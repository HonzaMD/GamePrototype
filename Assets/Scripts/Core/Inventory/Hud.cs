using Assets.Scripts.Bases;
using Assets.Scripts.Utils;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using UiLabel = UnityEngine.UIElements.Label;

namespace Assets.Scripts.Core.Inventory
{
    public partial class Hud : MonoBehaviour
    {
        public VisualTreeAsset ColumnTree;

        private UiLabel fpsLabel;
        private UiLabel debugModeLabel;
        private VisualElement cursorInfo;
        private UiLabel cursorLabel;
        private VisualElement cursorCosts;
        private string shownCursorText;
        private const string CursorCostMissingClass = "CursorCostMissing";
        private readonly List<(Label Material, int Count, bool Enough)> shownCosts = new();
        private readonly List<CostView> costViews = new();      // jen pribyvaji, prebytecne se skryji
        private DebugMode shownDebugMode;
        private VisualElement console;
        private VisualElement inventory;
        private VisualElement quickSlots;
        private VisualElement inventoryWindow;
        private VisualElement actionButtons;
        private Button shitButton;
        private Button sleepButton;
        private Button fastModeButton;
        private Button pauseButton;
        private bool shownSleeping;
        private bool shownInBase;
        private bool shownFastMode;
        private bool shownUserPause;
        private bool wasUserPause;
        private float fpsTimeStamp;
        private int framesCount;
        private float announcerDt;
        private bool wasFastMode;
        private InventoryVisualizer inventoryVisualizer;
        private Inventory controlledInventory;      // inventar ovladane postavy
        private bool inventoryOpen;                 // hrac si ho otevrel (I). Otevrene menu baze ma prednost
        private Label[] quickSlotKeys = new Label[10];
        private bool inventoryHovered;
        private bool actionButtonsHovered;
        private bool statusRowHovered;
        private const string StatusEntrySelectedClass = "StatusEntrySelected";
        private VisualElement statusRow;
        private bool statusRowDirty;
        private StatusEntryView[] statusViews = Array.Empty<StatusEntryView>();

        public Announcer Announcer { get; private set; }
        public Label SelectedInventoryKey => inventoryVisualizer.SelectedKey;
        public bool GuiInFocus => inventoryHovered || actionButtonsHovered || statusRowHovered || baseMenuHovered || baseCharactersHovered || (inventoryVisualizer != null && inventoryVisualizer.ItemDragActive);

