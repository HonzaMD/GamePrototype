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
    public class Base : MonoBehaviour, IHasCleanup, IActiveObject1Sec, IHasAfterMapPlaced, IInteractive, IControllable
    {
        private const int refreshSpaceInterval = 6;
        private const float InteractReach = 5f;     // od stredu ArmSphere ke stredu pylonu, v XY
        private const float MenuReach = InteractReach + 1f;

        public string Name;
        public Transform OnlineModel;
        public Transform BrokenModel;

        private static readonly EnclosedSpaceFinder spaceFinder = new();

        private Placeable placeable;
        private readonly List<int> spaceCells = new();      // posledni uzavreny prostor, zustava i kdyz uz IsEnclosed neplati
        private float lastRefreshSpaceTime;

        /// <summary>Stoji pylon v uzavrenem prostoru? Overuje se jednou za refreshSpaceInterval sekund, do prvniho overeni plati true.</summary>
        public bool IsEnclosed { get; private set; } = true;

        private readonly List<CharacterRec> characters = new();
        private readonly List<BedRec> beds = new();
        private readonly List<ChestRec> chests = new();

        public Placeable Placeable => placeable;
        public Map.Map ActiveMap => placeable.GetMap();
        public Sprite Icon => placeable.Settings.Icon;
        public int CharacterCount => characters.Count;
        public int BedCount => beds.Count;
        public Character3 GetCharacter(int index) => characters[index].Character;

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
            public Placeable Bed;
        }

        private struct BedRec : IRecord
        {
            public Placeable Bed;
            public BaseConnectable Connectable { get; set; }
            public Character3 Character;
        }

        private struct ChestRec : IRecord
        {
            public IHasInventory Inventory;
            public Placeable InvPlaceable;
            public BaseConnectable Connectable { get; set; }
        }


        /// <summary>Vola BaseConnectable, kdyz se vazba rusi (i zevnitr baze).</summary>
        internal void Disconnect(BaseConnectable connectable)
        {
            var ksid = connectable.Placeable.Ksid;
            if (ksid.IsChildOfOrEq(Ksid.Bed))
            {
                RemoveRecord(beds, connectable);
            }
            else if (ksid.IsChildOfOrEq(Ksid.Chest))
            {
                RemoveRecord(chests, connectable);
            }
            else
            {
                // Zpatky do ovladani. Spi dal, budi ji jen InputController.ReleaseFromBase nebo hrac.
                var character = connectable.Placeable.GetComponent<Character3>();
                RemoveRecord(characters, connectable);
                Game.Instance.Hud.CharacterLeftBase(character);
                Game.Instance.InputController.AddCharacter(character);
            }
        }

        /// <summary>Uspi postavu a vezme ji do baze. Telo zustane lezet, kde je. Z ovladani ji vyradi, vraci ji Disconnect.</summary>
        internal void AddCharacter(Character3 character)
        {
            character.EnterSleep(MetabolicState.Sleep);
            var item = character.Placeable;
            var connectable = Game.Instance.PrefabsStore.BaseConnectable.CreateCL(item.ParentForConnections);
            connectable.Init(item, this);
            characters.Add(new CharacterRec { Character = character, ChPlaceable = item, Connectable = connectable });
            Game.Instance.InputController.RemoveCharacter(character);
        }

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
