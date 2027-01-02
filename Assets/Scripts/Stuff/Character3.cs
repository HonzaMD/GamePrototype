using Assets.Scripts;
using Assets.Scripts.Bases;
using Assets.Scripts.Core;
using Assets.Scripts.Core.Inventory;
using Assets.Scripts.Map;
using Assets.Scripts.Utils;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using UnityTemplateProjects;

[RequireComponent(typeof(PlaceableSibling), typeof(Rigidbody), typeof(Status))]
public class Character3 : ChLegsArms, IHasInventory, IControllable
{
    // Jak dlouho po stisku skoku se skok jeste smi provest. Neni to zaplata na sync mezi
    // Update a FixedUpdate - je to buffer pro hrace, ktery zmackne skok tesne pred dopadem.
    private const float JumpBufferTime = 0.3f;

    private float lastJumpTime;

    private float zMoveTimeout;
    private float controlTimeout;
    private float resetHoldTimeout;

    private Inventory inventory;

    private InputController inputController;
    private ControlState cState;
    private bool firstPress;
    private Ksid pickupKsid;        // co se smi sbirat v Pickup, urci ho vec pod mysi pri stisku E
    private bool holdAtPointerOnRelease;    // E + klik s plnou rukou: bez posunu mysi se pri pusteni vezme vec pod ukazatelem
    private HoldAnimator holdAnimator;

    private enum ControlState
    { 
        EmptyHands, // default s prazdnyma rukama
        PickupPrepare, // Behem drzeni E, pokud neprerusis mysi
        Pickup, // po nepreruzenem PickapPrepare (po pusteni E), Dalsi stisk E zacne nove sbirani. Mys pickup vypne. Pickup konci po 2s neaktivite (nic jsi nesebral)
        TryHold, // aktivovani mysi ze satvu EmptyHands,PickupPrepare a ItemUse, u ItemUse jen pri drzeni E. Deaktivuje se zvednutim mysi. Pohybem mysi muze prejit do ItemAdjust
        ItemAdjust, // aktivuje se pohybem zmacknute mysi ze stavu TryHold (ten vznikne ze stavu PickupPrepare). Deaktivuje se zvednutim mysi.
        Throw, // Aktivace pokud neco drzis stiskem R. Nebo z Throwreload, kdyz drzis novou vec. Deaktivace pustenim druheho stisku R
        ThrowReload, // aktivace pokud pri hodu (mys pri Throw) pokud drzis R. Po 0.2s naloaduje vec z inventare a prejde do Throw
        ItemUse, // default s plnyma rukama
        ItemAnimation, // Aktivuje se stiskem mysi z ItemUse stavu. Trva nejakou dobu. Behem animace je azkazano spousta veci a prechodu
    }

    // Prechody stavu:
    // E, R,
    // mouse down. Pri Throw hazi, pri empty hands nebo pickup prepare sbira

    void Awake()
    {
        AwakeB();
    }

    public override void AfterMapPlaced(Map map, Placeable placeableSibling, bool goesFromInventory)
    {
        base.AfterMapPlaced(map, placeableSibling, goesFromInventory);
        CreateInventory();
        Game.Instance.InputController.AddCharacter(this);
    }

    private void CreateInventory()
    {
        inventory = Game.Instance.PrefabsStore.Inventory.Create(Game.Instance.InventoryRoot, Vector3.zero, null);
        var name = CharacterNames.GiveMeName();
        inventory.SetupIdentity(name, InventoryType.Character, placeable.Settings.Icon);
        Status.SetupIdentity(name);
        inventory.StoreProto(Game.Instance.PrefabsStore.Gravel, 50);
        inventory.SetQuickSlot(-9, Game.Instance.PrefabsStore.Gravel);
        inventory.StoreProto(Game.Instance.PrefabsStore.StickyBomb, 30);
        inventory.SetQuickSlot(-8, Game.Instance.PrefabsStore.StickyBomb);
        inventory.StoreProto(Game.Instance.PrefabsStore.PointLight, 3);
        inventory.SetQuickSlot(-7, Game.Instance.PrefabsStore.PointLight);
        inventory.StoreProto(Game.Instance.PrefabsStore.Knife, 10);
        inventory.SetQuickSlot(-6, Game.Instance.PrefabsStore.Knife);
        inventory.StoreProto(Game.Instance.PrefabsStore.JoinerGlue, 10);
        inventory.SetQuickSlot(-5, Game.Instance.PrefabsStore.JoinerGlue);
        inventory.StoreProto(Game.Instance.PrefabsStore.DeepGlue, 10);
        inventory.SetQuickSlot(-4, Game.Instance.PrefabsStore.DeepGlue);
        inventory.StoreProto(Game.Instance.PrefabsStore.DirtBuilder, 1);
        inventory.SetQuickSlot(-3, Game.Instance.PrefabsStore.DirtBuilder);
        inventory.StoreProto(Game.Instance.PrefabsStore.Fruit, 4);
        inventory.StoreProto(Game.Instance.PrefabsStore.Shit, 14);
        inventory.StoreProto(Game.Instance.PrefabsStore.GoldenGravel, 6);
    }

