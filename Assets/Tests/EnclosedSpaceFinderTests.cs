using Assets.Scripts.Bases;
using Assets.Scripts.Core;
using Assets.Scripts.Core.Inventory;
using Assets.Scripts.Map;
using Assets.Scripts.Stuff;
using Assets.Scripts.Utils;
using NUnit.Framework;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.UIElements;

// Hledani uzavreneho prostoru nad skutecnou Map. Mistnost ma vnitrek x 2..7, y 2..6 a kolem kamennou stenu.
public class EnclosedSpaceFinderTests
{
    private const int Plane0 = 1;
    private const int Plane1 = 2;
    private const int Both = Plane0 | Plane1;

    private const int Left = 1, Right = 8, Bottom = 1, Top = 7;
    private const int Inner = 30;       // vnitrni bunky mistnosti
    private const int DoorCells = 5;    // sloupec mezi podlahou a stropem
    private static readonly Vector2Int center = new(4, 4);

    private readonly EnclosedSpaceFinder finder = new();
    private readonly List<int> output = new();
    private readonly List<Object> toDestroy = new();
    private readonly List<Placeable> placed = new();
    private readonly Dictionary<Vector2Int, Placeable> stones = new();
    private PlaceableSettings singleCell;
    private PlaceableSettings doubleCell;
    private Map map;
    private Game previousGame;
    private UnityEngine.UIElements.Label announced;

    [SetUp]
    public void SetUp()
    {
        // Vlastni Game, at testy nesahaji na otevrenou scenu
        previousGame = Game.Instance;
        var go = new GameObject("Game");
        go.SetActive(false);
        toDestroy.Add(go);
        var game = go.AddComponent<Game>();
        game.OnAfterDeserialize();      // nastavi Instance a Ksids
        game.ConnectablePool = go.AddComponent<ConnectablesPool>();
        game.PrefabsStore = ScriptableObject.CreateInstance<PrefabsStore>();
        toDestroy.Add(game.PrefabsStore);
        var connectable = new GameObject("BaseConnectable");
        toDestroy.Add(connectable);
        game.PrefabsStore.BaseConnectable = connectable.AddComponent<BaseConnectable>();

        game.InputController = go.AddComponent<InputController>();
        game.Hud = go.AddComponent<Hud>();
        typeof(Hud).GetProperty(nameof(Hud.Announcer)).SetValue(game.Hud, CreateAnnouncer());

        singleCell = CreateSettings(false);
        doubleCell = CreateSettings(true);
        NewMap(30, 20);
    }

    [TearDown]
    public void TearDown()
    {
        ClearMap();
        foreach (var o in toDestroy)
            Object.DestroyImmediate(o);
        toDestroy.Clear();
        SetGameInstance(previousGame);
    }

    [Test]
    public void ClosedRoom()
    {
        BuildRoom();
        AssertClosed(Inner);

        foreach (int cellPos in output)
        {
            var cell = map.CellToCell(cellPos);
            Assert.IsTrue(cell.x is > Left and < Right && cell.y is > Bottom and < Top, $"Bunka mimo mistnost {cell}");
        }
    }

    [Test]
    public void DiagonalStonesAreTight()
    {
        BuildRoom();
        RemoveStone(Left, Bottom);
        AssertClosed(Inner);
    }

    [TestCase(Both)]
    [TestCase(Plane0)]
    [TestCase(Plane1)]
    public void HoleInWall(int openPlanes)
    {
        BuildRoom();
        RemoveStone(Right, 4);
        if (openPlanes != Both)
            AddStone(Right, 4, Both & ~openPlanes);
        AssertOpen();
    }

    [Test]
    public void DoorsInBothPlanes()
    {
        BuildRoom(false);
        AddDoor(Right, 0);
        AddDoor(Right, 1);
        AssertClosed(Inner + DoorCells);
    }

    [Test]
    public void OpenedDoorsAreStillWalls()
    {
        BuildRoom(false);
        AddDoor(Right, 0, opened: true);
        AddDoor(Right, 1, opened: true);
        AssertClosed(Inner + DoorCells);
    }

