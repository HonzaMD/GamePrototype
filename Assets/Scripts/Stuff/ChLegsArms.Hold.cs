using Assets.Scripts.Bases;
using Assets.Scripts.Core;
using Assets.Scripts.Core.Inventory;
using Assets.Scripts.Map;
using Assets.Scripts.Utils;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Serialization;

// Drzeni a sbirani predmetu: vyber predmetu, uchopeni, inventar, kolize, sila drzeni.
public abstract partial class ChLegsArms
{
    private const float HoldReachCoef = 1.4f;   // dosah uchopeni predmetu v nasobcich ArmSphere.radius
    private const float PointerTolerance = 0.1f;    // [m] jak daleko od ukazatele smi sbirany predmet byt
    private static readonly Vector2 DropSpeedMin = new(0.3f, 0f);   // [m/s] nahodna rychlost zahozene veci od tela (x ve smeru ruky)
    private static readonly Vector2 DropSpeedMax = new(1f, 0.5f);

    private static readonly RaycastHit[] holdRayHits = new RaycastHit[16];

    // Bod (stred predmetu) je v dosahu uchopeni - motor meri k nejblizsimu bodu collideru, ten je vzdy bliz.
    public bool IsInHoldReach(Vector2 point)
    {
        float reach = ArmSphere.radius * HoldReachCoef;
        return (point - ArmSphere.transform.position.XY()).sqrMagnitude < reach * reach;
    }

    private void TryHoldOrPickUp()
    {
        if (TrySelectArmForHold(out var index, out bool tryHold))
        {
            TryHold(index, tryHold);
        }
    }

    // Zahodi jeden kus z fronty inventare. Jen volnou rukou, kterou zadna vule nechce pouzit;
    // ruka pak jde do Timeoutu jako po sebrani. Energii nestoji.
    private void TryDropQueued()
    {
        if (desiredCatch || desiredPickUp || pickupToHold || (desiredHold && !ArmHolds))
            return;
        var inv = OwnInventory;
        if (!inv || !inv.HasQueuedDrop || !TrySelectFreeArm(out int index))
            return;

        limbStatus[index] = Timeout;
        var offset = new Vector2(Settings.HoldPosition.x * lastXOrientation, Settings.HoldPosition.y);
        // v rovine tela - ArmSphere double-cell tela je mezi rovinami
        var pos = (ArmSphere.transform.position.XY() + offset).AddZ(placeable.CellZ * Map.CellSize.z);
        var obj = inv.DropQueued(placeable.LevelGroup, pos, map);
        if (obj == null || !PrepareForHold(obj))
            return;     // zanikl (pisek)

        SetCollisionIgnored(obj, true);     // muze se objevit v tele
        ScheduleCollisionRestore(obj);
        var rb = obj.Rigidbody;
        if (rb)
        {
            var speed = new Vector2(UnityEngine.Random.Range(DropSpeedMin.x, DropSpeedMax.x) * lastXOrientation, UnityEngine.Random.Range(DropSpeedMin.y, DropSpeedMax.y));
            rb.linearVelocity = body.linearVelocity + (Vector3)speed;
        }
    }

    // Tri rezimy se prekryvaji: desiredHold (chci nest), desiredPickUp (chci sebrat do inventare),
    // pickupToHold (sebrani zahajene mysi, ma skoncit v ruce).
    // Kdyz zadna ruka neni volna a jde jen o dokonceni pickupToHold, pouzije se uz DRZICI ruka
    // - predmet v ni se prehmatne na sebrani, misto aby se pickup zahodil.
    private bool TrySelectArmForHold(out int index, out bool tryHold)
    {
        tryHold = desiredHold && !ArmHolds;
        bool freeArm = TrySelectFreeArm(out index);
        if (!freeArm && !tryHold && pickupToHold && !desiredPickUp)
        {
            index = GetHoldIndex();
            freeArm = index != -1;
        }
        return (tryHold || desiredPickUp || pickupToHold) && freeArm;
    }


