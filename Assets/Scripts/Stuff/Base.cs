using Assets.Scripts.Bases;
using Assets.Scripts.Map;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Assets.Scripts.Stuff
{
    [RequireComponent(typeof(PlaceableSibling))]
    public class Base : MonoBehaviour, IHasCleanup, IActiveObject1Sec, IHasAfterMapPlaced
    {
        private const int refreshSpaceInterval = 6;
        public string Name;

        private static readonly EnclosedSpaceFinder spaceFinder = new();

        private Placeable placeable;
        private readonly List<int> spaceCells = new();      // posledni uzavreny prostor, zustava i kdyz uz IsEnclosed neplati
        private float lastRefreshSpaceTime;

        /// <summary>Stoji pylon v uzavrenem prostoru? Overuje se jednou za 8 sekund.</summary>
        public bool IsEnclosed { get; private set; }

        private readonly List<CharacterRec> characters = new();
        private readonly List<BedRec> beds = new();
        private readonly List<ChestRec> chests = new();

        private struct CharacterRec
        {
            public Character3 Character;
            public Placeable ChPlaceable;
            public BaseConnectable Connectable;
            public Placeable Bed;
        }

        private struct BedRec
        {
            public Placeable Bed;
            public BaseConnectable Connectable;
            public Character3 Character;
        }

        private struct ChestRec
        {
            public IHasInventory Inventory;
            public Placeable InvPlaceable;
            public BaseConnectable Connectable;
        }


        internal void Disconnect(BaseConnectable baseConnectable)
        {
        }

        public void Cleanup(bool goesToInventory)
        {
            Game.Instance.DeactivateObject(this);
            spaceCells.Clear();
            IsEnclosed = false;
        }

        public void GameUpdate1Sec()
        {
            RefreshSpace();
        }

        private void RefreshSpace()
        {
            if (lastRefreshSpaceTime + refreshSpaceInterval < Time.time)
            {
                lastRefreshSpaceTime = Time.time;
                var map = placeable.GetMap();
                IsEnclosed = spaceFinder.TryFind(map, map.WorldToCell(placeable.Center), placeable.CellZ, spaceCells);
            }
        }

        private void OnDrawGizmosSelected()
        {
            if (!IsEnclosed)
                return;
            var map = placeable.GetMap();
            Gizmos.color = new Color(0.3f, 1f, 0.35f, 0.3f);
            foreach (int cellPos in spaceCells)
            {
                var center = map.CellToWorld(map.CellToCell(cellPos)) + Map.Map.CellSize2d * 0.5f;
                Gizmos.DrawCube(new Vector3(center.x, center.y, 0.25f), Map.Map.CellSize * 0.9f);
            }
        }

        public void AfterMapPlaced(Map.Map map, Placeable placeableSibling, bool goesFromInventory)
        {
            placeable = placeableSibling;
            Game.Instance.ActivateObject(this);
        }
    }
}
