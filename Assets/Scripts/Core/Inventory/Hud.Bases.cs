using Assets.Scripts.Stuff;
using Assets.Scripts.Utils;
using System;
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
        private bool baseMenuHovered;
        private bool baseMenuDirty;
        private StatusEntryView[] sleeperViews = Array.Empty<StatusEntryView>();
        private Base openBase;                      // baze, jejiz menu je otevrene
        private Character3 selectedSleeper;         // jeho inventar je videt pod menu

        private void InitBases(VisualElement root)
        {
            openBase = null;
            selectedSleeper = null;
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
            baseCharacters = baseMenu.Q<VisualElement>("BaseCharacters");
            stayInBaseButton = baseMenu.Q<Button>("StayInBaseButton");
            stayInBaseButton.clicked += () => Game.Instance.InputController.RequestStayInBase(openBase);
            SetVisible(baseMenu, false);
            baseMenu.RegisterCallback<MouseEnterEvent>(evt => baseMenuHovered = true);
            baseMenu.RegisterCallback<MouseLeaveEvent>(evt => baseMenuHovered = false);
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
            selectedSleeper = null;
            baseMenuDirty = true;
            SetVisible(baseMenu, true);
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
            selectedSleeper = null;
            baseMenuHovered = false;            // skryty panel nemusi poslat MouseLeave
            SetVisible(baseMenu, false);
            RefreshInventoryWindow();
        }

        internal void CloseBaseMenu(Base pylon)
        {
            if (openBase == pylon)
                CloseBaseMenu();
        }

        /// <summary>Vola se hned pri odpojeni - umirajici postava vzapeti zahodi inventar.</summary>
        internal void CharacterLeftBase(Character3 character)
        {
            if (selectedSleeper == character)
                SelectSleeper(null);
        }

        private void SelectSleeper(Character3 character)
        {
            selectedSleeper = character;
            RefreshInventoryWindow();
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
            stayInBaseButton.SetEnabled(ic.CanSwitchControl && !Game.Instance.IsUserPaused);

            if (baseMenuDirty)
            {
                baseMenuDirty = false;
                RebuildSleepers(ic);
            }
            for (int i = 0; i < sleeperViews.Length; i++)
            {
                var character = openBase.GetCharacter(i);
                sleeperViews[i].Update(character.Status, character == selectedSleeper, true);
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
                        SelectSleeper(character);
                });
                baseCharacters.Insert(0, view.Entry);   // row-reverse, viz RebuildStatusRow
                sleeperViews[i] = view;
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
