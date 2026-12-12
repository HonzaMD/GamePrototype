using System.Collections.Generic;
using Assets.Scripts.Bases;
using Assets.Scripts.Map;
using UnityEngine;

namespace Assets.Scripts.Core
{
    /// <summary>
    /// Hleda objekty pod mysi. Jen dotaz: nic neoznacuje a nic si nepamatuje.
    /// </summary>
    public class MousePicker
    {
        private const float rayLength = 200f;
        private readonly RaycastHit[] hits = new RaycastHit[32];
        private readonly List<Candidate> candidates = new();
        private int layerMask;

        private struct Candidate
        {
            public Label Label;
            public int Rank;
            public float Area;

            public readonly bool IsBetterThan(in Candidate other) => Rank < other.Rank || Rank == other.Rank && Area < other.Area;
        }

        /// <summary>
        /// Naplni output killable labely s danym Ksid, od nejlepsiho. Vynechava postavu a to, co drzi.
        /// Poradi podle roviny zasazeneho kusu: rovina postavy, cizi rovina, double cell; pak mensi plocha bounding boxu.
        /// </summary>
        public void Find(Ray ray, Character3 character, Ksid filter, List<Label> output)
        {
            output.Clear();
            if (layerMask == 0)
                layerMask = LayerMask.GetMask("Default", "Catches", "SmallObjs", "MovingObjs");

            int count = Physics.RaycastNonAlloc(ray, hits, rayLength, layerMask, QueryTriggerInteraction.Ignore);
            var self = character.Placeable.KillableLabel();
            var held = character.GetHoldObject();
            if (held)
                held = held.KillableLabel();
            int myPlane = 1 << character.Placeable.CellZ;

            candidates.Clear();
            for (int i = 0; i < count; i++)
            {
                if (!Label.TryFind(hits[i].collider.transform, out var label))
                    continue;
                var killable = label.KillableLabel();
                if (!killable || killable == self || killable == held || !killable.KsidGet.IsChildOfOrEq(filter))
                    continue;

                AddCandidate(new Candidate
                {
                    Label = killable,
                    Rank = label is Placeable hitP ? PlaneRank(CellUtils.ZPlanesOf(hitP), myPlane) : 1,
                    Area = killable is Placeable kp ? kp.Size.x * kp.Size.y : float.MaxValue,
                });
            }

            foreach (var c in candidates)
                output.Add(c.Label);
            candidates.Clear();
        }

        // Zatrideni vkladanim. Label zasazeny vic collidery zustane jednou, s nejlepsim poradim.
        private void AddCandidate(in Candidate candidate)
        {
            for (int i = 0; i < candidates.Count; i++)
            {
                if (candidates[i].Label == candidate.Label)
                {
                    if (!candidate.IsBetterThan(candidates[i]))
                        return;
                    candidates.RemoveAt(i);
                    break;
                }
            }

            int pos = 0;
            while (pos < candidates.Count && !candidate.IsBetterThan(candidates[pos]))
                pos++;
            candidates.Insert(pos, candidate);
        }

        // 0 = jen moje rovina, 1 = jen cizi rovina, 2 = double cell
        private static int PlaneRank(int zPlanes, int myPlane) => zPlanes == 3 ? 2 : (zPlanes & myPlane) != 0 ? 0 : 1;
    }
}