        private void OnEnable()
        {
            var doc = GetComponent<UIDocument>();
            fpsLabel = doc.rootVisualElement.Q<UiLabel>("FpsLabel");
            debugModeLabel = doc.rootVisualElement.Q<UiLabel>("DebugModeLabel");
            shownDebugMode = DebugMode.None;
            debugModeLabel.style.display = DisplayStyle.None;
            cursorInfo = doc.rootVisualElement.Q<VisualElement>("CursorInfo");
            cursorInfo.style.display = DisplayStyle.None;
            cursorLabel = cursorInfo.Q<UiLabel>("CursorLabel");
            cursorLabel.style.display = DisplayStyle.None;
            cursorCosts = cursorInfo.Q<VisualElement>("CursorCosts");
            cursorCosts.Clear();
            shownCursorText = null;
            shownCosts.Clear();
            costViews.Clear();
            console = doc.rootVisualElement.Q<VisualElement>("Console");
            inventory = doc.rootVisualElement.Q<VisualElement>("Inventory");
            quickSlots = doc.rootVisualElement.Q<VisualElement>("QuickSlots");
            inventoryWindow = doc.rootVisualElement.Q<VisualElement>("InventoryWindow");
            var scrollView = inventoryWindow.Q<ScrollView>();
            var itemDragElement = doc.rootVisualElement.Q<VisualElement>("itemDragElement");
            var bulkDragElement = doc.rootVisualElement.Q<Button>("bulkDragElement");
            statusRow = doc.rootVisualElement.Q<VisualElement>("StatusRow");
            actionButtons = doc.rootVisualElement.Q<VisualElement>("ActionButtons");
            shitButton = actionButtons.Q<Button>("ShitButton");
            shitButton.clicked += () => Game.Instance.InputController.RequestShit();
            sleepButton = actionButtons.Q<Button>("SleepButton");
            sleepButton.clicked += () => Game.Instance.InputController.RequestSleepToggle();
            fastModeButton = actionButtons.Q<Button>("FastModeButton");
            fastModeButton.clicked += () => Game.Instance.ToggleFastMode();
            pauseButton = actionButtons.Q<Button>("PauseButton");
            pauseButton.clicked += () => Game.Instance.ToggleUserPause();
            shownSleeping = false;
            shownFastMode = false;
            shownUserPause = false;
            shownInBase = false;
            inventoryOpen = false;
            InitBases(doc.rootVisualElement);
            DisableFocus(doc.rootVisualElement);

            InitQuickSlots(quickSlots);
            inventoryWindow.style.display = DisplayStyle.None;
            var guiAreas = new[] { inventoryWindow, actionButtons, statusRow, quickSlots, baseMenu, baseCharactersPanel, baseDropdown };
            inventoryVisualizer = new InventoryVisualizer(inventory, inventoryWindow, ColumnTree, itemDragElement, bulkDragElement, scrollView, guiAreas);
            Announcer = new Announcer(doc.rootVisualElement);

            Application.logMessageReceived += Application_logMessageReceived;
            inventoryWindow.RegisterCallback<MouseEnterEvent>(evt => inventoryHovered = true);
            inventoryWindow.RegisterCallback<MouseLeaveEvent>(evt => inventoryHovered = false);
            actionButtons.RegisterCallback<MouseEnterEvent>(evt => actionButtonsHovered = true);
            actionButtons.RegisterCallback<MouseLeaveEvent>(evt => actionButtonsHovered = false);
            // StatusRow musi byt jen tak siroky jako obsah (align-self v UXML), jinak by blokoval kliky pres celou sirku
            statusRow.RegisterCallback<MouseEnterEvent>(evt => statusRowHovered = true);
            statusRow.RegisterCallback<MouseLeaveEvent>(evt => statusRowHovered = false);
        }

        private void OnDisable()
        {
            Application.logMessageReceived -= Application_logMessageReceived;
        }

        private void DisableFocus(VisualElement rootVisualElement)
        {
            foreach(var button in rootVisualElement.Query<Button>().Build())
            {
                button.focusable = false;
            }
        }

        private void InitQuickSlots(VisualElement quickSlots)
        {
            for (int i = 0; i < 10; i++)
            {
                string text = i == 9 ? "0" : NumberToString.Convert(i + 1);
                quickSlots.ElementAt(i).Q<UiLabel>(className: "QuickSlotKey").text = text;
                quickSlots.ElementAt(i).style.display = DisplayStyle.None;
            }
        }

        private void Application_logMessageReceived(string condition, string stackTrace, LogType type)
        {
            var label = console.ElementAt(0) as UiLabel;
            label.text = condition;
            label.BringToFront();
        }

        private void Update()
        {
            float wheel = Input.mouseScrollDelta.y;
            if (wheel != 0)
                inventoryVisualizer.ItemDragWheel(wheel > 0 ? 1 : -1, Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));

            framesCount++;
            fpsTimeStamp += Time.unscaledDeltaTime;
            if (fpsTimeStamp > 1)
            {
                fpsLabel.text = NumberToString.Convert((int)(framesCount / fpsTimeStamp));
                framesCount = 0;
                fpsTimeStamp = 0;
            }

