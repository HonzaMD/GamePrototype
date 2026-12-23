using Assets.Scripts;
using Assets.Scripts.Bases;
using Assets.Scripts.Core;
using Assets.Scripts.Core.StaticPhysics;
using Assets.Scripts.Map;
using Assets.Scripts.Map.CellSims;
using Assets.Scripts.Utils;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;


[Flags]
public enum SubCellFlags : byte
{
    Free   = 0b0000,
    FullEx = 0b0010,
    Part   = 0b0001,
    Sand   = 0b0100,
    Full   = 0b0011,

    HasFloor = 0b0110,
}

[Flags]
public enum CellFlags
{
    Free              = 0b0000,

    // jednobitove hodnoty pred slozenymi: Unity inspektor pojmenuje jednobitovou hodnotu
    // prvni deklarovanou polozkou, ktera ji obsahuje (Cell0 by jinak prekryl Cell0Part)
    Cell0Part = SubCellFlags.Part << CellUtils.Cell0Shift,
    Cell0     = SubCellFlags.Full << CellUtils.Cell0Shift,
    Cell0Sand = SubCellFlags.Sand << CellUtils.Cell0Shift,

    Cell1Part = SubCellFlags.Part << CellUtils.Cell1Shift,
    Cell1     = SubCellFlags.Full << CellUtils.Cell1Shift,
    Cell1Sand = SubCellFlags.Sand << CellUtils.Cell1Shift,

    AllCells = Cell0 | Cell1,
    AllPartCells = Cell0Part | Cell1Part,
    AllFullEx = (SubCellFlags.FullEx << CellUtils.Cell0Shift) | (SubCellFlags.FullEx << CellUtils.Cell1Shift),
}

public class Placeable : Label, ILevelPlaceabe
{
    public Vector2 PosOffset;
    [HideInInspector]
    public Vector2 PlacedPosition = NotInMap;
    public Vector2 Size = new Vector2(0.5f, 0.5f);
    public Ksid Ksid;
    public CellFlags CellBlocking;
    [SerializeField, FormerlySerializedAs("AlwaysMapMove")]
    private bool alwaysMapMove;
    // index v Game.MovingObjects, -1 = neregistrovany
    [NonSerialized]
    public int MovingIndex = -1;
    [HideInInspector, NonSerialized]
    public int Tag;
    public PlaceableSettings Settings;
    private int spNodeIndex;

    public bool IsInMovingObjects => MovingIndex >= 0;

    /// <summary>
    /// RefreshMapPositions dela plny map.Move kazdou simulaci misto prahu 0,1 m. Lze menit za behu, Cleanup vraci hodnotu z prototypu.
    /// </summary>
    public bool AlwaysMapMove
    {
        get => alwaysMapMove;
        set
        {
            alwaysMapMove = value;
            Game.Instance.MovingObjects.RefreshAlwaysMapMove(this);
        }
    }

    public bool IsMapPlaced => PlacedPosition != NotInMap;
    public override bool IsAlive => IsMapPlaced;

    internal readonly static Vector2 NotInMap = new Vector2(-12345678f, 12345678f);

    // OBB corners computed in RefreshOBB, consumed by Map.Add/Move
    // Static: safe because everything runs on main thread
    internal static Vector2 TempObbC0, TempObbC1, TempObbC2, TempObbC3;

    public virtual void RefreshCoordinates()
    {
        var pos = transform.position;
        if (Settings.IsOBB || Settings.RecomputeBB)
            RefreshBounds(Settings.BBPosOffset, Settings.BBSize, pos);
        PlacedPosition = pos.XY() + PosOffset;
        if (!Settings.IsDoubleCell)
            CellBlocking = CellBlocking.MoveToPlane(pos.z);
        // FullEx resi Map.RefreshFullEx
    }

    /// <summary>
    /// Lezi objekt na mrizce bunek? Roh BB na rohu bunky a natoceni kolem Z na nasobek 90°.
    /// </summary>
    internal bool IsOnCellGrid(Vector2 mapOffset, float maxShift, float maxAngle)
    {
        var (shift, angle) = CellGridDeviation(mapOffset);
        return Mathf.Abs(shift.x) <= maxShift && Mathf.Abs(shift.y) <= maxShift && Mathf.Abs(angle) <= maxAngle;
    }

