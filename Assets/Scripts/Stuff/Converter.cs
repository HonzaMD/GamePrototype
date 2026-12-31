using Assets.Scripts.Bases;
using Assets.Scripts.Core;
using Assets.Scripts.Core.Inventory;
using Assets.Scripts.Map;
using Assets.Scripts.Utils;
using System.Collections.Generic;
using UnityEngine;

namespace Assets.Scripts.Stuff
{
    /// <summary>
    /// Premena objektu ve svete (Ksid.Convertable) na jine, pouziva ho DirtBuilder. Recepty jsou natvrdo v kodu,
    /// zebrik -> posuvne dvere (Docs/dvere.md), dve utrzene travy -> postel, postel -> pylon zakladny (postel zustane).
    /// </summary>
    public class Converter : ITargetAction
    {
        private const float Reach = 1.5f;           // od handlu nastroje ke kurzoru, v XY
        private const float LadderRadius = 1.2f;    // od kurzoru ke stredu segmentu zebriku, v XY
        private const float ChainTolerance = 0.1f;  // o kolik smi segment zebriku uhnout z rady
        private const int TrunksPerSegment = 2;     // cena dveri v kusech TreeTrunk

        private const float GrassRadius = 1f;     // mezi stredy obou trav, v XY
        private const int TrunksPerBed = 4;

        private const float PylonReach = 2.5f;      // jako Reach
        private const float PylonFloorDepth = 2f;   // jak hluboko pod stredem nohou hrace se hleda podlaha
        private const int GravelsPerPylon = 8;
        private const int GoldenGravelsPerPylon = 3;
        private const int LightsPerPylon = 2;

        // Novy recept: hodnota tady, podminka v GetConversion, vetev v CanDo a Do.
        private enum Conversion { None, LadderToDoor, GrassToBed, BedToPylon }

        private readonly Placeable tool;

        // Vysledek CanDo pro Do. Static, spolecne vsem nastrojum a receptum: Do nasleduje hned po CanDo tehoz cile.
        private static readonly List<Placeable> sources = new();    // co se premeni, u zebriku segmenty v poradi
        private static Vector3 bedCenter;
        private static bool bedFits;
        private static readonly List<(Label Material, int Count)> cost = new();     // kazdy material nejvys jednou
        private static Vector3 pylonPos;
        private static string pylonProblem;     // proc pylon postavit nejde (krome ceny), null = jde
        private static readonly List<int> baseCells = new();
        private static readonly List<Placeable> baseItems = new();      // volne postele a truhly v prostoru
        private static readonly EnclosedSpaceFinder spaceFinder = new();

        public Converter(Placeable tool) => this.tool = tool;

        Ksid ITargetAction.TargetKsid => Ksid.Convertable;

        bool ITargetAction.CanDo(Label target, Character3 character, PlayerAction action)
        {
            switch (GetConversion(target))
            {
                case Conversion.LadderToDoor: return CanConvertLadder((Placeable)target, character, action);
                case Conversion.GrassToBed: return CanConvertGrass((Placeable)target, character, action);
                case Conversion.BedToPylon: return CanBuildPylon((Placeable)target, character, action);
                default: return false;
            }
        }

        bool ITargetAction.Do(Label target, Character3 character)
        {
            switch (GetConversion(target))
            {
                case Conversion.LadderToDoor: return TryConvertLadder(character);
                case Conversion.GrassToBed: return TryConvertGrass(character);
                case Conversion.BedToPylon: return TryBuildPylon((Placeable)target, character);
                default: return false;
            }
        }

        private static Conversion GetConversion(Label target)
        {
            if (target.KsidGet.IsChildOfOrEq(Ksid.Ladder))
                return Conversion.LadderToDoor;
            if (target.KsidGet.IsChildOfOrEq(Ksid.GrassCutOff))
                return Conversion.GrassToBed;
            if (target.KsidGet.IsChildOfOrEq(Ksid.Bed))
                return Conversion.BedToPylon;
            return Conversion.None;
        }

