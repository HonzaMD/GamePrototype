using Assets.Scripts.Utils;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using UiLabel = UnityEngine.UIElements.Label;

namespace Assets.Scripts.Core.Inventory
{
    internal class InventoryVisualizer
    {
        private const string InventoryButtonSelected = "InventoryButtonSelected";

        private readonly SpanList<Slot> slots = new();
        private Inventory primaryInventory;     // pres jeho links se doplnuje po zmene pozadavku, v okne postavy je na radku 0
        private bool showsLinks;                // radky jsou links primarniho inventare, jinak chosenRows (menu baze)
        private readonly Inventory[] chosenRows = new Inventory[2];
        private string chosenBaseName;          // jmeno baze u radku s primarnim inventarem
        private readonly Inventory[] inventories = new Inventory[4];
        private readonly Dictionary<Label, int> keyToSlot = new();
        private readonly Dictionary<VisualElement, int> columnToSlot = new();
        private readonly ReqNumManipulator reqNumManipulator = new();
        private readonly ItemDragDropManipulator itemDragDropManipulator = new();
        private readonly BulkDragManipulator bulkDragManipulator = new();
        private readonly ScrollManipulator scrollManipulator = new ScrollManipulator();
        private readonly InvNameFilter invNameFilter;

        private static readonly Color dropAllowedColor = new(0.2f, 0.7f, 0.2f);
        private static readonly Color dropBlockedColor = new(0.6f, 0.2f, 0.2f);

        private readonly VisualElement inventoryPanel;
        private readonly VisualElement inventoryWindow;
        private readonly VisualTreeAsset columnAsset;
        private readonly VisualElement invNamesPanel;
        private readonly VisualElement itemDragElement;
        private readonly Button bulkDragElement;
        private readonly ScrollView scrollView;
        private readonly VisualElement[] guiAreas;     // co neni svet - pusteni mimo ne zahazuje
        private readonly UiLabel itemDragNum;
        private readonly UiLabel bulkDragNum;
        private int rowCount;
        private int shownRowCount;      // kolik radku maji sloupce ted; rowCount dozene ChangeVisibleRows, skryty inventar az pri otevreni
        private int selectedSlot = -1;
        private bool dirty;
        public bool Visible { get; set; }

        // Skryty panel ani sloupec nemusi poslat MouseLeave, selectedSlot pak zustane nastaveny.
        public Label SelectedKey => Visible && selectedSlot != -1 && slots[selectedSlot].Visible ? slots[selectedSlot].Key : null;

        // Prvky jedne bunky sloupce (cellFrame v InventoryColumn.uxml). Hledaji se jen jednou, pri vytvoreni sloupce.
        private readonly struct CellView
        {
            public readonly VisualElement Frame;
            public readonly VisualElement Content;      // obrazek a pocet, skryty kdyz vec v inventari neni
            public readonly VisualElement Image;
            public readonly UiLabel Num;
            public readonly UiLabel ReqNum;

            public CellView(VisualElement frame)
            {
                Frame = frame;
                Content = frame.Q("cell");
                Image = frame.Q(className: "InventoryImage");
                Num = frame.Q<UiLabel>(className: "InventoryNum");
                ReqNum = frame.Q<UiLabel>(className: "InventoryReqNum");
            }
        }

        private struct Slot
        {
            public readonly Label Key;
            public readonly VisualElement Column;
            public readonly CellView[] Cells;           // index = radek
            public readonly int IconOrder;
            public int activeRows;
            public bool Visible;
            
            public void ActivateRow(int row) => activeRows |= (1 << row);
            public void DeactivateRow(int row) => activeRows &= ~(1 << row);
            public bool IsRowActive(int row) => ((1 << row) & activeRows) != 0;

            public Slot(Label key, VisualElement column, int iconOrder)
            {
                Key = key;
                Column = column;
                IconOrder = iconOrder;
                Visible = false;
                activeRows = 0;

                var frames = column.ElementAt(0);
                Cells = new CellView[frames.childCount];
                for (int row = 0; row < Cells.Length; row++)
                    Cells[row] = new CellView(frames.ElementAt(row));
            }