    /// <summary>
    /// Odchylka od mrizky: pootoceni kolem Z na nejblizsi nasobek 90° a posun rohu BB na roh bunky po tomto pootoceni.
    /// Ostatni osy rotace ma RB zamcene.
    /// </summary>
    private (Vector2 Shift, float Angle) CellGridDeviation(Vector2 mapOffset)
    {
        var right = transform.right;
        float angle = Mathf.Atan2(right.y, right.x) * Mathf.Rad2Deg;
        float quarters = Mathf.Round(angle / 90f);
        float angleDelta = quarters * 90f - angle;

        Vector2 size = Size;
        if (Settings.IsOBB || Settings.RecomputeBB)
        {
            size = Settings.BBSize;
            if (((int)quarters & 1) != 0)
                size = new Vector2(size.y, size.x);
        }

        // rotace kolem stredu stred nemeni, roh tedy staci spocitat pro zarovnanou velikost
        var corner = (Center - size * 0.5f - mapOffset) * Map.CellSize2dInv;
        var shift = Vector2.Scale(new Vector2(Mathf.Round(corner.x), Mathf.Round(corner.y)) - corner, Map.CellSize2d);
        return (shift, angleDelta);
    }

    private const float MaxAlignShift = 0.1f;
    private const float MaxAlignAngle = 10f;

    /// <summary>
    /// Pred vstupem do SP zarovna StartsCellAligned objekt, ktery je blizko mrizky. FullEx mu da Map.Move.
    /// Jen bez RB: s RbLabelem ho drzi RB vazba (nebo ruka) a transform neni jeho.
    /// </summary>
    internal void TryAlignToCell()
    {
        if (SpNodeIndex != 0 || !Settings.StartsCellAligned || HasRB || !IsMapPlaced
            || (CellBlocking & CellFlags.AllFullEx) != 0)
            return;

        var map = GetMap();
        var (shift, angle) = CellGridDeviation(map.mapOffset);
        if (Mathf.Abs(shift.x) > MaxAlignShift || Mathf.Abs(shift.y) > MaxAlignShift || Mathf.Abs(angle) > MaxAlignAngle)
            return;

        transform.RotateAround(Center3D, Vector3.forward, angle);
        transform.position += (Vector3)shift;
        KinematicMove(map);
    }

    private void RefreshBounds(Vector3 offset, Vector3 size, Vector3 pos)
    {
        var m = transform.localToWorldMatrix;
        TempObbC0 = m.MultiplyPoint3x4(offset);
        TempObbC1 = m.MultiplyPoint3x4(offset.PlusX(size.x));
        TempObbC2 = m.MultiplyPoint3x4(offset + size);
        TempObbC3 = m.MultiplyPoint3x4(offset.PlusY(size.y));

        Vector2 start = TempObbC0;
        Vector2 end = TempObbC0;
        TryExtendBounds(ref start, ref end, TempObbC1);
        TryExtendBounds(ref start, ref end, TempObbC2);
        TryExtendBounds(ref start, ref end, TempObbC3);

        PosOffset = start - pos.XY();
        Size = end - start;
    }

    public Vector2 Center => Pivot + PosOffset + Size * 0.5f;
    public Vector3 Center3D => transform.position + (Vector3)(PosOffset + Size * 0.5f);

    public virtual Ksid TriggerTargets => Ksid.Unknown;
    public virtual void AddTarget(Placeable p) { }
    public virtual void RemoveTarget(Placeable p) { }

    public override Ksid KsidGet => Ksid;
    public override bool IsGroup => Settings.HasSubPlaceables;
    public override Label Prototype => Settings.Prototype;
    public override Placeable PlaceableC => this;
    public override bool CanBeKilled => !Settings.Unseparable;
    public override PlaceableSettings GetSettings() => Settings;
    public virtual (float StretchLimit, float CompressLimit, float MomentLimit) SpLimits => (Settings.SpStretchLimit, Settings.SpCompressLimit, Settings.SpMomentLimit);
    protected virtual void AfterMapPlaced(Map map, bool goesFromInventory) { }
    protected virtual void MapPlacedStatic(Map map) { SetupCellSimMaterial(map, true); }
    /// <summary>
    /// Vstup do Game.MovingObjects (aktivni RB) a odchod z nich, i pri Cleanup.
    /// </summary>
    protected internal virtual void MovingChanged(bool moving) { }
    protected virtual void MapRemovedStatic(Map map) { SetupCellSimMaterial(map, false); }
    protected virtual void DirtFlagChange(Map map, Vector2Int cellPos, MaterialChangeType changeType) {  }