        private static void SetCost(Label material, int count)
        {
            cost.Clear();
            cost.Add((material, count));
        }

        // Zaplati cost a energii, nebo ohlasi, co chybi, a nevezme nic.
        private static bool TryPay(Character3 character)
        {
            // Material prvni: cerveny obrys hlasi prave jeho nedostatek.
            if (!HasMaterial(character))
            {
                character.Announce(Announcements.NotEnoughMaterial, AnnounceStyle.Warning);
                return false;
            }
            if (!character.Status.TryDo(EnergyAction.Convert))
            {
                character.ReportNotEnoughEnergy();
                return false;
            }

            foreach (var (material, count) in cost)
                character.Inventory.TryConsume(material, count);
            return true;
        }

        private static bool HasMaterial(Character3 character)
        {
            foreach (var (material, count) in cost)
            {
                if (!HasMaterial(character, material, count))
                    return false;
            }
            return true;
        }

        private static bool HasMaterial(Character3 character, Label material, int count) => character.Inventory.CountConsumable(material) >= count;

        // Preda cost k zobrazeni, volat az po SetOutline.
        private static void ShowCost(Character3 character, PlayerAction action)
        {
            foreach (var (material, count) in cost)
                action.AddCost(material, count, HasMaterial(character, material, count));
        }

        // Drzadlo nastroje ke kurzoru v rovine cile.
        private bool IsInReach(Vector2 cursor, float reach = Reach) => (cursor - tool.GetHoldHandle().position.XY()).sqrMagnitude <= reach * reach;

        private bool TryConvertLadder(Character3 character)
        {
            if (!TryPay(character))
                return false;

            ConvertLadder();
            return true;
        }

        // Bez materialu si klik taky zabere, obrys je cerveny a Do ohlasi duvod.
        private bool CanConvertLadder(Placeable target, Character3 character, PlayerAction action)
        {
            Vector2 cursor = action.GetMousePosOnZPlane(target.transform.position.z).XY();
            if (!IsInReach(cursor))
                return false;

            FindLadder(target, cursor);
            SetCost(Game.Instance.PrefabsStore.TreeTrunk, sources.Count * TrunksPerSegment);

            var color = HasMaterial(character) ? OutlineColors.Allowed : OutlineColors.Blocked;
            action.SetOutline(ActionKind.HandActivate, color, ActionTexts.ConvertToDoor);
            ShowCost(character, action);
            foreach (var segment in sources)
                action.AddOutlined(segment);
            return true;
        }

        // Souvisla rada segmentu kolem target, do LadderRadius od kurzoru.
        private void FindLadder(Placeable target, Vector2 cursor)
        {
            sources.Clear();
            sources.Add(target);

            Vector3 step = target.transform.up * Game.Instance.PrefabsStore.LadderSegment.Size.y;
            ExtendLadder(step, cursor);
            sources.Reverse();
            ExtendLadder(-step, cursor);
        }

        // Pridava za posledni segment. step: od jeho stredu ke stredu dalsiho.
        private void ExtendLadder(Vector3 step, Vector2 cursor)
        {
            while (TryFindNextSegment(sources[^1], ref step, out var next)
                && (next.Center - cursor).sqrMagnitude <= LadderRadius * LadderRadius)
            {
                sources.Add(next);
            }
        }

        // Joint sam nestaci, spojuje i zebriky vedle sebe. Soused musi navazovat v ose.
        private static bool TryFindNextSegment(Placeable segment, ref Vector3 step, out Placeable next)
        {
            var expected = segment.Center3D + step;
            foreach (var rbj in segment.ConnectedJoints())
            {
                var other = rbj.OtherObj;
                if (!other.Ksid.IsChildOfOrEq(Ksid.Ladder) || (other.Center3D - expected).sqrMagnitude > ChainTolerance * ChainTolerance)
                    continue;

                var up = other.transform.up * step.magnitude;
                step = Vector3.Dot(up, step) >= 0 ? up : -up;
                next = other;
                return true;
            }

            next = null;
            return false;
        }