    private void DetachCatchDuplicatingHold()
    {
        for (int f = 0; f < limbStatus.Length; f++)
        {
            if (limbStatus[f] == Hold || limbStatus[f] == PickUp)
            {
                for (int g = 0; g < limbStatus.Length; g++)
                {
                    if (limbStatus[g] == Catch && limbTargets[f] == limbTargets[g])
                        DetachLimb(g);
                }
            }
        }
    }

    // Pusti drzeny predmet a ruku hned uvolni. Pouziva inventar, ktery do te same ruky
    // vzapeti vklada jinou vec - proto Free misto bezneho Timeoutu.
    protected void ResetHold()
    {
        if (limbStatus[2] == Hold)
        {
            DetachLimb(2);
            limbStatus[2] = Free;
        }
        if (limbStatus[3] == Hold)
        {
            DetachLimb(3);
            limbStatus[3] = Free;
        }
    }

    // Pusti drzeny predmet, ruka jde do bezneho Timeoutu. Pouziva hod: musi pustit uz
    // v tomhle fyzikalnim kroku, jinak by ApplyHoldForce stahla hozenou vec zpatky k ruce.
    protected void DetachHold()
    {
        if (limbStatus[2] == Hold)
            DetachLimb(2);
        if (limbStatus[3] == Hold)
            DetachLimb(3);
    }

    // Hod drzene veci rychlosti relVelocity (vuci telu, orizne se na Settings.MaxThrowSpeed).
    // Ruku pusti hned, impuls az na konci GameFixedUpdate (ApplyThrow) - jinak by ApplyHoldForces
    // stahla hozenou vec zpatky k ruce.
    protected void ThrowHeld(Label obj, Vector2 relVelocity)
    {
        bodyToThrow = obj.Rigidbody;
        throwVelocity = Vector2.ClampMagnitude(relVelocity, Settings.MaxThrowSpeed(bodyToThrow.mass));
        desiredHold = false;
        InventoryDrop();
        DetachHold();       // vec, ktera nebyla z inventare
    }

    // Vrati vytazeny predmet do inventare. Drzi-li ho ruka, nejdriv ji pusti - pripojena ruka
    // (Connectable pod predmetem) blokuje CanBeInInventory a predmet by misto navratu upadl.
    public void InventoryReturn()
    {
        var item = InventoryGet();
        if (item == null)
            return;
        ReleaseHoldOn(item);        // pri !desiredHold ho vrati uz OnLimbDetached
        if (IsInventoryActive)
            InventoryReturnRaw();
    }

    // Vyradi vytazeny predmet z inventare, zustane ve svete volny - pusti ho i ruka.
    public void InventoryDrop()
    {
        var item = InventoryGet();
        if (item == null)
            return;
        InventoryDropRaw();         // nejdriv drop - OnLimbDetached pak uz nic nevraci
        ReleaseHoldOn(item);
    }

    private void ReleaseHoldOn(Label item)
    {
        if (limbStatus[2] == Hold && limbTargets[2] == item)
            DetachLimb(2);
        if (limbStatus[3] == Hold && limbTargets[3] == item)
            DetachLimb(3);
    }

    private void ApplyThrow()
    {
        if (bodyToThrow == null)
            return;
        bodyToThrow.linearVelocity = (Vector3)throwVelocity + body.linearVelocity;
        body.AddForce(-throwVelocity, bodyToThrow.mass, VelocityFlags.None);
        bodyToThrow = null;
    }

    private void TryHold(int index, bool tryHold)
    {
        if (tryHold && IsInventoryActive)
        {
            TryHoldInventory(index);
        }
        else if (desiredPickUp || pickupToHold)
        {
            if (Status.CanDo(EnergyAction.PickUp))
                TryHoldNearItem(index, tryHold || pickupToHold);
            else
                ReportNotEnoughEnergy();
        }
        else if (tryHold)
        {
            TryHoldLastItem(index);
        }
    }

