using Assets.Scripts.Bases;
using Assets.Scripts.Core;
using Assets.Scripts.Core.StaticPhysics;
using Assets.Scripts.Map;
using Assets.Scripts.Stuff.Vegetation;
using Assets.Scripts.Utils;
using System.Collections.Generic;
using UnityEngine;

namespace Assets.Scripts.Stuff
{
    public class TreeTrunk : PlaceableSibling, ISimpleTimerConsumer, IHasRbJointCleanup
    {
        // Stromova struktura
        private TreeTrunk Parent;
        private TreeTrunk FirstChild;
        private TreeTrunk NextSibling;
        private Dir8 Direction;
        private bool IsUnderground;

        // Konfigurace (nastaveno na prefabu nebo pri spawnu)
        public TreeSettings TreeSettings;

        // Pocet segmentu: 1 (ja) + pocet vsech potomku
        private int SegmentCount;
        // Balance: kladne = prevaha nadzemi, zaporne = prevaha podzemi
        private float UndergroundBalance;
        private bool isGrowing;
        private bool hasBranch;
        private Collider myCollider;
        private int thicknessLevel = 1;
        private Transform myBranch; // child transform branche ze ktere tento segment vede

        // ISimpleTimerConsumer
        private int timerTag;
        int ISimpleTimerConsumer.ActiveTag { get => timerTag; set => timerTag = value; }

        private bool IsController => Parent == null;

        private void Awake()
        {
            myCollider = GetComponentInChildren<Collider>();
        }

        public override float GetMass()
        {
            return TreeSettings.BaseMass * thicknessLevel * thicknessLevel;
        }

        public override (float StretchLimit, float CompressLimit, float MomentLimit) SpLimits
        {
            get
            {
                float f = Mathf.Pow(thicknessLevel, TreeSettings.SpForceExponent);
                float m = Mathf.Pow(thicknessLevel, TreeSettings.SpMomentExponent);
                return (TreeSettings.BaseSpStretchLimit * f, TreeSettings.BaseSpCompressLimit * f, TreeSettings.BaseSpMomentLimit * m);
            }
        }

        private enum GrowTarget : byte { None, Free, Dirt }

        private struct GrowthCandidate
        {
            public TreeTrunk Source;
            public Dir8 Direction;
            public float Weight;
            public Placeable DirtTarget; // null = nadzemni, jinak hlina v cilove bunce
        }

        private static readonly List<GrowthCandidate> candidates = new List<GrowthCandidate>();

        private struct FruitCandidate
        {
            public TreeTrunk Segment;
            public float Weight;
        }

        private static readonly List<FruitCandidate> fruitCandidates = new List<FruitCandidate>();
        private static readonly List<TreeTrunk> roots = new List<TreeTrunk>();
        private static readonly List<RbJoint> fruitJoints = new List<RbJoint>();
        private int fruitTick;
        private int lastBranchTarget = -1; // -1 = jeste nepocitano

        // Listnata vetev (Ksid.Branch) vyrusta pod nahodnym uhlem BranchAngleFrom..To vlevo nebo vpravo od segmentu, BranchEndOffset pred jeho koncem
        private struct BranchSpot
        {
            public TreeTrunk Segment;
            public float Side; // -1 vlevo, 1 vpravo
        }

        private static readonly List<BranchSpot> branchSpots = new List<BranchSpot>();
        private static readonly List<Label> branches = new List<Label>();
        private static readonly RaycastHit[] branchHits = new RaycastHit[16];
        private static readonly Collider[] branchOverlaps = new Collider[16];

        protected override void AfterMapPlaced(Map.Map map, bool goesFromInventory)
        {
            ApplyThicknessScale(thicknessLevel);

            if (Parent == null)
            {
                // Volna vetev, neroste. Strom z ni udela az Plant.
                SegmentCount = 1;
                UndergroundBalance = 1f;
                AttachRigidBody(true, false);
            }

            base.AfterMapPlaced(map, goesFromInventory);
        }

        /// <summary>
        /// Zasadi volnou vetev tam, kde je: napoji ji na hlinu nebo okolni statiku a spusti rust.
        /// </summary>
        public void Plant(Map.Map map)
        {
            DetachRigidBody(true, false);

            // Zjistime zda jsme v hline
            ref var cell = ref map.GetCell(Pivot);
            var dirt = FindDirt(ref cell);
            if (dirt != null)
            {
                IsUnderground = true;
                DisableCollider();
                var rbj = CreateRbJoint(dirt);
                rbj.SetupSp();
                rbj.EnableRbjCleanup(this);
            }
            else
            {
                var segments = ListPool<Placeable>.Rent();
                segments.Add(this);
                Physics.SyncTransforms();
                var connector = new SpConnectionFinder(segments, map);
                connector.TryConnect();
                segments.Return();
            }

            UndergroundBalance = IsUnderground ? TreeSettings.UndergroundBalanceWeight : 1f;

            StartGrowth();
        }

