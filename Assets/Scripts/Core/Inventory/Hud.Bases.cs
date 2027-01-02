using Assets.Scripts.Stuff;
using Assets.Scripts.Utils;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using UiLabel = UnityEngine.UIElements.Label;

namespace Assets.Scripts.Core.Inventory
{
    // Baze v HUDu: ikona primarni baze ve StatusRow s nabidkou vsech bazi a menu baze.
    public partial class Hud
    {
        private VisualElement baseStatus;           // ikona primarni baze a pod ni nabidka
        private BaseStatusView primaryBaseView;
        private VisualElement baseDropdown;
        private BaseStatusView[] dropdownViews = Array.Empty<BaseStatusView>();    // stejne poradi jako InputController.Bases
        private bool baseDropdownOpen;
        private bool baseDropdownDirty;

        private VisualElement baseMenu;
        private VisualElement baseCharacters;
        private Button stayInBaseButton;
        private Button leaveBaseButton;             // na miste stayInBaseButton, kdyz se neovlada postava
        private bool baseMenuHovered;
        private bool baseMenuDirty;
        private StatusEntryView[] sleeperViews = Array.Empty<StatusEntryView>();
        private Base openBase;                      // baze, jejiz menu je otevrene

        private VisualElement baseCharactersPanel;  // pod oknem inventare, zbytek menu je nad nim
        private bool baseCharactersHovered;
        private VisualElement baseChests;
        private Button setPrimaryButton;
        private ChestEntryView[] chestViews = Array.Empty<ChestEntryView>();
        private VisualElement rowButtonsHeader;     // prohozeni radku
        private VisualElement rowButtons;           // sipky u radku
        private readonly Inventory[] baseRows = new Inventory[2];       // ruzne a pokud to jde, tak oba. Druhy bez prvniho byt nesmi
        private List<Inventory> baseInventories = new();                // vse v openBase, poradi pro sipky: truhly, postavy
        private List<Inventory> baseInventoriesOld = new();
        private Inventory shownPrimary;

        private void InitBases(VisualElement root)
        {
            openBase = null;
            ClearBaseRows();
            baseDropdownOpen = false;
            InvalidateStatusRow();

            baseStatus = new VisualElement();
            primaryBaseView = new BaseStatusView();
            primaryBaseView.Entry.RegisterCallback<ClickEvent>(evt => ToggleBaseDropdown());
            baseStatus.Add(primaryBaseView.Entry);
            baseDropdown = new VisualElement();
            baseDropdown.AddToClassList("BaseDropdown");
            SetVisible(baseDropdown, false);
            baseStatus.Add(baseDropdown);

            baseMenu = root.Q<VisualElement>("BaseMenu");
            baseChests = baseMenu.Q<VisualElement>("BaseChests");
            setPrimaryButton = baseMenu.Q<Button>("SetPrimaryButton");
            setPrimaryButton.clicked += () => openBase.SetPrimaryInventory(FindShownChest());
            baseCharactersPanel = root.Q<VisualElement>("BaseCharactersPanel");
            baseCharacters = baseCharactersPanel.Q<VisualElement>("BaseCharacters");
            stayInBaseButton = baseCharactersPanel.Q<Button>("StayInBaseButton");
            stayInBaseButton.clicked += () => Game.Instance.InputController.RequestStayInBase(openBase);
            leaveBaseButton = baseCharactersPanel.Q<Button>("LeaveBaseButton");
            leaveBaseButton.clicked += () =>
            {
                var character = FindShownCharacter();
                if (character)
                    Game.Instance.InputController.RequestReleaseFromBase(character);
            };
            SetVisible(baseMenu, false);
            baseMenu.RegisterCallback<MouseEnterEvent>(evt => baseMenuHovered = true);
            baseMenu.RegisterCallback<MouseLeaveEvent>(evt => baseMenuHovered = false);
            SetVisible(baseCharactersPanel, false);
            baseCharactersPanel.RegisterCallback<MouseEnterEvent>(evt => baseCharactersHovered = true);
            baseCharactersPanel.RegisterCallback<MouseLeaveEvent>(evt => baseCharactersHovered = false);

            rowButtonsHeader = root.Q<VisualElement>("RowButtonsHeader");
            rowButtonsHeader.Q<Button>("SwapRowsButton").clicked += SwapRows;
            rowButtons = root.Q<VisualElement>("RowButtons");
            for (int i = 0; i < baseRows.Length; i++)
            {
                int row = i;
                rowButtons.ElementAt(i).Q<Button>("prevButton").clicked += () => StepRow(row, -1);
                rowButtons.ElementAt(i).Q<Button>("nextButton").clicked += () => StepRow(row, 1);
            }
        }