    // GameUpdate nepouziva: vstup vzorkuje InputController, prezentaci pro hrace si od postavy
    // vola taky on (UpdateHandAim, UpdateThrowMarkers). Vse ostatni cte nebo pise fyziku -> GameFixedUpdate.

    // Prepina InputController na zacatku fixed kroku - spici postava zadny tick nema, sama by stisk neprecetla.
    internal void ToggleSleep()
    {
        if (IsSleeping)
            Wake();
        else
            EnterSleep(MetabolicState.Sleep);
    }

    // Zrusi ovladaci rezimy (hazeni, sbirani, animaci ruky). Koncetiny uz motor pustil.
    protected override void OnEnterSleep()
    {
        ResetControl();
        resetHoldTimeout = 0;
        zMoveTimeout = 0;
    }

    // Prezentace hodu: mirici sipka i duch letici veci. ShowThrowMarker pocita
    // s Time.deltaTime, takze do Update patri.
    internal void UpdateThrowMarkers()
    {
        var throwCtrl = inputController.ThrowController;
        if (!throwCtrl.ThrowActive)
            return;
        throwCtrl.PositionLongThrowMarker(this);
        throwCtrl.ShowThrowMarker(this, body.linearVelocity);
    }

    // Pozadavky na inventar ze snimku vstupu: klik v UI i klavesy 0-9.
    private void ConsumeInventoryRequests(in PlayerInput input)
    {
        if (input.InventoryKey != null && inventory.TryGetSlot(input.InventoryKey, out var uiSlot))
            InventoryAccess(uiSlot);

        if (input.InventorySlot != 0 && cState != ControlState.ItemAnimation)
            InventoryAccess(input.InventorySlot);
    }

