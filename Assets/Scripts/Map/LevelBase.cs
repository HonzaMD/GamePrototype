using Assets.Scripts.Core;
using Assets.Scripts.Stuff;
using Assets.Scripts.Utils;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Assertions;

namespace Assets.Scripts.Map
{
    abstract class LevelBase
    {
        protected abstract string[] Data { get; }
        private Vector2Int levelOffset;
        private Vector2 levelRootPos;

        public int SizeX => Data[0].Length;
        public int SizeY => Data.Length;

        private ILevelPlaceabe hotBlock;
        private ILevelPlaceabe treeTrunk;
        private ILevelPlaceabe basicDirt;
        private ILevelPlaceabe dirtElSrc;
        private readonly HashSet<Vector2Int> doorCells = new(); // pismenka dveri, ktera uz patri nejake oblasti

        private void InitPlaceableCache(PrefabsStore prefabsStore, List<Placeable> toConnect)
        {
            hotBlock = new ConnectSpPlacer(prefabsStore.HotBlock, toConnect);
            treeTrunk = new TreePlacer(prefabsStore.TreeTrunk);
            basicDirt = new ConnectSpPlacer(prefabsStore.BasicDirt, toConnect);
            dirtElSrc = new ConnectSpPlacer(prefabsStore.DirtElSrc, toConnect);
            doorCells.Clear();
        }


        public IEnumerable<(ILevelPlaceabe, Vector3)> Placeables(PrefabsStore prefabsStore, LvlBuildMode buildMode, Transform levelRoot, Vector2Int levelOffset)
        {
            this.levelOffset = levelOffset;
            levelRootPos = levelRoot.position.XY();
            Assert.IsTrue(Data.GroupBy(s => s.Length).Count() == 1);

            var delayed = new List<(ILevelPlaceabe, Vector3)>();
            var toConnect = new List<Placeable>();

            InitPlaceableCache(prefabsStore, toConnect);

            int y = Data.Length - 1;
            foreach (string str in Data)
            {
                int x = 0;
                foreach (char ch in str)
                {
                    Vector2 pos = ToWorld(x, y);

                    var p = PlaceableFromChar(ch, prefabsStore, x, y, buildMode);
                    if (p != null)
                    {
                        if (p.SecondPhase)
                            delayed.Add((p, pos));
                        else
                            yield return (p, pos);
                    }

                    x++;
                }
                y--;
            }

            foreach (var tc in toConnect)
                ConnectSpPlacer.ConnectSpNeighbors(tc);

            foreach (var d in delayed)
                yield return d;
        }

        private Vector2 ToWorld(float x, float y)
        {
            var pos = new Vector2(x + levelOffset.x, y + levelOffset.y);
            pos.Scale(Map.CellSize2d);
            return pos + levelRootPos;
        }

        private ILevelPlaceabe PlaceableFromChar(char ch, PrefabsStore prefabsStore, int x, int y, LvlBuildMode buildMode)
        {
            if (buildMode != LvlBuildMode.All && ch != 'H')
                return null;

            switch (ch)
            {
                case 'H': return prefabsStore.Block;
                case ' ': return null;
                case 'L':
                case 'R': return SearchLadder(ch, x, y, prefabsStore);
                case 'O':
                case 'P': return SearchRope(ch, x, y);
                case 'd': return SearchDoor(ch, x, y);
                case 'm': return prefabsStore.SmallMonster;
                case 'o': return prefabsStore.WallFollower;
                case 'b': return prefabsStore.BalloonMonster;
                case 'f': return prefabsStore.ButterFlyMonster;
                case 's': return prefabsStore.Stone;
                case '*': return prefabsStore.PointLight;
                case 'A': return prefabsStore.Character;
                case 'G': return prefabsStore.PoisonGas;
                case 'F': return hotBlock;
                case 'T': return treeTrunk;
                case 'D': return basicDirt;
                case 'E': return dirtElSrc;
                case '#': return prefabsStore.SandCombinerFull;
                default: throw new InvalidOperationException("Nezname pismeno");
            }
        }

        private ILevelPlaceabe SearchLadder(char ch, int x, int y, PrefabsStore prefabsStore)
        {
            if (!SearchLongItem(ch, ch == 'L', x, y, out var start, out var end))
                return null;

            return new LadderPlacer(start, end, Map.CellSize.z);
        }

        private ILevelPlaceabe SearchRope(char ch, int x, int y)
        {
            if (!SearchLongItem(ch, ch == 'O', x, y, out var start, out var end))
                return null;

            return new RopePlacer(start, end, Map.CellSize.z, start.x != end.x);
        }

