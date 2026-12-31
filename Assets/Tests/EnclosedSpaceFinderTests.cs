using Assets.Scripts.Bases;
using Assets.Scripts.Core;
using Assets.Scripts.Map;
using NUnit.Framework;
using System.Collections.Generic;
using UnityEngine;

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

    [SetUp]
    public void SetUp()
    {
        // Ksid.IsChildOfOrEq se pta Game.Instance, bez otevrene herni sceny neni
        previousGame = Game.Instance;
        if (previousGame is null || previousGame.Ksids == null)
        {
            var go = new GameObject("Game");
            go.SetActive(false);
            toDestroy.Add(go);
            var game = go.AddComponent<Game>();
            game.OnAfterDeserialize();      // nastavi Instance a Ksids
        }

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

    [TestCase(20, 20, true)]
    [TestCase(21, 20, false)]
    public void SizeLimit(int width, int height, bool closed)
    {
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
    private Placeable AddPlaceable(int x, int y, int width, int planes, bool full, bool opened = false)
    {
        var go = new GameObject($"{(full ? "Stone" : "Wall")} {x},{y}");
        toDestroy.Add(go);
        float z = planes == Plane1 ? Map.CellSize.z : 0f;
        if (opened)
            z += planes == Plane1 ? Map.CellSize.z : -Map.CellSize.z;
        var pos = map.CellToWorld(new Vector2Int(x, y));
        go.transform.position = new Vector3(pos.x, pos.y, z);

        var p = go.AddComponent<Placeable>();
        p.Settings = planes == Both ? doubleCell : singleCell;
        p.Ksid = full ? Ksid.StoneBlock : Ksid.Door;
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