        private void ToggleBaseDropdown()
        {
            baseDropdownOpen = !baseDropdownOpen;
            SetVisible(baseDropdown, baseDropdownOpen);
        }

        private void CloseBaseDropdown()
        {
            if (baseDropdownOpen)
                ToggleBaseDropdown();
        }

        private void UpdateBaseStatus(InputController ic)
        {
            SetVisible(baseStatus, ic.PrimaryBase);
            if (!ic.PrimaryBase || Input.GetMouseButtonDown(0) && !statusRowHovered)
                CloseBaseDropdown();
            if (!ic.PrimaryBase)
                return;

            primaryBaseView.Update(ic.PrimaryBase, ic.ControlledBase == ic.PrimaryBase);
            if (!baseDropdownOpen)
                return;

            if (baseDropdownDirty)
            {
                baseDropdownDirty = false;
                RebuildBaseDropdown(ic);
            }
            for (int i = 0; i < dropdownViews.Length; i++)
                dropdownViews[i].Update(ic.Bases[i], ic.PrimaryBase == ic.Bases[i]);
        }

        // Mrizka co nejblizsi ctverci
        private void RebuildBaseDropdown(InputController ic)
        {
            baseDropdown.Clear();
            int count = ic.Bases.Count;
            int columns = Mathf.CeilToInt(Mathf.Sqrt(count));
            dropdownViews = new BaseStatusView[count];
            VisualElement row = null;
            for (int i = 0; i < count; i++)
            {
                if (i % columns == 0)
                {
                    row = new VisualElement();
                    row.AddToClassList("BaseDropdownRow");
                    baseDropdown.Add(row);
                }
                var pylon = ic.Bases[i];
                var view = new BaseStatusView();
                view.Entry.RegisterCallback<ClickEvent>(evt =>
                {
                    if (!ic.CanSwitchControl)
                        return;
                    CloseBaseDropdown();
                    statusRowHovered = false;   // skryty panel nemusi poslat MouseLeave
                    ic.Control(pylon);
                });
                row.Add(view.Entry);
                dropdownViews[i] = view;
            }
        }

        internal void OpenBaseMenu(Base pylon)
        {
            if (openBase == pylon)
                return;
            openBase = pylon;
            ClearBaseRows();
            pylon.GetInventories(baseInventories);
            shownPrimary = pylon.Inventory;
            FillRows();
            baseMenuDirty = true;
            SetVisible(baseMenu, true);
            SetVisible(baseCharactersPanel, true);
            RefreshInventoryWindow();
        }

        /// <summary>Menu otevrela postava klikem na pylon. Nahradi jeji inventar, po zavreni se uz sam neukaze.</summary>
        internal void OpenBaseMenuByCharacter(Base pylon)
        {
            inventoryOpen = false;
            OpenBaseMenu(pylon);
        }

        internal void CloseBaseMenu()
        {
            if (!openBase)
                return;
            openBase = null;
            ClearBaseRows();
            baseMenuHovered = false;            // skryty panel nemusi poslat MouseLeave
            baseCharactersHovered = false;
            SetVisible(baseMenu, false);
            SetVisible(baseCharactersPanel, false);
            RefreshInventoryWindow();
        }

        internal void CloseBaseMenu(Base pylon)
        {
            if (openBase == pylon)
                CloseBaseMenu();
        }

        private void ClearBaseRows()
        {
            baseRows.AsSpan().Clear();
            baseInventories.Clear();
            shownPrimary = null;
        }

        /// <summary>Vola baze hned pri zmene truhel a postav - umirajici vzapeti zahodi inventar.</summary>
        internal void BaseInventoriesChanged(Base pylon)
        {
            if (openBase != pylon)
                return;

            (baseInventories, baseInventoriesOld) = (baseInventoriesOld, baseInventories);
            baseInventories.Clear();
            pylon.GetInventories(baseInventories);
            if (shownPrimary == pylon.Inventory && AreSame(baseInventories, baseInventoriesOld))
                return;

            shownPrimary = pylon.Inventory;
            for (int row = 0; row < baseRows.Length; row++)
            {
                if (baseRows[row] && !baseInventories.Contains(baseRows[row]))
                    baseRows[row] = FindNext(baseInventoriesOld, baseRows[row], 1, baseRows[1 - row]);
            }
            FillRows();
            baseMenuDirty = true;
            RefreshInventoryWindow();
        }

