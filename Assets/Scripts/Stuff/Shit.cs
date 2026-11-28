using Assets.Scripts.Bases;
using Assets.Scripts.Map.CellSims;
using Assets.Scripts.Utils;
using UnityEngine;

namespace Assets.Scripts.Stuff
{
    /// <summary>
    /// Lepi stejne jako StickyBomb, aktivuje se sama chvili po umisteni na mapu.
    /// Kazdou sekundu preda 1 element do hliny ve sve bunce nebo v bunkach veci, na kterych drzi.
    /// Vycerpana zmizi (obcas zbyde Gravel), nevycerpana do StoneDelay zkamenati.
    /// </summary>
    public class Shit : StickyRingBase, IHasAfterMapPlaced, ISimpleTimerConsumer, IActiveObject1Sec
    {
        private const float ActivationDelay = 0.7f;
        private const float StoneDelay = 4 * 60f;
        private const int ElementSupply = 25;
        private const float GravelChance = 0.1f;

        private int activeTag;
        private bool isActive;
        private int elements = ElementSupply;
        private float lastTickTime;

        int ISimpleTimerConsumer.ActiveTag { get => activeTag; set => activeTag = value; }

        protected override bool IsSticky => isActive;

        void IHasAfterMapPlaced.AfterMapPlaced(Map.Map map, Placeable placeableSibling, bool goesFromInventory)
        {
            this.Plan(ActivationDelay);
            lastTickTime = Time.time;
            Game.Instance.ActivateObject(this);
        }

        void ISimpleTimerConsumer.OnTimer()
        {
            if (!isActive)
            {
                isActive = true;
                this.Plan(StoneDelay);
            }
            else
            {
                ReplaceBy(Game.Instance.PrefabsStore.GoldenGravel);
            }
        }

        public void GameUpdate1Sec()
        {
            // 1s update je jen priblizny
            if (Time.time - lastTickTime < 1f)
                return;
            lastTickTime = Time.time;

            var map = myObj.GetMap();
            Vector2 myCenter = myObj.Center;
            Vector2Int myCell = map.WorldToCell(myCenter);
            if (!TryAddElement(map, myCell))
            {
                bool attached = false;
                foreach (var j in joints)
                {
                    if (j && j.IsConnected)
                    {
                        attached = true;
                        if (TryAddElement(map, OtherCell(map, myCenter, myCell, j.OtherObj.Center)))
                            break;
                    }
                }
                if (!attached)
                    TryAddElement(map, myCell + Vector2Int.down);
            }

            if (elements <= 0)
            {
                if (Random.value < GravelChance)
                    ReplaceBy(Game.Instance.PrefabsStore.Gravel);
                else
                    myObj.Kill();
            }
        }

        // Bunka pripojene veci. Pada-li do me bunky, zkusi o 0.5m dal ve smeru k ni.
        // Vrati myCell (= uz zkousena), kdyz smer nejde urcit nebo krok bunku neopusti.
        private static Vector2Int OtherCell(Map.Map map, Vector2 myCenter, Vector2Int myCell, Vector2 otherCenter)
        {
            var cell = map.WorldToCell(otherCenter);
            if (cell != myCell)
                return cell;
            var dir = otherCenter - myCenter;
            if (dir.sqrMagnitude < 0.0001f)
                return myCell;
            return map.WorldToCell(otherCenter + dir.normalized * 0.5f);
        }

        private bool TryAddElement(Map.Map map, Vector2Int cell)
        {
            if ((map.CellSim.GetMaterial(cell) & CellSimWorld.DirtMask) == 0)
                return false;
            map.CellSim.AddElement(cell, 1);
            elements--;
            return true;
        }

        private void ReplaceBy(Placeable prototype)
        {
            var map = myObj.GetMap();
            var parent = myObj.LevelGroup;
            var pos = myObj.transform.position;
            myObj.Kill();
            prototype.Create(parent, pos, map);
        }

        protected override void OnCleanup(bool goesToInventory)
        {
            activeTag++; // zrusi naplanovanou aktivaci / zkamenani
            isActive = false;
            Game.Instance.DeactivateObject(this);
            elements = ElementSupply;
        }
    }
}