    private void ControlledFixedUpdate()
    {
        ref readonly var input = ref inputController.Frame;
        var throwCtrl = inputController.ThrowController;

        desiredCatch = input.CatchHeld;
        if (input.JumpPressed)
            lastJumpTime = input.JumpPressTime;

        // TEST MoveMode (smazat) - G prepina Legged/Free, at jde odzkouset let.
        if (input.MoveModeTogglePressed)
        {
            MoveMode = MoveMode == MovementMode.Legged ? MovementMode.Free : MovementMode.Legged;
            Debug.Log($"MoveMode: {MoveMode}");
        }

        ConsumeInventoryRequests(input);

        if (input.ShitPressed)
            Shit();

        controlTimeout += Time.fixedDeltaTime;
        if (cState == ControlState.Pickup && controlTimeout > 2f)
            ResetControl();
        if (cState == ControlState.ThrowReload && controlTimeout > 0.2f)
        {
            if (!IsInventoryActive)
            {
                if (inventory.TryGetSlot(inventory.LastKey, out var lastSlot))
                    InventoryAccess(lastSlot);
                if (!IsInventoryActive)
                {
                    ResetControl();
                }
                else
                {
                    throwCtrl.SetThrowActive(true, false, this);
                }
            }
        }

        if (resetHoldTimeout > 0)
            resetHoldTimeout += Time.fixedDeltaTime;
        if (resetHoldTimeout > 0.6f && !(cState is ControlState.ItemAdjust or ControlState.TryHold or ControlState.ItemAnimation))
        {
            ResetHold();
            resetHoldTimeout = 0;
        }

        if (input.PickupPressed && cState != ControlState.ItemAnimation)
        {
            ResetControl();     // i bezici Pickup - po pusteni E zacne novy
            pickupKsid = FindPickupKsidAtPointer();
            firstPress = true;
            cState = ControlState.PickupPrepare;
        }
        if (input.PickupReleased && cState == ControlState.PickupPrepare)
        {
            // Bez veci pod mysi pri stisku E neni co sbirat
            if (firstPress && pickupKsid != Ksid.Unknown)
            {
                desiredPickUp = true;
                cState = ControlState.Pickup;
            }
            else
            {
                ResetControl();
            }
        }

        bool mouseDown = input.PrimaryPressed && cState != ControlState.ItemAnimation;
        bool mouseUp = input.PrimaryReleased;
        // Klik zabrany pro drzenou vec nebo objekt pod mysi nesmi udelat nic jineho (hod, sbirani).
        bool defaultClick = mouseDown && input.PrimaryKind == ActionKind.Default;

        if (defaultClick && (cState is ControlState.PickupPrepare or ControlState.EmptyHands || (cState is ControlState.ItemUse && input.PrimaryPressedWithPickup)))
        {
            desiredPickUp = false;
            cState = ControlState.TryHold;
            // Plna ruka: posun mysi (ItemAdjust) ma prednost, vec pod ukazatelem se bere az pri pusteni.
            if (ArmHolds)
            {
                holdAtPointerOnRelease = true;
            }
            else
            {
                pickupToHold = true;
                desiredHold = true;
            }
        }

        if (mouseDown && cState == ControlState.Pickup)
            ResetControl();

        // Jump buffer: stisk drzi prani skocit po JumpBufferTime, at hrac trefi i skok
        // zmackly tesne pred dopadem. Razitko hrany nese snimek vstupu.
        if (ArmCatched && desiredCatch)
        {
            desiredJump = false;
        }
        else if (input.JumpPressed)
        {
            desiredJump = true;
        }
        else if (JumpBufferExpired)
        {
            desiredJump = false;
        }

        AnimateHand();
        AdjustLegsArms(cState != ControlState.ItemAnimation);

        bool armHolds = ArmHolds;
        
        if (armHolds)
        {
            if (cState == ControlState.EmptyHands)
                cState = ControlState.ItemUse;
            if (cState == ControlState.ThrowReload)
                cState = ControlState.Throw;
        }
        else
        {
            if (cState == ControlState.Throw)
                ResetControl();
            if (cState == ControlState.ItemUse)
                cState = ControlState.EmptyHands;
        }

        if (input.ThrowPressed && cState != ControlState.ItemAnimation)
        {
            firstPress = false;
            if (cState != ControlState.Throw && armHolds)
            {
                ResetControl();
                firstPress = true;
                cState = ControlState.Throw;
                throwCtrl.SetThrowActive(true, false, this);
            }
        }

        if (input.ThrowReleased && !firstPress && cState != ControlState.ItemAnimation)
        {
            ResetControl();
        }

        if (defaultClick && throwCtrl.ThrowActive && cState == ControlState.Throw)
        {
            throwCtrl.SetThrowActive(false, true, this);
            if (cState != ControlState.ThrowReload)
                ResetControl();
        } 
        else if (mouseDown && !input.PrimaryPressedWithPickup && cState is ControlState.ItemUse or ControlState.EmptyHands)
        {
            // E + klik jen bere do ruky vec ze sveta - po prehmatnuti je tu uz zase ItemUse
            if (input.PrimaryKind == ActionKind.Interact)
            {
                inputController.TryInteract(this);
            }
            else if (cState == ControlState.ItemUse)
            {
                var ho = GetHoldObject();
                if (ho)
                    ho.TryActivateInHand(this);
            }
        }


        if (mouseUp && cState is ControlState.TryHold or ControlState.ItemAdjust)
        {
            if (holdAtPointerOnRelease)
            {
                TryHoldAtPointerNow();      // klik bez posunu - prechod do ItemAdjust priznak shodil
            }
            else if (pickupToHold)
            {
                desiredHold = false;
            }
            else
            {
                resetHoldTimeout = 0.2f;
            }
            ResetControl();
        }

        if (cState != ControlState.TryHold && desiredHold && !armHolds && !IsInventoryActive)
        {
            desiredHold = false;
        }

        //desiredCrouch = holdButton && !ArmHolds;

        if (zMoveTimeout > 0)
            zMoveTimeout -= Time.fixedDeltaTime * 3f;

        if (ArmCatched)
            desiredJump = false;

        var speedMode = input.SlowHeld ? 0.5f : (ArmCatched || desiredCrouch) ? 0.6f : 1f;

        if (ArmCatched)          
        {
            desiredVelocity = input.MoveAxes * MaxSpeed * speedMode;
        }
        else if (MoveMode == MovementMode.Free)
        {
            desiredVelocity = input.MoveAxes * MaxSpeedFloat * speedMode;
        }
        else
        {
            desiredVelocity.x = input.MoveAxes.x * MaxSpeed * speedMode;
            desiredVelocity.y = 0;
        }

        if (armHolds && cState is ControlState.TryHold or ControlState.ItemAdjust && holdTarget != Vector2.zero)
        {
            float amount = Vector2.Dot(holdTarget, input.HoldAdjustShift);

            if (Mathf.Abs(amount) > 0.05f)
            {
                if (cState == ControlState.TryHold)
                    ResetControl();
                cState = ControlState.ItemAdjust;

                var rot = Quaternion.AngleAxis(amount * 70, Vector3.forward);
                holdTarget = rot * holdTarget;
            }
        }

        ControlZMove(input);
    }