        public override void Cleanup(bool goesToInventory)
        {
            StopGrowth();
            RemoveFromParent();
            DetachChildren();
            if (IsUnderground)
                EnableCollider();
            ReturnBranchesToPool();

            NextSibling = null;
            SegmentCount = 0;
            UndergroundBalance = 0;
            IsUnderground = false;
            myBranch = null;
            fruitTick = 0;
            lastBranchTarget = -1;
            if (thicknessLevel > 1)
            {
                thicknessLevel = 1;
                ApplyThicknessScale(1);
            }

            base.Cleanup(goesToInventory);
        }

        // Rust

        public void StartGrowth()
        {
            if (IsController && TreeSettings != null && !isGrowing)
            {
                isGrowing = true;
                this.Plan(TreeSettings.GetGrowthDelay());
            }
        }

        public void StopGrowth()
        {
            isGrowing = false;
            timerTag++;
        }

        void ISimpleTimerConsumer.OnTimer()
        {
            if (HasActiveRB)
            {
                StopGrowth();
                return;
            }

            if (SegmentCount < TreeSettings.MaxSegments)
                TryGrow();

            if ((TreeSettings.FruitPrefab != null || TreeSettings.BranchPrefab != null) && ++fruitTick >= TreeSettings.FruitTickInterval)
            {
                fruitTick = 0;
                TryGrowFruitAndBranches();
            }

            if (isGrowing)
                this.Plan(TreeSettings.GetGrowthDelay());
        }

        private void TryGrow()
        {
            var map = GetMap();
            candidates.Clear();
            float totalWeight = 0f;

            CollectCandidates(this, map, ref totalWeight);

            if (candidates.Count > 0 && totalWeight > 0f)
            {
                float roll = Random.Range(0f, totalWeight);
                float cumulative = 0f;
                for (int i = 0; i < candidates.Count; i++)
                {
                    cumulative += candidates[i].Weight;
                    if (roll <= cumulative)
                    {
                        var c = candidates[i];
                        GrowSegment(c.Source, c.Direction, c.Source.Pivot + c.Direction.ToVector(), map, c.DirtTarget);
                        break;
                    }
                }
            }

            candidates.Clear();
        }

        private void CollectCandidates(TreeTrunk node, Map.Map map, ref float totalWeight)
        {
            int cellZ = node.CellZ;

            for (int d = 0; d < 8; d++)
            {
                var dir = (Dir8)d;
                if (node.Parent != null && dir == node.Direction.Opposite())
                    continue;

                TryAddCandidate(node, dir, map, cellZ, ref totalWeight);
            }

            var child = node.FirstChild;
            while (child != null)
            {
                CollectCandidates(child, map, ref totalWeight);
                child = child.NextSibling;
            }
        }

        private void TryAddCandidate(TreeTrunk source, Dir8 dir, Map.Map map, int cellZ, ref float totalWeight)
        {
            var targetPos = source.Pivot + dir.ToVector();
            var growTarget = GetGrowTarget(source, map, targetPos, cellZ, out var dirtTarget);
            if (growTarget == GrowTarget.None)
                return;

            bool direct = dir == source.Direction || dir == source.Direction.Opposite();
            bool targetUnderground = growTarget == GrowTarget.Dirt;

            float weight = 1;

            weight *= GetBalanceWeight(targetUnderground);
            if (weight <= 0)
                return;

            if (!targetUnderground && !direct)
            {
                weight *= TreeSettings.BranchWeight;
                if (HasNearbyBranch(source))
                    weight *= TreeSettings.NearBranchWeight;
                if (source.FirstChild == null)
                    weight *= TreeSettings.EndBranchPenalty;
            }

            // Smerova vaha
            if (targetUnderground)
                weight *= dir.Opposite().UpWeight(TreeSettings.RootUpExponent);
            else
                weight *= dir.UpWeight(TreeSettings.UpExponent);

            // Volny prostor - jen nadzemni
            if (!targetUnderground)
            {
                weight *= GetFreeNeighborWeight(map, targetPos, cellZ);
            }

            weight *= GetCenterWeight(targetPos.x);

            if (weight <= 0)
                return;

            candidates.Add(new GrowthCandidate
            {
                Source = source,
                Direction = dir,
                Weight = weight,
                DirtTarget = dirtTarget,
            });
            totalWeight += weight;
        }