    public bool IsTrigger => Settings.IsTrigger;
    public int SpNodeIndex => spNodeIndex;
    public bool IsStatic => Settings.IsStatic || SpNodeIndex != 0;

    void ILevelPlaceabe.Instantiate(Map map, Transform parent, Vector3 pos)
    {
        var p = Instantiate(this, parent);
        p.LevelPlaceAfterInstanciate(map, pos);
    }
    bool ILevelPlaceabe.SecondPhase => false;
    Placeable ILevelPlaceabe.Prototype => this;


    public void LevelPlaceAfterInstanciate(Map map, Vector3 pos)
    {
        SetPlacedPosition(pos);
        Init(map);
    }

    public void SetPlacedPosition(Vector3 pos)
    {
        pos -= (Vector3)PosOffset;
        transform.position = pos;
    }

    public override void Init(Map map) => PlaceToMap(map, false);

    public void PlaceToMap(Map map, bool goesFromInventory)
    {
        AutoAttachRB();
        map.Add(this);
        if (HasActiveRB)
            Game.Instance.AddMovingObject(this, map);

        if (IsGroup)
        {
            var placeables = ListPool<Placeable>.Rent();
            GetComponentsInChildren(placeables);
            foreach (var p in placeables)
                if (p != this)
                    p.PlaceToMap(map, goesFromInventory);
            placeables.Return();
        }

        AfterMapPlaced(map, goesFromInventory);
        if (Settings.IsStatic)
            MapPlacedStatic(map);
    }

    private void AutoAttachRB()
    {
        if (Settings.AutoAtachRB && IsTopLabel)
            AttachRigidBody(true, false);
    }

    public override void Cleanup(bool goesToInventory)
    {
        if (IsMapPlaced)
        {
            var map = GetMap();
            map.Remove(this);
            Game.Instance.RemoveMovingObject(this);
            
            if (IsStatic)
                MapRemovedStatic(map);
            
            if (spNodeIndex != 0)
            {
                Game.Instance.StaticPhysics.RemoveNode(spNodeIndex);
                spNodeIndex = 0;
            }

            if (Settings.Prototype is Placeable proto)
            {
                CellBlocking = proto.CellBlocking;
                AlwaysMapMove = proto.AlwaysMapMove;
            }
        }
        base.Cleanup(goesToInventory);
    }

    public void KinematicMove(Map map)
    {
        map.Move(this);
        if (IsGroup)
        {
            var placeables = ListPool<Placeable>.Rent();
            GetComponentsInChildren(placeables);
            foreach (var p in placeables)
                if (p != this)
                    map.Move(p);
            placeables.Return();
        }
    }


    public void AttachRigidBody(bool startMoving, bool incConnection)
    {
        BefereAtachRigidBody();
        if (HasRB)
        {
            if (TryGetRbLabel(out var rbLabel))
            {
                rbLabel.Init(startMoving, false, incConnection);
            }
        }
        else
        {
            Transform transform = KillableLabel().transform;
            var rbLabel = Game.Instance.PrefabsStore.RbBase.Create(transform.parent, transform.position, null);
            var rb = rbLabel.Rigidbody;
            rb.mass = GetMass();
            transform.SetParent(rbLabel.transform, true);
            rbLabel.Init(startMoving, !startMoving, incConnection);
        }
    }

    public void RegisterMovingObjRecursivelly()
    {
        if (IsMapPlaced)
        {
            var map = GetMap();
            Game.Instance.AddMovingObject(this, map);
            if (IsGroup)
            {
                var placeables = ListPool<Placeable>.Rent();
                GetComponentsInChildren(placeables);
                foreach (var p in placeables)
                    if (p != this)
                        Game.Instance.AddMovingObject(p, map);
                placeables.Return();
            }
        }
    }

    public void UnRegisterMovingObjRecursivelly()
    {
        if (IsMapPlaced)
        {
            Game.Instance.RemoveMovingObject(this);
            if (IsGroup)
            {
                var placeables = ListPool<Placeable>.Rent();
                GetComponentsInChildren(placeables);
                foreach (var p in placeables)
                    if (p != this)
                        Game.Instance.RemoveMovingObject(p);
                placeables.Return();
            }
        }
    }