    private void TryHoldLastItem(int index)
    {
        var center = ArmSphere.transform.position.XY();
        var center3d = ArmSphere.transform.position + new Vector3(0, 0, Settings.limbZ[index]);
        var radius2 = new Vector2(ArmSphere.radius, ArmSphere.radius) * 1.2f;
        map.Get(placeables, center - radius2 * HoldReachCoef, 2 * HoldReachCoef * radius2, Settings.HoldType);

        if (pendingCollisionRestore != null)
        {
            foreach (var p in placeables)
            {
                if (p == pendingCollisionRestore)
                {
                    TryHoldOne(p, index, center3d, tryPickUp: false, tryHold: true);
                    break;
                }
            }
        }

        placeables.Clear();
    }

    private void TryHoldNearItem(int index, bool tryHold)
    {
        var center = ArmSphere.transform.position.XY();
        var center3d = ArmSphere.transform.position + new Vector3(0, 0, Settings.limbZ[index]);
        var radius2 = new Vector2(ArmSphere.radius, ArmSphere.radius) * 1.2f;
        map.Get(placeables, center - radius2 * HoldReachCoef, 2 * HoldReachCoef * radius2, PickupQueryKsid);

        // Ciste sebrani umi vzit i to, co uz drzi druha ruka. Volne veci pod ukazatelem maji prednost.
        var held = tryHold ? null : GetHeldByOtherArm(index);
        var heldGroup = ListPool<Placeable>.Rent();
        if (held && held.KsidGet.IsChildOf(Ksid.SpecialInvPickup))
            RbJointGroup.TryCollect(held.PlaceableC, heldGroup);
        bool pickUpHeld = false;

        foreach (var p in placeables)
        {
            if (held && (p == held || (p.Ksid == held.KsidGet && heldGroup.Contains(p))))
            {
                pickUpHeld |= IsPickupAllowed(p) && IsPointedAt(p);
                continue;
            }
            if (IsHeldByOtherArm(p, index))
                continue;
            var result = TryHoldOne(p, index, center3d, tryPickUp: true, tryHold);
            if (result == HoldOneResult.Lost)
                break;      // zaniknout mohly i dalsi objekty v placeables
            if (result == HoldOneResult.Attached)
            {
                Status.Pay(EnergyAction.PickUp);
                pickUpHeld = false;
                break;
            }
        }

        heldGroup.Return();
        placeables.Clear();

        if (pickUpHeld)
            PickUpHeld(held);
    }

    private Label GetHeldByOtherArm(int index)
    {
        int other = PairedLimb(index);
        return limbStatus[other] == Hold ? limbTargets[other] : null;
    }

    // Drzena vec uz je u tela, sebere se hned. Vytazena z inventare se do nej jen vrati.
    private void PickUpHeld(Label held)
    {
        desiredHold = false;
        if (InventoryGet() == held)
        {
            InventoryReturn();
        }
        else
        {
            ReleaseHoldOn(held);    // pripojena ruka by ulozeni blokovala
            InventoryPickup(held);
        }
    }

    // Jeden pokus vzit do ruky vec pod ukazatelem (bez opakovani v dalsich krocich).
    // Drzena vec se jen prehmatne, nic pod ukazatelem = ruka se vyprazdni.
    protected void TryHoldAtPointerNow()
    {
        if (TryResetHoldAtPointer())
            return;
        desiredPickUp = false;
        pickupToHold = true;
        desiredHold = true;
        TryHoldOrPickUp();
        DetachCatchDuplicatingHold();
        if (pickupToHold)
        {
            pickupToHold = false;
            desiredHold = false;
        }
    }

    // Drzena vec pod ukazatelem: ruka ji pusti a s desiredHold ji hned chyti znovu. Do inventare se nevraci.
    private bool TryResetHoldAtPointer()
    {
        var ho = GetHoldObject();
        if (ho == null || !desiredHold || !IsPointedAt(ho))
            return false;
        ResetHold();
        return true;
    }

    private bool IsPointedAt(Label p) => PointerDistanceSqr(p) <= PointerTolerance * PointerTolerance;

