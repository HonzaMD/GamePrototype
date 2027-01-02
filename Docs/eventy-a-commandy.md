# Eventy a Commandy Herních Objektů

Herní objekty komunikují se systémem přes lifecycle eventy (volané automaticky) a commandy (volané explicitně). Všechny jsou definované jako rozhraní nebo metody na `Label` / `Placeable`.

---

## Lifecycle Objektu

```
Instantiate()         ← kopie prefabu z poolu
    └── Init(map)     ← přidání na mapu
            └── PlaceToMap()
                    ├── AutoAttachRB()
                    ├── map.Add(this)
                    ├── registrace do update systému
                    └── AfterMapPlaced()   ← setup komponent

GameUpdate() / GameFixedUpdate()           ← per-frame

Kill()
    └── RecursiveCleanup()
            └── Cleanup(goesToInventory)   ← odregistrování ze systémů
```

---

## Lifecycle Eventy

### `Init(Map map)` — inicializace

**Implementuje:** Potomek `Label` nebo `Placeable` přetížením virtuální metody.

Volána ihned po vytvoření objektu. Ve `Placeable` automaticky zavolá `PlaceToMap()`. Přepisuj pokud potřebuješ vlastní inicializaci, ale zavolej `base.Init(map)`.

Viz: `Assets/Scripts/Bases/Label.cs`, `Placeable.cs`

---

### `AfterMapPlaced(Map map, Placeable placeableSibling, bool goesFromInventory)` — po umístění na mapu

```csharp
public interface IHasAfterMapPlaced
{
    void AfterMapPlaced(Map.Map map, Placeable placeableSibling, bool goesFromInventory);
}
```

**Implementuje:** Kdokoliv přes `IHasAfterMapPlaced` — typicky sibling `MonoBehaviour` komponenty na stejném objektu jako `Placeable`. Lze implementovat i přímo na potomku `Placeable` přetížením virtuální metody `AfterMapPlaced(Map map, bool goesFromInventory)` (bez parametru `placeableSibling`).

Volána z `PlaceToMap()` poté, co je objekt přidán do mapy a zaregistrován do update systémů. Ideální místo pro setup závislý na mapě (vytvoření inventáře, registrace do dalších systémů apod.).

**Parametry:**
- `map` — instance mapy, na které objekt leží
- `placeableSibling` — `Placeable` komponenta, ke které tato komponenta patří
- `goesFromInventory` — `true` pokud objekt přichází z inventáře (obnova stavu), `false` při prvním umístění

**Typická použití:**
```csharp
// Chest.cs — vytvoří inventář truhly
void IHasAfterMapPlaced.AfterMapPlaced(Map.Map map, Placeable placeableSibling, bool goesFromInventory)
{
    if (inventory == null)
    {
        inventory = Game.Instance.PrefabsStore.Inventory.Create(...);
        inventory.SetupIdentity("Chest", InventoryType.Chest, ...);
    }
}

// InventorySearcher.cs — zaregistruje se do 1-sec updatů
void IHasAfterMapPlaced.AfterMapPlaced(...)
{
    this.map = map;
    Game.Instance.ActivateObject(this);  // IActiveObject1Sec
}
```

Viz: `Assets/Scripts/Bases/PlaceableSibling.cs`

---

### `MovingChanged(Placeable placeableSibling, bool moving)` — začátek a konec aktivního RB

```csharp
public interface IHasMovingChanged
{
    void MovingChanged(Placeable placeableSibling, bool moving);
}
```

**Implementuje:** Kdokoliv přes `IHasMovingChanged` na `PlaceableSibling`, nebo potomek `Placeable` přetížením `MovingChanged(bool moving)`.

Volá se při vstupu do `Game.MovingObjects` (aktivní nekinematické RB) a při odchodu z nich, včetně `Cleanup`. Hodí se pro registraci do update systémů jen po dobu pohybu, viz `SpAutoConnects`.

---

### `Cleanup(bool goesToInventory)` — úklid před smrtí / vložením do inventáře

```csharp
public interface IHasCleanup
{
    void Cleanup(bool goesToInventory);
}
```

**Implementuje:** Kdokoliv přes `IHasCleanup` — typicky komponenty na `PlaceableSibling`. Lze přetížit i přímo na potomku `Label` / `Placeable` virtuální metodou `Cleanup()`.