            public readonly void ShowRows(int rowCount)
            {
                for (int row = 0; row < Cells.Length; row++)
                    Cells[row].Frame.style.display = row < rowCount ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        private class InvNameFilter
        {
            private bool AllVisible = true;
            private int activeRows;
            private readonly InventoryVisualizer visualizer;
            private readonly Button allNamesButton;
            private readonly Button[] nameButtons;

            public InvNameFilter(InventoryVisualizer visualizer, Button allNamesButton, VisualElement invNamesPanel)
            {
                this.visualizer = visualizer;
                this.allNamesButton = allNamesButton;
                nameButtons = invNamesPanel.Children().Select(ch => ch.Q<Button>("nameButton")).ToArray();
                for (int i = 0; i < nameButtons.Length; i++)
                {
                    int row = i;
                    nameButtons[i].clicked += () => ToggleRow(row);
                }
                allNamesButton.clicked += AllNamesButton_clicked;
            }

            private void AllNamesButton_clicked()
            {
                if (!AllVisible)
                {
                    AllVisible = true;
                    allNamesButton.AddToClassList(InventoryButtonSelected);

                    for (int row = 0; row < nameButtons.Length; row++)
                    {
                        if (IsRowActive(row))
                        {
                            nameButtons[row].RemoveFromClassList(InventoryButtonSelected);
                        }
                    }

                    activeRows = 0;

                    visualizer.ChangeFilters();
                }
            }

            private void ToggleRow(int row)
            {
                bool wasActive = IsRowActive(row);
                if (AllVisible)
                {
                    AllVisible = false;
                    allNamesButton.RemoveFromClassList(InventoryButtonSelected);
                }

                nameButtons[row].EnableInClassList(InventoryButtonSelected, !wasActive);
                if (wasActive) 
                    DeactivateRow(row);
                else
                    ActivateRow(row);

                if (activeRows == 0)
                {
                    AllVisible = true;
                    allNamesButton.AddToClassList(InventoryButtonSelected);
                }

                visualizer.ChangeFilters();
            }

            public void ClearRow(int row)
            {
                if (IsRowActive(row))
                    ToggleRow(row);
            }

            private void ActivateRow(int row) => activeRows |= (1 << row);
            private void DeactivateRow(int row) => activeRows &= ~(1 << row);
            private bool IsRowActive(int row) => ((1 << row) & activeRows) != 0;

            public bool Test(ref Slot slot)
            {
                return (AllVisible && slot.activeRows != 0) || (activeRows & slot.activeRows) != 0;
            }
        }

        public InventoryVisualizer(VisualElement inventoryPanel, VisualElement inventoryWindow, VisualTreeAsset columnAsset, VisualElement itemDragElement, Button bulkDragElement, ScrollView scrollView, VisualElement[] guiAreas)
        {
            this.guiAreas = guiAreas;
            this.inventoryPanel = inventoryPanel;
            this.inventoryWindow = inventoryWindow;
            this.bulkDragElement = bulkDragElement;
            this.columnAsset = columnAsset;
            this.itemDragElement = itemDragElement;
            this.scrollView = scrollView;
            itemDragNum = itemDragElement.Q<UiLabel>("itemDragNum");
            bulkDragNum = bulkDragElement.Q<UiLabel>("bulkDragNum");
            invNamesPanel = inventoryWindow.Q("InvNamesPanel");
            var allNamesButton = inventoryWindow.Q<Button>("allNamesButton");
            invNameFilter = new(this, allNamesButton, invNamesPanel);

            inventoryPanel.RegisterCallback<MouseEnterEvent>(OnMouseEnter, TrickleDown.TrickleDown);
            inventoryPanel.RegisterCallback<MouseLeaveEvent>(OnMouseLeave, TrickleDown.TrickleDown);
            inventoryPanel.RegisterCallback<MouseUpEvent>(OnMouseUp, TrickleDown.TrickleDown);
            inventoryPanel.RegisterCallback<MouseDownEvent>(OnMouseDown);
            inventoryPanel.RegisterCallback<MouseMoveEvent>(OnMouseMove);
            inventoryPanel.RegisterCallback<WheelEvent>(OnWheel);

            invNamesPanel.Query<Button>("fillDrag").ForEach(b => InitBulkDragButton(b, PasteMode.Fill));
            invNamesPanel.Query<Button>("overFillDrag").ForEach(b => InitBulkDragButton(b, PasteMode.Overflow));
            bulkDragElement.generateVisualContent += ctx => BulkDragIcon.Draw(ctx, bulkDragManipulator.Mode);
            invNamesPanel.RegisterCallback<MouseDownEvent>(OnNamesMouseDown);
            invNamesPanel.RegisterCallback<MouseMoveEvent>(OnNamesMouseMove);
            invNamesPanel.RegisterCallback<MouseUpEvent>(OnNamesMouseUp);
        }

        private static void InitBulkDragButton(Button button, PasteMode mode)
        {
            button.clickable = null;    // zabral by si mys pro sebe, tlacitko se jen taha
            button.generateVisualContent += ctx => BulkDragIcon.Draw(ctx, mode);
        }


        public void UpdateItem(Label key, int count, int desiredCount, int row)
        {
            ref Slot slot = ref GetSlot(key);
            bool active = slot.IsRowActive(row);
            slot.ActivateRow(row);
            ref readonly var cell = ref slot.Cells[row];
            cell.ReqNum.text = NumberToString.Convert(desiredCount);
            cell.Num.text = NumberToString.Convert(count);
            if (!active)
                cell.Content.style.visibility = Visibility.Visible;
            TryShowColumn(ref slot);
        }

        private void TryShowColumn(ref Slot slot)
        {
            if (!slot.Visible && invNameFilter.Test(ref slot))
            {
                slot.Visible = true;
                slot.Column.style.display = DisplayStyle.Flex;
            }
        }

        public void ChangeFilters()
        {
            if (!Visible)
            {
                dirty = true;
            }
            else
            {
                for (int i = 0; i < slots.Count; i++)
                {
                    ref var slot = ref slots[i];
                    bool newVisible = invNameFilter.Test(ref slot);
                    if (slot.Visible != newVisible)
                    {
                        slot.Visible = newVisible;
                        slot.Column.style.display = newVisible ? DisplayStyle.Flex : DisplayStyle.None;
                    }
                }
            }
        }

        public void HideItem(Label key, int row)
        {
            ref Slot slot = ref GetSlot(key);
            HideItem(row, ref slot);
        }

        private static void HideItem(int row, ref Slot slot)
        {
            bool active = slot.IsRowActive(row);
            if (active)
            {
                slot.DeactivateRow(row);
                ref readonly var cell = ref slot.Cells[row];
                cell.ReqNum.text = "0";
                cell.Content.style.visibility = Visibility.Hidden;
            }
        }

        private ref Slot GetSlot(Label key)
        {
            if (keyToSlot.TryGetValue(key, out int index))
            {
                return ref slots[index];
            }
            else
            {
                keyToSlot.Add(key, slots.Count);
                var settings = key.GetSettings();
                int iconOrder = settings.IconOrder;
                if (iconOrder == 0)
                    iconOrder = int.MaxValue;   // nezadane poradi patri na konec

                VisualElement col = columnAsset.Instantiate();
                col.style.display = DisplayStyle.None;      // ukaze ho az TryShowColumn, kdyz projde filtrem
                var slot = new Slot(key, col, iconOrder);
                slot.ShowRows(shownRowCount);
                foreach (ref readonly var cell in slot.Cells.AsSpan())
                {
                    cell.Image.style.backgroundImage = new StyleBackground(settings.Icon);
                    cell.Content.style.visibility = Visibility.Hidden;
                }

                columnToSlot.Add(col, slots.Count);
                slots.Add(slot);
                InsertToPanel(col, iconOrder);
                return ref slots[^1];
            }
        }

        private void InsertToPanel(VisualElement col, int iconOrder)
        {
            int index = 0;
            while (index < inventoryPanel.childCount && slots[columnToSlot[inventoryPanel.ElementAt(index)]].IconOrder <= iconOrder)
                index++;
            inventoryPanel.Insert(index, col);
        }

        /// <summary>Ukaze inventar a vsechny, ke kterym ma linky.</summary>
        internal void Setup(Inventory inventory)
        {
            primaryInventory = inventory;
            showsLinks = true;
            chosenRows.AsSpan().Clear();
            RefreshRows();
        }

        /// <summary>Ukaze presne tyto inventare (ruzne, null = radek neni). Primarni inventar baze muze a nemusi byt mezi nimi.</summary>
        internal void SetupBase(Inventory primary, Inventory row0, Inventory row1, string baseName)
        {
            primaryInventory = primary;
            showsLinks = false;
            chosenRows[0] = row0;
            chosenRows[1] = row1;
            chosenBaseName = baseName;
            RefreshRows();
        }

        private int CountRows()
        {
            if (showsLinks)
                return primaryInventory ? primaryInventory.Links.Count : 0;
            return !chosenRows[0] ? 0 : !chosenRows[1] ? 1 : 2;
        }

        private Inventory GetRow(int row) => showsLinks ? primaryInventory.Links[row] : chosenRows[row];

        private string GetRowBaseName(int row)
        {
            if (showsLinks)
                return primaryInventory.GetLinkBaseName(row);
            return chosenRows[row] == primaryInventory ? chosenBaseName : null;
        }

        private void RefreshRows()
        {
            rowCount = CountRows();
            dirty = !Visible;

            for (int f = 0; f < inventories.Length; f++)
            {
                if (f >= rowCount || inventories[f] != GetRow(f))
                {
                    ClearRow(f);
                    inventories[f] = null;
                }
            }


            if (Visible)
            {
                for (int f = 0; f < rowCount; f++)
                {
                    if (inventories[f] != GetRow(f))
                    {
                        inventories[f] = GetRow(f);
                        inventories[f].ShowInHud(this, f);
                    }
                }

                for (int f = 0; f < invNamesPanel.childCount; f++)
                {
                    var cell = invNamesPanel.ElementAt(f);
                    cell.style.display = f < rowCount ? DisplayStyle.Flex : DisplayStyle.None;
                    if (f < rowCount)
                    {
                        var nameButton = cell.Q<Button>("nameButton");
                        var baseName = GetRowBaseName(f);
                        nameButton.text = baseName != null ? inventories[f].Name + "\n" + baseName : inventories[f].Name;
                        nameButton.iconImage = Background.FromSprite(inventories[f].Icon);
                    }
                }

                ChangeFilters();
                ChangeVisibleRows();
            }
        }

        private void ChangeVisibleRows()
        {
            if (shownRowCount != rowCount)
            {
                foreach (ref var slot in slots.AsSpan())
                    slot.ShowRows(rowCount);

                shownRowCount = rowCount;
            }
        }

        private void ClearRow(int f)
        {
            if (inventories[f] != null)
            {
                invNameFilter.ClearRow(f);
                reqNumManipulator.ConcelIf(inventories[f]);
                itemDragDropManipulator.ConcelIf(inventories[f]);
                bulkDragManipulator.ConcelIf(inventories[f]);
                inventories[f].StopShowInHud();
                inventories[f] = null;

                foreach (ref var slot in slots.AsSpan())
                {
                    HideItem(f, ref slot);
                }
            }
        }

        private void OnMouseEnter(MouseEnterEvent evt)
        {
            var target = evt.target as VisualElement;
            if (target.name == "InventoryColumn")
                selectedSlot = columnToSlot[target.parent];
        }


        private void OnMouseLeave(MouseLeaveEvent evt)
        {
            var target = evt.target as VisualElement;
            if (target.name == "InventoryColumn")
                selectedSlot = -1;
        }

        private void OnMouseDown(MouseDownEvent evt)
        {
            if (evt.button != 0 || itemDragDropManipulator.Down(evt.mousePosition))
                return;

            var target = evt.target as VisualElement;
            if (target.name == "RequestNum" && selectedSlot != -1)
            {
                reqNumManipulator.Start(evt, target, this);
            }
            else
            {
                if (target.parent?.name == "cell" && selectedSlot != -1)
                {
                    bool setCount = target.ClassListContains("InventoryNum");   // tah za cislo nastavuje pocet
                    itemDragDropManipulator.Start(evt, target.parent, this, setCount);
                }

                if (!itemDragDropManipulator.IsSettingCount)
                    scrollManipulator.Start(evt, !itemDragDropManipulator.Enabled, this);
            }
        }

        // Kolecko behem tahu meni pocet (ItemDragWheel) - ScrollView nesmi posouvat sloupce.
        private void OnWheel(WheelEvent evt)
        {
            if (itemDragDropManipulator.WheelActive)
                evt.StopPropagation();
        }

        // Vola Hud z Input - WheelEvent nad svetem do inventare nedojde.
        public void ItemDragWheel(int dir, bool shift) => itemDragDropManipulator.Wheel(dir, shift);

        // Tazena vec (i Sticky bez stisknuteho tlacitka) - klik do sveta patri inventari, ne hre.
        public bool ItemDragActive => itemDragDropManipulator.Enabled;

        private void OnMouseUp(MouseUpEvent evt)
        {
            if (evt.button != 0)
                return;

            reqNumManipulator.Done(evt, primaryInventory);
            itemDragDropManipulator.Done(evt);
            scrollManipulator.Cancel();
        }

        private void OnMouseMove(MouseMoveEvent evt)
        {
            reqNumManipulator.Continue(evt);
            itemDragDropManipulator.Continue(evt);
            scrollManipulator.Continue(evt);
        }

        private void OnNamesMouseDown(MouseDownEvent evt)
        {
            if (evt.button != 0)
                return;

            var target = evt.target as VisualElement;
            if (target.name == "fillDrag")
                bulkDragManipulator.Start(evt, PasteMode.Fill, this);
            else if (target.name == "overFillDrag")
                bulkDragManipulator.Start(evt, PasteMode.Overflow, this);
        }

        private void OnNamesMouseMove(MouseMoveEvent evt) => bulkDragManipulator.Continue(evt);

        private void OnNamesMouseUp(MouseUpEvent evt)
        {
            if (evt.button == 0)
                bulkDragManipulator.Done(evt);
        }

        // Inventar, v jehoz radku mys je. Plati cela sirka okna vcetne jmena a prazdneho mista za sloupci.
        private Inventory GetInventoryUnderMouse(Vector2 mousePosition)
        {
            if (!inventoryWindow.worldBound.Contains(mousePosition))
                return null;
            for (int row = 0; row < rowCount; row++)
            {
                var bound = invNamesPanel.ElementAt(row).worldBound;
                if (mousePosition.y >= bound.yMin && mousePosition.y < bound.yMax)
                    return inventories[row];
            }
            return null;
        }

        // Pod mysi neni zadna cast HUDu (skryte se nepocitaji).
        private bool IsOverWorld(Vector2 mousePosition)
        {
            foreach (var area in guiAreas)
            {
                if (area.resolvedStyle.display != DisplayStyle.None && area.worldBound.Contains(mousePosition))
                    return false;
            }
            return true;
        }

        private static void SetBorderColor(VisualElement element, Color color)
        {
            element.style.borderBottomColor = color;
            element.style.borderLeftColor = color;
            element.style.borderRightColor = color;
            element.style.borderTopColor = color;
        }

        public void CancelManipulators()
        {
            reqNumManipulator.Cancel();
            itemDragDropManipulator.Cancel();
            bulkDragManipulator.Cancel();
            scrollManipulator.Cancel();
        }

        internal void LinksChanged()
        {
            if (showsLinks)
                RefreshRows();
        }

        internal void SetupIfDirty()
        {
            if (dirty)
                RefreshRows();
        }

        private class ReqNumManipulator
        {
            private bool enabled;
            private Vector2 mouseStartPos;
            private Inventory inventory;
            private Label key;
            private int startNum;
            private UiLabel target;
            private VisualElement captured;


            public void Start(MouseDownEvent evt, VisualElement target, InventoryVisualizer visualizer)
            {
                int row = target.parent.parent.hierarchy.IndexOf(target.parent);
                inventory = visualizer.inventories[row];
                key = visualizer.SelectedKey;
                ref var slot = ref inventory.FindSlot(key);
                enabled = true;
                mouseStartPos = evt.mousePosition;
                startNum = slot.DesiredCount;
                evt.currentTarget.CaptureMouse();
                this.target = target as UiLabel;
                captured = evt.currentTarget as VisualElement;
            }

            public void Continue(MouseMoveEvent evt)
            {
                if (enabled/* && evt.target.HasMouseCapture() && evt.target == target*/)
                {
                    int newNum = ComputeNewNum(evt);
                    target.text = NumberToString.Convert(newNum);
                }
            }

            internal void Done(MouseUpEvent evt, Inventory mainInventory)
            {
                if (enabled/* && evt.target.HasMouseCapture() && evt.target == target*/)
                {
                    int newNum = ComputeNewNum(evt);
                    target.text = NumberToString.Convert(newNum);
                    inventory.SetDesiredCount(key, newNum);
                    evt.currentTarget.ReleaseMouse();
                    mainInventory?.Balance(key);
                }

                enabled = false;

            }

            private int ComputeNewNum(IMouseEvent evt)
            {
                Vector2 delta = evt.mousePosition - mouseStartPos;
                float d2 = MathF.Abs(delta.x) >= MathF.Abs(delta.y) ? delta.x : -delta.y;
                float num = Mathf.Pow(1.02f, d2) * (startNum + 10) - 10;
                return (int)Mathf.Clamp(num, 0f, 10000f);
            }

            public void Cancel()
            {
                if (enabled)
                {
                    ref var slot = ref inventory.FindSlot(key);
                    target.text = NumberToString.Convert(slot.DesiredCount);
                    captured.ReleaseMouse();
                    enabled = false;
                }
            }

            internal void ConcelIf(Inventory inventory)
            {
                if (enabled && this.inventory == inventory)
                    Cancel();
            }
        }

        /// <summary>
        /// Tazeni veci do jineho radku nebo mimo HUD do sveta (zahodi primarni inventar). Tri faze:
        /// Drag - tah se stisknutym tlacitkem, pusteni presouva;
        /// SetCount - tah za cislo poctu v bunce nastavuje limit, pusteni prepne do Sticky;
        /// Sticky - vec se vozi bez stisknuteho tlacitka, klik (az pusteni) presouva, klik mimo platny cil jen rusi.
        /// Cislo tazene veci v jeji bunce ukazuje pod mysi limit, stisk na nem vraci do SetCount od tohoto limitu.
        /// Kolecko v Drag a Sticky meni limit po 1 (Shift po 10). Limit plati jen pro tento presun.
        /// Nad max skoci limit na 1.
        /// </summary>
        private class ItemDragDropManipulator
        {
            private enum Phase { None, Drag, SetCount, Sticky }

            private const float ClickDistanceSqr = 50;     // mensi posun mysi je klik, ne tah
            private const string NumHoverClass = "InventoryNumHover";   // :hover pod capture mysi nefunguje

            private Phase phase;
            private Inventory inventory;
            private Label key;
            private VisualElement captured;
            private InventoryVisualizer visualizer;
            private bool selectItem;
            private Vector2 mouseStartPos;
            private int limit;              // 0 = neni, plati default (radek max, svet 1)
            private int setCountStart;      // SetCount: limit v miste setCountPos
            private Vector2 setCountPos;
            private Vector2 lastMousePos;
            private int setCountMax;
            private UiLabel setCountLabel;  // cislo v bunce, behem SetCount (a v Sticky pod mysi) ukazuje limit
            private bool numHover;
            private bool stickyPressed;

            public bool Enabled => phase != Phase.None;
            public bool IsSettingCount => phase == Phase.SetCount;

            public void Start(MouseDownEvent evt, VisualElement cell, InventoryVisualizer visualizer, bool setCount)
            {
                int row = cell.parent.parent.hierarchy.IndexOf(cell.parent);
                this.visualizer = visualizer;
                inventory = visualizer.inventories[row];
                key = visualizer.SelectedKey;
                ref var slot = ref inventory.FindSlot(key);
                if (slot.Count <= 0)     // vcetne kusu v ruce: klik ho vraci, pretahnout ho CanPaste nedovoli
                    return;

                selectItem = true;
                limit = 0;
                mouseStartPos = evt.mousePosition;
                evt.currentTarget.CaptureMouse();
                captured = evt.currentTarget as VisualElement;
                if (setCount && slot.CountInside > 0)
                {
                    setCountLabel = evt.target as UiLabel;
                    StartSetCount(slot.CountInside, slot.CountInside, evt.mousePosition);
                }
                else
                {
                    StartDrag(Phase.Drag, evt.mousePosition);
                }
            }

            private void StartSetCount(int start, int max, Vector2 mousePosition)
            {
                phase = Phase.SetCount;
                setCountMax = max;
                setCountStart = start;
                setCountPos = mousePosition;
                limit = start;
                SetNumHover(true);
            }

            // Sticky: stisk na cisle tazene veci znovu nastavuje limit, od posledne nastaveneho.
            private bool TryRestartSetCount(Vector2 mousePosition)
            {
                int countInside = inventory.FindSlot(key).CountInside;
                if (setCountLabel == null || countInside <= 0 || !setCountLabel.worldBound.Contains(mousePosition))
                    return false;
                visualizer.itemDragElement.transform.position = Vector3.left * 500;
                selectItem = false;     // pusteni bez zmeny vraci do Sticky, ne klik na bunku
                StartSetCount(LimitOnNum(countInside), countInside, mousePosition);
                return true;
            }

            private int LimitOnNum(int countInside) => limit > 0 ? Mathf.Min(limit, countInside) : countInside;

            // Sticky: cislo pod mysi se zvetsi a ukazuje limit misto poctu
            private void UpdateNumHover(Vector2 mousePosition)
            {
                if (setCountLabel == null)
                    return;
                bool hover = inventory.FindSlot(key).CountInside > 0 && setCountLabel.worldBound.Contains(mousePosition);
                if (hover != numHover)
                    SetNumHover(hover);
                else if (hover)
                    ShowNum();      // limit muze zmenit kolecko
            }

            private void SetNumHover(bool hover)
            {
                numHover = hover;
                setCountLabel.EnableInClassList(NumHoverClass, hover);
                ShowNum();
            }

            private void ShowNum()
            {
                int countInside = inventory.FindSlot(key).CountInside;
                setCountLabel.text = NumberToString.Convert(numHover ? LimitOnNum(countInside) : countInside);
            }

            private void StartDrag(Phase dragPhase, Vector2 mousePosition)
            {
                phase = dragPhase;
                visualizer.itemDragElement.style.backgroundImage = new StyleBackground(key.GetSettings().Icon);
                Continue(mousePosition);
            }

            public void Continue(MouseMoveEvent evt)
            {
                if (Enabled)
                    Continue(evt.mousePosition);
            }

            private void Continue(Vector2 mousePosition)
            {
                lastMousePos = mousePosition;
                if ((mouseStartPos - mousePosition).sqrMagnitude > ClickDistanceSqr)
                    selectItem = false;
                if (phase == Phase.SetCount)
                {
                    UpdateSetCount(mousePosition);
                    return;
                }
                if (phase == Phase.Sticky)
                    UpdateNumHover(mousePosition);
                visualizer.itemDragElement.transform.position = mousePosition;
                int moveCount = CountMove(mousePosition, out _, out _, out _);
                SetBorderColor(visualizer.itemDragElement, moveCount > 0 ? dropAllowedColor : dropBlockedColor);
                visualizer.itemDragNum.text = NumberToString.Convert(moveCount);
            }

            // Stejna krivka jako ReqNumManipulator. Pretece-li max (nebo podtece 1), pokracuje od 1 (od max) v miste mysi.
            private void UpdateSetCount(Vector2 mousePosition)
            {
                Vector2 delta = mousePosition - setCountPos;
                float d2 = MathF.Abs(delta.x) >= MathF.Abs(delta.y) ? delta.x : -delta.y;
                int num = (int)(Mathf.Pow(1.02f, d2) * (setCountStart + 10) - 10);
                if (num > setCountMax || num < 1)
                {
                    num = WrapLimit(num, setCountMax);
                    setCountPos = mousePosition;
                    setCountStart = num;
                }
                if (num != limit)
                    selectItem = false;     // jednou zmenene cislo = vzdy tah, ne klik
                limit = num;
                setCountLabel.text = NumberToString.Convert(limit);
            }

            private static int WrapLimit(int num, int max) => num > max ? 1 : num < 1 ? max : num;

            public bool WheelActive => phase == Phase.Drag || phase == Phase.Sticky;

            // dir +1 = nahoru. Jen nad platnym cilem - jinak by se menil limit, ktery neni videt.
            public void Wheel(int dir, bool shift)
            {
                if (!WheelActive)
                    return;
                int shown = CountMove(lastMousePos, out _, out _, out int max);
                if (max <= 0)
                    return;
                limit = WrapLimit(shown + dir * (shift ? 10 : 1), max);
                Continue(lastMousePos);
            }

            // Kolik kusu by pusteni presunulo: do radku inventare, nebo mimo HUD do sveta (zahodi primarni inventar).
            // max = kolik by slo bez limitu.
            private int CountMove(Vector2 mousePosition, out Inventory target, out bool toWorld, out int max)
            {
                target = visualizer.GetInventoryUnderMouse(mousePosition);
                toWorld = target == null && Game.Instance.InputController.ControlsInventory(visualizer.primaryInventory) && visualizer.IsOverWorld(mousePosition);
                if (target != null)
                {
                    max = target.CanPaste(inventory, key);
                    return limit > 0 ? Mathf.Min(limit, max) : max;
                }
                if (toWorld)
                {
                    max = visualizer.primaryInventory.CanDrop(inventory, key);
                    return Mathf.Min(limit > 0 ? limit : 1, max);
                }
                max = 0;
                return 0;
            }

            // True = mys patri manipulatoru (Sticky ceka na pusteni), dalsi zpracovani se preskoci.
            public bool Down(Vector2 mousePosition)
            {
                if (phase != Phase.Sticky)
                    return false;
                if (!TryRestartSetCount(mousePosition))
                    stickyPressed = true;
                return true;
            }

            internal void Done(MouseUpEvent evt)
            {
                switch (phase)
                {
                    case Phase.SetCount:
                        SetNumHover(false);     // v Sticky ho podle mysi zase zapne UpdateNumHover
                        if (selectItem)
                        {
                            RequestAccess();    // jen klik na cislo - jako klik na bunku
                            Cleanup();
                        }
                        else
                        {
                            stickyPressed = false;
                            StartDrag(Phase.Sticky, evt.mousePosition);
                        }
                        break;
                    case Phase.Sticky:
                        if (stickyPressed)
                        {
                            Move(evt.mousePosition);
                            Cleanup();
                        }
                        break;
                    case Phase.Drag:
                        if (!Move(evt.mousePosition) && selectItem)
                            RequestAccess();
                        Cleanup();
                        break;
                }
            }

            // Presune na cil pod mysi. False = nebyl platny cil.
            private bool Move(Vector2 mousePosition)
            {
                int count = CountMove(mousePosition, out var target, out bool toWorld, out _);
                if (target != null && target != inventory)
                {
                    target.TryPaste(inventory, key, PasteMode.All, count);
                    return true;
                }
                if (toWorld)
                {
                    visualizer.primaryInventory.QueueDrop(inventory, key, count);
                    return true;
                }
                return false;
            }

            private void RequestAccess()
            {
                if (Game.Instance.InputController.ControlsInventory(visualizer.primaryInventory))
                    Game.Instance.InputController.RequestInventoryAccess(key);
            }

            public void Cancel()
            {
                if (Enabled)
                    Cleanup();
            }

            internal void ConcelIf(Inventory inventory)
            {
                if (Enabled && this.inventory == inventory)
                    Cancel();
            }

            private void Cleanup()
            {
                captured.ReleaseMouse();
                phase = Phase.None;
                limit = 0;
                if (setCountLabel != null)
                    SetNumHover(false);
                setCountLabel = null;
                visualizer.itemDragElement.transform.position = Vector3.left * 500;
            }
        }

        /// <summary>
        /// Tazeni tlacitka Fill / OF na jiny radek: hromadne presune vsechny druhy veci, ktere prosly filtrem (i odskrolovane).
        /// </summary>
        private class BulkDragManipulator
        {
            private bool enabled;
            private Inventory inventory;
            private PasteMode mode;
            private VisualElement captured;
            private InventoryVisualizer visualizer;

            public PasteMode Mode => mode;

            public void Start(MouseDownEvent evt, PasteMode mode, InventoryVisualizer visualizer)
            {
                this.visualizer = visualizer;
                this.mode = mode;
                inventory = visualizer.GetInventoryUnderMouse(evt.mousePosition);
                if (inventory == null)
                    return;

                enabled = true;
                evt.currentTarget.CaptureMouse();
                captured = evt.currentTarget as VisualElement;
                visualizer.bulkDragElement.MarkDirtyRepaint();      // obrazek zavisi na Mode
                visualizer.bulkDragElement.style.display = DisplayStyle.Flex;
                Continue(evt.mousePosition);
            }

            public void Continue(MouseMoveEvent evt)
            {
                if (enabled)
                    Continue(evt.mousePosition);
            }

            private void Continue(Vector2 mousePosition)
            {
                visualizer.bulkDragElement.style.translate = new Translate(mousePosition.x, mousePosition.y);
                int moveCount = CanPasteAll(visualizer.GetInventoryUnderMouse(mousePosition));
                SetBorderColor(visualizer.bulkDragElement, moveCount > 0 ? dropAllowedColor : dropBlockedColor);
                visualizer.bulkDragNum.text = NumberToString.Convert(moveCount);
            }

            public void Done(MouseUpEvent evt)
            {
                if (enabled)
                {
                    var target = visualizer.GetInventoryUnderMouse(evt.mousePosition);
                    if (target != null)
                        PasteAll(target);
                    Cancel();
                }
            }

            // kolik kusu by presunul PasteAll
            private int CanPasteAll(Inventory target)
            {
                if (target == null)
                    return 0;
                int count = 0;
                foreach (ref var slot in visualizer.slots.AsSpan())
                {
                    if (slot.Visible)
                        count += target.CanPaste(inventory, slot.Key, mode);
                }
                return count;
            }

            private void PasteAll(Inventory target)
            {
                foreach (ref var slot in visualizer.slots.AsSpan())
                {
                    if (slot.Visible)
                        target.TryPaste(inventory, slot.Key, mode);
                }
            }

            public void Cancel()
            {
                if (enabled)
                {
                    enabled = false;
                    captured.ReleaseMouse();
                    visualizer.bulkDragElement.style.display = DisplayStyle.None;
                }
            }

            public void ConcelIf(Inventory inventory)
            {
                if (enabled && this.inventory == inventory)
                    Cancel();
            }
        }

        private class ScrollManipulator
        {
            private bool enabled;
            private VisualElement captured;
            private InventoryVisualizer visualizer;


            public void Start(MouseDownEvent evt, bool capture, InventoryVisualizer visualizer)
            {
                this.visualizer = visualizer;
                enabled = true;
                if (capture)
                {
                    evt.currentTarget.CaptureMouse();
                    captured = evt.currentTarget as VisualElement;
                }
            }

            public void Continue(MouseMoveEvent evt)
            {
                if (enabled)
                {
                    var delta = evt.mouseDelta;
                    var scroller = visualizer.scrollView.horizontalScroller;
                    float newValue = scroller.value - delta.x;
                    newValue = Mathf.Clamp(newValue, scroller.lowValue, scroller.highValue);
                    scroller.value = newValue;
                }
            }



            public void Cancel()
            {
                if (enabled)
                {
                    captured?.ReleaseMouse();
                    captured = null;
                    enabled = false;
                }
            }
        }
    }
}