        private void ConvertLadder()
        {
            var map = sources[0].GetMap();
            var parent = sources[0].LevelGroup;
            var saved = ListPool<SavedJoint>.Rent();
            var poses = ListPool<Pose>.Rent();
            var doors = ListPool<Placeable>.Rent();

            SpConnectionFinder.SaveJoints(sources, saved);
            foreach (var segment in sources)
                poses.Add(new Pose(segment.transform.position, segment.transform.rotation));

            foreach (var segment in sources)
                segment.Kill();
            sources.Clear();

            foreach (var pose in poses)
            {
                Placeable door = Game.Instance.PrefabsStore.DoorSegment.CreateWithotInit(parent);
                door.transform.SetPositionAndRotation(pose.position, pose.rotation);
                doors.Add(door);
                door.Init(map);
            }
            Physics.SyncTransforms();

            var connector = new SpConnectionFinder(doors, map, saved);
            connector.TryConnect();
            DoorSegment.LinkSegments(doors);

            saved.Return();
            poses.Return();
            doors.Return();
        }

        private static Placeable BedPrefab => Game.Instance.PrefabsStore.Bed;

        // Bez druhe travy klik nezabira. Bez mista nebo materialu ano, obrys je cerveny a Do ohlasi duvod.
        private bool CanConvertGrass(Placeable target, Character3 character, PlayerAction action)
        {
            if (!IsInReach(action.GetMousePosOnZPlane(target.transform.position.z).XY()) || !TryFindGrasses(target))
                return false;

            // Teziste trav, o pul vysky postele vys: lezici trava je nizsi nez postel, ta by jinak byla v podlaze.
            Vector2 center = (sources[0].Center + sources[1].Center) * 0.5f;
            center.y += BedPrefab.Size.y * 0.5f;
            bedCenter = center.AddZ(target.transform.position.z);
            bedFits = BedPrefab.IsFreeAt(bedCenter, null, sources);

            SetCost(Game.Instance.PrefabsStore.TreeTrunk, TrunksPerBed);

            bool allowed = bedFits && HasMaterial(character);
            action.SetOutline(ActionKind.HandActivate, allowed ? OutlineColors.Allowed : OutlineColors.Blocked, ActionTexts.ConvertToBed);
            ShowCost(character, action);
            foreach (var grass in sources)
                action.AddOutlined(grass);
            return true;
        }

        // K target najde nejblizsi dalsi travu ve stejne rovine.
        private bool TryFindGrasses(Placeable target)
        {
            sources.Clear();
            if (!IsUsableGrass(target))
                return false;

            var center = target.Center;
            var radius = new Vector2(GrassRadius, GrassRadius);
            var found = ListPool<Placeable>.Rent();
            target.GetMap().Get(found, center - radius, radius * 2, Ksid.GrassCutOff);

            Placeable second = null;
            float bestDistSq = GrassRadius * GrassRadius;
            foreach (var grass in found)
            {
                if (grass == target || grass.CellZ != target.CellZ || !IsUsableGrass(grass))
                    continue;
                float distSq = (grass.Center - center).sqrMagnitude;
                if (distSq <= bestDistSq)
                {
                    bestDistSq = distSq;
                    second = grass;
                }
            }
            found.Return();

            if (!second)
                return false;
            sources.Add(target);
            sources.Add(second);
            return true;
        }

        private static bool IsUsableGrass(Placeable grass) => grass.IsNonMoving && !grass.HasConnectable(ConnectableType.OwnedByInventory);

        private bool TryConvertGrass(Character3 character)
        {
            if (!bedFits)
            {
                character.Announce(Announcements.BuildBlocked, AnnounceStyle.Warning);
                return false;
            }
            if (!TryPay(character))
                return false;

            var map = sources[0].GetMap();
            var parent = sources[0].LevelGroup;
            foreach (var grass in sources)
                grass.Kill();
            sources.Clear();

            var bed = BedPrefab;
            bed.Create(parent, bedCenter - (Vector3)(bed.PosOffset + bed.Size * 0.5f), map);
            return true;
        }

        private static Placeable PylonPrefab => Game.Instance.PrefabsStore.BasePylon;