            if (shownDebugMode != DebugModes.Mode)
            {
                shownDebugMode = DebugModes.Mode;
                debugModeLabel.text = DebugModes.Name;
                debugModeLabel.style.display = shownDebugMode != DebugMode.None ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (Input.GetKeyDown(KeyCode.I))
            {
                if (!TryLeaveBaseByKey())
                {
                    inventoryOpen = !inventoryOpen;
                    RefreshInventoryWindow();
                }
            }
            UpdateBaseMenuReach();

            // Rezimy meni vic zdroju (tlacitka, klavesa +, prepnuti postavy, smrt) - proto polling.
            var character = Game.Instance.InputController.Character;
            bool sleeping = character && character.IsSleeping;
            bool inBase = Game.Instance.InputController.ControlledBase;
            bool fastMode = Game.Instance.FastMode;
            bool userPause = Game.Instance.IsUserPaused;
            if (sleeping != shownSleeping || inBase != shownInBase || fastMode != shownFastMode || userPause != shownUserPause)
            {
                shownSleeping = sleeping;
                shownInBase = inBase;
                shownFastMode = fastMode;
                shownUserPause = userPause;
                sleepButton.text = sleeping ? "Vzbudit" : "Spát";
                sleepButton.EnableInClassList("InventoryButtonSelected", sleeping);
                fastModeButton.EnableInClassList("InventoryButtonSelected", fastMode);
                pauseButton.EnableInClassList("InventoryButtonSelected", userPause);
                // akce ve svete: v pauze by se stejne zahodily (Game.EndUserPause)
                sleepButton.SetEnabled(!userPause);
                shitButton.SetEnabled(!sleeping && !userPause);
                // baze nema telo ani ruce
                SetVisible(sleepButton, !inBase);
                SetVisible(shitButton, !inBase);
                SetVisible(quickSlots, !inBase);
                RefreshActionButtons();
            }

            // ve FastMode jen na vykreslovanych framech
            announcerDt += Time.unscaledDeltaTime;
            if (fastMode && !OnDemandRendering.willCurrentFrameRender)
                return;

            UpdateStatusRow();
            UpdateBaseMenu();
            if (fastMode)
                Announcer.Announce(Announcements.FastMode, AnnounceStyle.Info); // opakovane volani drzi zpravu bez fade
            else if (wasFastMode)
                Announcer.Remove(Announcements.FastMode, AnnounceStyle.Info);
            wasFastMode = fastMode;
            if (userPause)
                Announcer.Announce(Announcements.Pause, AnnounceStyle.Info);
            else if (wasUserPause)
                Announcer.Remove(Announcements.Pause, AnnounceStyle.Info);
            wasUserPause = userPause;
            Announcer.Update(announcerDt);
            announcerDt = 0;
        }

        // Akcni tlacitka jsou videt s inventarem a menu baze, a ve spanku, zrychlenem case a pauze vzdy - at je
        // jasne, v jakem rezimu hra je a jak ho vypnout.
        private void RefreshActionButtons()
        {
            bool visible = inventoryVisualizer.Visible || openBase || shownSleeping || shownFastMode || shownUserPause;
            actionButtons.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!visible)
                actionButtonsHovered = false;   // skryty panel nemusi poslat MouseLeave
        }

        /// <summary>Popis akce vedle mysi (null = zadny) a pod nim jeji cena. Vola InputController kazdy snimek.</summary>
        internal void ShowCursorInfo(string text, List<(Label Material, int Count, bool Enough)> costs)
        {
            bool visible = text != null || costs.Count > 0;
            cursorInfo.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;

            if (text != shownCursorText)
            {
                shownCursorText = text;
                cursorLabel.style.display = text != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (text != null)
                    cursorLabel.text = text;
            }
            if (!AreCostsShown(costs))
                RefreshCosts(costs);
            if (!visible)
                return;

            Vector2 mouse = Input.mousePosition;
            mouse.y = Screen.height - mouse.y;
            var pos = cursorInfo.parent.WorldToLocal(RuntimePanelUtils.ScreenToPanel(cursorInfo.panel, mouse));
            cursorInfo.style.translate = new Translate(pos.x, pos.y);     // odsazeni od kurzoru je v USS (.CursorInfo)
        }

        private bool AreCostsShown(List<(Label Material, int Count, bool Enough)> costs)
        {
            if (costs.Count != shownCosts.Count)
                return false;
            for (int i = 0; i < costs.Count; i++)
            {
                var cost = costs[i];
                var shown = shownCosts[i];
                if (cost.Material != shown.Material || cost.Count != shown.Count || cost.Enough != shown.Enough)
                    return false;
            }
            return true;
        }