        private GrowTarget GetGrowTarget(TreeTrunk source, Map.Map map, Vector2 targetPos, int cellZ, out Placeable dirtTarget)
        {
            dirtTarget = null;
            ref var cell = ref map.GetCell(targetPos);
            bool hasPart = cell.Blocking.HasSubFlag(SubCellFlags.Part, cellZ);

            if (!hasPart)
            {
                // Volna bunka - nadzemni rust
                return GrowTarget.Free;
            }

            // Nadzemni source nemuze prechazet do zeme (krome controlleru)
            if (!source.IsUnderground && !source.IsController)
                return GrowTarget.None;

            // Bunka je obsazena - zkusime najit hlinu

            // Kontrola zda bunka neobsahuje neco co blokuje koreny (napr. jiny TreeTrunk)
            if (map.ContainsType(ref cell, Ksid.BlocksTreeRoots))
                return GrowTarget.None;

            dirtTarget = FindDirt(ref cell);
            return dirtTarget != null ? GrowTarget.Dirt : GrowTarget.None;
        }

        private static Placeable FindDirt(ref Map.Cell cell)
        {
            foreach (var p in cell)
            {
                if (p.Ksid.IsChildOfOrEq(Ksid.Dirt) && !p.HasActiveRB)
                    return p;
            }
            return null;
        }

        private float GetBalanceWeight(bool targetUnderground)
        {
            float balance = UndergroundBalance * TreeSettings.BalanceWeight / SegmentCount;
            // balance > 0 = prevaha nadzemi -> preferovat podzemi
            // balance < 0 = prevaha podzemi -> preferovat nadzemi
            if (targetUnderground)
                balance *= -1;

            return Mathf.Clamp01(1 - balance);
        }

        private static bool HasNearbyBranch(TreeTrunk node)
        {
            if (node.Parent != null && node.Parent.hasBranch)
                return true;
            var child = node.FirstChild;
            while (child != null)
            {
                if (child.hasBranch)
                    return true;
                child = child.NextSibling;
            }
            return false;
        }

        private float GetCenterWeight(float targetX)
        {
            float dist = Mathf.Abs(targetX - Pivot.x);
            return 1f / (1f + dist * TreeSettings.CenterPreference);
        }

        private float GetFreeNeighborWeight(Map.Map map, Vector2 targetPos, int cellZ)
        {
            int freeCount = 0;
            for (int d = 0; d < 8; d++)
            {
                var neighborPos = targetPos + ((Dir8)d).ToVector();
                var blocking = map.GetCellBlocking(neighborPos);
                if (!blocking.HasSubFlag(SubCellFlags.Part, cellZ))
                    freeCount++;
            }

            var weight = freeCount / 8f;
            return weight * weight;
        }

        private void GrowSegment(TreeTrunk parentTrunk, Dir8 direction, Vector2 targetPos, Map.Map map, Placeable dirtTarget)
        {
            var pos = new Vector3(targetPos.x, targetPos.y, parentTrunk.transform.position.z);
            bool isDiagonal = direction.IsDiagonal();
            bool underground = dirtTarget != null;
            bool direct = direction == parentTrunk.Direction || direction == parentTrunk.Direction.Opposite();

            var prefab = isDiagonal
                ? Game.Instance.PrefabsStore.TreeTrunkDg
                : Game.Instance.PrefabsStore.TreeTrunk;

            var newTrunk = prefab.CreateWithotInit(LevelGroup, pos);

            newTrunk.transform.rotation = direction.ToRotation();

            // Nastav stromovou strukturu pred Init
            newTrunk.Parent = parentTrunk;
            newTrunk.Direction = direction;
            newTrunk.TreeSettings = TreeSettings;
            newTrunk.IsUnderground = underground;
            newTrunk.SegmentCount = 1;
            if (direct && parentTrunk.thicknessLevel > 1)
                newTrunk.thicknessLevel = parentTrunk.thicknessLevel - 1;
            float balanceDelta = underground ? TreeSettings.UndergroundBalanceWeight : 1f;
            newTrunk.UndergroundBalance = balanceDelta;

            AddChild(parentTrunk, newTrunk);

            // Umisti na mapu
            newTrunk.Init(map);
            if (!underground)
                DropCollidingBranches(newTrunk);

            // Propoj statickou fyzikou s parentem
            var rbj = parentTrunk.CreateRbJoint(newTrunk);
            rbj.SetupSp();
            rbj.OtherConnectable.EnableRbjCleanup(newTrunk);

            // Podzemni: deaktivuj collider a propoj s hlinou
            if (underground)
            {
                newTrunk.DisableCollider();
                var dirtRbj = newTrunk.CreateRbJoint(dirtTarget);
                dirtRbj.SetupSp();
                dirtRbj.EnableRbjCleanup(newTrunk);
            }

            PropagateCountChange(parentTrunk, 1, balanceDelta);

            // Vizualni odbocka
            if (!direct)
            {
                CreateBranchVisual(newTrunk, parentTrunk, direction, isDiagonal);
            }
        }

        // Plody

