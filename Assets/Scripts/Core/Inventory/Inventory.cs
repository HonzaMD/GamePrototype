using Assets.Scripts.Bases;
using Assets.Scripts.Map;
using Assets.Scripts.Utils;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Assets.Scripts.Core.Inventory
{
    public class Inventory : Label
    {
        public struct Slot
        {
            public Label Key;
            public int Count;
            public float Mass;
            public int DesiredCount;
            public bool IsActivated;
            public bool IsLiveObj;
            public int Index;
            public readonly int CountInside => IsActivated ? Count - 1 : Count;
            public readonly Label LiveObj => CountInside > 0 && IsLiveObj ? Key : null;
        }

        public InventoryType Type { get; private set; }
        public string Name { get; private set; }
        public Sprite Icon { get; private set; }

        private const float BalancePeriod = 4f;     // periodicky BalanceAll z TryUpdateLinks nejdriv po teto dobe od posledniho

        private readonly Slot[] quickAccess = new Slot[10];
        private readonly SpanList<Slot> slots = new();
        private readonly List<Inventory> links = new();         // [0] jsem ja sam. Meni se jen pres SetLinks, UpdateLinks, ClearLinks a Unlink
        private string linkedBaseName;                          // jmeno baze, jejiz sklad je links[1]. Null = links[1] neni baze
        private readonly List<Inventory> linkedFrom = new();    // opacny smer: kdo ma me v links
        private readonly SpanList<Slot> dropQueue = new(8);     // k zahozeni do sveta, [0] jde prvni; hmotnost je v mass, dokud nevypadne
        private readonly Dictionary<Label, int> keyToSlot = new();
        private float mass;
        private float lastBalanceTime;
        private Slot dummySlot;
        private Label activeObj;
        private int activeSlot;
        private bool isAlive;

        private InventoryVisualizer visualizer;
        private int visualizerRow;
        private Hud quickSlotsHud;

        public float Mass => mass;
        public Label ActiveObj => activeObj;
        public Connectable ActiveObjHandle;
        public Label LastKey { get; private set; }

        public override Placeable PlaceableC => throw new NotSupportedException();
        public override Label Prototype => Game.Instance.PrefabsStore.Inventory;
        public override Ksid KsidGet => Ksid.Unknown;
        public override bool IsAlive => isAlive;

        public List<Inventory> Links => links;

        /// <summary>Jmeno baze, ke ktere odkaz vede, null = obycejny inventar.</summary>
        internal string GetLinkBaseName(int index) => index == 1 ? linkedBaseName : null;

        private void Awake()
        {
            ActiveObjHandle.Init(Disconnect);
        }

        private Transform Disconnect()
        {
            if (ActiveObj)
                RemoveObjActive();
            return transform;
        }

        public Inventory()
        {
            ResetQuickAccess();
        }

        // Prazdny quick slot musi znat svuj Index, podle nej se kresli v HUD.
        private void ResetQuickAccess()
        {
            for (int f = 0; f < quickAccess.Length; f++)
            {
                quickAccess[f] = new() { Index = f - quickAccess.Length };
            }
        }

        public override void Init(Map.Map map)
        {
            isAlive = true;
            links.Add(this);
        }

        public void SetupIdentity(string name, InventoryType type, Sprite icon)
        {
            Name = name;
            Type = type;
            Icon = icon;
        }

        public void Clear()
        {
            Unlink();
            ClearLinks();

            RemoveObjActive();
            ClearSlots(dropQueue.AsSpan());
            dropQueue.Clear();
            ClearSlots(quickAccess.AsSpan());
            ResetQuickAccess();
            ClearSlots(slots.AsSpan());
            slots.Clear();

            keyToSlot.Clear();
            mass = 0f;
            activeObj = null;
            activeSlot = 0;
            isAlive = false;
        }

        private void ClearSlots(Span<Slot> slots)
        {
            for (int f = 0; f < slots.Length; f++)
            {
                var obj = slots[f].LiveObj;
                if (obj != null && obj != activeObj)
                {
                    obj.Kill();
                }
            }
        }

        // Sebrani veci ze sveta. False, kdyz ulozit nejde - vec zustane ve svete.
        public bool TryPickUp(Label obj)
        {
            if (!obj.IsAlive)
                return false;   // ruka pousti vec, ktera prave umira
            if (obj.KsidGet.IsChildOf(Ksid.SpecialInvPickup))
                return SpecialInventoryPickup.TryStore(obj, this);
            if (!obj.CanBeInInventory(this))
                return false;
            Store(obj);
            return true;
        }

        public void Store(Label obj)
        {
            if (obj.KsidGet.IsChildOf(Ksid.InventoryAsObj))
            {
                obj.InventoryPush(this);
                StoreProto(obj, 1, true);
            }
            else
            {
                var key = obj.Prototype;
                obj.Kill();
                StoreProto(key, 1, false);
            }
        }

        internal void StoreAsActive(Label obj)
        {
            if (activeObj != null)
                throw new InvalidOperationException("Nemuzu aktivovat, kdyz je neco jineho aktivni");
            if (obj.KsidGet.IsChildOf(Ksid.InventoryAsObj))
            {
                activeSlot = StoreProto2(obj, 1);
            }
            else
            {
                var prototype = obj.Prototype;
                activeSlot = StoreProto2(prototype, 1);
            }

            ActivateObj(obj, activeSlot);
        }

        private void ActivateObj(Label obj, int slotNum)
        {
            activeSlot = slotNum;
            activeObj = obj;
            ref var slot = ref GetSlot(slotNum);
            LastKey = slot.Key;
            mass -= slot.Mass;
            slot.IsActivated = true;
            ActiveObjHandle.ConnectTo(obj, ConnectableType.OwnedByInventory);
            HudUpdate(ref slot);
        }

        private void DeactivateObj(ref Slot slot)
        {
            slot.IsActivated = false;
            mass += slot.Mass;
            activeSlot = 0;
            activeObj = null;
            ActiveObjHandle.Disconnect();
            HudUpdate(ref slot);
        }


        public void StoreProto(Label key, int count = 1, bool isLiveObj = false)
        {
            foreach (var inv in links)
            {
                if (count == 0)
                    return;
                int storeHere = inv.DesiredCount(key, ref count);
                if (storeHere > 0)
                    inv.StoreProto2(key, storeHere);
            }

            if (count > 0)
            {
                var target = !isLiveObj && linkedBaseName != null ? links[1] : this;
                target.StoreProto2(key, count);
            }
        }

        public void SetQuickSlot(int newSlot, Label key)
        {
            if (key == null || newSlot >= 0)
                return;

            SetQuickSlot(newSlot, FindOrCreateSlot(key).Index);
        }

        private void SetQuickSlot(int newSlot, int oldSlot)
        {
            if (newSlot == oldSlot)
            {
                newSlot = AddSlot().Index; // zrusi quick slot
            }

            ref var sN = ref GetSlot(newSlot);
            ref var sO = ref GetSlot(oldSlot);
            (sN, sO) = (sO, sN);
            FixIndex(ref sN, newSlot);
            FixIndex(ref sO, oldSlot);
            TryFreeSlot(ref sN);
            TryFreeSlot(ref sO);
            HudUpdate(ref sN);
            QuickSlotsUpdate(ref sO);
        }


        public Label ActivateObj(int slotNum, Transform parent, Vector3 pos, Map.Map map)
        {
            if (slotNum == activeSlot && activeObj != null)
                return activeObj;
            if (activeObj != null)
                throw new InvalidOperationException("Nemuzu aktivovat, kdyz je neco jineho aktivni");
            ref var slot = ref GetSlot(slotNum);
            if (slot.Count == 0 && slot.Key != null)
                TryRefill(ref slot, Math.Max(slot.DesiredCount, 1), links);
            if (slot.Count == 0)
                return null;
            Label newActiveObj;
            if (!slot.IsLiveObj)
            {
                newActiveObj = slot.Key.Create(parent, pos, map);
            }
            else
            {
                slot.Key.InventoryPop(parent, pos, map);
                newActiveObj = slot.Key;
            }

            ActivateObj(newActiveObj, slotNum);
            return activeObj;
        }

        public void ReturnActiveObj()
        {
            if (activeObj != null)
            {
                if (activeObj.CanBeInInventory(this))
                {
                    ReturnObj(activeObj);
                }
                else
                {
                    RemoveObjActive();
                }
            }
        }

        private void ReturnObj(Label obj)
        {
            Debug.Assert(activeObj == obj, "Cekam ze inventoryObj == label");
            ref var slot = ref GetSlot(activeSlot);
            if (slot.IsLiveObj)
                slot.Mass = obj.GetMass();
            DeactivateObj(ref slot);
            if (!slot.IsLiveObj)
            {
                obj.Kill();
            }
            else
            {               
                obj.InventoryPush(this);
            }
        }

        internal void RemoveObjActive()
        {
            if (activeObj != null)
                RemoveObj(activeSlot, 1);
        }

        // pokud nejsou objekty aktivovani, tak budou killnuty
        public void RemoveObj(int slotNum, int count)
        {
            ref var slot = ref GetSlot(slotNum);
            count = Math.Min(slot.Count, count);
            if (count == 0)
                return;
            if (slotNum == activeSlot && activeObj != null)
            {
                DeactivateObj(ref slot);
            }
            else if (slot.IsLiveObj)
            {
                slot.Key.Kill();
            }
            slot.Count -= count;
            mass -= slot.Mass * count;
            TryFreeAndNotify(ref slot);
        }

        public void Balance(Label key)
        {
            foreach (var inv in links)
            {
                inv.TryRefill(key, links);
            }
        }

        private void TryRefill(Label key, List<Inventory> links)
        {
            ref var slot = ref FindSlot(key);
            if (slot.Key == key)
                TryRefill(ref slot, slot.DesiredCount, links);
        }

        private void TryRefill(ref Slot slot, int desiredCount, List<Inventory> links)
        {
            int toFill = desiredCount - slot.Count;
            int removed = 0;
            foreach (var link in links)
            {
                if (toFill <= 0)
                    break;
                if (link != this)
                    removed += link.RemoveUnneeded(slot.Key, ref toFill);
            }
            MoveItems(ref slot, removed);
        }

        private int RemoveUnneeded(Label key, ref int requestedCount)
        {
            ref var slot = ref FindSlot(key);
            if (slot.Key == null)
                return 0;
            int count = Math.Min(slot.CountInside - slot.DesiredCount, requestedCount);
            if (count <= 0)
                return 0;
            MoveItems(ref slot, -count);
            requestedCount -= count;
            return count;
        }

        private void MoveItems(ref Slot slot, int count)
        {
            if (count == 0)
                return;
            slot.Count += count;
            mass += slot.Mass * count;
            TryFreeAndNotify(ref slot);
        }

        private void TryFreeAndNotify(ref Slot slot)
        {
            if (TryFreeSlot(ref slot))
            {
                QuickSlotsUpdate(ref slot);
            }
            else
            {
                HudUpdate(ref slot);
            }
        }

        private bool TryFreeSlot(ref Slot slot)
        {
            if (slot.DesiredCount > 0 || slot.Count > 0)
                return false;
            if (slot.IsActivated)
                throw new InvalidOperationException("Divnost, necekal jsem ze bude aktivovanej");
            if (slot.Index < 0)
            {
                return false;
            }
            else
            {
                var oldKey = slot.Key;
                if (oldKey != null)
                    keyToSlot.Remove(oldKey);
                int index = slot.Index;
                slots.RemoveAt(index);
                FixIndex(ref slot, index);

                if (oldKey != null && visualizer != null)
                    visualizer.HideItem(oldKey, visualizerRow);
                return true;
            }
        }

        private void FixIndex(ref Slot slot, int index)
        {
            slot.Index = index;
            if (slot.Key != null && keyToSlot.ContainsKey(slot.Key))
            {
                keyToSlot[slot.Key] = index;
            }
            if (slot.IsActivated)
            {
                activeSlot = index;
            }
        }


        private int StoreProto2(Label key, int count)
        {
            ref var slot = ref FindOrCreateSlot(key);
            if (slot.IsLiveObj)
            {
                slot.Mass = key.GetMass();
            }
            MoveItems(ref slot, count);
            return slot.Index;
        }

        private ref Slot AddSlot()
        {
            slots.Add(new() { Index = slots.Count });
            return ref slots[^1];
        }

        private int DesiredCount(Label key, ref int toStore)
        {
            ref var slot = ref FindSlot(key);
            int storeHere = Math.Min(Math.Max(0, slot.DesiredCount - slot.Count), toStore);
            toStore -= storeHere;
            return storeHere;
        }

        public ref Slot FindSlot(Label key)
        {
            if (key != null && keyToSlot.TryGetValue(key, out var slot))
            {
                return ref GetSlot(slot);
            }
            else
            {
                return ref dummySlot;
            }
        }

        public ref Slot FindOrCreateSlot(Label key)
        {
            if (keyToSlot.TryGetValue(key, out var index))
                return ref GetSlot(index);

            ref var slot = ref AddSlot();
            slot.Key = key;
            slot.Mass = key.GetMass();
            slot.IsLiveObj = key.KsidGet.IsChildOf(Ksid.InventoryAsObj);
            keyToSlot.Add(key, slot.Index);
            return ref slot;
        }

        // DesiredCount se zapisuje jen tudy: prazdny slot se uvolni a HUD se obnovi. Kusy nepresouva, to dela Balance.
        internal void SetDesiredCount(Label key, int count)
        {
            if (count == 0 && !keyToSlot.ContainsKey(key))
                return;
            ref var slot = ref FindOrCreateSlot(key);
            slot.DesiredCount = count;
            TryFreeAndNotify(ref slot);
        }

        // Kolik kusu daneho typu je k dispozici napric linkovanymi inventari.
        // Z vlastniho inventare bereme az do nuly, z linku jen prebytek nad jejich DesiredCount
        // (stejna semantika jako RemoveUnneeded pri auto-doplnovani).
        public int CountConsumable(Label key)
        {
            int sum = 0;
            foreach (var inv in links)
            {
                ref var slot = ref inv.FindSlot(key);
                if (slot.Key == key)
                    sum += inv == this ? slot.CountInside : Math.Max(0, slot.CountInside - slot.DesiredCount);
            }
            return sum;
        }

        // Odebere count kusu napric linky. Z vlastniho inventare az do nuly (resi se prvni),
        // z ostatnich linku jen prebytek nad jejich DesiredCount.
        // Vrati false a nic neodebere, pokud neni dost.
        public bool TryConsume(Label key, int count)
        {
            if (CountConsumable(key) < count)
                return false;
            foreach (var inv in links)
            {
                if (count <= 0)
                    break;
                ref var slot = ref inv.FindSlot(key);
                if (slot.Key != key)
                    continue;
                int available = inv == this ? slot.CountInside : Math.Max(0, slot.CountInside - slot.DesiredCount);
                int take = Math.Min(available, count);
                if (take > 0)
                {
                    Debug.Assert(!slot.IsLiveObj, "Zivy objekt neumim spotrebovat, musel by se zabit");
                    inv.MoveItems(ref slot, -take);     // ne RemoveObj - ten by vzal i aktivni kus z ruky
                    count -= take;
                }
            }
            return true;
        }

        /// <summary>Najde napric linky prvni jidlo, ktere consumer umi snist a ktere jde odebrat pres TryConsume.</summary>
        public bool TryFindFood(Ksid consumer, out Label key, out FoodValue food)
        {
            foreach (var inv in links)
            {
                if (TryFindFood(inv.quickAccess.AsSpan(), consumer, out key, out food) || TryFindFood(inv.slots.AsSpan(), consumer, out key, out food))
                    return true;
            }
            key = null;
            food = default;
            return false;
        }

        private bool TryFindFood(Span<Slot> slots, Ksid consumer, out Label key, out FoodValue food)
        {
            foreach (ref var slot in slots)
            {
                if (slot.Key != null && !slot.IsLiveObj && slot.Key.KsidGet.IsChildOfOrEq(Ksid.Food)
                    && Game.Instance.FoodTable.TryGet(slot.Key.KsidGet, consumer, out food) && CountConsumable(slot.Key) > 0)
                {
                    key = slot.Key;
                    return true;
                }
            }
            key = null;
            food = default;
            return false;
        }

        // Kolik kusu (jen v tomhle inventari, bez linku) ma Ksid potomkem ksid. Pocita i aktivni kus.
        public int CountKsid(Ksid ksid) => CountKsid(quickAccess.AsSpan(), ksid) + CountKsid(slots.AsSpan(), ksid);

        private static int CountKsid(Span<Slot> slots, Ksid ksid)
        {
            int sum = 0;
            foreach (ref var slot in slots)
            {
                if (slot.Key != null && slot.Key.KsidGet.IsChildOfOrEq(ksid))
                    sum += slot.Count;
            }
            return sum;
        }

        // Prvni slot (jen v tomhle inventari, bez linku), ve kterem lezi aspon jeden kus s Ksid potomkem ksid.
        public bool TryFindSlotKsid(Ksid ksid, out int slotNum, out Label key)
        {
            for (int f = 0; f < quickAccess.Length; f++)
            {
                if (IsKsidAvailable(in quickAccess[f], ksid))
                {
                    slotNum = f - quickAccess.Length;
                    key = quickAccess[f].Key;
                    return true;
                }
            }
            for (int f = 0; f < slots.Count; f++)
            {
                if (IsKsidAvailable(in slots[f], ksid))
                {
                    slotNum = f;
                    key = slots[f].Key;
                    return true;
                }
            }
            slotNum = 0;
            key = null;
            return false;
        }

        private static bool IsKsidAvailable(in Slot slot, Ksid ksid)
            => slot.Key != null && slot.CountInside > 0 && slot.Key.KsidGet.IsChildOfOrEq(ksid);

        public bool TryGetSlot(Label key, out int slot)
        {
            if (key == null)
            {
                slot = 0;
                return false;
            }
            return keyToSlot.TryGetValue(key, out slot);
        }

        private ref Slot GetSlot(int slot)
        {
            if (slot < 0)
                return ref quickAccess[slot + quickAccess.Length];
            else
                return ref slots[slot];
        }

        public override void Cleanup(bool goesToInventory)
        {
            Clear();
            base.Cleanup(goesToInventory);
        }

        internal bool HasObj(int slot) => GetSlot(slot).Count > 0;
        internal bool IsActive(int slot) => activeObj != null && activeSlot == slot;

        internal void ShowInHud(InventoryVisualizer inventoryVisualizer, int row)
        {
            visualizer = inventoryVisualizer;
            visualizerRow = row;

            HudUpdate(quickAccess.AsSpan());
            HudUpdate(slots.AsSpan());
        }

        internal void StopShowInHud() => visualizer = null;

        private void HudUpdate(Span<Slot> slots)
        {
            foreach (ref var slot in slots)
            {
                if (slot.Key != null)
                    visualizer.UpdateItem(slot.Key, slot.CountInside, slot.DesiredCount, visualizerRow);
            }
        }

        private void HudUpdate(ref Slot slot)
        {
            if (visualizer != null && slot.Key != null)
                visualizer.UpdateItem(slot.Key, slot.CountInside, slot.DesiredCount, visualizerRow);
            QuickSlotsUpdate(ref slot);
        }

        private void QuickSlotsUpdate(ref Slot slot)
        {
            if (quickSlotsHud != null && slot.Index < 0)
                quickSlotsHud.UpdateQuickSlot(slot.Index, slot.Key, slot.CountInside);
        }

        internal void ShowInQuickSlots()
        {
            quickSlotsHud = Game.Instance.Hud;
            foreach (ref var slot in quickAccess.AsSpan())
            {
                quickSlotsHud.UpdateQuickSlot(slot.Index, slot.Key, slot.CountInside);
            }
        }

        internal void DisconnectQuickSlots()
        {
            quickSlotsHud = null;
        }


        internal void TryPaste(Inventory srcInventory, Label key, PasteMode mode = PasteMode.All, int maxCount = int.MaxValue)
        {
            int moveCount = Math.Min(CanPaste(srcInventory, key, mode), maxCount);
            if (moveCount == 0)
                return;

            ref var srcSlot = ref srcInventory.FindSlot(key);
            ref var destSlot = ref FindOrCreateSlot(key);
            srcInventory.MoveItems(ref srcSlot, -moveCount);
            MoveItems(ref destSlot, moveCount);
        }

        // Kolik kusu by se sem presunulo. Kus v ruce zustava zdroji.
        internal int CanPaste(Inventory srcInventory, Label key, PasteMode mode = PasteMode.All)
        {
            if (srcInventory == null || srcInventory == this)
                return 0;

            ref var srcSlot = ref srcInventory.FindSlot(key);
            if (srcSlot.CountInside <= 0)
                return 0;

            ref var destSlot = ref FindSlot(key);       // neznama vec = 0 kusu, 0 pozadavek
            return PasteCount(ref srcSlot, destSlot.DesiredCount - destSlot.Count, mode);
        }

        private static int PasteCount(ref Slot srcSlot, int destMissing, PasteMode mode)
        {
            if (destMissing > 0)
                return (mode & PasteMode.Fill) != 0 ? Mathf.Min(srcSlot.CountInside, destMissing) : 0;
            else
                return (mode & PasteMode.Overflow) != 0 ? Mathf.Max(0, srcSlot.CountInside - srcSlot.DesiredCount) : 0;
        }

        // Kolik kusu by se zahodilo do sveta. Svet je cil s 0 kusy a DesiredCount 0, tedy jen prebytek zdroje.
        internal int CanDrop(Inventory srcInventory, Label key)
        {
            if (srcInventory == null)
                return 0;
            ref var srcSlot = ref srcInventory.FindSlot(key);
            return PasteCount(ref srcSlot, 0, PasteMode.Overflow);
        }

        // Prebytek ze zdroje (i ciziho, napr. truhly), nejvys maxCount, si vezme tento inventar a zaradi ho na konec fronty k zahozeni.
        internal void QueueDrop(Inventory srcInventory, Label key, int maxCount)
        {
            int count = Math.Min(CanDrop(srcInventory, key), maxCount);
            if (count == 0)
                return;

            ref var srcSlot = ref srcInventory.FindSlot(key);
            var entry = srcSlot;    // kopie pred MoveItems - prazdny slot se uvolni a prepise
            srcInventory.MoveItems(ref srcSlot, -count);

            mass += entry.Mass * count;
            if (dropQueue.Count > 0 && dropQueue[^1].Key == key)
            {
                dropQueue[^1].Count += count;
            }
            else
            {
                dropQueue.Add(new() { Key = entry.Key, Count = count, Mass = entry.Mass, IsLiveObj = entry.IsLiveObj, Index = -1 });
            }
        }

        public bool HasQueuedDrop => dropQueue.Count > 0;

        // Vytvori ve svete prvni kus z fronty k zahozeni. Null = fronta je prazdna.
        public Label DropQueued(Transform parent, Vector3 pos, Map.Map map)
        {
            if (dropQueue.Count == 0)
                return null;
            ref var entry = ref dropQueue[0];
            Label obj;
            if (entry.IsLiveObj)
            {
                entry.Key.InventoryPop(parent, pos, map);
                obj = entry.Key;
            }
            else
            {
                obj = entry.Key.Create(parent, pos, map);
            }
            mass -= entry.Mass;
            if (--entry.Count == 0)
                RemoveFirstDrop();
            return obj;
        }

        // Vse z fronty k zahozeni vrati do tohoto inventare.
        public void CancelDrop()
        {
            foreach (ref var entry in dropQueue.AsSpan())
            {
                mass -= entry.Mass * entry.Count;
                StoreProto2(entry.Key, entry.Count);
            }
            dropQueue.Clear();
        }

        private void RemoveFirstDrop()
        {
            var span = dropQueue.AsSpan();
            span[1..].CopyTo(span);         // SpanList.RemoveAt nezachova poradi
            dropQueue.RemoveAt(dropQueue.Count - 1);
        }

        /// <summary>linkArrNew[0] patri bazi jmenem baseName, oboji muze byt null.</summary>
        internal void TryUpdateLinks(Inventory[] linkArrNew, Inventory[] linkArrOld, string baseName)
        {
            ExpandLinks(linkArrOld);
            if (LinksChanged(linkArrNew, linkArrOld) || baseName != linkedBaseName)
            {
                SetLinks(linkArrNew, baseName);
                RefreshLinksInHud();
                if (links.Count > 1)
                    BalanceAll();
            }
            else if (links.Count > 1 && Time.time - lastBalanceTime >= BalancePeriod)
            {
                BalanceAll();
            }
        }

        /// <summary>Nastavi links na presne tyto inventare (bez sebe). Nebalancuje.</summary>
        internal void UpdateLinks(List<Inventory> others)
        {
            if (AreLinked(others))
                return;
            ClearLinks();
            links.Add(this);
            foreach (var link in others)
                AddLink(link);
            RefreshLinksInHud();
        }

        private bool AreLinked(List<Inventory> others)
        {
            if (links.Count != others.Count + 1)
                return false;
            for (int i = 0; i < others.Count; i++)
            {
                if (links[i + 1] != others[i])
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Hned odebere tento inventar z links vsech ostatnich (InventorySearcher by to opravil az do sekundy).
        /// Vlastni links nemeni.
        /// </summary>
        internal void Unlink()
        {
            foreach (var inv in linkedFrom)
            {
                if (inv.links[1] == this)
                    inv.linkedBaseName = null;
                inv.links.Remove(this);
                inv.RefreshLinksInHud();
            }
            linkedFrom.Clear();
        }

        private void RefreshLinksInHud()
        {
            if (visualizer != null && visualizerRow == 0)
                visualizer.LinksChanged();
        }

        /// <summary>Vsem v links doplni, co jim chybi do DesiredCount, z prebytku ostatnich.</summary>
        internal void BalanceAll()
        {
            lastBalanceTime = Time.time;
            foreach (var inv in links)
            {
                inv.TryRefillAll(inv.quickAccess.AsSpan(), links);
                inv.TryRefillAll(inv.slots.AsSpan(), links);
            }
        }

        // Me sloty jen pribiraji kusy, zadny se pri tom neuvolni ani nepresune.
        private void TryRefillAll(Span<Slot> slots, List<Inventory> links)
        {
            foreach (ref var slot in slots)
            {
                if (slot.Key != null && slot.DesiredCount > slot.Count)
                    TryRefill(ref slot, slot.DesiredCount, links);
            }
        }

        private void SetLinks(Inventory[] linkArrNew, string baseName)
        {
            ClearLinks();
            links.Add(this);
            foreach (var link in linkArrNew)
            {
                if (link != null)
                    AddLink(link);
            }
            linkedBaseName = baseName;
        }

        private void AddLink(Inventory link)
        {
            links.Add(link);
            link.linkedFrom.Add(this);
        }

        private void ClearLinks()
        {
            foreach (var link in links)
                link.linkedFrom.Remove(this);   // links[0] jsem ja sam, ten v linkedFrom neni
            links.Clear();
            linkedBaseName = null;
        }

        private void ExpandLinks(Inventory[] linkArrOld)
        {
            int p = 0;
            for (int i = 1; i < links.Count; i++, p++)
            {
                if (i == 1 && linkedBaseName == null)
                    p++;

                linkArrOld[p] = links[i];
            }
        }

        private bool LinksChanged(Inventory[] linkArrNew, Inventory[] linkArrOld)
        {
            if ((linkArrNew[1] != null && linkArrNew[1] == linkArrOld[2]) || (linkArrNew[2] != null && linkArrNew[2] == linkArrOld[1]))
                (linkArrNew[1], linkArrNew[2]) = (linkArrNew[2], linkArrNew[1]);

            for (int i = 0; i < linkArrNew.Length; i++)
            {
                if (linkArrNew[i] != linkArrOld[i])
                    return true;
            }

            return false;
        }
    }

    /// <summary>Co se smi presunout mezi inventari. Pro jednu vec plati vzdy nejvys jedna moznost.</summary>
    [Flags]
    internal enum PasteMode
    {
        Fill = 1,       // cili neco chybi do DesiredCount: dorovnat, i pod DesiredCount zdroje
        Overflow = 2,   // cili nic nechybi: cely prebytek zdroje nad jeho DesiredCount
        All = Fill | Overflow,
    }

    public enum InventoryType
    {
        Unknown,
        Character,
        Chest,
        Monster,
    }
}