Volána těsně před tím, než objekt zanikne (`Kill()`) nebo je vložen do inventáře. `Placeable.Cleanup()` odregistruje objekt z mapy a z update systémů. Komponenty implementují `IHasCleanup` pro vlastní cleanup (zrušení joinů, zabití podřízených objektů apod.).

**Parametry:**
- `goesToInventory = false` — objekt umírá, uvolni všechny zdroje
- `goesToInventory = true` — objekt jde do inventáře, zachovej stav (neprovádí plný cleanup)

**Typická použití:**
```csharp
// Chest.cs — zabije inventář, pokud objekt umírá
void IHasCleanup.Cleanup(bool goesToInventory)
{
    if (!goesToInventory)
    {
        inventory.Kill();
        inventory = null;
    }
}

// StickyBomb2.cs — deaktivuje timery a jointy
void IHasCleanup.Cleanup(bool goesToInventory)
{
    Deactivate();
}
```

Viz: `Assets/Scripts/Bases/PlaceableSibling.cs`

---

## Update Eventy

### `IActiveObject` — per-frame update

```csharp
public interface IActiveObject
{
    void GameUpdate();
    void GameFixedUpdate();
}
```

**Implementuje:** Potomek `Placeable` nebo sibling `MonoBehaviour`. `PlaceToMap()` automaticky zaregistruje jen první nalezenou komponentu (`TryGetComponent`) — pro ostatní musíš registrovat ručně. Pro více komponent s per-frame updatem použij `IActiveObject1Sec` nebo vlastní callback.

Opt-in alternativa k MonoBehaviour `Update()`. `Cleanup()` odregistruje automaticky.

**Důležité:** Pokud jsi zaregistrován jako `IActiveObject`, musíš si v `GameUpdate()` sám aktualizovat pozici v mapě při pohybu objektu.

```csharp
// Automatická registrace v PlaceToMap():
if (TryGetComponent<IActiveObject>(out var ao))
    Game.Instance.ActivateObject(ao);

// Manuální registrace (sibling MonoBehaviour komponenty):
Game.Instance.ActivateObject(this);
Game.Instance.DeactivateObject(this);
```

Viz: `Assets/Scripts/Bases/IActiveObject.cs`

---

### `IActiveObject1Sec` — update přibližně jednou za sekundu

```csharp
public interface IActiveObject1Sec
{
    void GameUpdate1Sec();
}
```

**Implementuje:** Kdokoliv — bez omezení počtu komponent. Registrace není automatická, proveď ji ručně v `AfterMapPlaced()`.

Vhodné pro operace, které nepotřebují per-frame přesnost (prostorové vyhledávání, AI rozhodování apod.).

```csharp
// Registrace:
Game.Instance.ActivateObject(this);    // v AfterMapPlaced()
Game.Instance.DeactivateObject(this);  // v Cleanup()
```

Viz: `Assets/Scripts/Bases/IActiveObject.cs`

---

### `IActiveObject20Sec` — update jednou za 15–25 s

```csharp
public interface IActiveObject20Sec
{
    int Active20SecToken { get; set; }   // spravuje GameUpdates20Sec, implementor jen drzi hodnotu
    void GameUpdate20Sec(float dt);      // dt od aktivace nebo od posledniho volani
}
```

Registrace ručně přes `Game.Instance.ActivateObject/DeactivateObject`, opakované volání nevadí. Token odliší zastaralý záznam ve frontě, takže časté odregistrování a nová registrace objekt nezdvojí. Odregistrovat se lze i uvnitř `GameUpdate20Sec`.

Viz: `Assets/Scripts/Utils/GameUpdates20Sec.cs`

---

## Interakční Eventy

**Implementuje:** Kdokoliv přes interface — typicky sibling `MonoBehaviour` komponenta. Vše kromě `IPhysicsEvents` je v `Assets/Scripts/Bases/ActivationInterfaces.cs`.

### Co udělá klik (`PlayerAction`)

`InputController.EvaluateAction` každý `Update` znovu zjistí, komu patří příští klik levým tlačítkem. Vše platí jeden snímek, nic se neuklízí.