        private void TryGrowFruitAndBranches()
        {
            var map = GetMap();
            ClearTreeInfo();
            int aboveGround = 0;
            float totalWeight = 0f;

            CollectTreeInfo(this, map, ref aboveGround, ref totalWeight);
            int elements = GetRootElements(map);

            if (TreeSettings.FruitPrefab != null)
            {
                if (totalWeight > 0f && Random.value < GetFruitChance(aboveGround, fruitJoints.Count, elements))
                {
                    CreateFruit(PickFruitSegment(totalWeight), map);
                    PayForFruit(map);
                }

                if (fruitJoints.Count > 0 && Random.value < GetFruitActivateChance(elements))
                    TryActivateFruit(map);
            }

            if (TreeSettings.BranchPrefab != null)
                UpdateBranches(map, aboveGround, elements);

            ClearTreeInfo();
        }

        private static void ClearTreeInfo()
        {
            fruitCandidates.Clear();
            roots.Clear();
            fruitJoints.Clear();
            branchSpots.Clear();
            branches.Clear();
        }

        private void CollectTreeInfo(TreeTrunk node, Map.Map map, ref int aboveGround, ref float totalWeight)
        {
            if (node.IsUnderground)
            {
                roots.Add(node);
            }
            else
            {
                aboveGround++;
                int occupied = CollectBranches(node);
                if ((occupied & 1) == 0)
                    branchSpots.Add(new BranchSpot { Segment = node, Side = -1f });
                if ((occupied & 2) == 0)
                    branchSpots.Add(new BranchSpot { Segment = node, Side = 1f });
                if (TryGetFruitJoint(node, out var fruitJoint))
                {
                    fruitJoints.Add(fruitJoint);
                }
                else
                {
                    float weight = GetFruitPlaceWeight(node, map);
                    if (weight > 0f)
                    {
                        fruitCandidates.Add(new FruitCandidate { Segment = node, Weight = weight });
                        totalWeight += weight;
                    }
                }
            }

            var child = node.FirstChild;
            while (child != null)
            {
                CollectTreeInfo(child, map, ref aboveGround, ref totalWeight);
                child = child.NextSibling;
            }
        }

        // Plod = pripojeny RbJoint na Ksid.Fruit. Utrzeny/sebrany plod spoj zrusi, neni treba nic pamatovat.
        private static bool TryGetFruitJoint(TreeTrunk node, out RbJoint fruitJoint)
        {
            var t = node.ParentForConnections;
            for (int i = 0; i < t.childCount; i++)
            {
                if (t.GetChild(i).TryGetComponent(out RbJoint j) && j.IsConnected && j.OtherObj.Ksid.IsChildOfOrEq(Ksid.Fruit))
                {
                    fruitJoint = j;
                    return true;
                }
            }
            fruitJoint = null;
            return false;
        }

        // Pod segmentem musi byt volna bunka. Preferovany je nevertikalni predposledni segment.
        private float GetFruitPlaceWeight(TreeTrunk node, Map.Map map)
        {
            var below = map.GetCellBlocking(node.Pivot + Dir8.Down.ToVector());
            if (below.HasSubFlag(SubCellFlags.Part, node.CellZ))
                return 0f;

            bool vertical = node.Direction == Dir8.Up || node.Direction == Dir8.Down;
            bool preferred = node.Parent != null && !vertical && HasLeafChild(node);
            return preferred ? TreeSettings.FruitPreferredWeight : TreeSettings.FruitOtherWeight;
        }

        private static bool HasLeafChild(TreeTrunk node)
        {
            var child = node.FirstChild;
            while (child != null)
            {
                if (child.FirstChild == null)
                    return true;
                child = child.NextSibling;
            }
            return false;
        }

        // Navrh, konstanty se budou ladit
        private float GetFruitChance(int aboveGround, int fruitCount, int elements)
        {
            var s = TreeSettings;
            float size = Mathf.Clamp01((float)(aboveGround - s.FruitMinSegments) / Mathf.Max(1, s.FruitFullSegments - s.FruitMinSegments));
            if (size <= 0f)
                return 0f;

            float p = Mathf.Clamp01(s.FruitBaseChance * size * Mathf.Pow(s.FruitCountDecay, fruitCount));
            return ApplyElementFactor(p, elements / s.FruitElementsPerRoll);
        }

        // Raw: dluh v jednom koreni snizi soucet
        private static int GetRootElements(Map.Map map)
        {
            int elements = 0;
            foreach (var root in roots)
                elements += map.CellSim.GetElementRaw(map.WorldToCell(root.Center));
            return elements;
        }