    public virtual void BefereAtachRigidBody()
    {
        TryCollapseSandCombiner();
    }

    private void TryCollapseSandCombiner()
    {
        if (Ksid.IsChildOf(Ksid.SandLike) && TryGetParentLabel(out var pl) && pl is SandCombiner sandCombiner)
        {
            sandCombiner.CollapseNow(this);
        }
    }

    public void DetachRigidBody(bool stopMoving, bool decConnection)
    {
        if (TryGetRbLabel(out var rbLabel))
        {
            if (stopMoving)
            {
                rbLabel.StopMoving();
            }
            if (decConnection)
                rbLabel.ChengeConnectionCounter(-1);
        }
    }

    public override float GetMass()
    {
        var rb = Rigidbody;
        if (rb && rb.mass > 0)
            return rb.mass;

        var settings = Settings;

        if (settings.Mass > 0)
            return settings.Mass;

        switch (settings.DensityMode)
        {
            case DensityMode.BoundingBox:
                {
                    int doublecell = settings.IsDoubleCell ? 2 : 1;
                    float vol = Size.x * Size.y * Mathf.Min(Size.x, Size.y) * doublecell;
                    return vol * settings.Density;
                }
            case DensityMode.Circle:
                {
                    float radius = Mathf.Min(Size.x, Size.y) / 2;
                    float vol = Mathf.PI * 4 * radius * radius * radius / 3;
                    return vol * settings.Density;
                }
            default:
                throw new InvalidOperationException("Neplatny case");
        }
    }

    /// <summary>
    /// Presun samotneho objektu. Objekty spojene RbJointy presouva ZMoveGroup.
    /// </summary>
    public bool CanZMove(float newZ, Label ignored) => !HasRbJoints() && IsFreeAtZ(newZ, ignored, null);

    private static readonly Collider[] collidersBuff = new Collider[32];

    /// <summary>
    /// Ma objekt na pozici newZ misto? Kolize s ignored a se cleny group nevadi.
    /// </summary>
    internal bool IsFreeAtZ(float newZ, Label ignored, List<Placeable> group) => IsFreeAt(Center.AddZ(newZ), ignored, group);

    /// <summary>
    /// Ma objekt misto, kdyz bude stred jeho BB v center? Lze volat i na prefabu. Kolize s ignored a se cleny group nevadi.
    /// </summary>
    internal bool IsFreeAt(Vector3 center, Label ignored, List<Placeable> group)
    {
        var halfSize = Vector2.Max(Size * 0.5f - new Vector2(0.05f, 0.05f), new Vector2(0.02f, 0.02f));
        var game = Game.Instance;
        int mask = gameObject.layer == game.SmallObjsLayer ? game.SmallObjsCollisionMask : game.CollisionLayaerMask;
        int count = Physics.OverlapBoxNonAlloc(center, halfSize.AddZ(0.2f), collidersBuff, Quaternion.identity, mask, QueryTriggerInteraction.Ignore);

        bool ok = count < collidersBuff.Length;
        for (int f = 0; f < count; f++)
        {
            if (ok)
            {
                ok = Label.TryFind(collidersBuff[f].transform, out var l);
                if (ok)
                {
                    l = l.KillableLabel();
                    ok = l && (l == ignored || (group != null && l is Placeable p && group.Contains(p)));
                }
            }
            collidersBuff[f] = null;
        }
        return ok;
    }

    public void SetTagRecursive(int tag)
    {
        if (IsGroup)
        {
            var placeables = ListPool<Placeable>.Rent();
            GetComponentsInChildren(placeables);
            foreach (var p in placeables)
                p.Tag = tag;
            placeables.Return();
        }
        else
        {
            Tag = tag;
        }
    }

    internal virtual void MoveZ(float newZ, Map map)
    {
        var rb = Rigidbody;
        if (rb)
        {
            rb.transform.position = rb.transform.position.WithZ(newZ);
        }
        else
        {
            if (!CanBeKilled)
                Debug.LogError("Hejbes necim co neni samostatna entita");
            transform.position = transform.position.WithZ(newZ);
            TryCollapseSandCombiner();
        }
        KinematicMove(map);
    }

    internal void SpFall(int index)
    {
        if (spNodeIndex == index)
        {
            BeforeSpFall();
            AttachRigidBody(true, false);
        }
    }