    [Test]
    public void DoorInSinglePlaneIsNotEnough()
    {
        BuildRoom(false);
        AddDoor(Right, 0);
        AssertOpen();
    }

    [Test]
    public void PlanesShiftedByOneCell()
    {
        BuildRoom(false);
        AddDoor(Right, 0);
        AddDoor(Right - 1, 1);
        AssertClosed(Inner + DoorCells);
    }

    [Test]
    public void PlanesShiftedByTwoCells()
    {
        BuildRoom(false);
        AddDoor(Right, 0);
        AddDoor(Right - 2, 1);
        AssertOpen();
    }

    [Test]
    public void LadderInSinglePlaneDoesNotDivide()
    {
        BuildRoom();
        AddDoor(5, 0);
        AssertClosed(Inner);
    }

    [Test]
    public void LadderInBothPlanesDivides()
    {
        BuildRoom();
        AddDoor(5, 0);
        AddDoor(5, 1);
        AssertClosed(3 * DoorCells + DoorCells);
    }

    [Test]
    public void WallInsideIsInOutput()
    {
        BuildRoom();
        AddPlaceable(4, 2, 2, Both, false);
        AssertClosed(Inner);
    }

    [Test]
    public void MovingWallIsIgnored()
    {
        BuildRoom();
        RemoveStone(Right, 4);
        var wall = AddPlaceable(Right, 4, 1, Both, false);
        var rb = wall.gameObject.AddComponent<Rigidbody>();
        AssertClosed(Inner + 1);
        rb.linearVelocity = Vector3.right;
        AssertOpen();
        rb.linearVelocity = Vector3.zero;
        AssertClosed(Inner + 1);
    }

    [TestCase(0)]
    [TestCase(1)]
    public void StartInsideLadderIsFree(int cellZ)
    {
        BuildRoom();
        AddDoor(5, 0);
        AddDoor(5, 1);
        AssertClosed(Inner, new Vector2Int(5, 4), cellZ);
    }

    [Test]
    public void StartInsideLadderNextToOpenWall()
    {
        BuildRoom(false);
        AddDoor(5, 0);
        AddDoor(5, 1);
        AssertOpen(new Vector2Int(5, 4));
    }

    [Test]
    public void StartInOuterWallOpensIt()
    {
        BuildRoom();
        AssertOpen(new Vector2Int(Right, 4));
    }

    [TestCase(0, true)]
    [TestCase(1, false)]
    public void SizeLimit(int extraWidth, bool closed)
    {
        const int height = 25;      // MaxCells musi byt jeho nasobek
        int width = EnclosedSpaceFinder.MaxCells / height + extraWidth;
        NewMap(30, 30);
        BuildFrame(1, 1, width + 2, height + 2);
        if (closed)
            AssertClosed(EnclosedSpaceFinder.MaxCells);
        else
            AssertOpen();
    }

    [Test]
    public void MapEdgeIsOpen()
    {
        NewMap(6, 6);
        AssertOpen(new Vector2Int(2, 2));
        AssertOpen(new Vector2Int(0, 0));
        AssertOpen(new Vector2Int(-1, 2));
    }

    [Test]
    public void GetObjectsInSpace()
    {
        BuildRoom();
        var inside = AddPlaceable(4, 2, 2, Both, false);    // ve dvou bunkach, vratit se ma jednou
        AddPlaceable(12, 4, 1, Both, false);
        AssertClosed(Inner);

        var found = new List<Placeable>();
        map.Get(found, output, Ksid.Door);
        CollectionAssert.AreEqual(new[] { inside }, found);
        found.Clear();
        map.Get(found, output, Ksid.Bed);
        Assert.IsEmpty(found);
    }

    [Test]
    public void FinderIsReusable()
    {
        BuildRoom();
        AssertClosed(Inner);
        RemoveStone(Right, 4);
        AssertOpen();
        AddStone(Right, 4);
        AssertClosed(Inner);
    }