        // Pri >= 0 elementech nula, s dluhem roste log2: pri -N zakladni sance, pri -3N dvojnasobna, -7N trojnasobna...
        private float GetFruitActivateChance(int elements)
        {
            if (elements >= 0)
                return 0f;
            var s = TreeSettings;
            return Mathf.Clamp01(s.FruitActivateBaseChance * Mathf.Log(1f - elements / s.FruitElementsPerRoll, 2f));
        }

        // Odpoji nahodny plod a aktivuje ho (ThrowAndConvert ho pri dotyku promeni v priseru).
        // Jen kdyz plod umi promenu a v okoli neni prisera stejneho typu.
        private void TryActivateFruit(Map.Map map)
        {
            if (!TreeSettings.FruitPrefab.TryGetComponent(out ThrowAndConvert tac))
                return;
            var monster = tac.ConvertTo;
            if (monster == null)
                return;
            if (monster.Settings.SecondaryMapIndex == SecondaryMap.Beasts && IsMonsterNear(map, monster))
                return;

            var joint = fruitJoints[Random.Range(0, fruitJoints.Count)];
            var fruit = joint.OtherObj;
            joint.Disconnect();
            fruit.TryActivateByThrow();
        }

        private bool IsMonsterNear(Map.Map map, Placeable monster)
        {
            float radius = TreeSettings.FruitMonsterRadius;
            var r = new Vector2(radius, radius);
            return map.Secondary(monster.Settings.SecondaryMapIndex).ContainsType(Center - r, r * 2f, monster.Ksid);
        }

        // rolls = elementy / FruitElementsPerRoll
        //  rolls >= 1: tolik hodu kostkou se sanci p
        //  0..1:       p * lerp(Zero, 1, rolls)
        //  < 0:        p * Zero * (Debt/Zero)^(-rolls) — pri -1 vyjde p * Debt
        private float ApplyElementFactor(float p, float rolls)
        {
            var s = TreeSettings;
            if (rolls >= 1f)
                return 1f - Mathf.Pow(1f - p, rolls);
            if (rolls >= 0f)
                return p * Mathf.Lerp(s.FruitZeroElementFactor, 1f, rolls);
            return p * s.FruitZeroElementFactor * Mathf.Pow(s.FruitDebtElementFactor / s.FruitZeroElementFactor, -rolls);
        }

        private static TreeTrunk PickFruitSegment(float totalWeight)
        {
            float roll = Random.Range(0f, totalWeight);
            float cumulative = 0f;
            for (int i = 0; i < fruitCandidates.Count; i++)
            {
                cumulative += fruitCandidates[i].Weight;
                if (roll <= cumulative)
                    return fruitCandidates[i].Segment;
            }
            return fruitCandidates[fruitCandidates.Count - 1].Segment;
        }

        private void CreateFruit(TreeTrunk segment, Map.Map map)
        {
            var s = TreeSettings;
            var prefab = s.FruitPrefab;

            // Plod pod spodkem vetve: polomer valce kmene (mesh r = 0.5 * scale) + FruitGap + polomer plodu.
            // U diagonaly je spodek pod osou dal o sqrt(2).
            float trunkR = 0.5f * (s.ScaleConstant + (segment.thicknessLevel - 1) * s.ScalePerLevel);
            if (segment.Direction.IsDiagonal())
                trunkR *= 1.4142136f;
            float fruitR = prefab.Size.y * 0.5f;

            Vector2 center = segment.Center + Vector2.down * (trunkR + s.FruitGap + fruitR);
            var pos = (center - prefab.PosOffset - prefab.Size * 0.5f).AddZ(segment.transform.position.z);

            var fruit = prefab.CreateWithotInit(LevelGroup, pos);
            fruit.Init(map);

            // Plod visi dynamicky na FixedJointu, kmen dostane kinematicke RB (HasActiveRB zustane false)
            fruit.AttachRigidBody(true, false);
            segment.CreateRbJoint(fruit).SetupRb();
        }

        // Cena rovnym dilem z korenu s elementy, jinak ze vsech korenu (muze jit do zaporu). Bez korenu zdarma.
        private void PayForFruit(Map.Map map)
        {
            if (roots.Count == 0)
                return;

            var cellSim = map.CellSim;
            int paying = 0;
            foreach (var root in roots)
            {
                if (cellSim.GetElement(map.WorldToCell(root.Center)) > 0)
                    paying++;
            }

            int share = Mathf.CeilToInt((float)TreeSettings.FruitCost / (paying > 0 ? paying : roots.Count));
            foreach (var root in roots)
            {
                var cell = map.WorldToCell(root.Center);
                if (paying == 0 || cellSim.GetElement(cell) > 0)
                    cellSim.AddElement(cell, -share);
            }
        }

        // Listnate vetve