        // Oblast = sousedici pismenka (i diagonalne). Dvere vedou podel jejiho delsiho rozmeru (ctverec = svisle):
        // podel od hrany k hrane krajnich bunek, napric stredem bunky.
        private ILevelPlaceabe SearchDoor(char ch, int x, int y)
        {
            var first = new Vector2Int(x, y);
            if (!doorCells.Add(first))
                return null;

            var area = new List<Vector2Int> { first };
            var min = first;
            var max = first;
            for (int i = 0; i < area.Count; i++)
            {
                min = Vector2Int.Min(min, area[i]);
                max = Vector2Int.Max(max, area[i]);

                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        var c = area[i] + new Vector2Int(dx, dy);
                        if (GetChar(c.x, c.y) == ch && doorCells.Add(c))
                            area.Add(c);
                    }
                }
            }

            int along = max.y - min.y >= max.x - min.x ? 1 : 0;
            return new DoorPlacer(
                DoorEnd(area, along, min[along], min[along]),
                DoorEnd(area, along, max[along], max[along] + 1));
        }

        // line: krajni radek (sloupec) oblasti, edge: hrana bunky, na ktere dvere konci
        private Vector2 DoorEnd(List<Vector2Int> area, int along, int line, int edge)
        {
            int across = 1 - along;
            int from = int.MaxValue;
            int to = int.MinValue;
            foreach (var c in area)
            {
                if (c[along] == line)
                {
                    from = Mathf.Min(from, c[across]);
                    to = Mathf.Max(to, c[across]);
                }
            }

            Vector2 pos = default;
            pos[along] = edge;
            pos[across] = (from + to) / 2 + 0.5f;
            return ToWorld(pos.x, pos.y);
        }

        private bool SearchLongItem(char ch, bool lowCorner, int x, int y, out Vector2 start, out Vector2 end)
        {
            int xFrom = int.MaxValue;
            int yFrom = int.MaxValue;
            if (GetNeighnbour(ch, ref x, ref y, ref xFrom, ref yFrom) == 1)
            {
                start = lowCorner ? ToWorld(xFrom, yFrom) : ToWorld(xFrom + 1, yFrom + 1);

                while (true)
                {
                    int count = GetNeighnbour(ch, ref x, ref y, ref xFrom, ref yFrom);
                    if (count == 0) 
                        break;
                    if (count > 1)
                        throw new InvalidOperationException("Ladder pismeno pismena netvori jednu linii!");
                }

                end = lowCorner ? ToWorld(x, y) : ToWorld(x + 1, y + 1);
                if (start == end)
                    throw new InvalidOperationException("Ladder pismeno je jen jedno!");

                if (start.y > end.y || (start.y == end.y && start.x < end.x))
                    return true;
            }

            start = default;
            end = default;
            return false;
        }

        private int GetNeighnbour(char ch, ref int x, ref int y, ref int xFrom, ref int yFrom)
        {
            int counter = 0;
            int x2 = 0;
            int y2 = 0;
            GetNeigbour1(ch, x - 1, y - 1, xFrom, yFrom, ref counter, ref x2, ref y2);
            GetNeigbour1(ch, x,     y - 1, xFrom, yFrom, ref counter, ref x2, ref y2);
            GetNeigbour1(ch, x + 1, y - 1, xFrom, yFrom, ref counter, ref x2, ref y2);
            GetNeigbour1(ch, x - 1, y,     xFrom, yFrom, ref counter, ref x2, ref y2);
            GetNeigbour1(ch, x + 1, y,     xFrom, yFrom, ref counter, ref x2, ref y2);
            GetNeigbour1(ch, x - 1, y + 1, xFrom, yFrom, ref counter, ref x2, ref y2);
            GetNeigbour1(ch, x,     y + 1, xFrom, yFrom, ref counter, ref x2, ref y2);
            GetNeigbour1(ch, x + 1, y + 1, xFrom, yFrom, ref counter, ref x2, ref y2);
            if (counter == 1)
            {
                xFrom = x; yFrom = y;
                x = x2; y = y2;
            }
            return counter;
        }

        private void GetNeigbour1(char ch, int x, int y, int xFrom, int yFrom, ref int counter, ref int x2, ref int y2)
        {
            if (GetChar(x, y) == ch && !(xFrom == x && yFrom == y))
            {
                counter++;
                x2 = x;
                y2 = y;
            }
        }

        private char GetChar(int x, int y) => (x < 0 || y < 0 || x >= Data[0].Length || y >= Data.Length) ? ' ' : Data[Data.Length - y - 1][x];

        private class LadderPlacer : ILevelPlaceabe
        {
            private readonly Vector2 start;
            private readonly Vector2 end;
            private readonly float z;

            public LadderPlacer(Vector2 start, Vector2 end, float z)
            {
                this.start = start;
                this.end = end;
                this.z = z;
            }

            void ILevelPlaceabe.Instantiate(Map map, Transform parent, Vector3 pos)
            {
                PlankSegment.AddToMap(map, Game.Instance.PrefabsStore.LadderSegment, parent, start.AddZ(z), end.AddZ(z));
            }
            bool ILevelPlaceabe.SecondPhase => true;
            Placeable ILevelPlaceabe.Prototype => throw new NotSupportedException();
        }

        // Dvoje samostatne dvere, v kazde rovine jedny
        private class DoorPlacer : ILevelPlaceabe
        {
            private readonly Vector2 start;
            private readonly Vector2 end;

            public DoorPlacer(Vector2 start, Vector2 end)
            {
                this.start = start;
                this.end = end;
            }

            void ILevelPlaceabe.Instantiate(Map map, Transform parent, Vector3 pos)
            {
                DoorSegment.AddToMap(map, parent, start.AddZ(0), end.AddZ(0));
                DoorSegment.AddToMap(map, parent, start.AddZ(Map.CellSize.z), end.AddZ(Map.CellSize.z));
            }
            bool ILevelPlaceabe.SecondPhase => true;
            Placeable ILevelPlaceabe.Prototype => throw new NotSupportedException();
        }

        private class RopePlacer : ILevelPlaceabe
        {
            private readonly Vector2 start;
            private readonly Vector2 end;
            private readonly float z;
            private readonly bool fixEnd;

            public RopePlacer(Vector2 start, Vector2 end, float z, bool fixEnd)
            {
                this.start = start;
                this.end = end;
                this.z = z;
                this.fixEnd = fixEnd;
            }

            void ILevelPlaceabe.Instantiate(Map map, Transform parent, Vector3 pos)
            {
                RopeSegment.AddToMap(map, parent, start.AddZ(z), end.AddZ(z), fixEnd);
            }
            bool ILevelPlaceabe.SecondPhase => true;
            Placeable ILevelPlaceabe.Prototype => throw new NotSupportedException();
        }

        private class TreePlacer : ILevelPlaceabe
        {
            private readonly TreeTrunk prototype;

            public TreePlacer(TreeTrunk prototype)
            {
                this.prototype = prototype;
            }

            public bool SecondPhase => true;

            public void Instantiate(Map map, Transform parent, Vector3 pos)
            {
                var trunk = GameObject.Instantiate(prototype, parent);
                trunk.LevelPlaceAfterInstanciate(map, pos);
                trunk.Plant(map);
            }
            Placeable ILevelPlaceabe.Prototype => prototype;
        }

        private class ConnectSpPlacer : ILevelPlaceabe
        {
            private static readonly Vector2Int[] neighborOffsets =
            {
                Vector2Int.left, Vector2Int.right, Vector2Int.up, Vector2Int.down,
            };

            private readonly Placeable prototype;
            private readonly List<Placeable> toConnect;

            public ConnectSpPlacer(Placeable prototype, List<Placeable> toConnect)
            {
                this.prototype = prototype;
                this.toConnect = toConnect;
            }

            public bool SecondPhase => false;
            Placeable ILevelPlaceabe.Prototype => prototype;

            public void Instantiate(Map map, Transform parent, Vector3 pos)
            {
                var p = GameObject.Instantiate(prototype, parent);
                p.LevelPlaceAfterInstanciate(map, pos);
                toConnect.Add(p);
            }

            public static void ConnectSpNeighbors(Placeable p)
            {
                Map map = p.GetMap();
                Vector2Int cell = map.WorldToCell(p.Center);
                var candidates = ListPool<Placeable>.Rent();
                int tag = 0;

                foreach (var off in neighborOffsets)
                    map.Get(candidates, cell + off, Ksid.SpAutoConnect, ref tag);

                foreach (var c in candidates)
                {
                    if (c != p && (p.CellBlocking & c.CellBlocking & CellFlags.AllPartCells) != 0)
                        p.CreateRbJoint(c).SetupSp();
                }

                if (p.SpNodeIndex == 0)
                    p.AttachRigidBody(true, false);

                candidates.Return();
            }
        }
    }
}
