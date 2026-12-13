using Assets.Scripts.Bases;
using Assets.Scripts.Utils;
using System.Collections.Generic;
using UnityEngine;

namespace Assets.Scripts.Core.Inventory
{
    /// <summary>
    /// Ukladani veci s Ksid.SpecialInvPickup: cela spojena skupina se pred ulozenim rozebere a prevede na pocet kusu prototypu.
    /// </summary>
    internal static class SpecialInventoryPickup
    {
        private const int MaxTrunks = 4;

        /// <summary>
        /// Skupina nesmi drzet na statice. Kusy, ktere po rozpojeni drzi jeste neco jineho, zustanou volne ve svete.
        /// False, kdyz se neulozilo nic.
        /// </summary>
        public static bool TryStore(Label label, Inventory inventory)
        {
            var group = ListPool<Placeable>.Rent();
            bool stored = RbJointGroup.TryCollect(label.PlaceableC, group) && TryStoreGroup(label.KsidGet, group, inventory);
            group.Return();
            return stored;
        }

        private static bool TryStoreGroup(Ksid ksid, List<Placeable> group, Inventory inventory)
        {
            switch (ksid)
            {
                case Ksid.TreeTrunk: return TryStoreTrunks(group, inventory);
                case Ksid.Rope: return TryStoreRopes(group, inventory);
                default:
                    Debug.LogError($"SpecialInventoryPickup neumi {ksid}");
                    return false;
            }
        }

        // Tlusta vetev se ulozi jako vic nejtencich, podle hmotnosti.
        private static bool TryStoreTrunks(List<Placeable> group, Inventory inventory)
        {
            KeepOnly(group, Ksid.TreeTrunk);
            if (group.Count > MaxTrunks)
                return false;

            SplitToStorable(group, inventory);
            if (group.Count == 0)
                return false;

            float mass = 0;
            foreach (var p in group)
                mass += p.GetMass();

            var prototype = Game.Instance.PrefabsStore.TreeTrunk;
            // 0.001: cely podil nesmi kvuli zaokrouhleni spadnout o kus niz
            int count = Mathf.FloorToInt(mass / prototype.GetMass() + 0.001f);
            Store(group, prototype, count, inventory);
            return true;
        }

        private static bool TryStoreRopes(List<Placeable> group, Inventory inventory)
        {
            KeepOnly(group, Ksid.Rope);
            SplitToStorable(group, inventory);
            if (group.Count == 0)
                return false;

            Store(group, Game.Instance.PrefabsStore.RopeSegment, group.Count, inventory);
            return true;
        }

        private static void KeepOnly(List<Placeable> group, Ksid ksid)
        {
            for (int i = group.Count - 1; i >= 0; i--)
            {
                if (!group[i].Ksid.IsChildOfOrEq(ksid))
                    group.RemoveAt(i);
            }
        }

        private static void SplitToStorable(List<Placeable> group, Inventory inventory)
        {
            RbJointGroup.DisconnectInside(group);
            for (int i = group.Count - 1; i >= 0; i--)
            {
                if (!group[i].CanBeInInventory(inventory))
                    group.RemoveAt(i);
            }
        }

        private static void Store(List<Placeable> group, Label prototype, int count, Inventory inventory)
        {
            foreach (var p in group)
                p.Kill();
            inventory.StoreProto(prototype, count);
        }
    }
}