        private void RefreshCosts(List<(Label Material, int Count, bool Enough)> costs)
        {
            shownCosts.Clear();
            shownCosts.AddRange(costs);

            while (costViews.Count < costs.Count)
                costViews.Add(new CostView(cursorCosts));
            for (int i = 0; i < costViews.Count; i++)
            {
                if (i < costs.Count)
                    costViews[i].Show(costs[i].Material, costs[i].Count, costs[i].Enough);
                else
                    costViews[i].Hide();
            }
        }

        // Jeden material v cene u mysi: pocet a ikona.
        private sealed class CostView
        {
            private readonly VisualElement root;
            private readonly UiLabel count;
            private readonly VisualElement icon;

            public CostView(VisualElement parent)
            {
                root = new VisualElement { pickingMode = PickingMode.Ignore };
                root.AddToClassList("CursorCost");
                count = new UiLabel { pickingMode = PickingMode.Ignore };
                count.AddToClassList("CursorCostNum");
                icon = new VisualElement { pickingMode = PickingMode.Ignore };
                icon.AddToClassList("CursorCostIcon");
                root.Add(count);
                root.Add(icon);
                parent.Add(root);
            }

            public void Show(Label material, int number, bool enough)
            {
                root.style.display = DisplayStyle.Flex;
                count.text = NumberToString.Convert(number);
                count.EnableInClassList(CursorCostMissingClass, !enough);
                icon.style.backgroundImage = new StyleBackground(material.GetSettings().Icon);
            }

            public void Hide() => root.style.display = DisplayStyle.None;
        }

        internal void SetupInventory(Inventory inventory)
        {
            controlledInventory = inventory;
            RefreshInventoryWindow();
        }

        // Okno ukazuje inventar ovladane postavy, s otevrenym menu baze radky vybrane v menu.
        private void RefreshInventoryWindow()
        {
            bool visible = openBase ? baseRows[0] : inventoryOpen;

            if (openBase)
                inventoryVisualizer.SetupBase(openBase.Inventory, baseRows[0], baseRows[1], openBase.Name);
            else
                inventoryVisualizer.Setup(controlledInventory);
            RefreshRowButtons();
            if (visible != inventoryVisualizer.Visible)
            {
                inventoryVisualizer.CancelManipulators();
                inventoryVisualizer.Visible = visible;
                SetVisible(inventoryWindow, visible);
                if (visible)
                    inventoryVisualizer.SetupIfDirty();
                else
                    inventoryHovered = false;   // skryty panel nemusi poslat MouseLeave
            }
            RefreshActionButtons();
        }

        internal bool IsControlledInventoryShown => controlledInventory && inventoryVisualizer.Visible && !openBase;

        private static void SetVisible(VisualElement e, bool visible) => e.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;

        public void UpdateQuickSlot(int index, Label key, int count) 
        {
            index += 9;
            if (index < 0)
                index = 9;
            var cell = quickSlots.ElementAt(index);
            if (key != null)
            {                
                cell.Q<UiLabel>(className: "InventoryNum").text = NumberToString.Convert(count);
                if (quickSlotKeys[index] != key)
                {
                    cell.style.display = DisplayStyle.Flex;
                    cell.Q(className: "QuickSlotImage").style.backgroundImage = new StyleBackground(key.GetSettings().Icon);
                }
            }
            else if (quickSlotKeys[index] != null)
            {
                cell.style.display = DisplayStyle.None;
            }
            quickSlotKeys[index] = key;
        }

        /// <summary>Zmenil se seznam postav, bazi, nebo kdo je v bazi.</summary>
        public void InvalidateStatusRow()
        {
            statusRowDirty = true;
            baseDropdownDirty = true;
            baseMenuDirty = true;
        }

        private void UpdateStatusRow()
        {
            var ic = Game.Instance.InputController;
            var chars = ic.Characters;

            if (statusRowDirty)
            {
                statusRowDirty = false;
                RebuildStatusRow(chars, ic);
            }

            bool detail = inventoryVisualizer.Visible;
            for (int i = 0; i < chars.Count; i++)
                statusViews[i].Update(chars[i].Status, chars[i] == ic.Character, detail);
            UpdateBaseStatus(ic);
        }

