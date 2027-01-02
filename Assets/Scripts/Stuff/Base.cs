using Assets.Scripts.Bases;
using Assets.Scripts.Core;
using Assets.Scripts.Core.Inventory;
using Assets.Scripts.Map;
using Assets.Scripts.Utils;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Assets.Scripts.Stuff
{
    [RequireComponent(typeof(PlaceableSibling))]
    public class Base : MonoBehaviour, IHasCleanup, IActiveObject1Sec, IHasAfterMapPlaced, IInteractive, IControllable, IHasInventory
    {
        private const int refreshSpaceInterval = 6;
        private const float InteractReach = 5f;     // od stredu ArmSphere ke stredu pylonu, v XY
        private const float MenuReach = InteractReach + 1f;
        private const float BedReach = 1f;          // od stredu postele ke stredu postavy, v XY. Schvalne i kdyz lezi vedle

        public string Name;
        public Transform OnlineModel;
        public Transform BrokenModel;

        private static readonly EnclosedSpaceFinder spaceFinder = new();
        private static readonly List<Placeable> ignoredSelf = new();
        private static readonly List<Inventory> inventoriesBuff = new();

        private Placeable placeable;
        private readonly List<int> spaceCells = new();      // posledni uzavreny prostor, zustava i kdyz uz IsEnclosed neplati
        private float lastRefreshSpaceTime;

        /// <summary>Stoji pylon v uzavrenem prostoru? Overuje se jednou za refreshSpaceInterval sekund, do prvniho overeni plati true.</summary>
        public bool IsEnclosed { get; private set; } = true;

        private readonly List<CharacterRec> characters = new();
        private readonly List<BedRec> beds = new();
        private readonly List<ChestRec> chests = new();
        private Inventory primaryInventory;     // jedna z chests, null = zadna truhla v bazi neni. Linky ma na vsechny inventare v bazi

        public Placeable Placeable => placeable;
        public Map.Map ActiveMap => placeable.GetMap();
        public Sprite Icon => placeable.Settings.Icon;
        public int CharacterCount => characters.Count;
        public int BedCount => beds.Count;
        public Character3 GetCharacter(int index) => characters[index].Character;
        public int ChestCount => chests.Count;
        public Inventory GetChest(int index) => chests[index].Inventory.Inventory;

        /// <summary>Primarni truhla. Kdo k ni ma pristup pres pylon, tomu slouzi jako sklad baze.</summary>
        public Inventory Inventory => primaryInventory;
        string IHasInventory.BaseName => Name;

        Transform IControllable.CameraAnchor => transform;
        Vector2 IControllable.CameraPosition => placeable.Center;
        Vector3 IControllable.Focus => placeable.Center3D;
        void IControllable.ActivateInput(InputController inputController) => Game.Instance.Hud.OpenBaseMenu(this);
        void IControllable.DeactivateInput() { }    // menu zavira InputController.Control, mohla ho otevrit i postava

        private interface IRecord
        {
            BaseConnectable Connectable { get; }
        }

        private struct CharacterRec : IRecord
        {
            public Character3 Character;
            public Placeable ChPlaceable;
            public BaseConnectable Connectable { get; set; }
            public Placeable Bed;       // null = spi mimo postel. Jedina vazba postava - postel
        }

        private struct BedRec : IRecord
        {
            public Placeable Bed;
            public BaseConnectable Connectable { get; set; }
        }

        private struct ChestRec : IRecord
        {
            public IHasInventory Inventory;
            public Placeable InvPlaceable;
            public BaseConnectable Connectable { get; set; }
        }

        /// <summary>Postel a misto nad ni, kam se vejde stred postavy.</summary>
        internal struct BedPlace
        {
            public Placeable Bed;
            public Vector3 Center;
        }

        /// <summary>Vola BaseConnectable, kdyz se vazba rusi (i zevnitr baze).</summary>
        internal void Disconnect(BaseConnectable connectable)
        {
            var ksid = connectable.Placeable.Ksid;
            if (ksid.IsChildOfOrEq(Ksid.Bed))
            {
                RemoveRecord(beds, connectable);
                ReleaseBed(connectable.Placeable);
            }
            else if (ksid.IsChildOfOrEq(Ksid.Chest))
            {
                RemoveRecord(chests, connectable);
                RefreshInventories();       // hned, umirajici truhla vzapeti zahodi inventar
            }
            else
            {
                // Zpatky do ovladani. Spi dal, budi ji jen InputController.ReleaseFromBase nebo hrac.
                var character = connectable.Placeable.GetComponent<Character3>();
                RemoveRecord(characters, connectable);
                character.Status.SetSleepState(MetabolicState.Sleep);
                RefreshInventories();
                Game.Instance.InputController.AddCharacter(character);
            }
        }

        /// <summary>Uspi postavu, presune ji na postel z TryFindBedFor a vezme ji do baze. Z ovladani ji vyradi, vraci ji Disconnect.</summary>
        internal void AddCharacter(Character3 character, BedPlace place)
        {
            character.EnterSleep(MetabolicState.Sleep);     // mohla uz spat, stav proto jeste nastavi UpdateSleepState
            character.Teleport(place.Center);
            var item = character.Placeable;
            var connectable = Game.Instance.PrefabsStore.BaseConnectable.CreateCL(item.ParentForConnections);
            connectable.Init(item, this);
            var rec = new CharacterRec { Character = character, ChPlaceable = item, Connectable = connectable, Bed = place.Bed };
            characters.Add(rec);
            UpdateSleepState(rec);
            RefreshInventories();
            Game.Instance.InputController.RemoveCharacter(character);
        }

        /// <summary>Inventare vsech truhel a pak vsech postav v bazi.</summary>
        internal void GetInventories(List<Inventory> output)
        {
            foreach (var rec in chests)
                output.Add(rec.Inventory.Inventory);
            foreach (var rec in characters)
                output.Add(rec.Character.Inventory);
        }

        internal bool IsChest(Inventory inventory)
        {
            foreach (var rec in chests)
            {
                if (rec.Inventory.Inventory == inventory)
                    return true;
            }
            return false;
        }

        internal void SetPrimaryInventory(Inventory chest)
        {
            if (!IsChest(chest))
                return;
            ChangePrimaryInventory(chest);
            RefreshInventories();
        }

        private void ChangePrimaryInventory(Inventory chest)
        {
            if (primaryInventory && primaryInventory != chest)
            {
                inventoriesBuff.Clear();
                primaryInventory.UpdateLinks(inventoriesBuff);      // stara primarni truhla uz nikam nevidi
            }
            primaryInventory = chest;
        }

        // Vola se pri kazde zmene truhel a postav.
        private void RefreshInventories()
        {
            if (!IsChest(primaryInventory))
                ChangePrimaryInventory(chests.Count > 0 ? GetChest(0) : null);

            if (primaryInventory)
            {
                inventoriesBuff.Clear();
                GetInventories(inventoriesBuff);
                inventoriesBuff.Remove(primaryInventory);
                primaryInventory.UpdateLinks(inventoriesBuff);
                inventoriesBuff.Clear();
            }
            Game.Instance.Hud.BaseInventoriesChanged(this);
        }

        /// <summary>Najde volnou postel pro postavu, ktera do baze teprve prijde. Pri neuspechu je v problem text hlasky.</summary>
        internal bool TryFindBedFor(Character3 character, out BedPlace place, out string problem)
        {
            place = default;
            RefreshItems(placeable.GetMap());       // at vi i o prave postavene posteli
            if (character.Placeable.HasRbJoints())
                problem = Announcements.CantDoNow;
            else if (!HasFreeBed())
                problem = Announcements.NotEnoughBeds;
            else if (!TryFindFreeBed(character, out place))
                problem = Announcements.BedBlocked;
            else
                problem = null;
            return problem == null;
        }

        private bool HasFreeBed()
        {
            foreach (var rec in beds)
            {
                if (!IsBedTaken(rec.Bed))
                    return true;
            }
            return false;
        }

        private bool IsBedTaken(Placeable bed)
        {
            foreach (var rec in characters)
            {
                if (rec.Bed == bed)
                    return true;
            }
            return false;
        }

        private bool TryFindFreeBed(Character3 character, out BedPlace place)
        {
            foreach (var rec in beds)
            {
                if (!IsBedTaken(rec.Bed) && TryFindPlace(character, rec.Bed, out place))
                    return true;
            }
            place = default;
            return false;
        }

        // Zkusi postavit postavu na stred postele a na oba kraje.
        private static bool TryFindPlace(Character3 character, Placeable bed, out BedPlace place)
        {
            place = default;
            var body = character.Placeable;
            if (body.HasRbJoints())
                return false;       // prilepenou teleportovat nejde

            var top = bed.Center3D + new Vector3(0, (bed.Size.y + body.Size.y) * 0.5f, 0);
            float side = Mathf.Max(0, (bed.Size.x - body.Size.x) * 0.5f);
            ignoredSelf.Clear();
            ignoredSelf.Add(body);
            var held = character.InventoryGet();        // pri usnuti se vrati do inventare
            for (int i = 0; i < 3; i++)
            {
                var center = top;
                center.x += i == 0 ? 0 : i == 1 ? -side : side;
                if (body.IsFreeAt(center, held, ignoredSelf))
                {
                    place = new BedPlace { Bed = bed, Center = center };
                    return true;
                }
            }
            return false;
        }

        // Postel mizi, mozna uprostred Cleanup. Jinou da postave az RefreshBeds.
        private void ReleaseBed(Placeable bed)
        {
            for (int i = 0; i < characters.Count; i++)
            {
                var rec = characters[i];
                if (rec.Bed == bed)
                    SetBed(i, null);
            }
        }

        private void SetBed(int index, Placeable bed)
        {
            var rec = characters[index];
            rec.Bed = bed;
            characters[index] = rec;
            UpdateSleepState(rec);
        }

        private void UpdateSleepState(in CharacterRec rec)
            => rec.Character.Status.SetSleepState(rec.Bed && IsEnclosed ? MetabolicState.GoodSleep | MetabolicState.Healing : MetabolicState.Sleep);

        // Kdo je daleko od sve postele, vrati se na ni. Kdyz to nejde nebo postel nema, dostane jinou volnou.
        private void RefreshBeds()
        {
            for (int i = 0; i < characters.Count; i++)
            {
                var rec = characters[i];
                if (!rec.Bed || !IsNearBed(rec))
                {
                    if (rec.Bed && TryFindPlace(rec.Character, rec.Bed, out var place) || TryFindFreeBed(rec.Character, out place))
                        rec.Character.Teleport(place.Center);
                    SetBed(i, place.Bed);
                }
                else
                {
                    UpdateSleepState(rec);      // mohlo se zmenit IsEnclosed
                }
            }
        }

        private static bool IsNearBed(in CharacterRec rec)
            => (rec.Bed.Center - rec.ChPlaceable.Center).sqrMagnitude <= BedReach * BedReach;

        /// <summary>Je postava tak blizko, aby ji menu otevrene klikem na pylon zustalo?</summary>
        internal bool IsInMenuReach(Character3 character) => IsInReach(character, MenuReach);

        private bool IsInReach(Character3 character, float reach)
            => (placeable.Center - character.ArmSphere.transform.position.XY()).sqrMagnitude <= reach * reach;

        bool IInteractive.CanInteract(Character3 character, PlayerAction action)
        {
            if (!IsInReach(character, InteractReach))
                return false;
            action.SetOutline(ActionKind.Interact, OutlineColors.Interact, ActionTexts.OpenBase);
            action.AddOutlined(placeable);
            return true;
        }

        void IInteractive.Interact(Character3 character) => Game.Instance.InputController.InteractWithBase(this);

        private static void RemoveRecord<T>(List<T> records, BaseConnectable connectable) where T : struct, IRecord
        {
            for (int i = 0; i < records.Count; i++)
            {
                if (records[i].Connectable == connectable)
                {
                    records.RemoveAt(i);
                    return;
                }
            }
        }

        public void Cleanup(bool goesToInventory)
        {
            Game.Instance.DeactivateObject(this);
            DisconnectAll(characters);
            DisconnectAll(beds);
            DisconnectAll(chests);
            Game.Instance.InputController.RemoveBase(this);     // az po odpojeni postav, muze na ne prepnout ovladani
            spaceCells.Clear();
            SetEnclosed(true);      // do poolu ve stavu jako v prefabu
        }

        public void GameUpdate1Sec()
        {
            RefreshSpace();
        }

        /// <summary>Preda nove postavene bazi uz nalezeny uzavreny prostor a veci z FindFreeItems.</summary>
        public void InitSpace(List<int> cells, List<Placeable> items)
        {
            lastRefreshSpaceTime = Time.time;
            spaceCells.Clear();
            spaceCells.AddRange(cells);
            foreach (var item in items)
                AddItem(item);
            RefreshInventories();
        }

        /// <summary>Postele a truhly v danych bunkach, ktere jeste nepatri zadne bazi.</summary>
        public static void FindFreeItems(Map.Map map, List<int> cells, List<Placeable> output, int tag = 0)
        {
            map.Get(output, cells, Ksid.BaseItem, tag);
            for (int i = output.Count - 1; i >= 0; i--)
            {
                if (output[i].HasConnectable(ConnectableType.InsideBase))
                    output.RemoveAt(i);
            }
        }

        private void RefreshSpace()
        {
            if (lastRefreshSpaceTime + refreshSpaceInterval < Time.time)
            {
                lastRefreshSpaceTime = Time.time;
                var map = placeable.GetMap();
                var myCell = map.WorldToCell(placeable.Center);
                bool enclosed = spaceFinder.TryFind(map, myCell, placeable.CellZ, spaceCells);
                // Pylon se dostal mimo posledni prostor, RefreshItems pak vsechno odpoji
                if (!enclosed && !(map.CellToCell(myCell, out int cellPos) && spaceCells.Contains(cellPos)))
                    spaceCells.Clear();
                if (enclosed != IsEnclosed)
                    AnnounceEnclosed(enclosed);
                SetEnclosed(enclosed);
                RefreshItems(map);
                if (primaryInventory)
                {
                    CharacterCare();        // pred BalanceAll, at hladovi dostanou jidlo driv, nez se rozda do zasob
                    primaryInventory.BalanceAll();
                }
            }
        }

        // Nakrmi hladove a odnese bobky do primarni truhly. Kazdemu nejvys jeden kus od kazdeho.
        private void CharacterCare()
        {
            foreach (var rec in characters)
            {
                var status = rec.Character.Status;
                if (status.Hungry && primaryInventory.TryFindFood(rec.ChPlaceable.Ksid, out var key, out var food) && primaryInventory.TryConsume(key, 1))
                    status.Eat(food.Energy, food.Waste);
                if (status.NeedShit && status.Shit(Status.ShitAmount))
                    primaryInventory.StoreProto(Game.Instance.PrefabsStore.Shit);
            }
        }

        // Tag dostane vsechno v prostoru (i hraci, ktere nehledam). Co ho nema, je venku.
        private void RefreshItems(Map.Map map)
        {
            int tag = map.GetNextTag();
            var items = ListPool<Placeable>.Rent();
            FindFreeItems(map, spaceCells, items, tag);

            DisconnectOutside(characters, tag);
            DisconnectOutside(beds, tag);
            DisconnectOutside(chests, tag);

            foreach (var item in items)
                AddItem(item);
            items.Return();
            RefreshBeds();
            RefreshInventories();
        }

        private void AddItem(Placeable item)
        {
            var connectable = Game.Instance.PrefabsStore.BaseConnectable.CreateCL(item.ParentForConnections);
            connectable.Init(item, this);
            if (item.Ksid.IsChildOfOrEq(Ksid.Bed))
                beds.Add(new BedRec { Bed = item, Connectable = connectable });
            else
                chests.Add(new ChestRec { Inventory = item.GetComponent<IHasInventory>(), InvPlaceable = item, Connectable = connectable });
        }

        // Disconnect zaznam z pole odebere, proto od konce
        private static void DisconnectOutside<T>(List<T> records, int tag) where T : struct, IRecord
        {
            for (int i = records.Count - 1; i >= 0; i--)
            {
                var connectable = records[i].Connectable;
                if (connectable.Placeable.Tag != tag)
                    connectable.Disconnect();
            }
        }

        private static void DisconnectAll<T>(List<T> records) where T : struct, IRecord
        {
            for (int i = records.Count - 1; i >= 0; i--)
                records[i].Connectable.Disconnect();
        }

        private static void AnnounceEnclosed(bool enclosed)
        {
            if (enclosed)
                Game.Instance.Hud.Announcer.Announce(Announcements.BaseRepaired, AnnounceStyle.Info);
            else
                Game.Instance.Hud.Announcer.Announce(Announcements.BaseBroken, AnnounceStyle.Danger);
        }

        private void SetEnclosed(bool enclosed)
        {
            if (IsEnclosed == enclosed)
                return;
            IsEnclosed = enclosed;
            OnlineModel.gameObject.SetActive(enclosed);
            BrokenModel.gameObject.SetActive(!enclosed);
        }

        private void OnDrawGizmosSelected()
        {
            if (!IsEnclosed || spaceCells.Count == 0)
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
            Game.Instance.InputController.AddBase(this);
        }
    }
}