1. `IHandAimer` držené věci (`Ksid.AimsInHand`).
2. `IInteractive` objekty pod myší (`Ksid.Interactive`, pořadí z `MousePicker`), první `true` vyhrává.
3. Nikdo → `ActionKind.Default`: použití držené věci (`IHoldActivate`), s prázdnou rukou sbírání.

Testovací metoda dostane `PlayerAction` a nastaví v ní **buď** marker (`SetMarker`, libovolný scénový `Transform`), **nebo** obrys (`SetOutline` + `AddOutlined`, libovolná barva; `AddPreview` obkreslí prefab na místě, kde ještě nestojí), **nebo** jen text (`SetText`). Cenu v materiálu přidá `AddCost` (až po `Set*`), kreslí se pod textem jako počet a ikona, při nedostatku červeně. `ActionKind` jiný než `Default` klik zabere a nižší priorita se už netestuje. S `Default` je nastavení jen informace a další zdroj ho může přepsat.

- Nabízí se jen ve stavech `EmptyHands`, `ItemUse` a `Pickup` (klik ho zároveň ukončí). Ne s drženým E, s tlačítkem myši dole, nad GUI, ve spánku, v pauze a ve FastMode.
- Klik nese `ActionKind`, cíl a paprsek v `PlayerInput`. Provádí se ve `FixedUpdate`, kde se **všechny podmínky testují znovu**; když neplatí, neprovede se nic, ani jiná akce.
- Texty jsou konstanty v `ActionTexts`, barvy v `OutlineColors`. Barva obrysu je společná pro celý snímek.

### `IInteractive` — objekt ve světě

```csharp
interface IInteractive
{
    bool CanInteract(Character3 character, PlayerAction action);
    void Interact(Character3 character);
}
```

`CanInteract` řeší dosah i další podmínky. Při `true` nastaví kurzor s `ActionKind.Interact`, při `false` na `action` nesahá. Volá se i ve `FixedUpdate` těsně před `Interact`, proto smí zapisovat jen do předané `action`. Objekt musí mít `Ksid.Interactive`. Viz `DoorSegment.cs` a `Base.cs`.

### Ovládání báze

`InputController.Controlled` je právě ovládaný objekt (`IControllable`: postava, báze). Přepíná ho jen `Control(target)`. `Character` a `ControlledBase` jsou z něj odvozené; když se neovládá postava, je `Character` null a vstup do světa nikdo nepřečte. Objekty jednoho druhu drží `ControlGroup<T>` i s naposledy vybraným (`Current`). Pořadí pro `Tab` určuje `GetNextControlled` (postavy, pak primární báze), `I` vrací z báze k naposledy ovládané postavě.

Nový ovládaný druh: implementovat `IControllable`, přidat skupinu, výběr v `Control` a členství v `CanControl` (bez něj ho `Control` odmítne). `Tab` ho přeskakuje, dokud není v `GetNextControlled`.

- Klik na pylon (`IInteractive`, 5 m) otevře jen menu báze, ovládání zůstává postavě. Menu se zavře `I` nebo odchodem (6 m).
- „Zůstat v základně“, „Odejdi“ a dvojklik na postavu v menu jdou přes `PlayerInput` a provádí je `InputController` na začátku fixed kroku. V pauze a ve FastMode nejdou.
- Do báze se postava dostane jen s volnou postelí, nad kterou je místo (střed nebo kraje, `IsFreeAt`); teleportuje se na ni. Jinak se ohlásí důvod.
- V posteli a v uzavřené bázi má `GoodSleep | Healing`, jinak `Sleep`. Vazbu na postel drží jen `Base.CharacterRec.Bed`. `Base.RefreshBeds` ji kontroluje po každém `RefreshItems` (à 6 s): kdo je od postele dál než 1 m nebo žádnou nemá, zkusí se vrátit nebo dostane jinou.
- Primární truhla báze (`Base.Inventory`, výchozí je první) má linky na všechny inventáře v bázi. Obnoví je `Base.RefreshInventories` při každé změně truhel a postav, `BalanceAll` běží s `RefreshItems`. Bez truhly je `null`.
- `Base.CharacterCare` (à 6 s, před `BalanceAll`, jen s primární truhlou): hladová postava sní jeden kus `Ksid.Food` přes linky primární truhly, z ostatních inventářů jen přebytek nad `DesiredCount`. Při `NeedShit` uloží bobek do primární truhly.
- Pylon je `IHasInventory` s `BaseName`: kdo na něj dosáhne, má primární truhlu na prvním linku a přebytek sebraných věcí jde do ní. Táž truhla v dosahu se pak počítá jen jednou. Linky nejsou rekurzivní, každý `InventorySearcher` mění jen ty svého inventáře.
- Menu báze ukazuje dva vybrané inventáře (`Hud.baseRows`), ne linky. Jsou vždy různé, a pokud to jde, zaplněné oba; za zmizelý se vezme další v pořadí truhly, postavy.
- Postava v bázi spí a není v `InputController.Characters`. Vrátí ji tam každé odpojení `BaseConnectable`; budí ji jen „Odejdi“ nebo dvojklik.