    [Test]
    public void BaseConnectsBedsAndChests()
    {
        BuildRoom();
        var pylon = AddPylon(4, 4);
        var bed = AddItem(2, 2, Ksid.Bed);
        var chest = AddItem(6, 2, Ksid.Chest);
        var other = AddItem(5, 2, Ksid.Fruit);
        var outside = AddItem(12, 4, Ksid.Chest);

        RefreshBase(pylon);
        Assert.AreEqual(pylon, BaseOf(bed));
        Assert.AreEqual(pylon, BaseOf(chest));
        Assert.IsNull(BaseOf(other));
        Assert.IsNull(BaseOf(outside));

        // zustava, i kdyz prostor uz uzavreny neni
        RemoveStone(Right, 4);
        RefreshBase(pylon);
        Assert.IsFalse(pylon.IsEnclosed);
        Assert.AreEqual(pylon, BaseOf(bed));
    }

    [Test]
    public void BaseAnnouncesChange()
    {
        BuildRoom();
        var pylon = AddPylon(4, 4);
        RefreshBase(pylon);
        AssertAnnounced(null);

        RemoveStone(Right, 4);
        RefreshBase(pylon);
        AssertAnnounced(Announcements.BaseBroken);
        RefreshBase(pylon);
        AssertAnnounced(null);

        AddStone(Right, 4);
        RefreshBase(pylon);
        AssertAnnounced(Announcements.BaseRepaired);

        // uklid rozborene baze nic nehlasi
        RemoveStone(Right, 4);
        RefreshBase(pylon);
        AssertAnnounced(Announcements.BaseBroken);
        pylon.Cleanup(false);
        AssertAnnounced(null);
    }

    // Tak zakladnu stavi Converter
    [Test]
    public void BaseTakesFoundSpace()
    {
        BuildRoom();
        var first = AddPylon(4, 4);
        var taken = AddItem(2, 2, Ksid.Bed);
        RefreshBase(first);
        var bed = AddItem(3, 2, Ksid.Bed);
        var chest = AddItem(6, 2, Ksid.Chest);

        AssertClosed(Inner);
        var items = new List<Placeable>();
        Base.FindFreeItems(map, output, items);
        CollectionAssert.AreEquivalent(new[] { bed, chest }, items);

        var second = AddPylon(6, 4);
        second.InitSpace(output, items);
        Assert.AreEqual(first, BaseOf(taken));
        Assert.AreEqual(second, BaseOf(bed));
        Assert.AreEqual(second, BaseOf(chest));

        // dalsi overeni nic nezdvoji
        RefreshBase(second);
        Assert.AreEqual(1, bed.GetComponentsInChildren<BaseConnectable>().Length);
    }

    [Test]
    public void BaseDisconnectsItemOutside()
    {
        BuildRoom();
        var pylon = AddPylon(4, 4);
        var bed = AddItem(2, 2, Ksid.Bed);
        var chest = AddItem(6, 2, Ksid.Chest);
        RefreshBase(pylon);

        MoveTo(chest, 12, 4);
        RefreshBase(pylon);
        Assert.IsNull(BaseOf(chest));
        Assert.AreEqual(pylon, BaseOf(bed));

        MoveTo(chest, 6, 2);
        RefreshBase(pylon);
        Assert.AreEqual(pylon, BaseOf(chest));
    }

    [Test]
    public void BaseForgetsBrokenConnection()
    {
        BuildRoom();
        var pylon = AddPylon(4, 4);
        var beds = new[] { AddItem(2, 2, Ksid.Bed), AddItem(3, 2, Ksid.Bed), AddItem(6, 2, Ksid.Bed) };
        RefreshBase(pylon);

        beds[1].GetComponentInChildren<BaseConnectable>().Disconnect();
        Assert.IsNull(BaseOf(beds[1]));
        RefreshBase(pylon);
        foreach (var bed in beds)
            Assert.AreEqual(1, bed.GetComponentsInChildren<BaseConnectable>().Length);
    }