    // Ctrl presouva hrace, E + Ctrl jen drzenou vec. Pri drzeni opakovane po timeoutu.
    private void ControlZMove(in PlayerInput input)
    {
        if (!input.ZMoveHeld || zMoveTimeout > 0 || cState == ControlState.ItemAnimation)
            return;

        zMoveTimeout = 1;
        if (!input.PickupHeld)
        {
            desiredZMove = true;
            return;
        }

        if (!GetHoldObject())
            return;
        if (cState == ControlState.PickupPrepare)
            ResetControl();     // jako klik behem E: pusteni E uz nezacne sbirat
        if (!TryMoveHeldToOtherPlane())
            Announce(Announcements.CantMoveToOtherPlane, AnnounceStyle.Warning);
    }

    // Stavy, ve kterych klik provadi akci. Pickup klik zaroven ukonci. Ostatni stavy maji klik pro sebe.
    internal bool AcceptsAction => !IsSleeping && cState is ControlState.EmptyHands or ControlState.ItemUse or ControlState.Pickup;

    // Drzena vec (IHandAimer) nastavi kurzor nebo popis a pripadne si zabere klik.
    internal void UpdateHandAim(PlayerAction action)
    {
        var ho = GetHoldObject();
        if (ho != null && ho.KsidGet.IsChildOf(Ksid.AimsInHand) && ho.TryGetComponent(out IHandAimer aimer))
            aimer.UpdateAim(this, action);
    }

    private void ResetControl()
    {
        if (inputController != null)
        {
            var throwCtrl = inputController.ThrowController;
            if (throwCtrl.ThrowActive)
                throwCtrl.SetThrowActive(false, false, this);
        }
        if (holdAnimator != null)
        {
            holdTarget = holdAnimator.Cancel();
            holdAnimator = null;
        }
        controlTimeout = 0;
        desiredPickUp = false;
        pickupToHold = false;
        holdAtPointerOnRelease = false;
        pickupKsid = Ksid.Unknown;
        firstPress = false;
        cState = ArmHolds ? ControlState.ItemUse : ControlState.EmptyHands;
    }

    private bool JumpBufferExpired => lastJumpTime + JumpBufferTime < Time.time;

    private void UncontrolledFixedUpdate()
    {
        // Buffer musi vyprset i bez hrace. Jinak by postava opustena ve vzduchu drzela
        // prani skoku az do dopadu (klidne sekundy) a do te doby nemela podporu nohou.
        if (JumpBufferExpired)
            desiredJump = false;

        AnimateHand();
        AdjustLegsArms(cState != ControlState.ItemAnimation);
    }

    private void AnimateHand()
    {
        if (cState == ControlState.ItemAnimation)
        {
            holdTarget = holdAnimator.Evaluate(holdTarget);
            if (holdAnimator.Completed)
                ResetControl();
        }
    }

    // Vytahne vec ze slotu do ruky. Uz vytazenou schova zpatky.
    private void InventoryAccess(int quickSlot)
    {
        bool putAway = inventory.IsActive(quickSlot);
        desiredHold = false;
        if (ArmHolds)
            ResetHold();
        if (IsInventoryActive)
            InventoryReturn();
        if (putAway)
            return;
        Vector3 pos = holdTarget != Vector2.zero
            ? ArmSphere.transform.position + holdTarget.AddZ(0)
            : ArmSphere.transform.position + new Vector3(Settings.HoldPosition.x * lastXOrientation, Settings.HoldPosition.y, 0);
        var obj = inventory.ActivateObj(quickSlot, placeable.LevelGroup, pos, map);
        if (obj != null)
        {
            // Nova vec v ruce konci sbirani, jinak by se pod ukazatelem hned sebrala zpatky.
            if (cState is ControlState.PickupPrepare or ControlState.Pickup)
                ResetControl();
            desiredHold = true;
        }
    }


    // Poradi je nosne: stavovy automat muze pres ThrowObj pustit ruku, takze uz na ni
    // ApplyHoldForces v base.GameFixedUpdate nesahne a hozena vec dostane plny impuls.
    public override void GameFixedUpdate()
    {
        if (!inputController)
            UncontrolledFixedUpdate();
        else
            ControlledFixedUpdate();

        base.GameFixedUpdate();
    }

    protected override Inventory OwnInventory => inventory;
    public override Label InventoryGet() => inventory.ActiveObj;