### `ITargetAction` — akce na objektu pod myší

```csharp
interface ITargetAction
{
    Ksid TargetKsid { get; }
    bool CanDo(Label target, Character3 character, PlayerAction action);
    bool Do(Label target, Character3 character);
}
```

Společný průběh pro „najdi pod myší, otestuj, zapamatuj si cíl, při kliku najdi a otestuj znovu“. `InputController.TryAimTarget` ho volá v `Update`, `TryDoTarget` ve `FixedUpdate` s paprskem z okamžiku kliknutí. Pozici myši proto ber z `action.GetMousePosOnZPlane`, ne z `InputControlleru`.

Implementace: `InputController.InteractAction` (volá `IInteractive`) a `Converter` (`Ksid.Convertable`, přeměna žebříku na dveře, dvou utržených trav na postel a stavba pylonu základny u postele – v uzavřeném prostoru s postelí a truhlou, volá ho `DirtBuilder`).

### `IHandAimer` — kurzor držené věci

```csharp
interface IHandAimer
{
    void UpdateAim(Character3 character, PlayerAction action);
}
```

`DirtBuilder` nejdřív zkusí přeměnu (`Converter`), jinak nastaví marker s `HandActivate` a cenu. Ovoce (`Consumable`) přidá jen text „Sníst“ s `Default`.

---

### `IThrowActivate.Activate()` — aktivace předmětu hodem

```csharp
interface IThrowActivate
{
    void Activate();
}
```

Voláno při aktivaci předmětu (např. při hodu nebo výstřelu z kanónu). Předmět musí mít `Ksid.ActivatesByThrow`. Volej přes extension metodu `label.TryActivateByThrow()`, která zkontroluje Ksid a zavolá `Activate()`.

Pokud objekt má více `IThrowActivate` komponent (např. bomba s jedem), přiřaď mu `Ksid.MultiActivatesByThrow` — metoda pak použije `GetComponents` a aktivuje všechny.

```csharp
// Volání (ThrowController, Cannon, ...):
body.TryActivateByThrow();
```

Viz: `Assets/Scripts/Bases/StaticBehaviour.cs`, `Assets/Scripts/Bases/ActivationInterfaces.cs`

---

### `IHoldActivate.Activate(Character3 character)` — použití drženého předmětu

```csharp
public interface IHoldActivate
{
    void Activate(Character3 character);
}
```

Voláno z `Character3` při použití drženého předmětu (levé tlačítko myši ve stavu `ItemUse`). Předmět musí mít `Ksid.ActivatesInHand`. Volej přes extension metodu `label.TryActivateInHand(character)`, která zkontroluje Ksid a zavolá `Activate()`.

Pokud objekt má více `IHoldActivate` komponent, přiřaď mu `Ksid.MultiActivatesInHand` — metoda pak použije `GetComponents` a aktivuje všechny.

```csharp
// Volání (Character3):
ho.TryActivateInHand(this);

// Knife.cs — spustí animaci bodání
public void Activate(Character3 character)
{
    var settings = GetComponent<PlaceableSibling>().Settings;
    character.ActivateHoldAnimation(settings.ActivityAnimation, 0.55f, 2f);
}
```

Viz: `Assets/Scripts/Bases/StaticBehaviour.cs`, `Assets/Scripts/Bases/ActivationInterfaces.cs`

---