        private void RebuildStatusRow(List<Character3> chars, InputController ic)
        {
            statusRow.Clear();
            statusViews = new StatusEntryView[chars.Count];

            for (int i = 0; i < chars.Count; i++)
            {
                var view = new StatusEntryView(chars[i].Status);
                var character = chars[i];
                view.Entry.RegisterCallback<ClickEvent>(evt =>
                {
                    CloseBaseDropdown();
                    if (ic.CanSwitchControl)
                        ic.Control(character);
                });
                // UI Toolkit kresli v poradi deti. StatusRow je row-reverse => prvni postava je posledni dite a jeji tooltip
                // se kresli nad dalsimi postavami. Ze stejneho duvodu je StatusRow v Top (column-reverse) az za inventarem.
                statusRow.Insert(0, view.Entry);
                statusViews[i] = view;
            }
            statusRow.Insert(0, baseStatus);    // uplne vpravo, v Tab cyklu je za posledni postavou
        }

        /// <summary>
        /// Polozka postavy ve StatusRow. Strucny rezim: zdravi, energie, varovani. Detail (otevreny inventar): navic Food, SleepEnergy, Waste.
        /// </summary>
        private sealed class StatusEntryView
        {
            public readonly VisualElement Entry;
            private readonly StatusBar health;
            private readonly StatusBar energy;
            private readonly VisualElement detail;
            private readonly StatusBar food;
            private readonly StatusBar sleepEnergy;
            private readonly StatusBar waste;
            private readonly VisualElement warnings;
            private readonly VisualElement hungry;
            private readonly VisualElement needSleep;
            private readonly VisualElement needShit;

            public StatusEntryView(Status status)
            {
                Entry = new VisualElement();
                Entry.AddToClassList("StatusEntry");

                var left = new VisualElement();
                left.AddToClassList("StatusLeft");

                var icon = new VisualElement();
                icon.AddToClassList("StatusIcon");
                if (status.Icon != null)
                    icon.style.backgroundImage = new StyleBackground(status.Icon);
                left.Add(icon);

                var nameLabel = new UiLabel();
                nameLabel.AddToClassList("StatusName");
                nameLabel.text = status.Name ?? "";
                left.Add(nameLabel);

                Entry.Add(left);

                health = new StatusBar(Entry, "StatusFillHealth", "Zdraví:");
                energy = new StatusBar(Entry, "StatusFillEnergy", "Energie:");

                detail = new VisualElement();
                detail.AddToClassList("StatusDetail");
                Entry.Add(detail);
                food = new StatusBar(detail, "StatusFillFood", "Jídlo:");
                sleepEnergy = new StatusBar(detail, "StatusFillSleep", "Spánek:");
                waste = new StatusBar(detail, "StatusFillWaste", "Hnědá:");

                warnings = new VisualElement();
                warnings.AddToClassList("StatusWarnings");
                Entry.Add(warnings);
                hungry = AddWarning("StatusFillFood", "Potřebuješ jíst.");
                needSleep = AddWarning("StatusFillSleep", "Potřebuješ spát.");
                needShit = AddWarning("StatusFillWaste", "Potřebuješ na záchod.");
            }

            private VisualElement AddWarning(string colorClass, string text)
            {
                var w = new VisualElement();
                w.AddToClassList("StatusWarning");
                w.AddToClassList(colorClass);
                AddTooltip(w, text);
                warnings.Add(w);
                return w;
            }

            public void Update(Status status, bool selected, bool showDetail)
            {
                Entry.EnableInClassList(StatusEntrySelectedClass, selected);

                float max = status.MaxHealth;
                health.SetFraction(max > 0 ? status.CurrentHealth / max : 0, status.CurrentHealth);
                energy.SetSegmented(status.Energy);

                SetVisible(detail, showDetail);
                if (showDetail)
                {
                    food.SetSegmented(status.Food);
                    sleepEnergy.SetSegmented(status.SleepEnergy);
                    waste.SetSegmented(status.Waste);
                }

                bool isHungry = status.Hungry;
                bool isSleepy = status.NeedSleep;
                bool isFull = status.NeedShit || status.IsOverEated;
                SetVisible(hungry, isHungry);
                SetVisible(needSleep, isSleepy);
                SetVisible(needShit, isFull);
                SetVisible(warnings, isHungry || isSleepy || isFull);
            }
        }

