using Assets.Scripts.Bases;
using Assets.Scripts.Core;
using Assets.Scripts.Map;
using System.Collections.Generic;
using UnityEngine;

namespace Assets.Scripts.Utils
{
    /// <summary>
    /// Presun objektu do druhe roviny Z i se vsim, co je s nim spojene RbJointy.
    /// </summary>
    internal static class ZMoveGroup
    {
        private const int MaxSize = 19;

        /// <summary>
        /// Bud se presune cela skupina, nebo nic. Vsichni clenove musi mit aktivni RB, byt ve stejne rovine a v druhe mit misto.
        /// Kolize s ignored se netestuji. Do group (prazdny list) zapise cleny, pri neuspechu muze byt neuplna.
        /// </summary>
        public static bool TryMoveToOtherPlane(Placeable start, Map.Map map, Label ignored, List<Placeable> group)
        {
            int cellZ = start.CellZ;
            if (!TryCollect(start, cellZ, group))
                return false;

            float newZ = (1 - cellZ) * Map.Map.CellSize.z;
            foreach (var p in group)
            {
                if (!p.IsFreeAtZ(newZ, ignored, group))
                    return false;
            }

            foreach (var p in group)
            {
                Debug.Assert(Mathf.Abs(p.transform.position.z - cellZ * Map.Map.CellSize.z) < 0.01f, "Objekt nelezi presne v rovine Z", p);
                p.MoveZ(newZ, map);
            }
            return true;
        }

        private static bool TryCollect(Placeable start, int cellZ, List<Placeable> group)
        {
            group.Add(start);
            for (int i = 0; i < group.Count; i++)
            {
                var p = group[i];
                // Spojeni se statikou sem spadne taky: druhy konec je v SP, nebo ma kinematicke RB
                if (!p.HasActiveRB || p.SpNodeIndex != 0 || p.CellBlocking.IsDoubleCell() || p.CellZ != cellZ)
                    return false;

                var t = p.ParentForConnections;
                for (int f = 0; f < t.childCount; f++)
                {
                    if (!t.GetChild(f).TryGetComponent(out RbJoint rbj) || !rbj.IsConnected || group.Contains(rbj.OtherObj))
                        continue;
                    if (group.Count == MaxSize)
                        return false;
                    group.Add(rbj.OtherObj);
                }
            }
            return true;
        }
    }
}