    private float PointerDistanceSqr(Label p)
    {
        Vector3 pointer = GetTargetPointer(p.transform.position.z);
        return (pointer - p.GetClosestPoint(pointer)).sqrMagnitude;
    }

    // Ksid sebratelneho predmetu nejbliz ukazateli, Unknown = v toleranci zadny neni. Dosah ruky nevadi.
    // Je-li jich pod ukazatelem vic, ma prednost moje rovina Z.
    protected Ksid FindPickupKsidAtPointer()
    {
        // Ukazatel je v kazde rovine Z jinde (perspektiva)
        Vector2 p0 = GetTargetPointer(0);
        Vector2 p1 = GetTargetPointer(Map.CellSize.z);
        var margin = new Vector2(PointerTolerance, PointerTolerance);
        var start = Vector2.Min(p0, p1) - margin;
        map.Get(placeables, start, Vector2.Max(p0, p1) + margin - start, PickupQueryKsid);

        Placeable best = null;
        float bestDist = PointerTolerance * PointerTolerance;
        foreach (var p in placeables)
        {
            if (!CanBeGrabbed(p) || !IsPickupAllowed(p))
                continue;
            float dist = PointerDistanceSqr(p);
            if (dist < bestDist || (dist == bestDist && (best == null || p.CellZ == placeable.CellZ)))
            {
                best = p;
                bestDist = dist;
            }
        }
        placeables.Clear();
        return best ? best.Ksid : Ksid.Unknown;
    }

    // Pisek v SandCombineru RB nema, PrepareForHold ho rozpadne. Uzel SP ne: AttachRigidBody by ho
    // vytrhl fyzice, aniz by zmizel ze SP.
    private static bool CanBeGrabbed(Label p) => p.HasActiveRB
        || (p.KsidGet.IsChildOf(Ksid.SandLike) && p.PlaceableC.SpNodeIndex == 0);

    // Predmet, ktery druha ruka uz drzi nebo sbira, se znovu nechyta - pri sebrani by ho obe ruce
    // ulozily do inventare (druhy Store na umirajici label). Catch nevadi, ten DetachCatchDuplicatingHold pusti.
    private bool IsHeldByOtherArm(Label p, int index)
    {
        int other = PairedLimb(index);
        return (limbStatus[other] == Hold || limbStatus[other] == PickUp) && limbTargets[other] == p;
    }

    private enum HoldOneResult
    {
        Attached,       // uchopeno
        NotACandidate,  // objekt vubec nepripada v uvahu (mimo dosah, nesplnuje podminky)
        RaycastMissed,  // kandidat byl, ale raycast na nej netrefil (neco stoji v ceste)
        Lost,           // objekt behem priprav na uchopeni zanikl, ruka zustala volna
    }

    private HoldOneResult TryHoldOne(Label p, int index, Vector3 center3d, bool tryPickUp, bool tryHold)
    {
        if (CanBeGrabbed(p))
        {
            bool holdsAtHandle = p.KsidGet.IsChildOf(Ksid.HoldsAtHandle);
            Transform holdHandle = null;
            if (holdsAtHandle)
                holdHandle = p.GetHoldHandle();
            var pos = holdsAtHandle ? holdHandle.position : p.GetClosestPoint(center3d);
            var zDiff = center3d.z - pos.z;
            var radius = p == pendingCollisionRestore
                ? ArmSphere.radius * 1.5f
                : Mathf.Sqrt(zDiff * zDiff + ArmSphere.radius * ArmSphere.radius * HoldReachCoef * HoldReachCoef);
            if (holdsAtHandle)
                radius *= 1.2f * 1.2f;

            bool pickUpAllowed = false;
            if (tryPickUp)
            {
                pickUpAllowed = IsPickupAllowed(p);
                if (!tryHold && !pickUpAllowed)
                    return HoldOneResult.NotACandidate;
                if (!IsPointedAt(p))
                    return HoldOneResult.NotACandidate;
            }

            if ((center3d - pos).magnitude <= radius)
            {
                if (RaycastSkipOwnBody(center3d, pos - center3d, radius, out var hitInfo))
                {
                    if ((holdsAtHandle || (hitInfo.point - pos).sqrMagnitude < 0.001) && FindLimbTarget(ref hitInfo, p, out _))
                    {
                        if (tryHold && desiredHold && ArmHolds)
                        {
                            desiredHold = false;
                            ResetHold();
                            desiredHold = true;
                        }
                        if (tryHold && IsInventoryActive && InventoryGet() != p)
                            InventoryReturn();

                        if (!PrepareForHold(p))
                            return HoldOneResult.Lost;

                        CompleteHold(index, ref hitInfo, holdHandle, p, tryHold, pickUpAllowed);
                        return HoldOneResult.Attached;
                    }
                }
                return HoldOneResult.RaycastMissed;
            }
        }
        return HoldOneResult.NotACandidate;
    }

