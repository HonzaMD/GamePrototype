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

// Motor postavy i priser. Zadna AI uvnitr - jen provadi, co rekne potomek pres desired*.
// Rozdeleno do partial souboru: .Limbs (stav koncetin), .Hold (drzeni), .Forces (sily).
//
// DVA VSTUPNI BODY, oba na 50 Hz - motor nesmi zaviset na frame rate:
//   AdjustLegsArms(bool)  <- GameFixedUpdate potomka  - umistuje/odpojuje koncetiny
//   GameFixedUpdate()     <- Game.FixedUpdate         - aplikuje sily
// Potomek vola AdjustLegsArms sam, aby si kolem nej mohl polozit vlastni stavovy automat
// (krmi ho pres desired*, cte z nej ArmHolds/ArmCatched). Vstup hrace vzorkuje
// InputController a Character3 ho cte jako snimek (PlayerInput) ve fixed kroku.
//
// AUTOMAT KONCETINY (indexy 0,1 = nohy; 2,3 = ruce):
//   Free --TryCatch*--> Catch  --+
//   Free --TryHold*---> Hold   --+-- Detach* --> Timeout(1.0) --TickLimbTimers--> Free(<=0)
//   Free --TryHold*---> PickUp --+
//
// limbStatus[i] je float se TREMI vyznamy:
//   - presna konstanta Free/Timeout/Catch/Hold/PickUp = stav
//   - hodnota v (0, 1]  = dobihajici timeout po pusteni
//   - ZAPORNA hodnota bez dolni meze = jak dlouho je koncetina volna;
//     TrySelectFreeLimb na tom stoji (zapornejsi = dele volna = vyber ji)
//
// ODPOJENI JDE PRES CALLBACK, ne primo:
//   DetachLimb(i) -> Connectable.Disconnect() -> lambda z InitConnectables -> OnLimbDetached(i)
//   Nepřimost je nutna: Disconnect() chodi i zvenku (DisconnectTargetsOwnJoints),
//   a OnLimbDetached je jedine misto, ktere vraci vec do inventare a obnovuje kolize.
//
// SPANEK: telo je mimo IActiveObject smycku (zadny tick), koncetiny pustene, metabolismus
// pocita Status pres 1Sec smycku. Vstup EnterSleep, vystup Wake.

// Rezim pohybu tela. Ruce (chytani, drzeni, pickup) funguji v obou stejne.
public enum MovementMode
{
    Legged,   // stoji na nohou: pohon jen horizontalne, vertikalu resi pruzina nohou a skok
    Free,     // let: gravitace vypnuta, plny 2D regulator rychlosti, nohy se nechytaji
}

public abstract partial class ChLegsArms : MonoBehaviour, IActiveObject, IHasCleanup, IHasAfterMapPlaced
{
    public bool PendingRemove { get; set; }
    public bool IsSleeping => Status.IsSleeping;

    private const float Free = 0;
    private const float Timeout = 1;
    private const float Catch = 2;
    private const float Hold = 3;
    private const float PickUp = 4;

    public ChSettings Settings;

    public Status Status { get; private set; }
    public Placeable Placeable => placeable;

    // Poradi je nosne: 0,1 = nohy, 2,3 = ruce.
    [FormerlySerializedAs("Legs")]
    public Transform[] Limbs;
    private float[] limbStatus = new float[4];
    private Label[] limbTargets = new Label[4];
    private bool[] limbIgnoresCollision = new bool[4];   // uchopeni vypnulo kolize s cilem, OnLimbDetached je obnovi
    private Connectable[] limbConnectors = new Connectable[4];

    protected bool LegOnGround => limbStatus[0] == Catch || limbStatus[1] == Catch;
    protected bool ArmCatched => limbStatus[2] == Catch || limbStatus[3] == Catch;
    protected bool ArmHolds => limbStatus[2] == Hold || limbStatus[3] == Hold;

    // Pohybove limity snizene unavou (Status.MoveFactor). Pohyb cte tyto, ne Settings primo.
    // Zrychleni se nesnizuje - s nizsim zrychlenim motor neubrzdi setrvacnost (prisera ujizdi).
    // Sily Holdu a hazeni se zatim nesnizuji.
    protected float MaxSpeed => Settings.maxSpeed * Status.MoveFactor;
    protected float MaxSpeedFloat => Settings.maxSpeedFloat * Status.MoveFactor;
    protected float MaxSpeedAir => Settings.MaxSpeedAir * Status.MoveFactor;
    protected float JumpHeight => Settings.jumpHeight * Status.MoveFactor;
    private Vector3 legUpDir = Vector3.up;
    private MovementMode movementMode;