        // Pod cilem pridava, nad cilem s hysterezi shazuje; vzdy max jedna za tick a jen kdyz padne hod.
        // Cil se za jedno vyhodnoceni zmeni nejvys o 1 (krivka je u malo elementu prudka). Prvni cil vychazi z poctu vetvi.
        private void UpdateBranches(Map.Map map, int aboveGround, int elements)
        {
            var s = TreeSettings;
            int last = lastBranchTarget >= 0 ? lastBranchTarget : branches.Count;
            int target = Mathf.Clamp(s.GetBranchTarget(aboveGround, elements), last - 1, last + 1);
            lastBranchTarget = target;

            if (branches.Count < target)
            {
                if (Random.value < s.BranchGrowChance)
                    TryGrowBranch(map);
            }
            else if (branches.Count > target * s.BranchDropMargin + 2f && Random.value < s.BranchDropChance)
            {
                DropBranch(branches[Random.Range(0, branches.Count)]);
            }
        }

        // Vetev = pripojeny RbJoint na Ksid.Branch, stejne jako plod.
        // Vraci obsazene strany segmentu: bit 0 = vlevo, bit 1 = vpravo (podle smeru vetve proti ose).
        private static int CollectBranches(TreeTrunk node)
        {
            int occupied = 0;
            var axis = node.myCollider.transform.up;
            var right = new Vector3(axis.y, -axis.x, 0f);
            var t = node.ParentForConnections;
            for (int i = 0; i < t.childCount; i++)
            {
                if (t.GetChild(i).TryGetComponent(out RbJoint j) && j.IsConnected && j.OtherObj.Ksid.IsChildOfOrEq(Ksid.Branch))
                {
                    var branch = j.OtherObj;
                    branches.Add(branch);
                    occupied |= Vector3.Dot(branch.transform.up, right) >= 0f ? 2 : 1;
                }
            }
            return occupied;
        }

        // Nahodne misto z volnych: vybrane misto, ktere neprojde, se vyradi a losuje se znovu
        private void TryGrowBranch(Map.Map map)
        {
            float length = GetBranchLength();
            Physics.SyncTransforms();
            while (branchSpots.Count > 0)
            {
                int index = Random.Range(0, branchSpots.Count);
                var spot = branchSpots[index];
                if (spot.Segment.GetBranchPlace(spot.Side, out var start, out var dir) && IsBranchFree(spot.Segment, start, dir, length))
                {
                    CreateBranch(spot.Segment, start, dir, map);
                    return;
                }
                branchSpots[index] = branchSpots[branchSpots.Count - 1];
                branchSpots.RemoveAt(branchSpots.Count - 1);
            }
        }

        // Koren vetve je na povrchu segmentu: primka vetve pak nezasahne primeho potomka (je tensi a vede o BranchAngleFrom..To jinam)
        private bool GetBranchPlace(float side, out Vector3 start, out Vector3 dir)
        {
            start = default;
            dir = default;
            if (!GetCapsule(out var center, out var axis, out float halfLength, out float radius))
                return false;
            var s = TreeSettings;
            var sideDir = new Vector3(axis.y, -axis.x, 0f) * side;
            start = center + axis * (halfLength - s.BranchEndOffset) + sideDir * radius;
            float angle = Random.Range(s.BranchAngleFrom, s.BranchAngleTo);
            dir = Quaternion.Euler(0f, 0f, -angle * side) * axis;
            return true;
        }

        private const float BranchRootProbe = 0.005f;

        // Primka vetve nesmi nic protnout, krome jinych listnatych vetvi a segmentu, ze ktereho roste.
        // Raycast nevidi collider, ve kterem zacina - koren se proto testuje zvlast malou kouli.
        private static bool IsBranchFree(TreeTrunk segment, Vector3 start, Vector3 dir, float length)
        {
            var game = Game.Instance;
            int mask = game.CollisionLayaerMask | game.SmallObjsCollisionMask;

            int count = Physics.RaycastNonAlloc(start, dir, branchHits, length, mask, QueryTriggerInteraction.Ignore);
            bool free = count < branchHits.Length;
            for (int i = 0; i < count; i++)
            {
                if (free)
                    free = !IsBranchObstacle(branchHits[i].collider, segment);
                branchHits[i] = default;
            }
            if (!free)
                return false;

            count = Physics.OverlapSphereNonAlloc(start, BranchRootProbe, branchOverlaps, mask, QueryTriggerInteraction.Ignore);
            free = count < branchOverlaps.Length;
            for (int i = 0; i < count; i++)
            {
                if (free)
                    free = !IsBranchObstacle(branchOverlaps[i], segment);
                branchOverlaps[i] = null;
            }
            return free;
        }

        private static bool IsBranchObstacle(Collider c, TreeTrunk segment)
        {
            if (!Label.TryFind(c.transform, out var l))
                return true;
            l = l.KillableLabel();
            return !l || (l != segment && !l.KsidGet.IsChildOfOrEq(Ksid.Branch));
        }