        /// <summary>
        /// Tooltip zobrazeny pri hoveru nad parentem (viz USS). Staticky text se nastavi jednou; promennou cast lze pridat dalsim labelem do vraceneho kontejneru.
        /// </summary>
        // TODO, pokud predelame tooltipy na neco robustnejsiho. Predelat i zde.
        private static VisualElement AddTooltip(VisualElement parent, string text)
        {
            var tooltip = new VisualElement();
            tooltip.AddToClassList("StatusTooltip");
            tooltip.pickingMode = PickingMode.Ignore;
            tooltip.Add(CreateTooltipText(text));
            parent.Add(tooltip);
            return tooltip;
        }

        private static UiLabel CreateTooltipText(string text)
        {
            var label = new UiLabel(text);
            label.AddToClassList("StatusTooltipText");
            label.pickingMode = PickingMode.Ignore;
            return label;
        }

        /// <summary>
        /// Svisly bar. Bud jeden segment 0..max (SetFraction), nebo segmenty po 100 vedle sebe, ktere se objevuji a mizi podle hodnoty a plni se zleva (SetSegmented).
        /// </summary>
        private sealed class StatusBar
        {
            private const float SegmentSize = 100;
            private readonly VisualElement root;
            private readonly string fillClass;
            private readonly UiLabel label;
            private readonly List<VisualElement> segments = new();
            private readonly List<VisualElement> fills = new();
            private readonly List<int> shownFills = new();
            private int shownSegments;
            private int shownValue = int.MinValue;

            public StatusBar(VisualElement parent, string fillClass, string caption)
            {
                this.fillClass = fillClass;
                root = new VisualElement();
                root.AddToClassList("StatusBar");
                // caption a cislo jako 2 labely, cislo z cache NumberToString => bez alokaci
                label = CreateTooltipText("");
                label.AddToClassList("StatusTooltipValue");
                AddTooltip(root, caption).Add(label);
                parent.Add(root);
            }

            public void SetFraction(float fraction, float value)
            {
                SetSegmentCount(1);
                SetFill(0, fraction);
                SetLabel(value);
            }

            public void SetSegmented(float value)
            {
                int count = Mathf.Max(1, Mathf.CeilToInt(value / SegmentSize));
                SetSegmentCount(count);
                for (int i = 0; i < count; i++)
                    SetFill(i, (value - i * SegmentSize) / SegmentSize);
                SetLabel(value);
            }

            private void SetSegmentCount(int count)
            {
                if (count == shownSegments)
                    return;
                while (segments.Count < count)
                {
                    var segment = new VisualElement();
                    segment.AddToClassList("StatusBarSegment");
                    var fill = new VisualElement();
                    fill.AddToClassList("StatusBarFill");
                    fill.AddToClassList(fillClass);
                    segment.Add(fill);
                    root.Insert(segments.Count, segment); // tooltip zustava posledni, kresli se navrch
                    segments.Add(segment);
                    fills.Add(fill);
                    shownFills.Add(-1);
                }
                for (int i = 0; i < segments.Count; i++)
                    segments[i].style.display = i < count ? DisplayStyle.Flex : DisplayStyle.None;
                shownSegments = count;
            }

            // Hodnoty se meni kazdy snimek a kazdy zapis vysky vyvola layout, proto jen po celych pixelech.
            private void SetFill(int index, float fraction)
            {
                fraction = Mathf.Clamp01(fraction);
                float barHeight = root.layout.height;
                if (!(barHeight > 0))       // pred prvnim layoutem neni vyska znama (0 nebo NaN)
                {
                    shownFills[index] = -1;
                    fills[index].style.height = Length.Percent(fraction * 100f);
                    return;
                }

                int fill = Mathf.RoundToInt(fraction * barHeight);
                if (fill != shownFills[index])
                {
                    shownFills[index] = fill;
                    fills[index].style.height = fill;
                }
            }

            private void SetLabel(float value)
            {
                int v = (int)value;
                if (v != shownValue)
                {
                    shownValue = v;
                    label.text = NumberToString.Convert(v);
                }
            }
        }
    }
}