### `IPhysicsEvents` — fyzikální kolize

```csharp
interface IPhysicsEvents
{
    void OnCollisionEnter(Collision collision, Label otherLabel);
    void OnCollisionStay(Collision collision, Label otherLabel);
}
```

**Implementuje:** Kdokoliv přes interface — typicky sibling `MonoBehaviour` komponenta.

Voláno z `CollisionForceToSp`, která přijímá Unity `OnCollisionEnter`/`OnCollisionStay` a přeposílá je komponentám implementujícím `IPhysicsEvents` na stejném objektu.

**Konfigurace přes `PlaceableSettings`:**
- `RecievesOnCollisionEnter` — povolí přeposílání `OnCollisionEnter`
- `RecievesOnCollisionStay` — povolí přeposílání `OnCollisionStay`
- `HasMultiplePhysicsEvents` — pokud `true`, použije `GetComponents` a zavolá všechny `IPhysicsEvents` komponenty; jinak `TryGetComponent` pro jedinou

Typické využití: přichycení k objektu při dopadu (StickyBomb), damage při nárazu.

```csharp
// Implementace:
public void OnCollisionEnter(Collision collision, Label otherLabel)
{
    // reakce na kolizi s otherLabel
}
```

Viz: `Assets/Scripts/Bases/IPhysicsEvents.cs`, `Assets/Scripts/Bases/CollisionForceToSp.cs`

---

### `ILevelPlaceable` — instanciace z písmenkového levelu

```csharp
internal interface ILevelPlaceabe
{
    void Instantiate(Map map, Transform parent, Vector3 pos);
    bool SecondPhase { get; }
}
```

**Implementuje:** `Placeable` a `RbLabel` — interní rozhraní, běžně neimplementuješ sám.

Volané při načítání levelu. `SecondPhase = true` říká loaderu, aby objekt instancioval až po všech základních objektech (pro objekty s vazbami na jiné).

Viz: `Assets/Scripts/Map/ILevelPlaceabe.cs`

---

## Commandy

### `label.Kill()` — zabití objektu

Zahájí sekvenci zániku. Rekurzivně zavolá `Cleanup(false)` na celém stromu objektů, odpojí od map a update systémů, vrátí do poolu (nebo `Destroy`).

```csharp
label.Kill();

// Pokud objekt sám nemůže být zabit (CanBeKilled = false),
// Kill() eskaluje na rodičovský objekt.
```

---

### `label.AttachRigidBody(bool startMoving, bool incConnection)` — připojení RigidBody

Připojí fyzikální těleso k objektu. Pokud ještě nemá `RbLabel`, vytvoří ho.

**Parametry:**

| Parametr | `true` | `false` |
|----------|--------|---------|
| `startMoving` | RB se stane dynamickým (`isKinematic = false`), objekt se pohybuje fyzikou | RB zůstane kinematické |
| `incConnection` | Inkrementuje connection counter — RB přetrvá, dokud je objekt připojený k něčemu | Bez connection trackingu |

```csharp
// Objekt začne okamžitě padat / být ovlivněn fyzikou:
placeable.AttachRigidBody(startMoving: true, incConnection: false);

// Připojení s connection trackingem (joint, chyt):
placeable.AttachRigidBody(startMoving: true, incConnection: true);
```

Viz: `Assets/Scripts/Bases/Placeable.cs`

---

### `PrefabsStore.Xxx.Create(...)` — instanciace objektu z prefab store

Obecný způsob vytvoření libovolného objektu z poolu přes `PrefabsStore`. Objekt je získán z poolu, umístěn do scény a inicializován.

```csharp
Game.Instance.PrefabsStore.Explosion.Create(
    label.LevelGroup,          // parent Transform (stejná skupina v hierarchii)
    label.transform.position,  // pozice vytvoření objektu
    map                        // mapa — null pokud objekt mapu nepotřebuje
);
```

Pokud potřebuješ předat vlastní parametry do `Init()`, použij variantu `CreateWithoutInit()` a zavolej `Init()` ručně:

```csharp
var obj = Game.Instance.PrefabsStore.Xxx.CreateWithotInit(parent, position);
obj.Init(map, extraParam);
```

Viz: `Assets/Scripts/Utils/Extensions.cs`
