using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using LifeVerse.Shared.Items;
using LifeVerse.Unity.Avatar;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// "Meu inventário": the inventory as a tree of folders, in the manner of the Second Life viewer and with the look of LifeVerse. A search box on top (it finds items and folders of every kind),
    /// the tabs «Meu inventário» and «Recentes», the system folders every person has (Animações, Roupas, Texturas… from the server) beside «Roupa atual», «Achados e perdidos» and «Lixeira»,
    /// the folders the person made, and a bar at the bottom (Criar, Nova pasta, Lixeira, engrenagem). A folder opens in place and loads what it holds a page at a time. Everything is read from
    /// and written to <c>/api/v1/inventory</c>; the menu of the right button is the one of <see cref="InventoryContextActions"/>.
    /// </summary>
    public sealed partial class InventoryManagerWindow
    {
        /// <summary>The three places that are not folders of the database: what the body wears now, what was returned, and the bin.</summary>
        public static readonly Guid OutfitId = new Guid("11fe0000-0000-4000-8000-0000000000b1"), LostId = new Guid("11fe0000-0000-4000-8000-0000000000b2"), TrashId = new Guid("11fe0000-0000-4000-8000-0000000000b3");
        /// <summary>How many items a folder of the tree reads at a time (the most the server gives); the next page comes by itself when the end of the list comes on screen.</summary>
        public const int TreePage = 100;
        /// <summary>The height of a line of the tree (the list draws only the lines on screen, all of this height).</summary>
        public const float LineHeight = 30f;

        private string _tab = "mine", _find = "";
        private ListView _tree; private TextField _searchBox; private Button _tabMine, _tabRecent; private IVisualElementScheduledItem _searchTimer;
        private readonly HashSet<Guid> _picked = new HashSet<Guid>(); private readonly Dictionary<Guid, VisualElement> _rows = new Dictionary<Guid, VisualElement>(); private Guid _anchor;
        private readonly HashSet<Guid> _expanded = new HashSet<Guid>();
        /// <summary>The tree on screen and the one being read to take its place (null when none).</summary>
        private TreeModel _model = new TreeModel(), _coming; private float _comingSince; private readonly List<TreeLine> _flat = new List<TreeLine>(); private int _drawn = -1; private bool _flushAsked;
        private Dictionary<Guid, string> _kinds => _model.Kinds;
        private Dictionary<Guid, JsonElement> _data => _model.Data;
        private Dictionary<Guid, Action> _toggles => _model.Toggles;
        private Dictionary<Guid, TreeNode> _nodes => _model.Nodes;
        /// <summary>How many row elements the tree has now (the list reuses them while scrolling), and how many lines it shows (for the checks).</summary>
        public int RowElements => _tree?.Query<VisualElement>(className: "lv-tree-line").ToList().Count ?? 0;
        public int Lines => _flat.Count;
        /// <summary>How many times a reading took the place of the tree on screen at once (one per reading, never one per answer).</summary>
        public int Swaps { get; private set; }

        public string Tab => _tab;
        public string Find => _find;
        /// <summary>What is selected now (items and folders).</summary>
        public IReadOnlyCollection<Guid> Picked => _picked;

        /// <summary>The picture of a system folder.</summary>
        public static string IconOfSystem(string key) => key switch
        {
            "animations" => "play", "body_parts" => "user", "clothing" => "avatar", "gestures" => "hand", "landmarks" => "pin", "notecards" => "doc", "objects" => "cube", "scripts" => "code", "sounds" => "volume", "textures" => "texture",
            "received" => "download", "outfits" => "layers", "favorites" => "star", "materials" => "grid-dots", "calling_cards" => "people", "photo_album" => "photo", "settings" => "settings",
            "clothing:tattoos" => "image", "clothing:alphas" => "eye", "clothing:universals" => "layers",
            _ => key != null && key.StartsWith("clothing:", StringComparison.Ordinal) ? "folder-filled" : "folder",   // the subfolders of "Roupas" by type
        };

        // ---- the page ----

        private void Tree() => LoadFolders(() =>
        {
            Reset(); _picked.Clear(); _rows.Clear(); _anchor = Guid.Empty; _flushAsked = false; _model.Dead = true; _model = new TreeModel(); _coming = null; _flat.Clear(); _drawn = -1; var stage = Stage(); stage.Clear();
            stage.Add(Header()); stage.Add(Tabs());
            _tree = new ListView { name = "tree", fixedItemHeight = LineHeight, virtualizationMethod = CollectionVirtualizationMethod.FixedHeight, selectionType = SelectionType.None, reorderable = false, showBoundCollectionSize = false, itemsSource = _flat };
            _tree.makeItem = MakeLine; _tree.bindItem = BindLine; _tree.unbindItem = UnbindLine; _tree.AddToClassList("lv-tree");
            _tree.style.flexGrow = 1; _tree.style.flexShrink = 1; _tree.style.flexBasis = 0; _tree.style.minHeight = 0; _tree.style.minWidth = 0; _tree.focusable = true; _tree.tabIndex = 0;
            var middle = new VisualElement { name = "inventory-middle" }; middle.style.flexDirection = FlexDirection.Row; middle.style.flexGrow = 1; middle.style.flexShrink = 1; middle.style.flexBasis = 0; middle.style.minHeight = 0; middle.style.overflow = Overflow.Hidden; middle.Add(_tree);   // the middle gives way, never the search, the tabs or the bar
            if (_side) middle.Add(SidePane()); else _sidePane = null; stage.Add(middle); RegisterKeys();
            stage.Add(BottomBar()); FollowChanges(); Redraw();
        });

        private static Button IconButton(string icon, string tip, string name, Action run)
        {
            var button = UiKit.Button("", run, "lv-btn-flat"); button.name = name; button.tooltip = tip; button.AddToClassList("lv-nav-icon"); button.Add(new Icon(icon, 16)); return button;
        }

        private VisualElement Header()
        {
            _searchBox = UiKit.Field("", false, 60, _find); _searchBox.name = "inventory-search"; _searchBox.tooltip = "Procura em todo o inventário: itens e pastas de qualquer tipo"; _searchBox.style.flexGrow = 1; _searchBox.style.flexShrink = 1; _searchBox.style.flexBasis = 0; _searchBox.style.minWidth = 0; _searchBox.style.marginRight = 6;
            _searchBox.textEdition.placeholder = "Buscar itens e pastas";
            _searchBox.RegisterValueChangedCallback(e => { _searchTimer?.Pause(); _searchTimer = schedule.Execute(() => SetFind(e.newValue)); _searchTimer.ExecuteLater(300); });
            _searchBox.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Escape && _find.Length > 0) { _searchBox.value = ""; SetFind(""); e.StopPropagation(); } }, TrickleDown.TrickleDown);
            Button options = null; options = IconButton("dots", "Opções do inventário", "inventory-options", () => OptionsMenu(options));
            var side = IconButton("list", "Propriedades ao lado (mostrar ou esconder)", "inventory-side-toggle", () => SetSidePanel(!_side)); side.EnableInClassList("lv-btn-selected", _side);
            var another = IconButton("external", "Abrir outra janela do inventário (arraste entre as janelas para mover)", "inventory-another", () => OpenAnother());
            var header = UiKit.Row(_searchBox, IconButton("rotate", "Atualizar", "inventory-refresh", () => Refresh()), side, another, options); header.style.marginBottom = 4; header.style.flexShrink = 0; return header;
        }

        private VisualElement Tabs()
        {
            _tabMine = UiKit.Button("Meu inventário", () => SetTab("mine"), "lv-btn-flat"); _tabRecent = UiKit.Button("Recentes", () => SetTab("recent"), "lv-btn-flat");
            foreach (var tab in new[] { _tabMine, _tabRecent }) tab.AddToClassList("lv-tab"); _tabMine.name = "tab-mine"; _tabRecent.name = "tab-recent"; PaintTabs();
            var row = UiKit.Row(_tabMine, _tabRecent); row.style.marginBottom = 4; row.style.flexShrink = 0; return row;
        }

        private void PaintTabs() { _tabMine?.EnableInClassList("lv-btn-selected", _tab == "mine"); _tabRecent?.EnableInClassList("lv-btn-selected", _tab == "recent"); }

        /// <summary>Changes the tab (Meu inventário or Recentes) and draws it.</summary>
        public void SetTab(string tab) { _tab = tab == "recent" ? "recent" : "mine"; PaintTabs(); SaveView(); Redraw(); }

        /// <summary>Sets what the search box looks for ("" shows the tree again).</summary>
        public void SetFind(string text) { text = (text ?? "").Trim(); if (text == _find) return; _find = text; if (_searchBox != null && _searchBox.value != text) _searchBox.SetValueWithoutNotify(text); Redraw(); }

        private VisualElement BottomBar()
        {
            Button create = null, gear = null;
            create = UiKit.Button("Criar", () => CreateMenu(create), "lv-btn-primary"); create.name = "inventory-create"; UiKit.WithIcon(create, "plus", 15);
            var folder = UiKit.Button("Nova pasta", () => NewFolderHere(), "lv-btn"); folder.name = "inventory-new-folder"; UiKit.WithIcon(folder, "folder", 15);
            var trash = UiKit.Button("Lixeira", () => TrashAction(), "lv-btn"); trash.name = "inventory-trash"; UiKit.WithIcon(trash, "trash", 15); trash.tooltip = "Manda o que está selecionado para a lixeira; sem seleção, abre a lixeira";
            gear = IconButton("settings", "Ordem, atualizar e mais", "inventory-gear", () => OptionsMenu(gear));
            var bar = UiKit.Row(create, folder, trash, UiKit.Spacer(), SyncLabel(), gear); bar.style.marginTop = 4; bar.style.flexShrink = 0; return bar;
        }

        // ---- the model and the list ----

        /// <summary>
        /// Reads the tree again. A new model is filled beside the one on screen; with <paramref name="inPlace"/> (a change from the server or from this window) the one on screen stays until every
        /// answer of the new one arrived and then gives it its place at once, so the rows neither blink nor jump and the scroll stays; otherwise (another tab, a search) the new one shows at once.
        /// </summary>
        private void Redraw(bool inPlace = false)
        {
            if (_tree == null) return; _syncedAt = DateTime.Now; LoadWorn(); PaintTabs();
            if (_coming != null) _coming.Dead = true;
            var model = new TreeModel();
            if (inPlace && _flat.Count > 0) { _coming = model; _comingSince = Time.realtimeSinceStartup; }
            else { _model.Dead = true; _model = model; _coming = null; }
            if (_find.Length > 0) SearchResults(model.Root); else if (_tab == "recent") Recent(model.Root); else Root(model.Root);
            Touch();
        }

        /// <summary>Something in the tree changed: the list is drawn again soon (many answers arriving together make one drawing).</summary>
        private void Touch()
        {
            if (_flushAsked || _tree == null) return; _flushAsked = true;
            _tree.schedule.Execute(() => { _flushAsked = false; Flush(); });
        }

        /// <summary>Draws the list from the model: the new model takes the place of the old one when it is complete (or after 6 s), and only the lines on screen are made into elements.</summary>
        private void Flush()
        {
            if (_tree == null) return;
            if (_coming != null)
            {
                if (_coming.Pending > 0 && Time.realtimeSinceStartup - _comingSince < 6f) { _tree.schedule.Execute(Touch).ExecuteLater(150); return; }
                _model.Dead = true; _model = _coming; _coming = null; Swaps++; _drawn = -1;
                _picked.RemoveWhere(id => !_model.Kinds.ContainsKey(id)); if (_anchor != Guid.Empty && !_model.Kinds.ContainsKey(_anchor)) _anchor = Guid.Empty;
                if (_side && _sideShown != Guid.Empty) ShowSide(_model.Kinds.ContainsKey(_sideShown) ? _sideShown : Guid.Empty);
            }
            if (_drawn == _model.Version) return; _drawn = _model.Version;
            _model.Flatten(_flat); RowIds.Clear(); foreach (var line in _flat) if (line.IsRow) RowIds.Add(line.Id);
            _tree.RefreshItems();
        }

        /// <summary>Asks the server for a part of the tree; the answer goes into <paramref name="into"/> only if it is still on screen (or still coming). Quiet: a refusal says nothing.</summary>
        private void TreeGet(TreeNode into, string path, Action<JsonElement> fill, bool quiet = false)
        {
            into.Model.Pending++;
            var asked = _c.Api.ApiAsync("GET", path).ContinueWith(t => t.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? t.Result : (Status: 0, Body: ""));
            this.Then(asked, r =>
            {
                try
                {
                    if (!into.Alive) return;
                    if (r.Status != 200) { if (!quiet && r.Status != 0) Say(r.Status == 404 ? "O servidor ainda não tem esta seção." : UiTasks.Explain(r.Status, r.Body), true); return; }
                    using var d = JsonDocument.Parse(r.Body); fill(d.RootElement.Clone());
                }
                catch (Exception e) when (e is JsonException || e is InvalidOperationException || e is KeyNotFoundException || e is FormatException) { if (!quiet) Say("Resposta inesperada do servidor.", true); }
                finally { into.Model.Pending--; Touch(); }
            });
        }

        /// <summary>A line that is not a row (a «Ver mais», a note, a heading, a button), its element made when it first comes on screen.</summary>
        private TreeLine Note(TreeNode into, Func<VisualElement> make) { var line = new TreeLine { Custom = make }; into.Add(line); return line; }

        private TreeLine MutedNote(TreeNode into, string text, int depth) => Note(into, () => { var note = UiKit.Text(text, "lv-small", "lv-muted"); note.style.marginLeft = 34 + depth * 16; return note; });

        /// <summary>The element of a line, made once for each place on screen and used again for whatever line scrolls into it.</summary>
        private sealed class LineElement : VisualElement
        {
            public TreeLine Line; public Button Arrow; public Icon Caret, Picture; public VisualElement Gap, Extras, Holder; public Label Text, Note; public string Tint = "";
        }

        private VisualElement MakeLine()
        {
            var row = new LineElement(); row.AddToClassList("lv-tree-line"); row.style.flexDirection = FlexDirection.Row; row.style.alignItems = Align.Center; row.style.height = LineHeight - 2; row.style.overflow = Overflow.Hidden;
            row.Arrow = UiKit.Button("", () => row.Line?.Toggle?.Invoke(), "lv-btn-flat"); row.Arrow.AddToClassList("lv-nav-icon"); row.Arrow.tooltip = "Abrir ou fechar a pasta"; row.Caret = new Icon("caret-right", 12); row.Arrow.Add(row.Caret); row.Add(row.Arrow);
            row.Gap = new VisualElement(); row.Gap.style.width = 26; row.Gap.style.flexShrink = 0; row.Add(row.Gap);   // as wide as the arrow of a folder (24 + 2), so names line up
            row.Picture = new Icon("folder", 17); row.Picture.style.marginRight = 8; row.Picture.style.flexShrink = 0; row.Add(row.Picture);
            row.Text = UiKit.Text("", "lv-small"); row.Text.style.marginRight = 8; row.Text.style.flexShrink = 1; row.Text.style.minWidth = 0; row.Text.style.overflow = Overflow.Hidden; row.Text.style.whiteSpace = WhiteSpace.NoWrap; row.Text.style.textOverflow = TextOverflow.Ellipsis; row.Add(row.Text);   // a long name ends in "…", never on two lines
            row.Note = UiKit.Text("", "lv-small", "lv-muted"); row.Note.style.flexShrink = 0; row.Note.style.whiteSpace = WhiteSpace.NoWrap; row.Add(row.Note);
            row.Extras = new VisualElement(); row.Extras.style.flexDirection = FlexDirection.Row; row.Extras.style.alignItems = Align.Center; row.Extras.style.flexShrink = 0; row.Add(row.Extras);   // the buttons of a row (Restaurar, Tirar, Copiar) keep their size
            row.RegisterCallback<GeometryChangedEvent>(_ => FitNote(row));
            row.Holder = new VisualElement(); row.Holder.style.flexGrow = 1; row.Holder.style.flexDirection = FlexDirection.Row; row.Holder.style.alignItems = Align.Center; row.Add(row.Holder);
            row.RegisterCallback<PointerDownEvent>(e =>
            {
                var line = row.Line; if (line == null || !line.IsRow || e.target is Button) return;
                _tree?.Focus(); if (e.button == 0) { Pick(line.Id, e.ctrlKey || e.commandKey, e.shiftKey); if (e.clickCount == 2 && line.Toggle != null) line.Toggle(); }
                else if (e.button == 1 && !_picked.Contains(line.Id)) Pick(line.Id, false, false);
                line.Down?.Invoke(e);
            });
            TreeDrag(row);
            return row;
        }

        /// <summary>When a row is too narrow (the properties open beside it, the buttons of the bin), the words beside the name go away whole instead of breaking; they come back when there is room.</summary>
        private static void FitNote(LineElement row)
        {
            if (row.Line == null || !row.Line.IsRow || row.Line.Meta.Length == 0) return;
            var used = 4f;
            foreach (var child in row.Children())
            {
                if (child == row.Note || child == row.Holder || child.resolvedStyle.display != DisplayStyle.Flex) continue;
                if (child == row.Extras) { foreach (var part in row.Extras.Children()) if (part.resolvedStyle.flexGrow <= 0f) used += part.layout.width + part.resolvedStyle.marginLeft + part.resolvedStyle.marginRight; continue; }   // the buttons, not the space that pushes them right
                used += child.layout.width + child.resolvedStyle.marginLeft + child.resolvedStyle.marginRight;
            }
            var note = row.Note.MeasureTextSize(row.Note.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x;
            var room = row.layout.width - used - (row.Text.MeasureTextSize(row.Text.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x - row.Text.layout.width);   // the name gets its whole width first
            var show = note + 2f <= room; var now = row.Note.style.display != DisplayStyle.None;
            if (show != now) row.Note.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void BindLine(VisualElement element, int index)
        {
            var row = (LineElement)element; if (index < 0 || index >= _flat.Count) return; var line = _flat[index];
            if (row.Line != null && _rows.TryGetValue(row.Line.Id, out var was) && was == row) _rows.Remove(row.Line.Id);
            row.Line = line; row.Holder.Clear(); row.Extras.Clear(); var worn = row.Q<Label>("worn-tag"); worn?.RemoveFromHierarchy();
            var isRow = line.IsRow; void Shown(VisualElement e, bool on) => e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            Shown(row.Arrow, isRow && line.Toggle != null); Shown(row.Gap, isRow && line.Toggle == null); Shown(row.Picture, isRow); Shown(row.Text, isRow); Shown(row.Note, isRow && line.Meta.Length > 0); Shown(row.Extras, isRow && line.Extra != null); Shown(row.Holder, !isRow);
            row.EnableInClassList("lv-row", isRow);
            if (!isRow)
            {
                row.name = ""; row.userData = null; row.tooltip = ""; row.style.paddingLeft = 0; row.EnableInClassList("lv-btn-selected", false);
                line.Made ??= line.Custom(); row.Holder.Add(line.Made);
                if (!line.Seen) { line.Seen = true; var seen = line.WhenSeen; if (seen != null) _tree.schedule.Execute(seen); }
                return;
            }
            row.name = (line.Kind == "worn" ? "w-" : "r-") + line.Id; row.userData = line.DropTag; row.tooltip = line.Tooltip; row.style.paddingLeft = 4 + line.Depth * 16;
            row.Caret.Name = line.IsOpen != null && line.IsOpen() ? "caret-down" : "caret-right";
            row.Picture.Name = line.IconNow?.Invoke() ?? line.Icon;
            if (row.Tint != line.IconClass) { if (row.Tint.Length > 0) row.Picture.RemoveFromClassList(row.Tint); row.Tint = line.IconClass ?? ""; if (row.Tint.Length > 0) row.Picture.AddToClassList(row.Tint); }
            row.Text.text = line.Label; row.Text.EnableInClassList("lv-small", line.Kind == "item"); row.Text.EnableInClassList("lv-bold", line.Kind != "item");
            row.Note.text = line.Meta;
            if (line.Extra != null) { row.Extras.style.flexGrow = 1; line.Extra(row.Extras); }
            row.EnableInClassList("lv-btn-selected", _picked.Contains(line.Id)); _rows[line.Id] = row; MarkWorn(line.Id, row); row.schedule.Execute(() => FitNote(row));
        }

        private void UnbindLine(VisualElement element, int index)
        {
            var row = (LineElement)element; if (row.Line != null && _rows.TryGetValue(row.Line.Id, out var was) && was == row) _rows.Remove(row.Line.Id);
        }

        /// <summary>Scrolls the list to a row (the arrows of the keyboard follow the pick).</summary>
        public void ScrollToRow(Guid id) { Flush(); var at = _flat.FindIndex(l => l.IsRow && l.Id == id); if (at >= 0) _tree?.ScrollToItem(at); }

        /// <summary>The row at the top of the list now (the scroll place, for the checks).</summary>
        public Guid TopRow
        {
            get
            {
                var scroll = _tree?.Q<ScrollView>(); if (scroll == null || _flat.Count == 0) return Guid.Empty;
                for (var at = Math.Max(0, (int)(scroll.scrollOffset.y / LineHeight)); at < _flat.Count; at++) if (_flat[at].IsRow) return _flat[at].Id;
                return Guid.Empty;
            }
        }

        /// <summary>Scrolls to the end of the list (the next page of a long folder comes by itself).</summary>
        public void ScrollToEnd() { Flush(); if (_flat.Count > 0) _tree?.ScrollToItem(_flat.Count - 1); }

        // ---- drawing the tree ----

        private Guid? ParentOf(JsonElement folder) => Guid.TryParse(S(folder, "parentId"), out var p) ? p : (Guid?)null;
        private static int ByName(string a, string b) => string.Compare(a, b, CultureInfo.GetCultureInfo("pt-BR"), CompareOptions.IgnoreCase);

        private void Root(TreeNode into)
        {
            var systems = _folders.Where(f => ParentOf(f) == null && S(f, "systemType").Length > 0).Select(f => (Name: S(f, "name"), Draw: (Action)(() => SlFolder(into, f, 0)))).ToList();
            systems.Add(("Roupa atual", () => SlPlace(into, OutfitId, "Roupa atual", "avatar", PopulateOutfit)));
            systems.Add(("Achados e perdidos", () => SlPlace(into, LostId, "Achados e perdidos", "undo", (box, depth) => LoadItems(box, null, depth, 1, "returned"))));
            systems.Add(("Lixeira", () => SlPlace(into, TrashId, "Lixeira", "trash", PopulateTrash)));
            foreach (var entry in systems.OrderBy(x => x.Name, Comparer<string>.Create(ByName))) entry.Draw();
            foreach (var f in _folders.Where(f => ParentOf(f) == null && S(f, "systemType").Length == 0).OrderBy(f => S(f, "name"), Comparer<string>.Create(ByName))) SlFolder(into, f, 0);
            var loose = into.Part(); LoadLinks(loose, null, 0); LoadItems(loose, null, 0, 1, "unfiled");
            SlPlace(into.Part(), LibraryId, "Biblioteca", "globe", PopulateLibrary);   // the public Library at the foot, as in Second Life
        }

        /// <summary>A row of the tree: the arrow of a folder, its picture, the name and what is said beside it. A click picks it, Ctrl adds to the pick, Shift picks a stretch.</summary>
        private TreeLine SlRow(TreeNode into, int depth, string icon, string iconClass, string label, string meta, Guid id, string kind, Action toggle, int at = -1)
        {
            var line = new TreeLine { Id = id, Depth = depth, Icon = icon, IconClass = iconClass ?? "", Label = label ?? "", Meta = meta ?? "", Kind = kind, Toggle = toggle };
            if (!into.Alive) return line;   // an answer for a drawing no longer on screen takes no place
            if (kind == "item" || !into.Model.Kinds.TryGetValue(id, out var had) || had != "item") into.Model.Kinds[id] = kind;   /* another row with the same id (in «Roupa atual», say) never hides that it is an item in its folder */ if (at >= 0) into.Insert(at, line); else into.Add(line); return line;
        }

        // ---- picking ----

        /// <summary>Picks a row (Ctrl adds or removes it, Shift picks everything from the last pick to it).</summary>
        public void Pick(Guid id, bool ctrl, bool shift)
        {
            if (shift && _anchor != Guid.Empty && _tree != null)
            {
                var order = RowOrder();
                int a = order.IndexOf(_anchor), b = order.IndexOf(id);
                if (a >= 0 && b >= 0) { if (!ctrl) _picked.Clear(); for (var i = Math.Min(a, b); i <= Math.Max(a, b); i++) _picked.Add(order[i]); Paint(); return; }
            }
            if (ctrl) { if (!_picked.Remove(id)) _picked.Add(id); } else { _picked.Clear(); _picked.Add(id); }
            if (_side) ShowSide(_picked.Contains(id) ? id : Guid.Empty);
            _anchor = id; Paint();
        }

        /// <summary>The rows of the tree from top to bottom (on screen or scrolled away).</summary>
        public List<Guid> RowOrder() { if (_tree == null) return new List<Guid>(); Flush(); return _flat.Where(l => l.IsRow).Select(l => l.Id).ToList(); }

        private void Paint() { foreach (var pair in _rows) pair.Value.EnableInClassList("lv-btn-selected", _picked.Contains(pair.Key)); }

        // ---- folders ----

        private void SlFolder(TreeNode into, JsonElement f, int depth)
        {
            var id = G(f, "id"); var name = S(f, "name"); var key = S(f, "systemType"); var count = I(f, "itemCount"); var links = I(f, "linkCount"); var outfit = IsOutfit(f);
            if (!into.Alive) return; var model = into.Model; var under = (TreeNode)null;
            void Fill() { SubFolders(under, id, depth + 1); LoadLinks(under, id, depth + 1); LoadItems(under, id, depth + 1, 1, "all", links > 0); }
            string Picture() => key.Length > 0 ? IconOfSystem(key) : outfit ? "avatar" : _expanded.Contains(id) ? "folder-open" : "folder";
            void Toggle() { if (_expanded.Remove(id)) { _picked.ExceptWith(model.Forget(under)); under = under.Renew(); model.Nodes[id] = under; _pages.Remove(id + ":all"); } else { _expanded.Add(id); Fill(); } model.Changed(); SaveView(); Touch(); }
            var line = SlRow(into, depth, Picture(), key.Length > 0 || outfit ? "lv-accent" : "lv-sun", name, FolderMeta(count, links, outfit), id, "folder", Toggle);
            line.IconNow = Picture; line.IsOpen = () => _expanded.Contains(id); line.DropTag = "drop-folder:" + id; line.Drag = key.Length == 0;
            line.Down = e => { if (e.button == 1 && !(e.target is Button)) { ContextAt = e.position; OpenFolderMenu(id, name, ParentOf(f), e.position); e.StopPropagation(); } };
            model.Data[id] = f; model.Toggles[id] = Toggle;
            under = into.Part(); model.Nodes[id] = under; if (_expanded.Contains(id)) Fill();
        }

        /// <summary>Whether a folder is an outfit (a folder of links inside «Aparências» tied to a saved look).</summary>
        public static bool IsOutfit(JsonElement folder) => folder.ValueKind == JsonValueKind.Object && folder.TryGetProperty("lookId", out var look) && look.ValueKind == JsonValueKind.String;

        /// <summary>What a folder row says beside the name: how many items and links it holds, and that it is an outfit.</summary>
        public static string FolderMeta(long items, long links, bool outfit)
        {
            var parts = new List<string>(); if (outfit) parts.Add("aparência");
            if (items > 0 || links == 0) parts.Add(items + (items == 1 ? " item" : " itens")); if (links > 0) parts.Add(links + (links == 1 ? " link" : " links"));
            return string.Join(" · ", parts);
        }

        private void SubFolders(TreeNode into, Guid parent, int depth)
        {
            foreach (var f in _folders.Where(x => ParentOf(x) == parent).OrderBy(x => S(x, "name"), Comparer<string>.Create(ByName))) SlFolder(into, f, depth);
        }

        /// <summary>Opens or closes a folder of the tree.</summary>
        public void ToggleNode(Guid folder) { if (_toggles.TryGetValue(folder, out var toggle)) toggle(); else { if (!_expanded.Remove(folder)) _expanded.Add(folder); Show("arvore"); } }

        public bool Expanded(Guid folder) => _expanded.Contains(folder);
        /// <summary>What is shown under an open folder of the tree: its rows and the parts of its subfolders (for the checks).</summary>
        public int Under(Guid folder) => _nodes.TryGetValue(folder, out var node) ? node.Children.Count : 0;

        // ---- items ----

        /// <summary>How many pages of each list of the tree are open ("folder:view"), so a reading again brings them all back and the scroll keeps its place.</summary>
        private readonly Dictionary<string, int> _pages = new Dictionary<string, int>();

        /// <summary>The items of a folder (null: the ones outside every folder), a page at a time; the next page comes when the end of the list is on screen (or with «Ver mais»). <paramref name="view"/> is all, unfiled or returned.</summary>
        private void LoadItems(TreeNode into, Guid? folder, int depth, int page, string view, bool hasLinks = false)
        {
            var key = (folder ?? Guid.Empty) + ":" + view;
            LoadPages(into, folder, depth, page, page == 1 && _pages.TryGetValue(key, out var open) ? Math.Max(1, open) : 1, view, hasLinks, key);
        }

        /// <summary>The address the tree asks for a page of a folder with the order chosen now (for the checks).</summary>
        public string PagePath(Guid folder, int page) => ListPath("all", folder, "", _sort, page, TreePage, _dir);

        /// <summary>Asks for <paramref name="count"/> pages at once, each into its own part so they keep their order whatever answer comes first; the last one says whether there is more.</summary>
        private void LoadPages(TreeNode into, Guid? folder, int depth, int first, int count, string view, bool hasLinks, string key)
        {
            var parts = new List<TreeNode>(); for (var i = 0; i < count; i++) parts.Add(into.Part()); var tail = into.Part(); var last = first + count - 1;
            if (into.Model == _model || into.Model == _coming) _pages[key] = Math.Min(last, 50);
            for (var i = 0; i < count; i++)
            {
                var page = first + i; var part = parts[i];
                TreeGet(part, ListPath(view, folder, "", _sort, page, TreePage, _dir), root =>
                {
                    foreach (var item in Arr(root, "items")) SlItem(part, item, depth);
                    if (page != last) return;
                    var total = I(root, "total"); var shown = page * TreePage;
                    if (total > shown)
                    {
                        TreeLine more = null; var asked = false;
                        void Next() { if (asked || !tail.Alive) return; asked = true; tail.Remove(more); LoadPages(into, folder, depth, last + 1, 1, view, false, key); Touch(); }
                        more = Note(tail, () => { var button = UiKit.Button("Ver mais (" + (total - shown) + ")", Next, "lv-btn-flat"); button.name = "tree-more"; button.style.marginLeft = 30 + depth * 16; button.style.alignSelf = Align.Center; return button; });
                        more.WhenSeen = Next;
                    }
                    else if (first == 1 && count == 1 && part.Children.Count == 0 && folder != null && !hasLinks) MutedNote(tail, "Pasta vazia.", depth);
                });
            }
        }

        private void SlItem(TreeNode into, JsonElement item, int depth, string where = "")
        {
            var id = G(item, "itemId"); var name = S(item, "name"); var category = S(item, "category");
            var flags = (Flag(item, "favorite") ? "★ " : "") + (Flag(item, "hasUpdate") ? "versão nova · " : "") + (S(item, "origin") is "returned" or "recovered" ? "devolvido · " : "");
            var limits = LimitWords((int)I(item, "ownerRights")); if (limits.Length > 0) limits = " · " + limits;
            var line = SlRow(into, depth, IconOfCategory(category), "lv-accent", name, flags + CategoryWords(category) + limits + where, id, "item", null); if (!into.Alive) return;
            var data = item; into.Model.Data[id] = item; line.Drag = true;
            line.Down = e => { if (e.button == 1 && !(e.target is Button)) { ContextAt = e.position; OpenItemMenu(data, e.position, () => Refresh()); e.StopPropagation(); } else if (e.button == 0 && e.clickCount == 2 && !(e.target is Button)) Activate(data); };
        }

        // ---- links ----

        /// <summary>The links of a folder (null: the top), each a row with the arrow picture; a broken one says so and can only be moved, renamed or deleted.</summary>
        private void LoadLinks(TreeNode into, Guid? folder, int depth) => TreeGet(into, Inv + "/links" + (folder is { } f ? "?folderId=" + f : ""), root =>   // a server without links shows the folders as before
        {
            var at = 0; foreach (var link in Items(root)) SlLink(into, link, depth, at++);
        }, true);

        private void SlLink(TreeNode into, JsonElement link, int depth, int at)
        {
            var id = G(link, "linkId"); var broken = Flag(link, "broken"); var category = S(link, "category");
            var meta = broken ? "link quebrado" : "link · " + CategoryWords(category);
            var line = SlRow(into, depth, broken ? "unlink" : "link", broken ? "lv-muted" : "lv-accent", S(link, "name"), meta, id, "link", null, at); if (!into.Alive) return;   // links come first, before the items that may have arrived already
            var data = link; into.Model.Data[id] = link; line.Drag = true;
            line.Tooltip = broken ? "O original foi dado, vendido, usado ou está na lixeira." : "Link para «" + S(link, "targetName") + "»: usar o link usa o original; apagar o link não apaga o original.";
            line.Down = e => { if (e.button == 1 && !(e.target is Button)) { ContextAt = e.position; OpenLinkMenu(data, e.position); e.StopPropagation(); } else if (e.button == 0 && e.clickCount == 2 && !(e.target is Button) && !broken) Activate(Original(data)); };
        }

        /// <summary>What a link points at, in the shape of an item of the list (for the actions that take an item).</summary>
        public static JsonElement Original(JsonElement link) => JsonSerializer.SerializeToElement(new { itemId = G(link, "targetItemId"), assetId = G(link, "assetId"), name = S(link, "targetName"), category = S(link, "category") });

        /// <summary>Shows the original of a link in the tree, picked.</summary>
        public void ShowOriginal(JsonElement link)
        {
            var target = G(link, "targetItemId"); _picked.Clear(); _picked.Add(target);
            if (Guid.TryParse(S(link, "targetFolderId"), out var folder)) ShowFolder(folder); else { _find = ""; _searchBox?.SetValueWithoutNotify(""); _tab = "mine"; Redraw(); }
        }

        /// <summary>What a double click does with an item: opens a note or script, puts on what the body can wear, places a construction, looks at the rest.</summary>
        public void Activate(JsonElement item)
        {
            var category = S(item, "category"); var reload = (Action)(() => Refresh());
            switch (category)
            {
                case "notecards": case "scripts": RunItem(InventoryAction.Open, item, null, reload); break;
                case "clothing": case "accessories": RunItem(InventoryAction.Wear, item, null, reload); break;
                case "packages": case "objects": case "models": RunItem(InventoryAction.Place, item, null, reload); break;
                default: RunItem(InventoryAction.Preview, item, null, reload); break;
            }
        }

        // ---- the places that are not folders ----

        private void SlPlace(TreeNode into, Guid id, string name, string icon, Action<TreeNode, int> populate)
        {
            if (!into.Alive) return; var model = into.Model; TreeNode under = null;
            void Toggle() { if (_expanded.Remove(id)) { _picked.ExceptWith(model.Forget(under)); under = under.Renew(); model.Nodes[id] = under; } else { _expanded.Add(id); populate(under, 1); } model.Changed(); SaveView(); Touch(); }
            var line = SlRow(into, 0, icon, "lv-accent", name, "", id, "place", Toggle); line.IsOpen = () => _expanded.Contains(id); model.Toggles[id] = Toggle;
            if (id == TrashId) line.DropTag = "drop-trash";
            under = into.Part(); model.Nodes[id] = under; if (_expanded.Contains(id)) populate(under, 1);
        }

        /// <summary>
        /// «Roupa atual»: what the body wears now (the clothes of each slot and the attachments), a button that saves it as a look, and the saved looks with «Vestir». It reads the avatar and the saved looks
        /// the avatar window already keeps; there is no second wardrobe.
        /// </summary>
        private void PopulateOutfit(TreeNode into, int depth)
        {
            Note(into, () => { var save = UiKit.Button("Salvar como aparência…", () => SaveOutfit(), "lv-btn-flat"); save.name = "outfit-save"; save.tooltip = "Cria em «Aparências» uma pasta com links para o que você veste e guarda o resto da aparência."; save.style.marginLeft = 34 + depth * 16; save.style.alignSelf = Align.Center; return save; });
            TreeGet(into, AvatarRoute, avatar =>
            {
                foreach (var worn in Arr(avatar, "equippedItems").Where(w => S(w, "itemKey").Length > 0 && S(w, "itemKey") != "none" && S(w, "slot") is not ("hair" or "eyes")))
                {
                    var slot = S(worn, "slot"); var key = S(worn, "itemKey"); var piece = LifeVerse.Shared.Avatar.AvatarRules.Find(slot, key);
                    var line = SlRow(into, depth, "avatar", "lv-accent", piece?.Label ?? "Peça própria", AvatarStudioWindow.SlotWords(slot), Guid.NewGuid(), "worn", null);
                    if (BodyPartWear.CanTakeOff(slot, key, S(avatar, "baseModel")))
                    {
                        var required = Array.IndexOf(LifeVerse.Shared.Avatar.AvatarRules.RequiredSlots, slot) >= 0; var raw = avatar.GetRawText(); var label = piece?.Label ?? "A peça";
                        line.Extra = row => { var take = UiKit.Button("Tirar", () => TakeOffSlot(raw, slot, label), "lv-btn-flat"); take.tooltip = required ? "Este lugar nunca fica vazio: volta a peça básica do corpo." : "Deixa este lugar vazio."; take.name = "take-off-" + slot; row.Add(UiKit.Spacer()); row.Add(take); };
                    }
                }
                TreeGet(into, AttachmentsWindow.Route, root =>
                {
                    var attached = AttachmentData.ParseList(root.GetRawText(), out _).Where(x => x.Equipped).ToList();
                    foreach (var a in attached)
                    {
                        var data = a; var line = SlRow(into, depth, "avatar", "lv-accent", string.IsNullOrWhiteSpace(a.Name) ? "Objeto" : a.Name, a.PointName, a.InventoryItemId, "worn", null);
                        line.Extra = row => { row.Add(UiKit.Spacer()); row.Add(UiKit.Button("Tirar", () => this.Then(_c.Api.ApiAsync("DELETE", AttachmentsWindow.Route + "/" + data.Id, null), r => { if (r.Status >= 200 && r.Status < 300) { _c.AttachmentsChanged?.Invoke(); Say(data.Name + " tirado do corpo.", false); Refresh(); } else Say(AttachmentsWindow.Explain(r.Body) ?? UiTasks.Explain(r.Status, r.Body), true); }), "lv-btn-flat")); };
                    }
                    var layerPart = into.Part();   // the layers keep their place above the outfits, whichever answer comes first
                    TreeGet(layerPart, LayersRoute, layers =>   // quiet: a platform without layers yet still lists the outfits
                    {
                        foreach (var layer in Arr(layers, "layers"))
                        {
                            var item = G(layer, "itemId"); var name = S(layer, "name"); var kind = S(layer, "kind");
                            var line = SlRow(layerPart, depth, IconOfCategory(LifeVerse.Shared.Avatar.BodyLayerRules.CategoryOf(kind)), "lv-accent", name.Length > 0 ? name : LifeVerse.Shared.Avatar.BodyLayerRules.KindLabel(kind), LifeVerse.Shared.Avatar.BodyLayerRules.KindLabel(kind), item, "worn", null);
                            line.Extra = row => { var take = UiKit.Button("Tirar", () => WearLayer(item, name, false), "lv-btn-flat"); take.name = "layer-off-" + item; take.tooltip = "Tira esta camada da pele."; row.Add(UiKit.Spacer()); row.Add(take); };
                        }
                    }, true);
                    TreeGet(into, OutfitsRoute, outfits =>
                    {
                        var saved = Items(outfits); if (saved.Count > 0) Note(into, () => { var heading = UiKit.Text("Aparências salvas", "lv-small", "lv-muted"); heading.style.marginLeft = 34 + depth * 16; return heading; });
                        foreach (var outfit in saved)
                        {
                            var folder = G(outfit, "folderId"); var name = S(outfit, "name"); var links = Arr(outfit, "links").Count; var broken = I(outfit, "broken");
                            var line = SlRow(into, depth, "layers", "lv-sun", name, links + (links == 1 ? " peça" : " peças") + (broken > 0 ? " · " + broken + " quebrada(s)" : ""), folder, "look", null);
                            line.Extra = row =>
                            {
                                row.Add(UiKit.Spacer());
                                var wear = UiKit.Button("Vestir", () => WearOutfit(folder, name, "replace"), "lv-btn-flat"); wear.name = "outfit-wear-" + folder; wear.tooltip = "Troca a roupa atual por esta aparência."; row.Add(wear);
                                var add = UiKit.Button("Adicionar", () => WearOutfit(folder, name, "add"), "lv-btn-flat"); add.name = "outfit-add-" + folder; add.tooltip = "Põe as peças desta aparência por cima do que você veste."; row.Add(add);
                                row.Add(Sure("Apagar", () => "Mandar a aparência «" + name + "» para a lixeira? As peças continuam no inventário.", () => Change("DELETE", Inv + "/folders/" + folder, null, "Aparência na lixeira.", () => Refresh()), "lv-btn-flat"));
                            };
                        }
                    });
                });
            });
        }

        /// <summary>Takes the piece of a slot off the avatar (or puts the plain one back in a slot that cannot be empty) and saves it; the platform checks the request.</summary>
        public void TakeOffSlot(string avatarJson, string slot, string name)
        {
            var request = BodyPartWear.TakeOff(avatarJson, slot, out var error); if (request == null) { Say(error == "already_plain" ? "Já é a peça básica." : "Não deu para tirar (" + error + ").", true); return; }
            this.Then(_c.Api.ApiAsync("PUT", AvatarRoute, request), saved =>
            {
                if (saved.Status < 200 || saved.Status >= 300) { Say(Words(saved.Status, saved.Body), true); return; }
                _c.AttachmentsChanged?.Invoke(); Say(name + " tirado.", false); Refresh();
            });
        }

        private const string AvatarRoute = "/api/v1/users/me/avatar";
        public const string OutfitsRoute = "/api/v1/inventory/outfits";

        /// <summary>Asks for a name and saves what is worn now as an outfit in «Aparências».</summary>
        public void SaveOutfit()
        {
            ContextAt = new Vector2(420, 160);
            AskName("Nome da aparência", "Minha aparência", value => Change("POST", OutfitsRoute, new { name = value }, "Aparência «" + value + "» salva em Aparências.", () => { var home = _folders.FirstOrDefault(x => S(x, "systemType") == "outfits"); if (home.ValueKind == JsonValueKind.Object) _expanded.Add(G(home, "id")); Refresh(); }));
        }

        /// <summary>Puts an outfit on: "replace" trades the whole look, "add" puts its pieces over what is worn. The platform checks it and saves it in one step.</summary>
        public void WearOutfit(Guid folder, string name, string mode) => this.Then(_c.Api.ApiAsync("POST", OutfitsRoute + "/" + folder + "/wear", JsonSerializer.Serialize(new { mode })), r =>
        {
            if (r.Status < 200 || r.Status >= 300) { Say(Words(r.Status, r.Body), true); return; }
            var skipped = Arr(Json.One(r.Body).Element, "lookSkipped").Count;
            var said = (mode == "add" ? "«" + name + "» adicionada à roupa atual." : "«" + name + "» vestida.") + (skipped > 0 ? " " + skipped + " peça(s) não voltaram: não estão mais no inventário." : "");
            _c.AttachmentsChanged?.Invoke(); Say(said, skipped > 0); _c.Notices.Show(said, skipped > 0 ? NoticeKind.Warn : NoticeKind.Good); Refresh();
        });

        /// <summary>The outfit takes what is worn now (its links are made again).</summary>
        public void UpdateOutfit(Guid folder, string name) => Change("PUT", OutfitsRoute + "/" + folder, "{}", "«" + name + "» agora é a roupa atual.", () => { _expanded.Add(folder); Refresh(); });

        // ---- the actions of a kind: a gesture, a landmark ----

        private void ReadText(Guid item, Action<string> then) => this.Then(_c.Api.ApiAsync("GET", TextItemWindow.Route + "/" + item), r =>
        {
            if (r.Status != 200) { Say(Words(r.Status, r.Body), true); return; }
            var view = Json.One(r.Body); then(view.Text("text"));
        });

        /// <summary>Does a gesture of the inventory: its animations, lines and waits, in order.</summary>
        public void RunGesture(Guid item, string name) => ReadText(item, text =>
        {
            var steps = GestureScript.Steps(text); if (steps.Count == 0) { Say("O gesto «" + name + "» está vazio.", true); return; }
            Say("Gesto «" + name + "»…", false); GestureRunner.Run(_c, steps, this, Say);
        });

        /// <summary>Asks for the chat word of a gesture («/oi»; empty takes it away) and saves it in the gesture.</summary>
        public void SetTrigger(Guid item, string name) => ReadText(item, text =>
        {
            ContextAt = new Vector2(420, 160);
            AskName("Gatilho do gesto «" + name + "» (ex.: /oi; vazio tira)", GestureScript.Trigger(text), value =>
            {
                var changed = GestureScript.WithTrigger(text, value); if (changed == null) { Say("O gatilho é uma barra e 2 a 16 letras minúsculas ou números, como /oi.", true); return; }
                Change("PUT", TextItemWindow.Route + "/" + item, new { text = changed }, GestureScript.ValidTrigger(value.Trim().ToLowerInvariant()) ? "Gatilho " + value.Trim().ToLowerInvariant() + " salvo." : "Gatilho tirado.", () => Refresh());
            }, true);
        });

        /// <summary>Puts a body part of the inventory on the avatar: reads the avatar, applies the part and saves it (the platform checks the limits).</summary>
        public void WearBodyPart(Guid item, string name) => ReadText(item, part => this.Then(_c.Api.ApiAsync("GET", AvatarRoute), avatar =>
        {
            if (avatar.Status != 200) { Say(Words(avatar.Status, avatar.Body), true); return; }
            var request = BodyPartWear.Apply(avatar.Body, part, out var error); if (request == null) { Say("Esta parte do corpo não pode ser aplicada (" + error + ").", true); return; }
            this.Then(_c.Api.ApiAsync("PUT", AvatarRoute, request), saved =>
            {
                if (saved.Status < 200 || saved.Status >= 300) { Say(Words(saved.Status, saved.Body), true); return; }
                _c.AttachmentsChanged?.Invoke(); Say(name + " aplicado ao avatar.", false); _c.Notices.Show(name + " aplicado ao avatar.", NoticeKind.Good); Refresh();
            });
        }));

        /// <summary>Takes the person to the place a landmark marks.</summary>
        public void GoToLandmark(Guid item, string name) => ReadText(item, text =>
        {
            if (!GestureScript.Place(text, out var island, out var x, out var z) || _c.TravelTo == null) { Say("O marco «" + name + "» não tem um lugar válido.", true); return; }
            Say("Indo para «" + name + "»…", false); _c.TravelTo(island, x, z);
        });

        /// <summary>Opens the profile of the person a calling card points at.</summary>
        public void OpenCard(Guid item, string name) => ReadText(item, text =>
        {
            var person = Guid.Empty;
            try { using var doc = JsonDocument.Parse(text); if (doc.RootElement.TryGetProperty("userId", out var who) && who.ValueKind == JsonValueKind.String) Guid.TryParse(who.GetString(), out person); }
            catch (JsonException) { }
            if (person == Guid.Empty) { Say("O cartão «" + name + "» não aponta para ninguém.", true); return; }
            new ProfileHubWindow(_c, person).Open();
        });

        private void PopulateTrash(TreeNode into, int depth)
        {
            TreeGet(into, Inv + "/trash", bin => TreeGet(into, ListPath("trash", null, "", "", 1, TreePage), root =>
            {
                foreach (var f in Arr(bin, "folders"))
                {
                    var id = G(f, "id"); var name = S(f, "name"); var line = SlRow(into, depth, "folder", "lv-sun", name, I(f, "items") + " itens", id, "binned-folder", null);
                    line.Extra = row => { row.Add(UiKit.Spacer()); row.Add(UiKit.Button("Restaurar", () => Change("POST", Inv + "/folders/" + id + "/restore", "{}", name + " voltou da lixeira.", () => Refresh()), "lv-btn-flat")); };
                }
                foreach (var item in Arr(root, "items"))
                {
                    var id = G(item, "itemId"); var name = S(item, "name"); var line = SlRow(into, depth, IconOfCategory(S(item, "category")), "lv-accent", name, CategoryWords(S(item, "category")), id, "binned", null);
                    line.Extra = row =>
                    {
                        row.Add(UiKit.Spacer()); row.Add(UiKit.Button("Restaurar", () => Change("POST", Inv + "/items/" + id + "/restore", "{}", name + " voltou da lixeira.", () => Refresh()), "lv-btn-flat"));
                        row.Add(Sure("Apagar de vez", () => "Apagar " + name + " para sempre?", () => Change("DELETE", Inv + "/items/" + id + "/purge", null, name + " foi apagado.", () => Refresh()), "lv-btn-flat"));
                    };
                }
                if (into.Children.Count == 0) MutedNote(into, "A lixeira está vazia.", depth);
            }));
        }

        // ---- search and recents ----

        private void SearchResults(TreeNode into)
        {
            var words = _find.ToLowerInvariant(); var folders = _folders.Where(f => S(f, "name").ToLowerInvariant().Contains(words)).OrderBy(f => PathOf(G(f, "id")), Comparer<string>.Create(ByName)).ToList();
            foreach (var f in folders)
            {
                var id = G(f, "id"); var key = S(f, "systemType"); var line = SlRow(into, 0, key.Length > 0 ? IconOfSystem(key) : "folder", key.Length > 0 ? "lv-accent" : "lv-sun", PathOf(id), I(f, "itemCount") + " itens", id, "folder", () => ShowFolder(id));
                line.DropTag = "drop-folder:" + id; var data = f; into.Model.Data[id] = f; line.Down = e => { if (e.button == 1 && !(e.target is Button)) { ContextAt = e.position; OpenFolderMenu(id, S(data, "name"), ParentOf(data), e.position); e.StopPropagation(); } };
            }
            TreeGet(into, ListPath("all", null, _find, _sort, 1, 100, _dir), root =>
            {
                var items = Arr(root, "items"); foreach (var item in items) SlItem(into, item, 0, Has(item, "folderId") && _folders.Count > 0 ? " · " + PathOf(G(item, "folderId")) : "");
                if (items.Count == 0 && folders.Count == 0) MutedNote(into, "Nada encontrado para «" + _find + "».", -2);
                else if (I(root, "total") > items.Count) MutedNote(into, "Mostrando " + items.Count + " de " + I(root, "total") + ": refine a busca.", -2);
            });
        }

        /// <summary>Clears the search and shows a folder open in the tree.</summary>
        public void ShowFolder(Guid folder)
        {
            var at = ParentOf(_folders.FirstOrDefault(f => G(f, "id") == folder)); var seen = new HashSet<Guid>();
            while (at is { } parent && seen.Add(parent)) { _expanded.Add(parent); at = ParentOf(_folders.FirstOrDefault(f => G(f, "id") == parent)); }
            _expanded.Add(folder); _find = ""; if (_searchBox != null) _searchBox.SetValueWithoutNotify(""); _tab = "mine"; Redraw();
        }

        private void Recent(TreeNode into) => TreeGet(into, ListPath("recent", null, "", "", 1, 100), root =>
        {
            var items = Arr(root, "items"); foreach (var item in items) SlItem(into, item, 0, Has(item, "folderId") && _folders.Count > 0 ? " · " + PathOf(G(item, "folderId")) : "");
            if (items.Count == 0) MutedNote(into, "Você ainda não usou nenhum item.", -2);
        });

        // ---- the bottom bar and the options ----

        /// <summary>A small menu at a point: a title and entries that run and close it (Esc closes it too).</summary>
        public FloatingWindow Popup(string title, Vector2 at, params (string Label, bool On, Action Run)[] entries)
        {
            Menu?.Close(); var menu = new FloatingWindow(_c.Ui, "inventory-popup", title, 250f, -1f, at); menu.MoveTo(at); Menu = menu;
            foreach (var (label, on, run) in entries) { var action = run; var b = UiKit.Button(label, () => { menu.Close(); action(); }, "lv-btn-flat"); b.style.unityTextAlign = TextAnchor.MiddleLeft; b.SetEnabled(on); b.name = "pop-" + label; menu.Body.Add(b); }
            menu.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Escape) { menu.Close(); e.StopPropagation(); } }, TrickleDown.TrickleDown);
            CloseOnOutside(menu); menu.Open(); menu.Body.Q<Button>()?.Focus(); return menu;
        }
        /// <summary>The small menu open now (for the checks).</summary>
        public FloatingWindow Menu { get; private set; }

        private static Vector2 Below(VisualElement element) => new Vector2(element.worldBound.xMin, element.worldBound.yMax + 2);

        private void CreateMenu(VisualElement anchor)
        {
            var at = Below(anchor); var here = TargetFolder();
            Popup("Criar", at,
                ("Nova pasta", true, () => NewFolderHere()), ("Nova nota", true, () => CreateText("notecard", here, () => Refresh())), ("Novo script", true, () => CreateText("script", here, () => Refresh())),
                ("Novo gesto", true, () => CreateThing("gesture", "Gesto novo", null, here)), ("Novo marco (onde estou)", _c.Here() != null, () => NewLandmark(here)),
                ("Parte do corpo: forma", true, () => CreateThing("bodypart", "Forma nova", "{\"part\":\"shape\"}", here)), ("Parte do corpo: cabelo", true, () => CreateThing("bodypart", "Cabelo novo", "{\"part\":\"hair\",\"style\":\"short\"}", here)),
                ("Parte do corpo: pele", true, () => CreateThing("bodypart", "Pele nova", "{\"part\":\"skin\",\"color\":\"#E0B090\"}", here)), ("Parte do corpo: olhos", true, () => CreateThing("bodypart", "Olhos novos", "{\"part\":\"eyes\",\"color\":\"#3A6EA5\"}", here)),
                ("Nova tatuagem", true, () => CreateThing("tattoo", "Tatuagem nova", null, here)), ("Nova máscara alfa", true, () => CreateThing("alpha", "Máscara alfa nova", null, here)),
                ("Nova camada universal", true, () => CreateThing("universal", "Camada universal nova", null, here)));
        }

        /// <summary>The folder a new thing goes into: the real folder picked (a system folder too), or none (the server puts it in the folder of its kind).</summary>
        private Guid? TargetFolder() { foreach (var id in _picked) if (_kinds.TryGetValue(id, out var kind) && kind == "folder") return id; return null; }

        public void NewFolderHere()
        {
            var parent = TargetFolder(); ContextAt = new Vector2(420, 160);
            AskName("Nova pasta" + (parent is { } p ? " em " + FolderName(p) : ""), "Nova pasta", value => Change("POST", Inv + "/folders", new { name = value, parentId = parent }, "Pasta criada.", () => { if (parent is { } open) _expanded.Add(open); Refresh(); }));
        }

        /// <summary>A gesture, landmark or body part as a new item (the server checks what it holds).</summary>
        public void CreateThing(string kind, string name, string text, Guid? folder, Action then = null) => this.Then(_c.Api.ApiAsync("POST", TextItemWindow.Route, JsonSerializer.Serialize(new { kind, name, text, folderId = folder })), r =>
        {
            if (r.Status != 201 && r.Status != 200) { Say(Words(r.Status, r.Body), true); return; }
            Say(name + " criado no inventário.", false); _c.Notices.Show(name + " criado.", NoticeKind.Good); if (folder is { } f) _expanded.Add(f); Refresh(); then?.Invoke();
        });

        private void NewLandmark(Guid? folder)
        {
            var here = _c.Here(); if (here == null) { Say("Entre numa ilha para marcar um lugar.", true); return; }
            var (island, position) = here.Value; var text = JsonSerializer.Serialize(new { islandId = island, x = position.x, y = position.y, z = position.z, note = "" });
            ContextAt = new Vector2(420, 160); AskName("Nome do marco", "Meu marco", value => CreateThing("landmark", value, text, folder));
        }

        /// <summary>The Lixeira button: with something picked, sends it to the bin; with nothing, opens the bin in the tree.</summary>
        public void TrashAction()
        {
            var items = _picked.Where(id => _kinds.TryGetValue(id, out var k) && k == "item").ToList(); var folders = _picked.Where(id => _kinds.TryGetValue(id, out var k) && k == "folder" && !IsSystemFolder(id)).ToList();
            var links = _picked.Where(id => _kinds.TryGetValue(id, out var k) && k == "link").ToList(); foreach (var id in links) Change("DELETE", Inv + "/links/" + id, null, null, null);
            if (items.Count + folders.Count == 0 && links.Count > 0) { Say(links.Count + (links.Count == 1 ? " link apagado." : " links apagados."), false); schedule.Execute(() => Refresh()).ExecuteLater(600); return; }
            if (items.Count + folders.Count == 0)
            {
                if (_picked.Any(id => _kinds.TryGetValue(id, out var k) && k == "folder" && IsSystemFolder(id))) { Say(Words(400, "{\"error\":\"system_folder\"}"), true); return; }
                _tab = "mine"; PaintTabs(); _find = ""; _searchBox?.SetValueWithoutNotify(""); _expanded.Add(TrashId); Redraw(); return;
            }
            foreach (var id in items) Change("DELETE", Inv + "/items/" + id, null, null, null); foreach (var id in folders) Change("DELETE", Inv + "/folders/" + id, null, null, null);
            Say((items.Count + folders.Count) + " na lixeira.", false); schedule.Execute(() => Refresh()).ExecuteLater(600);
        }

        private bool IsSystemFolder(Guid id) => S(_folders.FirstOrDefault(f => G(f, "id") == id), "systemType").Length > 0;

        private void OptionsMenu(VisualElement anchor)
        {
            string Mark(string id) => _sort == id ? "✓ " : "   ";
            Popup("Opções", Below(anchor),
                (Mark("") + "Ordem padrão (favoritos primeiro)", true, () => SetSort("")), (Mark("name") + "Ordenar por nome", true, () => SetSort("name")), (Mark("date") + "Ordenar pelos mais novos", true, () => SetSort("date")),
                ("Atualizar", true, () => Refresh()), ((_side ? "✓ " : "   ") + "Propriedades ao lado", true, () => SetSidePanel(!_side)), ("Abrir outra janela do inventário", true, () => OpenAnother()), ("Mostrar os recentes", true, () => SetTab("recent")), ("Esvaziar a lixeira…", true, () => Confirm("Apagar para sempre tudo o que está na lixeira?", () => Change("POST", Inv + "/trash/empty", "{}", "Lixeira esvaziada.", () => Refresh()))));
        }

        /// <summary>Changes the order of the lists of the tree.</summary>
        public void SetSort(string sort) { _sort = sort ?? ""; _dir = ""; SaveView(); Refresh(); }

        /// <summary>A small question with Sim and Não (Esc says no).</summary>
        public void Confirm(string question, Action yes)
        {
            var window = new FloatingWindow(_c.Ui, "inventory-confirm", "Confirmar", 320f, -1f, ContextAt); window.MoveTo(ContextAt);
            var text = UiKit.Text(question); text.style.whiteSpace = WhiteSpace.Normal; window.Body.Add(text);
            window.Body.Add(UiKit.Row(UiKit.Button("Sim", () => { window.Close(); yes(); }, "lv-btn-primary"), UiKit.Button("Não", () => window.Close())));
            window.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Escape) { window.Close(); e.StopPropagation(); } }, TrickleDown.TrickleDown); window.Open();
        }
    }
}
