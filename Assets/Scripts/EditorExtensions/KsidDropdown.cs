#if UNITY_EDITOR
using Assets.Scripts.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace Assets.Scripts.EditorExtensions
{
    // Vyber Ksid: filtr podle substringu + abecedni seznam se scrollbarem.
    // Sipky, PgUp/PgDn posouvaji vyber, Enter potvrdi, Esc zavre.
    public class KsidDropdown : PopupWindowContent
    {
        private const float MinWidth = 240;
        private const float ListHeight = 400;
        private const float RowHeight = 18;
        private const float SearchHeight = 24;
        private const float ScrollbarWidth = 14;

        private static readonly Color SelectedColor = new(0.17f, 0.36f, 0.53f);

        private readonly List<Item> items;
        private readonly List<Item> filtered = new();
        private readonly Ksid? current;
        private readonly Action<Ksid> onSelected;
        private readonly SearchField searchField = new() { autoSetFocusOnFindCommand = false };
        private readonly float width;

        private string filter = "";
        private int selected;
        private Vector2 scroll;

        private readonly struct Item
        {
            public readonly Ksid Ksid;
            public readonly string Name;

            public Item(Ksid ksid)
            {
                Ksid = ksid;
                Name = ksid.ToString();
            }
        }

        public KsidDropdown(IEnumerable<Ksid> items, Ksid? current, Action<Ksid> onSelected, float width = 0)
        {
            this.items = items.Select(k => new Item(k)).OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
            this.current = current;
            this.onSelected = onSelected;
            this.width = Mathf.Max(width, MinWidth);
            ApplyFilter();
        }

        // Tlacitko s aktualni hodnotou, klik otevre vyber.
        public static void Button(Rect rect, Ksid value, bool mixed, Action<Ksid> onSelected)
        {
            var content = mixed ? new GUIContent("\u2014") : new GUIContent(value.ToString());
            if (EditorGUI.DropdownButton(rect, content, FocusType.Keyboard, EditorStyles.popup))
            {
                var all = (Ksid[])Enum.GetValues(typeof(Ksid));
                PopupWindow.Show(rect, new KsidDropdown(all, mixed ? null : value, onSelected, rect.width));
            }
        }

        public override Vector2 GetWindowSize() => new(width, SearchHeight + ListHeight);

        public override void OnOpen()
        {
            editorWindow.wantsMouseMove = true;
            searchField.SetFocus();
        }

        public override void OnGUI(Rect rect)
        {
            // Pred vyhledavacim polem, jinak by klavesy spolklo.
            HandleKeyboard(Event.current);

            var newFilter = searchField.OnGUI(new Rect(rect.x + 4, rect.y + 4, rect.width - 8, SearchHeight - 6), filter);
            if (newFilter != filter)
            {
                filter = newFilter;
                ApplyFilter();
                editorWindow.Repaint();
            }

            DrawList(new Rect(rect.x, rect.y + SearchHeight, rect.width, rect.height - SearchHeight));
        }

        private void ApplyFilter()
        {
            var text = filter.Trim();
            filtered.Clear();
            foreach (var item in items)
            {
                if (item.Name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0)
                    filtered.Add(item);
            }

            selected = 0;
            scroll = Vector2.zero;
            if (text.Length == 0 && current is Ksid c)
            {
                selected = Mathf.Max(0, filtered.FindIndex(i => i.Ksid == c));
                scroll.y = ClampScroll(selected * RowHeight - (ListHeight - RowHeight) * 0.5f);
            }
        }

        private float ClampScroll(float y) => Mathf.Clamp(y, 0, Mathf.Max(0, filtered.Count * RowHeight - ListHeight));

        private void HandleKeyboard(Event e)
        {
            if (e.type != EventType.KeyDown)
                return;

            int page = Mathf.FloorToInt(ListHeight / RowHeight) - 1;
            switch (e.keyCode)
            {
                case KeyCode.UpArrow: MoveSelection(-1); break;
                case KeyCode.DownArrow: MoveSelection(1); break;
                case KeyCode.PageUp: MoveSelection(-page); break;
                case KeyCode.PageDown: MoveSelection(page); break;
                case KeyCode.Return:
                case KeyCode.KeypadEnter:
                    e.Use();
                    if (filtered.Count > 0)
                        Select(filtered[selected].Ksid);
                    return;
                case KeyCode.Escape:
                    e.Use();
                    editorWindow.Close();
                    GUIUtility.ExitGUI();
                    return;
                default: return;
            }
            e.Use();
        }

        private void MoveSelection(int delta)
        {
            if (filtered.Count == 0)
                return;
            selected = Mathf.Clamp(selected + delta, 0, filtered.Count - 1);
            float top = selected * RowHeight;
            scroll.y = ClampScroll(Mathf.Clamp(scroll.y, top + RowHeight - ListHeight, top));
            editorWindow.Repaint();
        }

        private void DrawList(Rect rect)
        {
            if (filtered.Count == 0)
            {
                GUI.Label(rect, "Nic nenalezeno", EditorStyles.centeredGreyMiniLabel);
                return;
            }

            var e = Event.current;
            bool mouseInList = rect.Contains(e.mousePosition);
            var view = new Rect(0, 0, rect.width - ScrollbarWidth, filtered.Count * RowHeight);
            scroll = GUI.BeginScrollView(rect, scroll, view);

            int hover = mouseInList && e.mousePosition.x < view.width ? Mathf.FloorToInt(e.mousePosition.y / RowHeight) : -1;
            if (hover >= 0 && hover < filtered.Count)
            {
                if (e.type == EventType.MouseMove && hover != selected)
                {
                    selected = hover;
                    editorWindow.Repaint();
                }
                else if (e.type == EventType.MouseDown && e.button == 0)
                {
                    e.Use();
                    Select(filtered[hover].Ksid);
                }
            }

            if (e.type == EventType.Repaint)
            {
                int first = Mathf.Max(0, Mathf.FloorToInt(scroll.y / RowHeight));
                int last = Mathf.Min(filtered.Count - 1, Mathf.FloorToInt((scroll.y + rect.height) / RowHeight));
                for (int i = first; i <= last; i++)
                    DrawRow(new Rect(0, i * RowHeight, rect.width, RowHeight), i);
            }

            GUI.EndScrollView();
        }

        private void DrawRow(Rect rect, int i)
        {
            bool isSelected = i == selected;
            bool isCurrent = filtered[i].Ksid == current;
            if (isSelected)
                EditorGUI.DrawRect(rect, SelectedColor);
            var style = isSelected
                ? (isCurrent ? EditorStyles.whiteBoldLabel : EditorStyles.whiteLabel)
                : (isCurrent ? EditorStyles.boldLabel : EditorStyles.label);
            GUI.Label(new Rect(rect.x + 6, rect.y, rect.width - 6, rect.height), filtered[i].Name, style);
        }

        private void Select(Ksid ksid)
        {
            editorWindow.Close();
            onSelected(ksid);
            GUIUtility.ExitGUI();
        }
    }
}
#endif