        private static bool AreSame(List<Inventory> a, List<Inventory> b)
        {
            if (a.Count != b.Count)
                return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i] != b[i])
                    return false;
            }
            return true;
        }

        // Dalsi inventar v poradi order, ktery v bazi porad je a neni na druhem radku. Null = zadny neni.
        private Inventory FindNext(List<Inventory> order, Inventory from, int dir, Inventory other)
        {
            int count = order.Count;
            int index = order.IndexOf(from);
            for (int i = 1; i < count; i++)
            {
                index = (index + dir + count) % count;
                if (order[index] != other && baseInventories.Contains(order[index]))
                    return order[index];
            }
            return null;
        }

        // Prazdne radky: nahoru primarni truhla, dolu prvni postava, kdyz nejsou, tak prvni volny v poradi.
        private void FillRows()
        {
            if (!baseRows[0])
                (baseRows[0], baseRows[1]) = (baseRows[1], null);
            if (!baseRows[0])
                baseRows[0] = openBase.Inventory ? openBase.Inventory : FindFree(0);
            if (!baseRows[1])
                baseRows[1] = FindFree(openBase.ChestCount);
        }

        // Prvni nezobrazeny inventar od start, dokola.
        private Inventory FindFree(int start)
        {
            int count = baseInventories.Count;
            for (int i = 0; i < count; i++)
            {
                var inv = baseInventories[(start + i) % count];
                if (!IsInRow(inv))
                    return inv;
            }
            return null;
        }

        private bool IsInRow(Inventory inv) => baseRows[0] == inv || baseRows[1] == inv;

        private void StepRow(int row, int dir)
        {
            var next = FindNext(baseInventories, baseRows[row], dir, baseRows[1 - row]);
            if (!next)
                return;
            baseRows[row] = next;
            RefreshInventoryWindow();
        }

        private void SwapRows()
        {
            if (!baseRows[1])
                return;
            (baseRows[0], baseRows[1]) = (baseRows[1], baseRows[0]);
            RefreshInventoryWindow();
        }

        /// <summary>Postava prave vesla do baze s otevrenym menu: ukaze jeji inventar, pokud uz videt neni.</summary>
        internal void ShowNewSleeper(Character3 character)
        {
            if (!IsInRow(character.Inventory))
                ShowInRow(1, character.Inventory);
        }

        // Truhla, ktera je videt. Horni radek ma prednost, null = zadna.
        private Inventory FindShownChest()
        {
            foreach (var inv in baseRows)
            {
                if (inv && openBase.IsChest(inv))
                    return inv;
            }
            return null;
        }

        // Postava, jejiz inventar je videt. Dolni radek ma prednost, null = zadna.
        private Character3 FindShownCharacter()
        {
            for (int row = baseRows.Length - 1; row >= 0; row--)
            {
                for (int i = 0; i < openBase.CharacterCount; i++)
                {
                    var character = openBase.GetCharacter(i);
                    if (character.Inventory == baseRows[row])
                        return character;
                }
            }
            return null;
        }

        // Uz zobrazeny inventar radky prohodi, at je na kteremkoliv.
        private void ShowInRow(int row, Inventory inv)
        {
            if (!baseInventories.Contains(inv))
                return;
            if (IsInRow(inv))
            {
                SwapRows();
            }
            else
            {
                baseRows[row] = inv;
                RefreshInventoryWindow();
            }
        }

        // Sipky a prohozeni jsou jen v menu baze.
        private void RefreshRowButtons()
        {
            SetVisible(rowButtonsHeader, openBase);
            SetVisible(rowButtons, openBase);
            if (!openBase)
                return;
            rowButtonsHeader.SetEnabled(baseRows[1]);
            rowButtons.SetEnabled(baseInventories.Count > baseRows.Length);
            SetVisible(rowButtons.ElementAt(1), baseRows[1]);
        }

        // Klavesa I s menu baze. False = menu neni otevrene, klavesa patri inventari.
        private bool TryLeaveBaseByKey()
        {
            if (!openBase)
                return false;

            var ic = Game.Instance.InputController;
            if (!ic.ControlledBase)
            {
                CloseBaseMenu();
            }
            else if (ic.CanSwitchControl)
            {
                inventoryOpen = false;
                ic.ReturnToCharacter();
            }
            return true;
        }

        // Menu otevrene klikem na pylon se zavre, kdyz postava odejde (nebo zanikne).
        private void UpdateBaseMenuReach()
        {
            var ic = Game.Instance.InputController;
            if (openBase && !ic.ControlledBase && !(ic.Character && openBase.IsInMenuReach(ic.Character)))
                CloseBaseMenu();
        }

        private void UpdateBaseMenu()
        {
            if (!openBase)
                return;

            var ic = Game.Instance.InputController;
            SetVisible(stayInBaseButton, ic.Character);
            SetVisible(leaveBaseButton, !ic.Character);
            bool canAct = ic.CanSwitchControl && !Game.Instance.IsUserPaused;
            stayInBaseButton.SetEnabled(canAct);
            leaveBaseButton.SetEnabled(canAct && FindShownCharacter());

            if (baseMenuDirty)
            {
                baseMenuDirty = false;
                RebuildChests();
                RebuildSleepers(ic);
            }
            var shownChest = FindShownChest();
            setPrimaryButton.SetEnabled(shownChest && shownChest != openBase.Inventory);
            for (int i = 0; i < chestViews.Length; i++)
            {
                var chest = openBase.GetChest(i);
                chestViews[i].Update(IsInRow(chest), chest == openBase.Inventory);
            }
            for (int i = 0; i < sleeperViews.Length; i++)
            {
                var character = openBase.GetCharacter(i);
                sleeperViews[i].Update(character.Status, IsInRow(character.Inventory), true);
            }
        }

        private void RebuildChests()
        {
            baseChests.Clear();
            chestViews = new ChestEntryView[openBase.ChestCount];
            for (int i = 0; i < chestViews.Length; i++)
            {
                var chest = openBase.GetChest(i);
                var view = new ChestEntryView(chest);
                view.Entry.RegisterCallback<ClickEvent>(evt => ShowInRow(0, chest));
                baseChests.Add(view.Entry);
                chestViews[i] = view;
            }
        }

        private void RebuildSleepers(InputController ic)
        {
            baseCharacters.Clear();
            sleeperViews = new StatusEntryView[openBase.CharacterCount];
            for (int i = 0; i < sleeperViews.Length; i++)
            {
                var character = openBase.GetCharacter(i);
                var view = new StatusEntryView(character.Status);
                view.Entry.RegisterCallback<ClickEvent>(evt =>
                {
                    if (evt.clickCount == 2)
                        ic.RequestReleaseFromBase(character);
                    else
                        ShowInRow(1, character.Inventory);
                });
                baseCharacters.Insert(0, view.Entry);   // row-reverse, viz RebuildStatusRow
                sleeperViews[i] = view;
            }
        }

        /// <summary>Polozka truhly v menu baze: ikona a jmeno.</summary>
        private sealed class ChestEntryView
        {
            public readonly VisualElement Entry;

            public ChestEntryView(Inventory chest)
            {
                Entry = new VisualElement();
                Entry.AddToClassList("StatusEntry");
                var left = new VisualElement();
                left.AddToClassList("StatusLeft");
                var icon = new VisualElement();
                icon.AddToClassList("StatusIcon");
                icon.style.backgroundImage = new StyleBackground(chest.Icon);
                left.Add(icon);
                var nameLabel = new UiLabel(chest.Name);
                nameLabel.AddToClassList("StatusName");
                left.Add(nameLabel);
                Entry.Add(left);
            }

            public void Update(bool selected, bool primary)
            {
                Entry.EnableInClassList(StatusEntrySelectedClass, selected);
                Entry.EnableInClassList("BaseChestPrimary", primary);
            }
        }

        /// <summary>
        /// Polozka baze: ikona, jmeno, pocet postav / posteli a varovani, kdyz neni uzavrena.
        /// </summary>
        private sealed class BaseStatusView
        {
            public readonly VisualElement Entry;
            private readonly VisualElement icon;
            private readonly UiLabel nameLabel;
            private readonly UiLabel count;
            private readonly VisualElement warnings;
            private Base shownBase;
            private int shownCharacters = -1;
            private int shownBeds = -1;

            public BaseStatusView()
            {
                Entry = new VisualElement();
                Entry.AddToClassList("StatusEntry");

                var left = new VisualElement();
                left.AddToClassList("StatusLeft");
                icon = new VisualElement();
                icon.AddToClassList("StatusIcon");
                left.Add(icon);
                nameLabel = new UiLabel();
                nameLabel.AddToClassList("StatusName");
                left.Add(nameLabel);
                Entry.Add(left);

                count = new UiLabel();
                count.AddToClassList("BaseCount");
                Entry.Add(count);

                warnings = new VisualElement();
                warnings.AddToClassList("StatusWarnings");
                var broken = new VisualElement();
                broken.AddToClassList("StatusWarning");
                broken.AddToClassList("StatusFillBroken");
                AddTooltip(broken, "Základna není uzavřená.");
                warnings.Add(broken);
                Entry.Add(warnings);
            }

            public void Update(Base pylon, bool selected)
            {
                Entry.EnableInClassList(StatusEntrySelectedClass, selected);
                if (shownBase != pylon)
                {
                    shownBase = pylon;
                    icon.style.backgroundImage = new StyleBackground(pylon.Icon);
                    nameLabel.text = pylon.Name;
                }
                if (shownCharacters != pylon.CharacterCount || shownBeds != pylon.BedCount)
                {
                    shownCharacters = pylon.CharacterCount;
                    shownBeds = pylon.BedCount;
                    count.text = $"{shownCharacters}/{shownBeds}";
                }
                SetVisible(warnings, !pylon.IsEnclosed);
            }
        }
    }
}
