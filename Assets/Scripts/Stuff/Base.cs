using Assets.Scripts.Bases;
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
        public string Name;

        private readonly List<CharacterRec> characters = new();
        private readonly List<BedRec> beds = new();
        private readonly List<ChestRec> chests = new();

        private struct CharacterRec
        {
            public Character3 Character;
            public Character3 ChPlaceable;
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
        }

        public void GameUpdate1Sec()
        {
        }

        public void AfterMapPlaced(Map.Map map, Placeable placeableSibling, bool goesFromInventory)
        {
            Game.Instance.ActivateObject(this);
        }
    }
}