    [Test]
    public void SecondBaseWaitsForFirst()
    {
        BuildRoom();
        var first = AddPylon(4, 4);
        var second = AddPylon(6, 4);
        var bed = AddItem(2, 2, Ksid.Bed);
        RefreshBase(first);
        RefreshBase(second);
        Assert.AreEqual(first, BaseOf(bed));

        first.Cleanup(false);
        Assert.IsNull(BaseOf(bed));
        RefreshBase(second);
        Assert.AreEqual(second, BaseOf(bed));
    }

    [Test]
    public void PylonOutsideLosesItems()
    {
        BuildRoom();
        var pylon = AddPylon(4, 4);
        var bed = AddItem(2, 2, Ksid.Bed);
        RefreshBase(pylon);

        MoveTo(pylon.GetComponent<Placeable>(), 12, 4);
        RefreshBase(pylon);
        Assert.IsFalse(pylon.IsEnclosed);
        Assert.IsNull(BaseOf(bed));
    }


    // Ikona v HUD muze zaniklou bazi jeste chvili nabizet
    [Test]
    public void RemovedBaseCannotBeControlled()
    {
        BuildRoom();
        var pylon = AddPylon(4, 4);
        pylon.Cleanup(false);

        var ic = Game.Instance.InputController;
        ic.Control(pylon);
        Assert.IsNull(ic.Controlled);
        Assert.IsNull(ic.PrimaryBase);
    }

    private Placeable AddItem(int x, int y, Ksid ksid) => AddPlaceable(x, y, 1, Plane0, false, ksid: ksid);