        // Kdyz neco chybi, klik si taky zabere, obrys je cerveny a Do ohlasi duvod.
        private bool CanBuildPylon(Placeable bed, Character3 character, PlayerAction action)
        {
            if (!IsInReach(action.GetMousePosOnZPlane(bed.transform.position.z).XY(), PylonReach))
                return false;

            var pylon = PylonPrefab;
            bool hasFloor = TryFindPylonPos(character, out pylonPos);
            pylonProblem = hasFloor ? FindPylonProblem(bed.GetMap()) : Announcements.NoFloor;

            var prefabs = Game.Instance.PrefabsStore;
            cost.Clear();
            cost.Add((prefabs.Gravel, GravelsPerPylon));
            cost.Add((prefabs.GoldenGravel, GoldenGravelsPerPylon));
            cost.Add((prefabs.PointLight, LightsPerPylon));

            bool allowed = pylonProblem == null && HasMaterial(character);
            action.SetOutline(ActionKind.HandActivate, allowed ? OutlineColors.Allowed : OutlineColors.Blocked, ActionTexts.BuildPylon);
            ShowCost(character, action);
            action.AddOutlined(bed);
            if (hasFloor)
            {
                action.AddPreview(pylon, pylonPos);
                foreach (var item in baseItems)
                {
                    if (item != bed)
                        action.AddOutlined(item);
                }
            }
            return true;
        }

        // Otestuje pylon na pylonPos, naplni baseCells a baseItems.
        private static string FindPylonProblem(Map.Map map)
        {
            baseCells.Clear();
            baseItems.Clear();

            var pylon = PylonPrefab;
            var center = pylonPos + (Vector3)(pylon.PosOffset + pylon.Size * 0.5f);
            int cellZ = pylonPos.z < Map.Map.CellSize.z * 0.5f ? 0 : 1;
            bool enclosed = spaceFinder.TryFind(map, map.WorldToCell(center), cellZ, baseCells);
            Base.FindFreeItems(map, baseCells, baseItems);

            if (!pylon.IsFreeAt(center, null, null))
                return Announcements.BuildBlocked;
            if (!enclosed)
                return Announcements.BaseNotEnclosed;
            if (!ContainsType(baseItems, Ksid.Bed))
                return Announcements.BaseNeedsBed;
            if (!ContainsType(baseItems, Ksid.Chest))
                return Announcements.BaseNeedsChest;
            return null;
        }

        private static bool ContainsType(List<Placeable> items, Ksid ksid)
        {
            foreach (var item in items)
            {
                if (item.Ksid.IsChildOfOrEq(ksid))
                    return true;
            }
            return false;
        }

        // Na x hrace v opacne rovine, na podlaze te roviny. Podlaha musi byt staticka a ne postel.
        private static bool TryFindPylonPos(Character3 character, out Vector3 pos)
        {
            float z = character.Placeable.CellZ == 0 ? Map.Map.CellSize.z : 0f;
            Vector3 origin = character.LegSphere.transform.position.WithZ(z);
            pos = default;
            if (!Physics.Raycast(origin, Vector3.down, out var hit, PylonFloorDepth, Game.Instance.CollisionLayaerMask, QueryTriggerInteraction.Ignore))
                return false;
            if (!Label.TryFind(hit.collider.transform, out var label) || label is not Placeable floor
                || !floor.IsStatic || floor.Ksid.IsChildOfOrEq(Ksid.Bed))
            {
                return false;
            }

            pos = hit.point;
            return true;
        }

        private static bool TryBuildPylon(Placeable bed, Character3 character)
        {
            if (pylonProblem != null)
            {
                character.Announce(pylonProblem, AnnounceStyle.Warning);
                return false;
            }
            if (!TryPay(character))
                return false;

            var pylon = PylonPrefab.Create(bed.LevelGroup, pylonPos, bed.GetMap());
            SpConnectionFinder.ConnectOne(pylon);
            pylon.GetComponent<Base>().InitSpace(baseCells, baseItems);
            return true;
        }
    }
}
