using Assets.Scripts.Bases;
using Assets.Scripts.Core.Inventory;
using Assets.Scripts.Utils;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Assets.Scripts.Stuff
{
    [RequireComponent(typeof(PlaceableSibling), typeof(IHasInventory))]
    public class InventorySearcher : MonoBehaviour, IHasAfterMapPlaced, IHasCleanup, IActiveObject1Sec
    {
        private Map.Map map;
        private IHasInventory hasInventory;
        private Placeable placeableSibling;

        private static readonly Vector2 mainStart = new Vector2(-1f, -1f);
        private static readonly Vector2 mainSize = mainStart * -2;
        private static readonly Vector2 secondaryStart = new Vector2(-7f, -7f);
        private static readonly Vector2 secondarySize = secondaryStart * -2;
        private static readonly float maximumSqrDistance = secondaryStart.x * secondaryStart.x;
        private static readonly Inventory[] linkArrNew = new Inventory[3];
        private static readonly Inventory[] linkArrOld = new Inventory[3];

        private void Awake()
        {
            hasInventory = GetComponent<IHasInventory>();
        }

        public void GameUpdate1Sec()
        {
            int tag = map.GetNextTag();
            var list = ListPool<Placeable>.Rent();
            var center = placeableSibling.Center;
            map.Get(list, center + mainStart, mainSize, Core.Ksid.HasInventory, tag);
            map.Secondary(SecondaryMap.Beasts).Get(list, center + secondaryStart, secondarySize, Core.Ksid.HasInventory, tag);
            map.Secondary(SecondaryMap.Navigation).Get(list, center + secondaryStart, secondarySize, Core.Ksid.HasInventory, tag);

            SortThem(list, center);
            list.Return();
        }

        private void SortThem(List<Placeable> list, Vector2 center)
        {
            string baseName = FindBase(list, center);

            float dist1 = float.MaxValue, dist2 = float.MaxValue;
            foreach (var candidate in list)
            {
                // Primarni truhla baze muze byt v dosahu i sama: bereme ji jen jednou, jako bazi
                if (!TryGetInventory(candidate, center, out var owner, out float dist) || owner.BaseName != null || owner.Inventory == linkArrNew[0])
                    continue;
                if (dist < dist1)
                {
                    (linkArrNew[2], dist2) = (linkArrNew[1], dist1);
                    (linkArrNew[1], dist1) = (owner.Inventory, dist);
                }
                else if (dist < dist2)
                {
                    (linkArrNew[2], dist2) = (owner.Inventory, dist);
                }
            }

            hasInventory.Inventory.TryUpdateLinks(linkArrNew, linkArrOld, baseName);
            linkArrNew.AsSpan().Clear();
            linkArrOld.AsSpan().Clear();
        }

        // Nejblizsi bazi zapise do linkArrNew[0] a vrati jeji jmeno.
        private string FindBase(List<Placeable> list, Vector2 center)
        {
            string baseName = null;
            float bestDist = float.MaxValue;
            foreach (var candidate in list)
            {
                if (TryGetInventory(candidate, center, out var owner, out float dist) && owner.BaseName != null && dist < bestDist)
                {
                    bestDist = dist;
                    baseName = owner.BaseName;
                    linkArrNew[0] = owner.Inventory;
                }
            }
            return baseName;
        }

        private bool TryGetInventory(Placeable candidate, Vector2 center, out IHasInventory owner, out float dist)
        {
            owner = null;
            dist = (candidate.Center - center).sqrMagnitude;
            if (candidate == placeableSibling || dist > maximumSqrDistance)
                return false;
            owner = candidate.GetComponent<IHasInventory>();
            return owner.Inventory;     // baze bez truhly zadny nema
        }

        void IHasAfterMapPlaced.AfterMapPlaced(Map.Map map, Placeable placeableSibling, bool goesFromInventory)
        {
            this.map = map;
            this.placeableSibling = placeableSibling;
            Game.Instance.ActivateObject(this);
        }

        public void Cleanup(bool goesToInventory)
        {
            Game.Instance.DeactivateObject(this);
        }
    }
}