        private void CreateBranch(TreeTrunk segment, Vector3 start, Vector3 dir, Map.Map map)
        {
            var branch = TreeSettings.BranchPrefab.CreateWithotInit(LevelGroup, start);
            branch.transform.rotation = Quaternion.FromToRotation(Vector3.up, dir);
            branch.Init(map);
            segment.CreateRbJoint(branch).SetupAny();
        }

        private static void DropBranch(Label branch) => branch.DisconnectConnectables(ConnectableType.Physics);

        // Novy segment shodi vetve, do kterych vrostl - stejny test primky jako pri rustu vetve.
        // Vetve rodice primeho potomka neprotnou (koren je na povrchu rodice a vedou o BranchAngleFrom..To jinam).
        private void DropCollidingBranches(TreeTrunk trunk)
        {
            var s = TreeSettings;
            if (s.BranchPrefab == null || !trunk.GetCapsule(out var center, out var axis, out float halfLength, out float radius))
                return;

            // kandidati: vetve, jejichz kapsle se segmentu dotyka
            var a = axis * Mathf.Max(0f, halfLength - radius);
            int mask = 1 << s.BranchPrefab.gameObject.layer;
            int count = Physics.OverlapCapsuleNonAlloc(center - a, center + a, radius, branchOverlaps, mask, QueryTriggerInteraction.Ignore);
            if (count > 0)
                Physics.SyncTransforms(); // collider noveho segmentu jeste neni ve fyzice
            for (int i = 0; i < count; i++)
            {
                if (Label.TryFind(branchOverlaps[i].transform, out var l))
                {
                    l = l.KillableLabel();
                    if (l && l.KsidGet.IsChildOfOrEq(Ksid.Branch) && CrossesBranch(trunk.myCollider, l))
                        DropBranch(l);
                }
                branchOverlaps[i] = null;
            }
        }

        private static bool CrossesBranch(Collider trunkCollider, Label branch)
        {
            var start = branch.transform.position;
            if ((trunkCollider.ClosestPoint(start) - start).sqrMagnitude < 1e-8f)
                return true; // koren uvnitr segmentu
            var visual = branch.GetComponentInChildren<BranchVisual>();
            float length = visual != null ? visual.Length : 0.8f;
            return trunkCollider.Raycast(new Ray(start, branch.transform.up), out _, length);
        }

        // Kapsle segmentu ve world space (mesh i collider jsou na child objektu, osa = jeho y)
        private bool GetCapsule(out Vector3 center, out Vector3 axis, out float halfLength, out float radius)
        {
            if (myCollider is not CapsuleCollider cap)
            {
                center = axis = default;
                halfLength = radius = 0f;
                return false;
            }
            var t = cap.transform;
            var scale = t.lossyScale;
            center = t.TransformPoint(cap.center);
            axis = t.up;
            halfLength = cap.height * 0.5f * Mathf.Abs(scale.y);
            radius = cap.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            return true;
        }

        // Test se dela na nejdelsi variantu vetve
        private float GetBranchLength()
        {
            var visual = TreeSettings.BranchPrefab.GetComponentInChildren<BranchVisual>(true);
            return visual != null && visual.Settings != null ? visual.Settings.Length.y : 0.8f;
        }

        private void DisableCollider()
        {
            if (myCollider) myCollider.enabled = false;
        }

        private void EnableCollider()
        {
            if (myCollider) myCollider.enabled = true;
            if (hasBranch)
            {
                for (int i = transform.childCount - 1; i >= 0; i--)
                {
                    var child = transform.GetChild(i);
                    if (child.TryGetComponent<LabelWithSettings>(out var label) && label.Ksid == Ksid.TreeBranch)
                    {
                        var col = label.GetComponentInChildren<Collider>();
                        col.enabled = true;
                    }
                }
            }
        }

        private void CreateBranchVisual(TreeTrunk childTrunk, TreeTrunk onTrunk, Dir8 branchDirection, bool isDiagonal)
        {
            onTrunk.hasBranch = true;

            var prefab = isDiagonal
                ? Game.Instance.PrefabsStore.TreeBranchDg
                : Game.Instance.PrefabsStore.TreeBranch;

            var branch = Game.Instance.Pool.Get(prefab, onTrunk.transform);
            branch.transform.localPosition = Vector3.zero;
            branch.transform.rotation = branchDirection.ToRotation();

            // Scale na child objektu branche (mesh), podle levelu syna
            var meshTransform = branch.transform.GetChild(0);
            ApplyThicknessScale(meshTransform, childTrunk.thicknessLevel);

            // Syn si pamatuje svou branch
            childTrunk.myBranch = meshTransform;

            if (onTrunk.IsUnderground)
            {
                var col = branch.GetComponentInChildren<Collider>();
                if (col) col.enabled = false;
            }
        }

