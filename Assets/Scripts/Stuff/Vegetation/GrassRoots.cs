using Assets.Scripts.Bases;
using Assets.Scripts.Core;
using Assets.Scripts.Map;
using Assets.Scripts.Utils;
using UnityEngine;

namespace Assets.Scripts.Stuff.Vegetation
{
    /// <summary>
    /// Rostouci trava: po umisteni se pripoji k hline v bunce pod sebou. Kdyz vazba vzniknout nemuze
    /// nebo zanikne, za CutOffDelay se trava zmeni v GrassCutOff se stejnou variantou.
    /// Vyzaduje PlaceableSibling (vola IHasAfterMapPlaced a IHasCleanup).
    /// </summary>
    public class GrassRoots : MonoBehaviour, IHasAfterMapPlaced, IHasCleanup, IHasRbJointCleanup, ISimpleTimerConsumer
    {
        private const float CutOffDelay = 0.1f;
        private const float MaxGridShift = 0.02f;
        private const float MaxGridAngle = 2f;

        public int ActiveTag { get; set; }
        private bool CutOffPlanned => (ActiveTag & 1) == 1;

        void IHasAfterMapPlaced.AfterMapPlaced(Map.Map map, Placeable placeableSibling, bool goesFromInventory)
        {
            if (!TryConnectToDirt(map))
                PlanCutOff();
        }

        private bool TryConnectToDirt(Map.Map map)
        {
            Placeable placeable = GetComponent<Placeable>();
            var below = placeable.Pivot + new Vector2(0, -Map.Map.CellSize.y * 0.5f);
            if (!IsUpright(placeable) || !IsOnCellGrid(placeable, map))
                return false;

            var dirt = FindDirt(ref map.GetCell(below), map);
            if (dirt == null)
                return false;

            var rbj = placeable.CreateRbJoint(dirt);
            rbj.SetupAny();
            rbj.EnableRbjCleanup(this);
            return true;
        }

        // Obe na mrizce a hlina v bunce pod travou = dotykaji se.
        private static bool IsOnCellGrid(Placeable p, Map.Map map) => p.IsOnCellGrid(map.mapOffset, MaxGridShift, MaxGridAngle);

        // IsOnCellGrid bere libovolny nasobek 90°, trava ale musi stat korenem dolu
        private static bool IsUpright(Placeable p) => Vector2.Angle(p.transform.up, Vector2.up) <= MaxGridAngle;

        private static Placeable FindDirt(ref Map.Cell cell, Map.Map map)
        {
            foreach (var p in cell)
            {
                if (p.Ksid.IsChildOfOrEq(Ksid.Dirt) && IsOnCellGrid(p, map))
                    return p;
            }
            return null;
        }

        // Vola se i pri vlastnim Kill (base.Cleanup odpojuje jointy pred IHasCleanup), timer pak zneplatni Cleanup.
        void IHasRbJointCleanup.RbJointCleanup(RbJoint rbj) => PlanCutOff();

        private void PlanCutOff()
        {
            if (CutOffPlanned)
                return;
            this.Plan(CutOffDelay);
        }

        void ISimpleTimerConsumer.OnTimer()
        {
            Placeable placeable = GetComponent<Placeable>();
            GrassVisual visual = GetComponentInChildren<GrassVisual>();

            var map = placeable.GetMap();
            var parent = placeable.LevelGroup;
            var t = placeable.transform;
            var pos = t.position;
            var rot = t.rotation;
            int variant = visual.CurrentVariant;

            // vazby se zahodi s timto objektem, utrzena trava vznika volna
            placeable.Kill();

            var cutOff = Game.Instance.PrefabsStore.GrassCutOff.CreateWithotInit(parent, pos);
            cutOff.transform.rotation = rot;
            cutOff.GetComponentInChildren<GrassVisual>().SetVariant(variant);
            cutOff.Init(map);
            cutOff.Rigidbody.AddTorque(0, 0, 0.1f, ForceMode.VelocityChange);
        }

        void IHasCleanup.Cleanup(bool goesToInventory)
        {
            if (CutOffPlanned)
                ActiveTag++;
        }
    }
}
