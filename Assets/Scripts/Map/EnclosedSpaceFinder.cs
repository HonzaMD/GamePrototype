using Assets.Scripts.Core;
using System.Collections.Generic;
using UnityEngine;

namespace Assets.Scripts.Map
{
    /// <summary>
    /// Hleda uzavreny prostor floodfillem v obou rovinach. Mezi rovinami se prochazi tam, kde jsou na stejnem xy
    /// obe bunky volne, hranice v jedne rovine proto smi byt oproti druhe posunuta nejvys o jednu bunku.
    /// Stena je bunka s FullEx nebo s nehybnym Ksid.BaseWall. Diagonalne sousedici steny tesni.
    /// </summary>
    public class EnclosedSpaceFinder
    {
        /// <summary>Vetsi prostor (v xy bunkach vystupu, vcetne sten BaseWall) se za uzavreny nepocita.</summary>
        public const int MaxCells = 250;

        private enum CellKind { Free, Full, Wall }

        private Map map;
        private bool leaked;
        private readonly HashSet<int> visited = new();      // cellPos << 1 | z
        private readonly Queue<int> queue = new();          // volne bunky, klic jako visited
        private readonly HashSet<int> spaceCells = new();   // sjednoceni rovin, vnitrek i steny

        /// <summary>
        /// Naplni output vnitrnimi bunkami prostoru kolem start (index viz Map.CellToCell), sjednocene pres obe roviny.
        /// Navic obsahuje bunky BaseWall (ne FullEx), ktere s vnitrnimi sousedi stranou.
        /// Vrati true, kdyz je prostor uzavreny. Pri false (unik na okraj mapy nebo prekroceni MaxCells) se output nezmeni,
        /// zustane v nem posledni platny stav. Uzavrenost proto poznas jen z navratove hodnoty.
        /// Startovni bunka je v rovine cellZ vzdy volna, i kdyz ji protina stena (treba zebrik).
        /// </summary>
        public bool TryFind(Map map, Vector2Int start, int cellZ, List<int> output)
        {
            this.map = map;
            leaked = false;

            Visit(start, cellZ, true);
            while (!leaked && queue.Count > 0)
            {
                int key = queue.Dequeue();
                int z = key & 1;
                var pos = map.CellToCell(key >> 1);
                Visit(pos, 1 - z);
                Visit(pos + Vector2Int.left, z);
                Visit(pos + Vector2Int.right, z);
                Visit(pos + Vector2Int.down, z);
                Visit(pos + Vector2Int.up, z);
            }

            if (!leaked)
            {
                output.Clear();
                foreach (int cellPos in spaceCells)
                    output.Add(cellPos);
            }

            visited.Clear();
            queue.Clear();
            spaceCells.Clear();
            this.map = null;
            return !leaked;
        }

        private void Visit(Vector2Int pos, int z, bool forceFree = false)
        {
            if (!map.CellToCell(pos, out int cellPos))
            {
                leaked = true;
                return;
            }

            int key = cellPos << 1 | z;
            if (!visited.Add(key))
                return;

            var kind = forceFree ? CellKind.Free : GetKind(pos, z);
            if (kind == CellKind.Full)
                return;
            if (kind == CellKind.Free)
                queue.Enqueue(key);
            if (spaceCells.Add(cellPos) && spaceCells.Count > MaxCells)
                leaked = true;
        }

        private CellKind GetKind(Vector2Int pos, int z)
        {
            ref var cell = ref map.GetCell(pos);
            if (cell.Blocking.HasSubFlag(SubCellFlags.FullEx, z))
                return CellKind.Full;
            foreach (var p in cell)
            {
                if (IsWall(p, z))
                    return CellKind.Wall;
            }
            return CellKind.Free;
        }

        // Podle roviny, ne podle CellBlocking: otevrene dvere maji Free, ale hranici tvori dal.
        // Jedouci dvere zustavaji v SP, proto jsou IsStatic.
        private static bool IsWall(Placeable p, int z) => p.Ksid.IsChildOfOrEq(Ksid.BaseWall)
            && (CellUtils.ZPlanesOf(p) & (1 << z)) != 0
            && (p.IsStatic || p.IsNonMoving);
    }
}