    public override bool IsInventoryActive => inventory.ActiveObj != null;

    public Inventory Inventory => inventory;

    protected override void InventoryReturnRaw()
    {
        inventory.ReturnActiveObj();
    }

    protected override void InventoryDropRaw()
    {
        inventory.RemoveObjActive();
    }

    internal void ThrowObj(Label obj, Vector2 relVelocity)
    {
        bool reload = IsInventoryActive && cState == ControlState.Throw && inputController && inputController.Frame.ThrowHeld;
        ThrowHeld(obj, relVelocity);
        if (reload)
        {
            cState = ControlState.ThrowReload;
            controlTimeout = 0;
        }
    }

    protected override Vector3 GetTargetPointer(float z) => inputController.GetMousePosOnZPlane(z);
    protected override bool HasMouseControler => inputController != null;

    public void Shit()
    {
        if (!Status.Shit(Status.ShitAmount))
        {
            Announce(Announcements.CantDoNow, AnnounceStyle.Warning);
            return;
        }
        Vector3 pos = ArmSphere.transform.position + new Vector3(Settings.WastePosition.x * lastXOrientation, Settings.WastePosition.y, 0);
        var shit = Game.Instance.PrefabsStore.Shit.Create(placeable.LevelGroup, pos, map);
        if (shit.Rigidbody)
            shit.Rigidbody.linearVelocity = placeable.Velocity;
    }

    public override void ReportNotEnoughEnergy() => Announce(Announcements.NotEnoughEnergy, AnnounceStyle.Warning);

    // Hlasi jen aktivni hrac (s navazanym InputControllerem).
    public void Announce(string text, AnnounceStyle style)
    {
        if (inputController != null)
            Game.Instance.Hud.Announcer.Announce(text, style);
    }

    protected override bool IsPickupAllowed(Label p) => p.KsidGet.IsChildOf(Ksid.InventoryItem)
        && (cState != ControlState.Pickup || p.KsidGet == pickupKsid);

    protected override void InventoryPickup(Label label)
    {
        if (cState == ControlState.Pickup)
            controlTimeout = 0;
        if (!inventory.TryPickUp(label))
            Announce(Announcements.CantStore, AnnounceStyle.Warning);
    }

    protected override void InventoryPickupAndActivate(Label label)
    {
        Debug.Assert(!IsInventoryActive, "Cekam ze nebudu mit inventoryAccessor");
        desiredHold = true;
        inventory.StoreAsActive(label);
    }

    private const float mouseXDeadZone = 0.6f;
    protected override void AdjustXOrientation()
    {
        if (inputController)
        {
            var mouseX = inputController.GetMousePosOnZPlane(transform.position.z).x;
            if (lastXOrientation < 0 && mouseX > transform.position.x + mouseXDeadZone)
            {
                lastXOrientation = 1;
                FlipHoldTarget();
            }
            else if (lastXOrientation > 0 && mouseX < transform.position.x - mouseXDeadZone)
            {
                lastXOrientation = -1;
                FlipHoldTarget();
            }
        }
        else
        {
            base.AdjustXOrientation();
        }
    }

    private void FlipHoldTarget()
    {
        if (holdTarget != Vector2.zero && cState != ControlState.ItemAdjust && cState != ControlState.ItemAnimation)
        {
            holdTarget.x *= -1;
            resetHoldTimeout = 0.01f;
        }
    }

    Transform IControllable.CameraAnchor => transform;
    Vector2 IControllable.CameraPosition => transform.position;
    Vector3 IControllable.Focus => ArmSphere.transform.position;

    void IControllable.ActivateInput(InputController inputController)
    {
        this.inputController = inputController;
        inventory.ShowInQuickSlots();
        Game.Instance.Hud.SetupInventory(inventory);
    }

    void IControllable.DeactivateInput()
    {
        if (inputController != null)
        {
            ResetControl();
            // Opustena postava zastavi, ale desiredCatch drzi dal - visi-li na zdi, nespadne.
            desiredVelocity = Vector2.zero;
            inputController = null;
            inventory.DisconnectQuickSlots();
        }
    }

    public override void Cleanup(bool goesToInventory)
    {
        base.Cleanup(goesToInventory);
        Game.Instance.InputController.RemoveCharacter(this);
        inventory.Kill();
        inventory = null;
    }

    public void ActivateHoldAnimation(AnimationCurve animation, float returnTime, float speed)
    {
        cState = ControlState.ItemAnimation;
        holdAnimator = HoldAnimator.Create(GetHoldLimb(), holdTarget, animation, returnTime, speed);
    }
}