    public SphereCollider LegSphere;
    public SphereCollider ArmSphere;

    protected Rigidbody body;
    protected Placeable placeable;
    protected Map map;

    protected Vector2 desiredVelocity;
    protected int lastXOrientation = 1;
    protected bool desiredJump;
    protected float desiredJumpHeight;   // [m] vyska odrazu, 0 = JumpHeight (strop); po odrazu se nuluje
    protected bool desiredZMove;         // prejit do druhe roviny Z
    protected bool desiredCatch;
    protected bool desiredHold;
    protected bool desiredPickUp;
    protected bool pickupToHold;
    protected bool desiredCrouch;
    protected Vector2 holdTarget;

    private Rigidbody bodyToThrow;
    private Vector2 throwVelocity;

    private Label pendingCollisionRestore;
    private readonly Action<object, int> OnCollisionRestoreTimerA;


    private static List<Vector2> armCandidates = new List<Vector2>();
    private static List<Placeable> placeables = new List<Placeable>();


    public Map ActiveMap => map;

    public ChLegsArms()
    {
        OnCollisionRestoreTimerA = OnCollisionRestoreTimer;
    }

    protected void AwakeB()
    {
        body = GetComponent<Rigidbody>();
        placeable = GetComponent<Placeable>();
        Status = GetComponent<Status>();
        Settings.Initialize(ArmSphere, Limbs);
        InitConnectables();
        movementMode = Settings.DefaultMovementMode;
        ApplyMovementMode();
    }

    // Jde prepinat za behu (balon, ktery se odlepi od zeme; dravec, ktery dosedne).
    public MovementMode MoveMode
    {
        get => movementMode;
        set
        {
            if (movementMode != value)
            {
                movementMode = value;
                ApplyMovementMode();
            }
        }
    }

    private void ApplyMovementMode()
    {
        body.useGravity = movementMode == MovementMode.Legged;
        if (movementMode == MovementMode.Free)
            DetachAllLegs();   // uz se nechytaji, drzet stare opory nema smysl
    }

    private void InitConnectables()
    {
        for (int f = 0; f < Limbs.Length; f++)
        {
            int index = f;
            limbConnectors[f] = Limbs[f].GetComponent<Connectable>();
            limbConnectors[f].Init(() => OnLimbDetached(index));
        }
    }

    protected void AdjustLegsArms(bool allowHoldDrop)
    {
        ReleaseBrokenLimbs();
        TickLimbTimers();
        DetachUnwantedLimbs(allowHoldDrop);
        TryCatchWithFreeLeg();
        TryCatchWithFreeArm();
        PayForArmCatch();                      // az po chytani - plati se za stav po tomto kroku
        TryHoldOrPickUp();
        DetachCatchDuplicatingHold();
        TryDropQueued();                       // az nakonec - jen ruka, kterou nic jineho nevzalo
    }

    public virtual void GameUpdate()
    {
    }

    public virtual void GameFixedUpdate()
    {
        AdjustXOrientation();

        Vector2 groundVelocity = GetGroundVelocity();

        ApplyMoveForce(groundVelocity);              // pise legUpDir -> musi byt pred podporou nohou
        ApplyArmsCatchForce(groundVelocity);

        bool jumpStarted = ApplyJumpOrLegSupport();  // POZOR: pri odrazu vola DetachAllLegs()
        if (!jumpStarted)
            ApplyDrag();

        ApplyZMove();                                // POZOR: teleportuje transform, prepoji koncetiny
        ApplyHoldForces();
        ApplyLimbsContactDamage();
        ApplyThrow();

        Status.Metabolize(MetabolicState.None, Time.fixedDeltaTime);
    }

    protected virtual void InventoryPickup(Label label) { }
    protected virtual void InventoryPickupAndActivate(Label label) { }

    protected virtual Vector3 GetTargetPointer(float z) => throw new NotSupportedException();
    protected virtual Ksid PickupQueryKsid => Settings.HoldType;
    protected virtual bool IsPickupAllowed(Label p) => false;
    protected virtual bool HasMouseControler => false;
    // Akce odmitnuta kvuli energii. Hlasi jen hrac s navazanym InputControllerem.
    public virtual void ReportNotEnoughEnergy() { }