        private void ReturnBranchesToPool()
        {
            if (hasBranch)
            {
                for (int i = transform.childCount - 1; i >= 0; i--)
                {
                    var child = transform.GetChild(i);
                    if (child.TryGetComponent<LabelWithSettings>(out var label) && label.Ksid == Ksid.TreeBranch)
                    {
                        var col = label.GetComponentInChildren<Collider>();
                        col.enabled = true;
                        ApplyThicknessScale(col.transform, 1);
                        Game.Instance.Pool.Store(label, label.Prototype);
                    }
                }
                hasBranch = false;
            }
        }

        private static void AddChild(TreeTrunk parent, TreeTrunk child)
        {
            child.NextSibling = parent.FirstChild;
            parent.FirstChild = child;
        }

        private void PropagateCountChange(TreeTrunk node, int segmentDelta, float balanceDelta)
        {
            while (node != null)
            {
                node.SegmentCount += segmentDelta;
                node.UndergroundBalance += balanceDelta;

                int newLevel = TreeSettings.GetThicknessLevel(node.SegmentCount);
                if (newLevel > node.thicknessLevel)
                {
                    node.UpdateThickness(newLevel);
                }

                node = node.Parent;
            }
        }

        // Tloustka

        private void UpdateThickness(int newLevel)
        {
            float oldMass = GetMass();
            thicknessLevel = newLevel;
            float newMass = GetMass();

            PropagateLevelDiscontinuity();

            // Vizualni scale na child objektu (mesh + collider)
            ApplyThicknessScale(newLevel);

            // SP: aktualizuj hmotnost (delta sily)
            if (SpNodeIndex != 0)
            {
                var sp = Game.Instance.StaticPhysics;
                sp.ApplyForce(SpNodeIndex, Vector2.down * (newMass - oldMass));

                // SP: aktualizuj limity vsech jointu tohoto uzlu
                UpdateJointLimits(sp);
            }
        }

        private void PropagateLevelDiscontinuity()
        {
            var child = FirstChild;
            while (child != null)
            {
                if (child.myBranch == null && thicknessLevel > child.thicknessLevel + 1)
                {
                    child.UpdateThickness(thicknessLevel - 1);
                }
                child = child.NextSibling;
            }
        }

        private void ApplyThicknessScale(int level)
        {
            ApplyThicknessScale(myCollider.transform, level);
            if (myBranch != null)
                ApplyThicknessScale(myBranch, level);
        }

        private void ApplyThicknessScale(Transform t, int level)
        {
            float scale = TreeSettings.ScaleConstant + (level - 1) * TreeSettings.ScalePerLevel;
            var ls = t.localScale;
            ls.x = scale;
            ls.z = scale;
            t.localScale = ls;
        }

        // Vsechny SP jointy uzlu (kmen, hlina, cokoli z SpConnectionFinder)
        private void UpdateJointLimits(SpInterface sp)
        {
            var t = ParentForConnections;
            for (int i = 0; i < t.childCount; i++)
            {
                if (!t.GetChild(i).TryGetComponent(out RbJoint j) || (j.state & RbJoint.State.SpConnection) == 0)
                    continue;
                var other = j.OtherObj;
                if (other.SpNodeIndex == 0)
                    continue;

                var (s, c, m) = RbJoint.CombineSpLimits(this, other);
                sp.UpdateJointLimits(SpNodeIndex, other.SpNodeIndex, s, c, m);
            }
        }

        // Reakce na pretrzeni vazby

        void IHasRbJointCleanup.RbJointCleanup(RbJoint rbj)
        {
            if (rbj.OtherObj is TreeTrunk)
            {
                // Pretrzeni trunk-trunk: tento uzel je syn, odpojit od parenta
                RemoveFromParent();
            }
            else
            {
                // Pretrzeni trunk-hlina: zapnout collider
                if (IsUnderground)
                    EnableCollider();
            }
        }


        // Odpojeni ze stromove struktury

        private void RemoveFromParent()
        {
            if (Parent == null)
                return;

            PropagateCountChange(Parent, -SegmentCount, -UndergroundBalance);

            if (Parent.FirstChild == this)
            {
                Parent.FirstChild = NextSibling;
            }
            else
            {
                var sibling = Parent.FirstChild;
                while (sibling != null && sibling.NextSibling != this)
                    sibling = sibling.NextSibling;
                if (sibling != null)
                    sibling.NextSibling = NextSibling;
            }
            Parent = null;
            myBranch = null;
        }

        private void DetachChildren()
        {
            var child = FirstChild;
            FirstChild = null;
            while (child != null)
            {
                var next = child.NextSibling;
                child.NextSibling = null;
                child.Parent = null;
                child.myBranch = null;
                child = next;
            }
        }
    }
}