    // Nejblizsi zasah ruky krome vlastniho rigidbody - telo a Chyt na nem nesmi zaclanet predmetu.
    private bool RaycastSkipOwnBody(Vector3 origin, Vector3 direction, float length, out RaycastHit hitInfo)
    {
        int count = Physics.RaycastNonAlloc(origin, direction, holdRayHits, length, Settings.armCatchLayerMask, QueryTriggerInteraction.Ignore);
        hitInfo = default;
        float nearest = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            ref readonly var hit = ref holdRayHits[i];
            if (hit.distance < nearest && hit.rigidbody != body)
            {
                nearest = hit.distance;
                hitInfo = hit;
            }
        }
        return nearest < float.PositiveInfinity;
    }

    // Predmet dostane aktivni RB. Pritom se muze rozpadnout pisek a objekty zanikat, proto jeste pred pripojenim ruky.
    // False = zanikl i predmet (nebo uz pri pousteni predchoziho).
    private static bool PrepareForHold(Label p)
    {
        if (!p.IsAlive)
            return false;
        if (!p.HasActiveRB)
            ((Placeable)p).AttachRigidBody(true, false);
        return p.IsAlive;
    }

    // Pripoji ruku a udela vsechny side efekty uchopeni: vypne kolize s nami, pripadne predmet zaeviduje
    // do inventare a srovna Z. Nic z toho uz nesmi predmet zabit - co muze, patri do PrepareForHold.
    private void CompleteHold(int index, ref RaycastHit hitInfo, Transform holdHandle, Label p, bool tryHold, bool pickUpAllowed)
    {
        pickupToHold = false;
        AttachLimbTo(index, p);
        PlaceLimbAtHitZ(index, ref hitInfo, holdHandle, tryHold ? Hold : PickUp);
        ApplyLimbImpactDamage(index);
        SetCollisionIgnored(p, true);
        limbIgnoresCollision[index] = true;
        // SpecialInvPickup se jen drzi, do inventare jde az sebranim (InventoryPickup)
        if (tryHold && pickUpAllowed && !p.KsidGet.IsChildOf(Ksid.SpecialInvPickup))
            InventoryPickupAndActivate(p);
        if (tryHold)
            SetHoldTarget(index);
        TryCorrectZPos(p);
    }

    private void TryCorrectZPos(Label label)
    {
        var p = label.PlaceableC;
        int myCellZ = placeable.CellZ;
        // double-cell drzitel je v obou rovinach - zadnou nepreferuje, predmet nechava, kde je
        if (!p.Settings.IsDoubleCell && !placeable.Settings.IsDoubleCell && p.CellZ != myCellZ)
        {
            if (p.CanZMove(myCellZ * Map.CellSize.z, placeable))
                p.MoveZ(myCellZ * Map.CellSize.z, map);
        }
    }

    // Presune drzeny predmet i se vsim, co je s nim spojene, do druhe roviny Z. Telo zustane a drzi dal.
    // Misto, kde stoji telo, predmetum nevadi.
    protected bool TryMoveHeldToOtherPlane()
    {
        var ho = GetHoldObject();
        if (ho == null)
            return false;

        var group = ListPool<Placeable>.Rent();
        bool moved = ZMoveGroup.TryMoveToOtherPlane(ho.PlaceableC, map, placeable, group);
        if (moved)
            DetachLimbsCaughtOn(group);
        group.Return();
        return moved;
    }

    private void TryHoldInventory(int index)
    {
        var item = InventoryGet();
        var center3d = ArmSphere.transform.position + new Vector3(0, 0, Settings.limbZ[index]);
        if (TryHoldOne(item, index, center3d, tryPickUp: false, tryHold: true) == HoldOneResult.NotACandidate)
            InventoryReturn();
    }

    private void SetHoldTarget(int index)
    {
        if (holdTarget == Vector2.zero)
            holdTarget = ComputeHoldTarget(index);
    }

    private Vector2 ComputeHoldTarget(int index)
    {
        if (ArmSphere.transform.position.x < Limbs[index].position.x)
        {
            return Settings.HoldPosition;
        }
        else
        {
            return new Vector2(-Settings.HoldPosition.x, Settings.HoldPosition.y);
        }
    }

    private void ScheduleCollisionRestore(Label other)
    {
        if (other == pendingCollisionRestore)
            return;
        if (pendingCollisionRestore != null)
        {
            SetCollisionIgnored(pendingCollisionRestore, false);
        }
        pendingCollisionRestore = other;
        Game.Instance.Timer.Plan(OnCollisionRestoreTimerA, 0.25f, other, 0);
    }

    private void SetCollisionIgnored(Label other, bool ignore)
    {
        if (ignore && other == pendingCollisionRestore)
            pendingCollisionRestore = null;

        if (!placeable || !other)
            return;

        var colliders1 = placeable.GetCollidersBuff1();
        var colliders2 = other.GetCollidersBuff2();

        // Neaktivni collider IgnoreCollision odmitne s chybou - obnova chodi i po zniceni (poolnuti) predmetu.
        foreach (var c1 in colliders1)
            if (c1.enabled && c1.gameObject.activeInHierarchy)
                foreach (var c2 in colliders2)
                    if (c2.enabled && c2.gameObject.activeInHierarchy)
                        Physics.IgnoreCollision(c2, c1, ignore);

        colliders1.Clear();
        colliders2.Clear();
    }

    private void OnCollisionRestoreTimer(object other, int token)
    {
        var label = (Label)other;
        if (pendingCollisionRestore == label)
        {
            pendingCollisionRestore = null;
            SetCollisionIgnored(label, false);
        }
    }

    private void ApplyHoldForces()
    {
        if (limbStatus[2] == Hold)
            ApplyHoldForce(2, false);
        if (limbStatus[3] == Hold)
            ApplyHoldForce(3, false);
        if (limbStatus[2] == PickUp)
            ApplyHoldForce(2, true);
        if (limbStatus[3] == PickUp)
            ApplyHoldForce(3, true);
    }

    private void ApplyHoldForce(int index, bool isPickUp)
    {
        var label = limbTargets[index];
        if (label == null)
            return;
        var lRB = label.Rigidbody;
        if (lRB == null)
            return;

        var armPos = Limbs[index].position.XY() + label.Velocity.XY() * Time.fixedDeltaTime;
        var destPos = ComputeHoldDestination(index, isPickUp);

        var center = ArmSphere.transform.position.XY() + body.linearVelocity.XY() * Time.fixedDeltaTime;
        var speed = Mathf.Clamp((center - armPos).magnitude / ArmSphere.radius, 0.5f, 1.3f);

        var dist = (destPos - armPos) * Settings.HoldMoveSpeed * Settings.HoldMoveSpeed;
        var koef = body.mass * 0.6f / lRB.mass;
        if (koef > 1)
            koef = Mathf.Log(koef) + 1;
        var force = Vector2.ClampMagnitude(dist, Settings.HoldMoveAcceleration * speed * koef);
        label.ApplyVelocity(force, body.mass * 0.6f, VelocityFlags.LimitVelocity);

        ApplyHoldTorque(index, lRB, label);

        body.AddForce(-force * 0.8f, lRB.mass, VelocityFlags.None);
    }

    // Kam ma drzeny predmet mirit: pozice ruky + hold target + odstrceni z kolize
    // + predikce posunu tela za jeden fyzikalni krok.
    private Vector2 ComputeHoldDestination(int index, bool isPickUp)
    {
        var destPos = ArmSphere.transform.position.XY();
        destPos += isPickUp ? ComputeHoldTarget(index) : holdTarget;
        GetDecollisionDistance(limbTargets[index], out var decollision);
        destPos += decollision;
        destPos += body.linearVelocity.XY() * Time.fixedDeltaTime;
        return destPos;
    }

    private void ApplyHoldTorque(int index, Rigidbody lRB, Label p)
    {
        if (!HasMouseControler || !p.KsidGet.IsChildOf(Ksid.HoldsAtHandle))
        {
            lRB.angularVelocity = Vector3.zero;
        }
        else
        {
            Vector3 mousePos = GetTargetPointer(Limbs[index].position.z);
            Vector3 toMouse = mousePos - Limbs[index].position;
            if (toMouse.sqrMagnitude > 0.01f)
            {
                var rotVel = lRB.angularVelocity.z;
                var frameRot = rotVel * Time.fixedDeltaTime * Mathf.Rad2Deg;
                var labelRot = Quaternion.Euler(0, 0, frameRot) * Limbs[index].rotation;

                var mouseRot = Quaternion.FromToRotation(Vector3.down, toMouse);
                var diffRot = labelRot * mouseRot;
                float neededRot = diffRot.eulerAngles.z.Angle180();
                neededRot = Mathf.Clamp(neededRot, -60, 60) * 0.04f;
                neededRot = Mathf.Sign(neededRot) * Mathf.Max(0, neededRot * neededRot - 0.005f);

                var halfRotVel = rotVel * 0.01f;
                var clampedhrv = (halfRotVel > 0) ? Math.Min(halfRotVel, Math.Max(0, neededRot)) : Math.Max(halfRotVel, Math.Min(0, neededRot));
                var dump = clampedhrv - halfRotVel;

                //				Debug.Log($"{neededRot} {rotVel} {dump}");

                lRB.AddTorque(0, 0, neededRot + dump, ForceMode.VelocityChange);
            }
        }
    }

    private void GetDecollisionDistance(Label other, out Vector2 result)
    {
        var colliders1 = placeable.GetCollidersBuff1();
        var colliders2 = other.GetCollidersBuff2();
        result = Vector2.zero;

        foreach (var c1 in colliders1)
        {
            if (c1.enabled)
            {
                foreach (var c2 in colliders2)
                {
                    if (c2.enabled)
                    {
                        if (Physics.ComputePenetration(c1, c1.transform.position, c1.transform.rotation, c2, c2.transform.position, c2.transform.rotation, out var dir, out var dist))
                        {
                            if (dir.x != 0 || dir.y != 0)
                            {
                                result = dir.XY() * -dist;

                                colliders1.Clear();
                                colliders2.Clear();
                                return;
                            }
                        }
                    }
                }
            }
        }

        colliders1.Clear();
        colliders2.Clear();
    }

    public Label GetHoldObject()
    {
        if (limbStatus[2] == Hold && limbTargets[2] && limbTargets[2].HasActiveRB)
            return limbTargets[2];
        if (limbStatus[3] == Hold && limbTargets[3] && limbTargets[3].HasActiveRB)
            return limbTargets[3];
        return null;
    }

    public Transform GetHoldLimb()
    {
        if (limbStatus[2] == Hold && limbTargets[2])
            return Limbs[2];
        if (limbStatus[3] == Hold && limbTargets[3])
            return Limbs[3];
        return null;
    }

    private int GetHoldIndex()
    {
        if (limbStatus[2] == Hold)
            return 2;
        if (limbStatus[3] == Hold)
            return 3;
        return -1;
    }
}
