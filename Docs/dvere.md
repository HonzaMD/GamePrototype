# Posuvné dveře (`Stuff/DoorSegment.cs`)

Dveře jsou řada `DoorSegment` (jako žebřík), propojená SP jointy a obousměrným spojovým seznamem `Prev/Next`. Vytváří je `DoorSegment.AddToMap` (nad `PlankSegment.AddToMap`).

## Struktura
- Žádný řídicí segment: každý segment drží svůj stav (`closedZ`, `progress`, `opening`). Všechny začnou pohyb ve stejném snímku, takže jsou synchronní.
- Seznam = co tvoří jedny dveře. Hledání po jointech by spojilo sousední dveře (`SpConnectionFinder` je slepí k sobě).
- Rozpad: joint mezi sousedy má `EnableRbjCleanup` na obou koncích, `RbJointCleanup` rozpojí seznam. Odtržená část pokračuje v pohybu, dokud je v SP.
- Pád SP→RB joint nezabije (`SpConnectEdgeAsRb` ho jen převede), seznam přežije.

## V levelu
- Písmenko `d` (`LevelBase.SearchDoor`). Sousedící písmenka, i diagonálně, tvoří jednu oblast, tedy jedno místo dveří. Dvoje různé dveře proto musí mít mezi sebou mezeru.
- Dveře vedou podél delšího rozměru oblasti (čtverec a jedno písmenko = svisle): podél od hrany k hraně krajních buněk, napříč středem buňky. Posunuté řady dají šikmé dveře.
- Na každé místo se postaví dvoje samostatné dveře, v rovině 0 a 0,5 (`d` vrací `Planes.Both`, `DoorPlacer` staví jedny dveře v rovině `pos.z`). Otevírají se každé zvlášť.
- Collider segmentu má hloubku 0,44, aby mezi rovinami zbyla mezera 0,06. `SpConnectionFinder` spojuje objekty do 0,05, s hloubkou 0,45 by o spojení obojích dveří rozhodovalo zaokrouhlení.

## Přestavba ze žebříku (`Stuff/Converter.cs`)
- `DirtBuilder` v ruce, kurzor na žebříku (`Ksid.Convertable`) do 1,5 m od držadla. Převede se souvislá řada segmentů se středem do 1,2 m od kurzoru. Stojí energii (`EnergyAction.Convert`) a 2 `TreeTrunk` za segment. Když materiál nestačí na celou řadu, obrys je červený a klik jen ohlásí `NotEnoughMaterial`. Delší žebřík se převádí po částech, každá část jsou samostatné dveře.
- Řada se hledá po jointech, soused navíc musí navazovat v ose (joint spojuje i žebříky vedle sebe).
- Napojení dělá `SpConnectionFinder`: `SaveJoints` před zabitím uloží pevné spoje žebříku se `SpNode`, `TryConnect` je na dveřích obnoví a přidá okolní statickou fyziku stejně jako u nového žebříku. `DeepGlue` se nehodí: lepí i volné objekty, zesiluje spoje a mohl by vynechat spoj mezi segmenty.
- Převést jde i volný žebřík. Když se dveře chytí, přejde do SP i zbytek žebříku, který na nich drží. Když ne, zůstanou na RB a nejdou otevřít.
- Lano, bomba a klouby se ze žebříku uvolní.

## Ovládání
- `IInteractive` (`Ksid.Interactive`), klik na kterýkoli segment. `CanInteract`: segment pod myší je do 1,5 m od `ArmSphere` a všechny segmenty jsou v SP (`SpNodeIndex != 0`); obrys dostanou celé dveře, popis „Otevřít“/„Zavřít“. `Interact` přepne cíl celých dveří. Viz `eventy-a-commandy.md`.
- Pohyb po Z ven z mapy: rovina 0 → −0,5, rovina 0,5 → 1. XY se nemění, SP (2D) ani `CellZ` to neovlivní.
- Kinematické RB (`AttachRigidBody(false, true)`) má segment jen během pohybu (`isMoving` = registrace `IActiveObject` + RB). Stojící dveře, i otevřené, RB nemají. Pohyb `MovePosition`, odtlačí vše; zavření proběhne vždy. Na konci pohybu se Z nastaví přímo (`SetZ`), protože RB se uvolní dřív, než by se `MovePosition` projevil.
- `Cleanup` RB neuvolňuje: `Kill` i `InventoryPush` odpojí `RbLabel` přes `DetachKilledChild` už předtím.
- Každý tick pohybu se odpojí RbJointy s RB spojením (lano, bomba). SP jointy zůstanou. `LegArm` zůstává — logika končetin pracuje jen s XY, Z je jen vizuální cíl IK.

## Mapa a písek
- Plně otevřené dveře mají `CellBlocking = Free` (`RefreshCoordinates`). Blokování se vrací hned na začátku zavírání.
- Při změně blokování `map.Move` → `LeavingCheck` s blokováním starým | novým → `FreeSand` test → `SandCombiner` na dveřích se rozpadne. (Test kolapsu bere objekty podle `CellBlocking` a porovnává jen XY, proto samotný posun v Z nestačí.)

## Pád z SP
- `Placeable.BeforeSpFall` (před `AttachRigidBody` v `SpFall`): segment okamžitě skočí na `closedZ` a uvolní kinematické RB. Dynamické RB má zamčené Z.
- Prasklina (`RemoveJoint`) přichází v dávce před `FallNode`, takže se dveře nejdřív rozdělí a zavřou se jen padající části.

## Konstanty
`OpenDistance = 0.5`, `OpenDuration = 1 s` — v kódu.

## K ověření
- Plynulý posun: `FreezePositionZ` brzdil i `MovePosition`, `RbLabel.SetKinematic` ho proto u kinematického RB uvolňuje.
- Zda se probudí spící RB ležící na dveřích, když odjedou.
- `CollisionForceToSp` na RbBase: odtlačování převádí síly do SP dveří — při velkém tlaku může prasknout uchycení.
