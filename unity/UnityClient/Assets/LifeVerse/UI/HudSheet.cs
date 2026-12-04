using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// "Tudo da ilha": the sheet that the ⋮ button ("Mais") opens over the bar, with every menu of the game side by side and, under them, "Sua varanda": which buttons the bar shows, where it
    /// stands and the mode of the interface. The menus follow the Second Life viewer: an entry may have a mark (on or off), be grey (its tip says why) or open a submenu at its side.
    /// A click on an entry closes the sheet and does it; Esc closes the last submenu, then the sheet; a click outside closes it. The keyboard walks it: arrows up and down in a list, right
    /// into a submenu or the next menu, left back, Enter to do.
    /// </summary>
    public sealed class HudSheet : VisualElement
    {
        private readonly Hud _hud; private readonly VisualElement _panel; private readonly ScrollView _scroll;
        public bool IsOpen => parent != null;

        private static readonly (string Value, string Words)[] Edges = { ("bottom", "Embaixo"), ("left", "À esquerda"), ("right", "À direita") };
        private static readonly (string Value, string Words)[] Modes = { ("full", "Completa"), ("compact", "Compacta"), ("immersive", "Imersiva (F10)") };

        public HudSheet(Hud hud)
        {
            _hud = hud; name = "menu-sheet"; AddToClassList("lv-veil"); pickingMode = PickingMode.Position; focusable = true;
            RegisterCallback<PointerDownEvent>(e => { if (e.target == this) { _hud.CloseSheet(); e.StopPropagation(); } });
            RegisterCallback<KeyDownEvent>(OnKey, TrickleDown.TrickleDown);
            _panel = new VisualElement { name = "sheet" }; _panel.AddToClassList("lv-paper"); _panel.AddToClassList("lv-sheet"); Add(_panel);
            var head = Row("lv-sheet-head"); head.Add(UiKit.Text("Tudo da ilha", "lv-sheet-title")); var about = UiKit.Text("o menu completo, agrupado pelo que você quer fazer", "lv-muted"); about.style.flexGrow = 1; about.style.flexShrink = 1; about.style.overflow = Overflow.Hidden; head.Add(about); head.Add(UiKit.Text("Esc fecha", "lv-muted"));
            var close = UiKit.Button("", () => _hud.CloseSheet()); close.name = "sheet-close"; close.tooltip = "Fechar"; close.AddToClassList("lv-round"); close.style.marginLeft = 10; close.Add(new VarandaIcon("close", 13)); head.Add(close); _panel.Add(head);
            // the menus scroll when the screen is low; the choices of the bar stay in sight under them
            _scroll = new ScrollView(); _scroll.style.flexShrink = 1; _scroll.style.minHeight = 0; _scroll.style.overflow = Overflow.Hidden; _panel.Add(_scroll);
            _own = Row("lv-own"); _panel.Add(_own);
        }

        private readonly VisualElement _own;

        private static VisualElement Row(string kind) { var row = new VisualElement(); row.AddToClassList(kind); return row; }

        public void Open()
        {
            Fill(); if (parent == null) _hud.Ui.WindowLayer.Add(this); BringToFront(); Focus();
        }

        public void Close() { CloseFlyouts(0); RemoveFromHierarchy(); }

        /// <summary>The submenus open now, the first one at the side of the sheet, each next one at the side of the one before.</summary>
        public IReadOnlyList<VisualElement> Flyouts => _flyouts;
        private readonly List<VisualElement> _flyouts = new List<VisualElement>();

        /// <summary>Draws the sheet again from the menus and the bar as they are now.</summary>
        public void Fill()
        {
            CloseFlyouts(0); _scroll.Clear(); var columns = Row("lv-columns"); _scroll.Add(columns); VisualElement column = null;
            foreach (var menu in _hud.Menus)
            {
                if (!menu.Shown) continue;
                var entries = MenuEntry.Tidy(menu.Entries);
                // the long menus scroll: every column has the same width (a double one only past 40 entries)
                var under = menu.Title == "Desenvolver" && column != null;
                if (!under) { column = Row("lv-column"); columns.Add(column); if (entries.Count(i => !i.IsLine) > 40) column.AddToClassList("lv-column-double"); }
                var heading = menu.Heading; heading.RemoveFromHierarchy(); heading.RemoveFromClassList("lv-btn-flat"); heading.AddToClassList("lv-sheet-heading"); heading.EnableInClassList("lv-sheet-heading-second", under); heading.focusable = false; heading.pickingMode = PickingMode.Ignore; column.Add(heading);
                var items = Row("lv-column-items"); items.name = "items-" + menu.Title; column.Add(items);
                foreach (var entry in entries)
                {
                    if (entry.IsLine) { var line = Row("lv-sheet-rule"); line.pickingMode = PickingMode.Ignore; items.Add(line); continue; }
                    items.Add(Item(entry, 0));
                }
            }
            var own = _own; own.Clear();
            var title = Row("lv-own-row"); title.Add(UiKit.Text("Sua varanda", "lv-heading")); var hint = UiKit.Text("toque para mostrar ou guardar um botão; na barra, arraste para mudar a ordem", "lv-small", "lv-muted"); hint.style.marginLeft = 14; title.Add(hint); own.Add(title);
            var chips = Row("lv-own-row"); chips.name = "sheet-chips"; own.Add(chips);
            foreach (var id in _hud.ToolbarDefaults)
            {
                if (id == Hud.FixedTool) continue; var button = _hud.BottomBar.Q<Button>("btn-" + id); if (button == null) continue;
                var key = id; var shown = button.style.display != DisplayStyle.None;
                var chip = UiKit.WithIcon(UiKit.Button(_hud.NameOf(id), () => { _hud.ToolShownAsked?.Invoke(key, !shown); Fill(); }), "dots", 16); chip.name = "chip-" + id; chip.AddToClassList("lv-chip"); chip.EnableInClassList("lv-btn-selected", shown);
                if (VarandaIcons.Has(id)) ((UiKit.ButtonIcon)chip.userData).Art = id; chip.tooltip = shown ? "Na barra: toque para guardar" : "Guardado: toque para pôr na barra"; chips.Add(chip);
            }
            var options = Row("lv-own-row"); own.Add(options);
            Segments(options, "Onde fica", "sheet-edge", Edges, _hud.ToolbarEdge, value => _hud.EdgeAsked?.Invoke(value));
            Segments(options, "Interface", "sheet-mode", Modes, _hud.Mode, value => { _hud.ModeAsked?.Invoke(value); if (value == "immersive") _hud.CloseSheet(); });
        }

        /// <summary>One line of a menu: the place of the mark, the words, the key and, for a submenu, an arrow. <paramref name="depth"/> is 0 in the sheet, 1 in the first submenu.</summary>
        private Button Item(MenuEntry entry, int depth)
        {
            Button button = null; button = UiKit.Button("", () => Activate(entry, button)); button.name = "item-" + entry.Label; button.userData = entry; button.AddToClassList("lv-sheet-item");
            var mark = Row("lv-sheet-mark"); mark.pickingMode = PickingMode.Ignore; if (entry.IsOn) { mark.Add(new Icon("check", 12)); button.AddToClassList("lv-sheet-item-on"); } button.Add(mark);
            var word = UiKit.Text(entry.Label, "lv-sheet-word"); button.Add(word); KeepWordsWhole(word);
            var key = entry.KeyWords; if (!string.IsNullOrEmpty(key)) button.Add(UiKit.Text(key, "lv-sheet-key"));
            if (entry.IsSubmenu) { var arrow = new Icon("chevron-right", 12) { pickingMode = PickingMode.Ignore }; arrow.AddToClassList("lv-sheet-arrow"); button.Add(arrow); button.AddToClassList("lv-sheet-item-sub"); }
            var why = entry.WhyGrey; if (!string.IsNullOrEmpty(why)) { button.AddToClassList("lv-sheet-item-off"); button.tooltip = why; } else if (!string.IsNullOrEmpty(entry.Tip)) button.tooltip = entry.Tip;
            // pointing at a line opens its submenu, or closes the submenus of the lines beside it
            button.RegisterCallback<PointerEnterEvent>(_ => { if (entry.IsSubmenu && string.IsNullOrEmpty(entry.WhyGrey)) OpenFlyout(entry, button, depth + 1); else CloseFlyouts(depth); });
            return button;
        }

        /// <summary>
        /// A line's words never get narrower than its longest word, measured with its own font once it is on the screen. In a narrow column the shortcut
        /// (Alt+Shift+M) then goes down under the words (the line wraps) instead of squeezing them until a word spills out.
        /// </summary>
        private static void KeepWordsWhole(TextElement word)
        {
            EventCallback<GeometryChangedEvent> measure = null;
            measure = _ =>
            {
                word.UnregisterCallback(measure); var longest = 0f;
                foreach (var part in (word.text ?? "").Split(' ')) if (part.Length > 0) longest = Mathf.Max(longest, word.MeasureTextSize(part, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x);
                if (longest > 0f) word.style.minWidth = Mathf.Ceil(longest) + 1f;
            };
            word.RegisterCallback(measure);
        }

        /// <summary>What a click (or Enter) on an entry does: a submenu opens, a grey entry does nothing, any other closes the sheet and runs.</summary>
        private void Activate(MenuEntry entry, Button row)
        {
            if (entry.IsSubmenu) { if (row != null && string.IsNullOrEmpty(entry.WhyGrey)) OpenFlyout(entry, row, DepthOf(row) + 1); return; }
            if (!string.IsNullOrEmpty(entry.WhyGrey)) return;
            _hud.CloseSheet(); entry.TryRun();
        }

        /// <summary>0 for a line of the sheet, n for a line of the n-th submenu.</summary>
        private int DepthOf(VisualElement row) { for (var i = 0; i < _flyouts.Count; i++) if (_flyouts[i].Contains(row)) return i + 1; return 0; }

        /// <summary>Opens the submenu of <paramref name="entry"/> at the side of its line, as the submenu number <paramref name="depth"/> (the deeper ones close).</summary>
        public VisualElement OpenFlyout(MenuEntry entry, VisualElement row, int depth)
        {
            if (depth <= _flyouts.Count && depth >= 1 && _flyouts[depth - 1].userData == row) { CloseFlyouts(depth); return _flyouts[depth - 1]; }
            CloseFlyouts(depth - 1);
            var list = new VisualElement { name = "flyout-" + entry.Id, userData = row, focusable = false }; list.AddToClassList("lv-menu"); list.AddToClassList("lv-flyout");
            var children = entry.ShownChildren();
            if (children.Count == 0) { var none = UiKit.Text("Nada aqui agora.", "lv-muted"); none.style.marginLeft = 8; none.style.marginRight = 8; list.Add(none); }
            foreach (var child in children)
            {
                if (child.IsLine) { var line = Row("lv-sheet-rule"); line.pickingMode = PickingMode.Ignore; list.Add(line); continue; }
                list.Add(Item(child, depth));
            }
            var at = row.worldBound; var origin = worldBound;
            if (float.IsFinite(at.xMax) && float.IsFinite(origin.xMin)) { list.style.left = at.xMax + 2 - origin.xMin; list.style.top = at.yMin - 6 - origin.yMin; }   // before the first layout there is no place yet
            // kept on the screen: to the left of the line when there is no room at its right, and up when it would pass the bottom
            list.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                var size = list.layout; var room = worldBound; if (!float.IsFinite(at.xMax) || !float.IsFinite(room.xMax)) return;
                if (at.xMax + 2 + size.width > room.xMax) list.style.left = Mathf.Max(0f, at.xMin - 2 - size.width - origin.xMin);
                if (at.yMin - 6 + size.height > room.yMax) list.style.top = Mathf.Max(0f, room.yMax - size.height - 4 - origin.yMin);
            });
            Add(list); _flyouts.Add(list); row.AddToClassList("lv-sheet-item-open"); return list;
        }

        /// <summary>Closes the submenus after the first <paramref name="keep"/>.</summary>
        public void CloseFlyouts(int keep)
        {
            while (_flyouts.Count > Mathf.Max(0, keep))
            {
                var last = _flyouts[_flyouts.Count - 1]; _flyouts.RemoveAt(_flyouts.Count - 1);
                (last.userData as VisualElement)?.RemoveFromClassList("lv-sheet-item-open"); last.RemoveFromHierarchy();
            }
        }

        // ---- the keyboard ----

        private void OnKey(KeyDownEvent e)
        {
            var focused = panel?.focusController?.focusedElement as Button; var entry = focused?.userData as MenuEntry; if (entry == null) focused = null;
            switch (e.keyCode)
            {
                case KeyCode.Escape:
                    if (_flyouts.Count > 0) { var row = _flyouts[_flyouts.Count - 1].userData as VisualElement; CloseFlyouts(_flyouts.Count - 1); row?.Focus(); } else _hud.CloseSheet();
                    break;
                case KeyCode.DownArrow: case KeyCode.UpArrow:
                    if (focused == null) { FirstIn(Lists().FirstOrDefault())?.Focus(); break; }
                    Step(focused, e.keyCode == KeyCode.DownArrow ? 1 : -1)?.Focus(); break;
                case KeyCode.RightArrow:
                    if (focused == null) { FirstIn(Lists().FirstOrDefault())?.Focus(); break; }
                    if (entry.IsSubmenu && string.IsNullOrEmpty(entry.WhyGrey)) { FirstIn(OpenFlyout(entry, focused, DepthOf(focused) + 1))?.Focus(); break; }
                    if (DepthOf(focused) == 0) NextColumn(focused, 1)?.Focus();
                    break;
                case KeyCode.LeftArrow:
                    if (focused == null) break;
                    var at = DepthOf(focused);
                    if (at > 0) { var row = _flyouts[at - 1].userData as VisualElement; CloseFlyouts(at - 1); row?.Focus(); } else NextColumn(focused, -1)?.Focus();
                    break;
                case KeyCode.Return: case KeyCode.KeypadEnter: case KeyCode.Space:
                    if (focused == null) return;
                    if (entry.IsSubmenu) { if (string.IsNullOrEmpty(entry.WhyGrey)) FirstIn(OpenFlyout(entry, focused, DepthOf(focused) + 1))?.Focus(); }
                    else Activate(entry, focused);
                    break;
                default: return;
            }
            e.StopImmediatePropagation(); focusController?.IgnoreEvent(e);
        }

        /// <summary>The lists of the sheet, menu by menu (the submenus are walked apart).</summary>
        private IEnumerable<VisualElement> Lists() => _scroll.Query<VisualElement>(className: "lv-column-items").ToList();

        private static Button FirstIn(VisualElement list) => list?.Query<Button>(className: "lv-sheet-item").ToList().FirstOrDefault(b => b.parent == list);

        private static Button Step(Button from, int by)
        {
            var list = from.parent; var rows = list.Children().OfType<Button>().Where(b => b.ClassListContains("lv-sheet-item")).ToList(); var i = rows.IndexOf(from);
            return rows.Count == 0 ? null : rows[((i + by) % rows.Count + rows.Count) % rows.Count];
        }

        private Button NextColumn(Button from, int by)
        {
            var lists = Lists().ToList(); var i = lists.IndexOf(from.parent); if (i < 0 || lists.Count == 0) return null;
            return FirstIn(lists[((i + by) % lists.Count + lists.Count) % lists.Count]);
        }

        private void Segments(VisualElement parent, string title, string name, (string Value, string Words)[] choices, string chosen, Action<string> pick)
        {
            parent.Add(UiKit.Text(title, "lv-bold")); var row = Row("lv-segments"); row.name = name; parent.Add(row);
            foreach (var (value, words) in choices) { var key = value; var button = UiKit.Button(words, () => { pick(key); Fill(); }); button.name = name + "-" + value; button.EnableInClassList("lv-btn-selected", value == chosen); row.Add(button); }
        }
    }
}