    private Base AddPylon(int x, int y)
    {
        var level = new GameObject("Level");
        toDestroy.Add(level);
        // GetMap hleda LevelLabel v rodicich
        var label = level.AddComponent<LevelLabel>();
        typeof(LevelLabel).GetField("Map", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(label, map);

        var p = AddItem(x, y, Ksid.BasePylon);
        p.transform.SetParent(level.transform, true);
        var pylon = p.gameObject.AddComponent<Base>();
        pylon.OnlineModel = AddModel(p, true);
        pylon.BrokenModel = AddModel(p, false);
        pylon.AfterMapPlaced(map, p, false);
        return pylon;
    }

    private static Transform AddModel(Placeable p, bool active)
    {
        var go = new GameObject("Model");
        go.transform.SetParent(p.transform, false);
        go.SetActive(active);
        return go.transform;
    }

    private static void RefreshBase(Base pylon)
    {
        // jinak by se cekalo na interval
        typeof(Base).GetField("lastRefreshSpaceTime", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(pylon, -100f);
        pylon.GameUpdate1Sec();
    }

    private Announcer CreateAnnouncer()
    {
        var root = new VisualElement();
        root.Add(new VisualElement { name = "Top" });
        var area = new VisualElement { name = "AnnouncerArea" };
        announced = new UnityEngine.UIElements.Label { name = "AnnouncerLabel" };
        area.Add(announced);
        root.Add(area);
        return new Announcer(root);
    }

    // Zkontroluje zobrazenou zpravu a necha ji zmizet
    private void AssertAnnounced(string text)
    {
        bool visible = announced.style.display.value == DisplayStyle.Flex;
        Assert.AreEqual(text, visible ? announced.text : null);
        Game.Instance.Hud.Announcer.Update(10f);
    }

    private static Base BaseOf(Placeable p)
    {
        var connectable = p.GetComponentInChildren<BaseConnectable>();
        return connectable ? connectable.Base : null;
    }

    private void MoveTo(Placeable p, int x, int y)
    {
        map.Remove(p);
        p.transform.position = map.CellToWorld(new Vector2Int(x, y));
        map.Add(p);
    }

    private void AssertClosed(int cellCount, Vector2Int? start = null, int cellZ = 0)
    {
        Assert.IsTrue(finder.TryFind(map, start ?? center, cellZ, output), "Prostor ma byt uzavreny");
        CollectionAssert.AllItemsAreUnique(output);
        Assert.AreEqual(cellCount, output.Count);
    }

    // Pri uniku musi v output zustat predchozi stav.
    private void AssertOpen(Vector2Int? start = null)
    {
        var previous = output.ToArray();
        Assert.IsFalse(finder.TryFind(map, start ?? center, 0, output), "Prostor nema byt uzavreny");
        CollectionAssert.AreEqual(previous, output);
    }

    private void BuildRoom(bool rightWall = true)
    {
        BuildFrame(Left, Bottom, Right - Left + 1, Top - Bottom + 1);
        for (int y = Bottom + 1; y < Top && !rightWall; y++)
            RemoveStone(Right, y);
    }

    private void BuildFrame(int left, int bottom, int width, int height)
    {
        for (int x = 0; x < width; x++)
            for (int y = 0; y < height; y++)
                if (x == 0 || y == 0 || x == width - 1 || y == height - 1)
                    AddStone(left + x, bottom + y);
    }

    private void AddStone(int x, int y, int planes = Both) => stones.Add(new Vector2Int(x, y), AddPlaceable(x, y, 1, planes, true));

    private void RemoveStone(int x, int y)
    {
        stones.Remove(new Vector2Int(x, y), out var stone);
        placed.Remove(stone);
        map.Remove(stone);
    }

    // Rada segmentu od podlahy ke stropu mistnosti.
    private void AddDoor(int x, int cellZ, bool opened = false)
    {
        for (int y = Bottom + 1; y < Top; y++)
            AddPlaceable(x, y, 1, 1 << cellZ, false, opened);
    }

    // full: FullEx jako kamen, jinak tenka stena. opened: jako otevrene dvere, mimo rovinu a bez CellBlocking.
    private Placeable AddPlaceable(int x, int y, int width, int planes, bool full, bool opened = false, Ksid ksid = Ksid.Door)
    {
        var go = new GameObject($"{(full ? "Stone" : "Wall")} {x},{y}");
        toDestroy.Add(go);
        float z = planes == Plane1 ? Map.CellSize.z : 0f;
        if (opened)
            z += planes == Plane1 ? Map.CellSize.z : -Map.CellSize.z;
        var pos = map.CellToWorld(new Vector2Int(x, y));
        go.transform.position = new Vector3(pos.x, pos.y, z);

        var p = go.AddComponent<PlaceableSibling>();
        p.Settings = planes == Both ? doubleCell : singleCell;
        p.Ksid = full ? Ksid.StoneBlock : ksid;
        p.PosOffset = Vector2.zero;
        p.Size = new Vector2(width * Map.CellSize2d.x, Map.CellSize2d.y);
        var flags = opened ? SubCellFlags.Free : full ? SubCellFlags.Full : SubCellFlags.Part;
        if ((planes & Plane0) != 0)
            p.CellBlocking |= CellUtils.Combine(flags, 0);
        if ((planes & Plane1) != 0)
            p.CellBlocking |= CellUtils.Combine(flags, 1);

        map.Add(p);
        placed.Add(p);
        return p;
    }

    private PlaceableSettings CreateSettings(bool isDoubleCell)
    {
        var settings = ScriptableObject.CreateInstance<PlaceableSettings>();
        settings.IsDoubleCell = isDoubleCell;
        toDestroy.Add(settings);
        return settings;
    }

    private void NewMap(int width, int height)
    {
        ClearMap();
        map = new Map(0, 0, width, height, Game.Instance.Ksids, 0, null);
    }

    // Seznamy v bunkach jsou staticke (CellList), proto se objekty musi z mapy odebrat.
    private void ClearMap()
    {
        foreach (var p in placed)
            map.Remove(p);
        placed.Clear();
        stones.Clear();
        map?.CellSim.Dispose();
        map = null;
    }

    private static void SetGameInstance(Game game) => typeof(Game).GetProperty(nameof(Game.Instance)).SetValue(null, game);
}
