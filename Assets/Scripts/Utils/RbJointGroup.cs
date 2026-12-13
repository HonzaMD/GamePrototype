using Assets.Scripts.Bases;
using System.Collections.Generic;

namespace Assets.Scripts.Utils
{
    /// <summary>
    /// Skupina objektu spojenych RbJointy.
    /// </summary>
    internal static class RbJointGroup
    {
        private const int MaxSize = 20;

        /// <summary>
        /// Zapise do group (prazdny list) start a vse, co je s nim spojene. False, kdyz je skupina vetsi nez MaxSize,
        /// nebo neni cela v aktivni RB fyzice (drzi na statice) - group je pak neuplna.
        /// </summary>
        public static bool TryCollect(Placeable start, List<Placeable> group)
        {
            group.Add(start);
            for (int i = 0; i < group.Count; i++)
            {
                var p = group[i];
                // Spojeni se statikou sem spadne taky: druhy konec je v SP, nebo ma kinematicke RB
                if (!p.HasActiveRB || p.SpNodeIndex != 0)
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

        /// <summary>
        /// Rozpoji objekty group navzajem. Spoje s cimkoli mimo group necha.
        /// </summary>
        public static void DisconnectInside(List<Placeable> group)
        {
            var rbjs = ListPool<RbJoint>.Rent();
            foreach (var p in group)
            {
                p.ParentForConnections.GetComponentsInLevel1Children(rbjs);
                foreach (var rbj in rbjs)
                {
                    if (group.Contains(rbj.OtherObj))
                        rbj.Disconnect();
                }
                rbjs.Clear();
            }
            rbjs.Return();
        }
    }
}
