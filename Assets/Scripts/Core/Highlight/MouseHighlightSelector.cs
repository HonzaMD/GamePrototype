using Assets.Scripts.Map;
using UnityEngine;

namespace Assets.Scripts.Core.Highlight
{
    /// <summary>
    /// Vybira objekt pod mysi ke zvyrazneni. Zatim bez podminky (vse krome ovladane postavy);
    /// pozdeji Ksid filtr podle drzeneho predmetu, dosah a viditelnost.
    /// </summary>
    public class MouseHighlightSelector
    {
        private const float rayLength = 200f;
        private readonly RaycastHit[] hits = new RaycastHit[32];
        private int layerMask;

        public void GameUpdate(HighlightManager highlights)
        {
            var ic = Game.Instance.InputController;
            var character = ic.Character;
            if (!character)
                return;
            if (layerMask == 0)
                layerMask = LayerMask.GetMask("Default", "Catches", "SmallObjs", "MovingObjs");

            int count = Physics.RaycastNonAlloc(ic.GetMouseRay(), hits, rayLength, layerMask, QueryTriggerInteraction.Ignore);
            var self = character.Placeable.KillableLabel();
            int myPlane = 1 << character.Placeable.CellZ;

            // Poradi podle roviny zasazeneho kusu: moje rovina, cizi rovina, double cell; pak mensi plocha bounding boxu.
            Label best = null;
            int bestRank = int.MaxValue;
            float bestArea = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (!Label.TryFind(hits[i].collider.transform, out var label))
                    continue;
                var killable = label.KillableLabel();
                if (!killable || killable == self)
                    continue;

                int rank = label is Placeable hitP ? PlaneRank(CellUtils.ZPlanesOf(hitP), myPlane) : 1;
                float area = killable is Placeable kp ? kp.Size.x * kp.Size.y : float.MaxValue;
                if (rank > bestRank || rank == bestRank && area >= bestArea)
                    continue;
                best = killable;
                bestRank = rank;
                bestArea = area;
            }

            if (best)
                highlights.Submit(best);
        }

        // 0 = jen moje rovina, 1 = jen cizi rovina, 2 = double cell
        private static int PlaneRank(int zPlanes, int myPlane) => zPlanes == 3 ? 2 : (zPlanes & myPlane) != 0 ? 0 : 1;
    }
}