    /// <summary>
    /// Uzel opousti StaticPhysics a dostane aktivni RB. Vola se pred AttachRigidBody, SpNodeIndex je jeste platny.
    /// </summary>
    protected virtual void BeforeSpFall() { }

    internal void SpConnectEdgeAsRb(ref OutputCommand cmd)
    {
        if (spNodeIndex == cmd.indexA && cmd.nodeB.spNodeIndex == cmd.indexB)
        {
            RbJoint joint = CreateRbJoint(cmd.nodeB);
            joint.ClearSp();
            if (joint.state == RbJoint.State.None)
            {
                joint.SetupRb1();
                var j = Rigidbody.gameObject.AddComponent<FixedJoint>();
                j.breakForce = MathF.Min(cmd.compressLimit, cmd.stretchLimit) * PhysicsConsts.SpToRbLimitsMultiplier;
                j.breakTorque = cmd.momentLimit * PhysicsConsts.SpToRbLimitsMultiplier;
                //j.breakForce = float.PositiveInfinity;
                //j.breakTorque = float.PositiveInfinity;
                j.connectedBody = joint.OtherObj.Rigidbody;
                joint.SetupRb2(j);
            }
        }
    }

    internal void SpBreakEdge(ref OutputCommand cmd)
    {
        if (spNodeIndex == cmd.indexA && cmd.nodeB.spNodeIndex == cmd.indexB && TryFindRbJoint(cmd.nodeB, out var j))
        {
            var pos = Center3D + (cmd.nodeB.Center3D - Center3D) * 0.5f;
            var particleEffect = Game.Instance.PrefabsStore.ParticleEffect.CreateWithotInit(LevelGroup, pos);
            particleEffect.Init(10);

            j.ClearSp();
            j.Disconnect();
        }
    }

    public bool TryFindRbJoint(Placeable to, out RbJoint output)
    {
        var transform = ParentForConnections;
        for (int f = 0; f < transform.childCount; f++)
        {
            if (transform.GetChild(f).TryGetComponent(out output))
            {
                if (output.OtherObj == to)
                    return true;
            }
        }

        output = null;
        return false;
    }

    public bool HasRbJoints()
    {
        var transform = ParentForConnections;
        for (int f = 0; f < transform.childCount; f++)
        {
            if (transform.GetChild(f).TryGetComponent(out RbJoint j))
            {
                if (j.IsConnected)
                    return true;
            }
        }
        return false;
    }

    public bool TryFindClosestRbJoint(Vector3 hitPosition, out RbJoint closest)
    {
        closest = null;
        float bestDistSqr = float.MaxValue;
        var transform = ParentForConnections;
        for (int f = 0; f < transform.childCount; f++)
        {
            if (transform.GetChild(f).TryGetComponent(out RbJoint j) && j.IsConnected)
            {
                Vector3 mid = (j.MyObj.Center3D + j.OtherObj.Center3D) * 0.5f;
                float distSqr = (mid - hitPosition).sqrMagnitude;
                if (distSqr < bestDistSqr)
                {
                    bestDistSqr = distSqr;
                    closest = j;
                }
            }
        }
        return closest != null;
    }

    public RbJoint CreateRbJoint(Placeable to)
    {
        if (TryFindRbJoint(to, out var j))
            return j;
        
        RbJoint myJ = Game.Instance.PrefabsStore.RbJoint.CreateCL(ParentForConnections);
        RbJoint otherJ = Game.Instance.PrefabsStore.RbJoint.CreateCL(to.ParentForConnections);
        myJ.Setup(this, to, otherJ);
        otherJ.Setup(to, this, myJ);

        return myJ;
    }

    internal void SpRemoveIndex(int index)
    {
        if (spNodeIndex == index)
        {
            spNodeIndex = 0;
            DisconnectConnectables(ConnectableType.MassTransfer);
            if (!Settings.IsStatic)
                MapRemovedStatic(GetMap());
        }
    }

    public void FindTouchingObjs(Map map, List<Placeable> output, Ksid ksid, float margin, int tag = 0)
    {
        var marginVec = new Vector2(margin, margin);
        var placeables = ListPool<Placeable>.Rent();
        map.Get(placeables, PlacedPosition - marginVec, Size + 2 * marginVec, ksid, tag);

        foreach (Placeable p in placeables)
        {
            if (p != this && Touches(p, margin))
                output.Add(p);
            else
                p.Tag = 0; // abych to nasel pri hledani z jinych mist
        }

        placeables.Return();
    }