    // Vlastni inventar (zahazovani z fronty, CancelDrop pri usnuti). Null = zadny.
    protected virtual Inventory OwnInventory => null;
    public virtual Label InventoryGet() => null;
    public virtual bool IsInventoryActive => false;
    // Hole operace inventare - ruku neresi. Mimo motor volej InventoryReturn/InventoryDrop.
    protected virtual void InventoryReturnRaw() => throw new NotSupportedException();
    protected virtual void InventoryDropRaw() => throw new NotSupportedException();

    public virtual void Cleanup(bool goesToInventory)
    {
        Debug.Assert(!goesToInventory, "Nepodporuju imistovani do inventare");
        // Spici telo uz v IActiveObject listu neni. Druhy Deactivate by nechal PendingRemove
        // a ActivateObject po poolingu by ho jen shodil, misto aby telo zaregistroval.
        if (IsSleeping)
        {
            Status.StopSleep(false);
            SwapBodyMaterial(Settings.SleepMaterial, Settings.AwakeMaterial);   // pooling - ozije bdela
        }
        else
        {
            DeactivateBody();
        }
        DetachAllLimbs();
        ResetDesires();
        map = null;
    }

    public virtual void AfterMapPlaced(Map map, Placeable placeableSibling, bool goesFromInventory)
    {
        this.map = map;
        MoveMode = Settings.DefaultMovementMode;   // reset po poolingu
        ActivateBody();
    }

    // Jedine misto, ktere (de)registruje telo do per-frame smycky.
    private void ActivateBody()
    {
        Game.Instance.ActivateObject(this);
        placeable.AlwaysMapMove = true;
    }

    private void DeactivateBody()
    {
        Game.Instance.DeactivateObject(this);
        placeable.AlwaysMapMove = false;
    }

    // Vola se mimo tick tela (spici telo zadny nema) - z InputController.GameFixedUpdate.
    // MoveMode ani gravitaci nemeni: letajici telo spi ve vzduchu.
    public void EnterSleep(MetabolicState state)
    {
        if (IsSleeping)
            return;
        desiredHold = false;
        InventoryReturn();          // vytazeny predmet zpet do inventare
        var inv = OwnInventory;
        if (inv)
            inv.CancelDrop();       // spici telo nic nezahodi
        DetachAllLimbs();          // predmet mimo inventar upadne, rozpracovany PickUp se dokonci
        ResetDesires();
        OnEnterSleep();
        DeactivateBody();
        SwapBodyMaterial(Settings.AwakeMaterial, Settings.SleepMaterial);
        Status.StartSleep(state);   // az ted je IsSleeping true
    }

    public void Wake()
    {
        if (!IsSleeping)
            return;
        Status.StopSleep(true);
        SwapBodyMaterial(Settings.SleepMaterial, Settings.AwakeMaterial);
        ResetDesires();
        ActivateBody();             // v Game.FixedUpdate jeste tento krok dostane GameFixedUpdate
    }

    /// <summary>Presune spici telo (koncetiny pustene) stredem BB do center. Misto over pres IsFreeAt.</summary>
    internal void Teleport(Vector3 center)
    {
        Debug.Assert(IsSleeping, "Teleport nepousti koncetiny");
        transform.position += center - placeable.Center3D;
        body.linearVelocity = Vector3.zero;
        placeable.KinematicMove(map);
        Physics.SyncTransforms();       // dalsi IsFreeAt uz musi telo videt na novem miste
    }

    // Potomek zrusi sve ovladaci rezimy. Koncetiny uz jsou pustene.
    protected virtual void OnEnterSleep() { }

    // Telo bez treni (NoFriction) by ve spanku klouzalo. Meni se jen collidery s materialem from -
    // triggery a collidery s jinym materialem (i cizi pod nasi hierarchii) zustanou.
    private void SwapBodyMaterial(PhysicsMaterial from, PhysicsMaterial to)
    {
        if (from == null || to == null)
            return;
        var colliders = placeable.GetCollidersBuff1();
        foreach (var c in colliders)
        {
            if (c.sharedMaterial == from)
                c.sharedMaterial = to;
        }
        colliders.Clear();
    }

    private void ResetDesires()
    {
        desiredVelocity = Vector2.zero;
        desiredJump = false;
        desiredJumpHeight = 0;
        desiredZMove = false;
        desiredCatch = false;
        desiredHold = false;
        desiredPickUp = false;
        pickupToHold = false;
        desiredCrouch = false;
        bodyToThrow = null;
    }
}