    public bool Touches(Placeable p, float margin)
    {
        var colliders1 = p.GetCollidersBuff1();
        var colliders2 = GetCollidersBuff2();

        foreach (var c1 in colliders1)
            foreach (var c2 in colliders2)
                if (c1.Touches(c2, margin))
                {
                    colliders1.Clear();
                    colliders2.Clear();
                    return true;
                }

        colliders1.Clear();
        colliders2.Clear();
        return false;
    }


    private static void TryExtendBounds(ref Vector2 start, ref Vector2 end, Vector2 v)
    {
        if (v.x < start.x)
            start.x = v.x;
        if (v.y < start.y)
            start.y = v.y;
        if (v.x > end.x)
            end.x = v.x;
        if (v.y > end.y)
            end.y = v.y;
    }

    internal void AddSpNode(ref InputCommand cmd)
    {
        spNodeIndex = Game.Instance.StaticPhysics.ReserveNodeIndex();
        cmd.indexA = spNodeIndex;
        cmd.nodeA = this;
        cmd.pointA = Center;
        var isFixed = Ksid.IsChildOfOrEq(Ksid.SpFixed);
        cmd.isAFixed = isFixed;
        if (!isFixed)
            cmd.forceA = Vector2.down * GetMass();
        if (!Settings.IsStatic)
            MapPlacedStatic(GetMap());
    }

    private void SetupCellSimMaterial(Map map, bool adding)
    {
        if (Settings.SimMaterial == MaterialFlags.None)
            return;

        Vector2Int cellPos = map.WorldToCell(Center);
        Vector2 cellCenter = map.CellToWorld(cellPos) + Map.CellSize2d * 0.5f;

        Placeable best = null;
        int bestTier = 0;
        float bestDistSq = float.MaxValue;

        ref var cell = ref map.GetCell(cellPos);
        foreach (var p in cell)
        {
            if (!ChangesCellMaterial(map, cellPos, p))
                continue;

            float distSq = (p.Center - cellCenter).sqrMagnitude;
            int tier = p.Settings.IsDoubleCell ? 3
                     : (p.transform.position.z < 0.25f ? 2 : 1);

            const float eps = 1e-6f;
            if (distSq < bestDistSq - eps || (distSq < bestDistSq + eps && tier > bestTier))
            {
                best = p;
                bestTier = tier;
                bestDistSq = distSq;
            }
        }

        byte mat = best != null ? (byte)best.Settings.SimMaterial : (byte)0;
        byte oldMat = map.CellSim.SetMaterial(cellPos, mat);

        CallDirtFlagChangeEvents(map, cellPos, ref cell, mat, oldMat, adding);
    }

    private void CallDirtFlagChangeEvents(Map map, Vector2Int cellPos, ref Cell cell, byte mat, byte oldMat, bool adding)
    {
        bool wasDirt = HasDirt(oldMat);
        bool isDirt = HasDirt(mat);
        bool thisIsDirt = HasDirt(Settings.SimMaterial);

        if (wasDirt != isDirt)
        {
            var change = isDirt ? MaterialChangeType.Dirt0to1 : MaterialChangeType.Dirt1to0;
            foreach (var p in cell)
            {
                if (!ChangesCellMaterial(map, cellPos, p))
                    continue;
                if (HasDirt(p.Settings.SimMaterial))
                    p.DirtFlagChange(map, cellPos, change);
            }
            if (!adding && thisIsDirt)
                DirtFlagChange(map, cellPos, change);
        }
        else if (wasDirt && thisIsDirt)
        {
            DirtFlagChange(map, cellPos, adding ? MaterialChangeType.Dirt1to1Add : MaterialChangeType.Dirt1to1Remove);
        }
    }

    private static bool HasDirt(byte mat) => (mat & CellSimWorld.DirtMask) != 0;
    private static bool HasDirt(MaterialFlags flags) => ((byte)flags & CellSimWorld.DirtMask) != 0;

    private static bool ChangesCellMaterial(Map map, Vector2Int cellPos, Placeable p)
    {
        if (p.Settings.SimMaterial == MaterialFlags.None || !p.IsStatic)
            return false;
        if (map.WorldToCell(p.Center) != cellPos)
            return false;
        return true;
    }
}
