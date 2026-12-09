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
        public const int TreePage = 50;

        private string _tab = "mine", _find = "";
        private VisualElement _tree; private TextField _searchBox; private Button _tabMine, _tabRecent; private IVisualElementScheduledItem _searchTimer;
        private readonly HashSet<Guid> _picked = new HashSet<Guid>(); private readonly Dictionary<Guid, VisualElement> _rows = new Dictionary<Guid, VisualElement>(); private readonly Dictionary<Guid, string> _kinds = new Dictionary<Guid, string>();
        private readonly Dictionary<Guid, Action> _toggles = new Dictionary<Guid, Action>(); private HashSet<Guid> _keep = new HashSet<Guid>(); private Guid _anchor; private readonly Dictionary<Guid, JsonElement> _data = new Dictionary<Guid, JsonElement>();

        private readonly HashSet<Guid> _expanded = new HashSet<Guid>(); private readonly Dictionary<Guid, VisualElement> _nodes = new Dictionary<Guid, VisualElement>();

        public string Tab => _tab;
        public string Find => _find;
        /// <summary>What is selected now (items and folders).</summary>
        public IReadOnlyCollection<Guid> Picked => _picked;

        /// <summary>The picture of a system folder.</summary>
        public static string IconOfSystem(string key) => key switch
        {
            "animations" => "play", "body_parts" => "user", "clothing" => "avatar", "gestures" => "hand", "landmarks" => "pin", "notecards" => "doc", "objects" => "cube", "scripts" => "code", "sounds" => "volume", "textures" => "texture", _ => "folder",
        };

        // ---- the page ----

        private void Tree() => LoadFolders(() =>
        {
            Reset(); _nodes.Clear(); _picked.Clear(); _rows.Clear(); _kinds.Clear(); _data.Clear(); _toggles.Clear(); _anchor = Guid.Empty; var stage = Stage(); stage.Clear();
            stage.Add(Header()); stage.Add(Tabs());
            var scroll = new ScrollView { name = "tree" }; scroll.style.flexGrow = 1; scroll.style.flexShrink = 1; scroll.style.minHeight = 0; scroll.focusable = true; scroll.tabIndex = 0; stage.Add(scroll); RegisterKeys(); _tree = scroll.contentContainer;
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
            var header = UiKit.Row(_searchBox, IconButton("rotate", "Atualizar", "inventory-refresh", () => Refresh()), options); header.style.marginBottom = 4; return header;
        }

        private VisualElement Tabs()
        {
            _tabMine = UiKit.Button("Meu inventário", () => SetTab("mine"), "lv-btn-flat"); _tabRecent = UiKit.Button("Recentes", () => SetTab("recent"), "lv-btn-flat");
            foreach (var tab in new[] { _tabMine, _tabRecent }) tab.AddToClassList("lv-tab"); _tabMine.name = "tab-mine"; _tabRecent.name = "tab-recent"; PaintTabs();
            var row = UiKit.Row(_tabMine, _tabRecent); row.style.marginBottom = 4; return row;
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
            var bar = UiKit.Row(create, folder, trash, UiKit.Spacer(), gear); bar.style.marginTop = 4; return bar;
        }

        // ---- drawing the tree ----

        private void Redraw()
        {
            if (_tree == null) return; _tree.Clear(); RowIds.Clear(); _nodes.Clear(); _rows.Clear(); _kinds.Clear(); _data.Clear(); _toggles.Clear(); _keep = new HashSet<Guid>(_picked); _picked.Clear(); PaintTabs();
            var holder = new VisualElement { name = "tree-body" }; _tree.Add(holder);   // later answers for an older drawing land in a holder that is gone
            if (_find.Length > 0) SearchResults(holder); else if (_tab == "recent") Recent(holder); else Root(holder);
        }

        private Guid? ParentOf(JsonElement folder) => Guid.TryParse(S(folder, "parentId"), out var p) ? p : (Guid?)null;
        private static int ByName(string a, string b) => string.Compare(a, b, CultureInfo.GetCultureInfo("pt-BR"), CompareOptions.IgnoreCase);

        private void Root(VisualElement into)
        {
            var systems = _folders.Where(f => ParentOf(f) == null && S(f, "systemType").Length > 0).Select(f => (Name: S(f, "name"), Draw: (Action)(() => SlFolder(into, f, 0)))).ToList();
            systems.Add(("Roupa atual", () => SlPlace(into, OutfitId, "Roupa atual", "avatar", PopulateOutfit)));
            systems.Add(("Achados e perdidos", () => SlPlace(into, LostId, "Achados e perdidos", "undo", (box, depth) => LoadItems(box, null, depth, 1, "returned"))));
            systems.Add(("Lixeira", () => SlPlace(into, TrashId, "Lixeira", "trash", PopulateTrash)));
            foreach (var entry in systems.OrderBy(x => x.Name, Comparer<string>.Create(ByName))) entry.Draw();
            foreach (var f in _folders.Where(f => ParentOf(f) == null && S(f, "systemType").Length == 0).OrderBy(f => S(f, "name"), Comparer<string>.Create(ByName))) SlFolder(into, f, 0);
            var loose = new VisualElement(); into.Add(loose); LoadItems(loose, null, 0, 1, "unfiled");
        }

        /// <summary>A row of the tree: the arrow of a folder, its picture, the name and what is said beside it. A click picks it, Ctrl adds to the pick, Shift picks a stretch.</summary>
        private (VisualElement Row, Icon Caret, Icon Picture) SlRow(VisualElement into, int depth, string icon, string iconClass, string label, string meta, Guid id, string kind, bool open, Action toggle)
        {
            var row = new VisualElement { name = "r-" + id }; row.AddToClassList("lv-row"); row.style.flexDirection = FlexDirection.Row; row.style.alignItems = Align.Center; row.style.paddingLeft = 4 + depth * 16;
            Icon caret = null;
            if (toggle != null)
            {
                var arrow = UiKit.Button("", toggle, "lv-btn-flat"); arrow.name = "tree-" + id; arrow.AddToClassList("lv-nav-icon"); arrow.tooltip = "Abrir ou fechar a pasta"; caret = new Icon(open ? "caret-down" : "caret-right", 12); arrow.Add(caret); row.Add(arrow);
            }
            else { var gap = new VisualElement(); gap.style.width = 26; gap.style.flexShrink = 0; row.Add(gap); }   // as wide as the arrow of a folder (24 + 2), so names line up
            var picture = Tinted(new Icon(icon, 17), iconClass); picture.style.marginRight = 8; picture.style.flexShrink = 0; row.Add(picture);
            var text = UiKit.Text(label, kind == "item" ? "lv-small" : "lv-bold"); text.style.marginRight = 8; text.style.flexShrink = 1; row.Add(text);
            if (meta.Length > 0) { var note = UiKit.Text(meta, "lv-small", "lv-muted"); note.style.flexShrink = 0; row.Add(note); }
            into.Add(row); RowIds.Add(id); _rows[id] = row; _kinds[id] = kind; if (_keep.Contains(id)) { _picked.Add(id); row.AddToClassList("lv-btn-selected"); }
            row.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.target is Button) return;
                _tree?.parent?.Focus(); if (e.button == 0) { Pick(id, e.ctrlKey || e.commandKey, e.shiftKey); if (e.clickCount == 2 && toggle != null) toggle(); }
                else if (e.button == 1 && !_picked.Contains(id)) Pick(id, false, false);
            });
            return (row, caret, picture);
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
            _anchor = id; Paint();
        }

        /// <summary>The rows on screen from top to bottom.</summary>
        public List<Guid> RowOrder() => _tree == null ? new List<Guid>() : _tree.Query<VisualElement>(className: "lv-row").ToList().Select(r => r.name != null && r.name.StartsWith("r-", StringComparison.Ordinal) && Guid.TryParse(r.name.Substring(2), out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty).ToList();

        private void Paint() { foreach (var pair in _rows) pair.Value.EnableInClassList("lv-btn-selected", _picked.Contains(pair.Key)); }

        // ---- folders ----

        private void SlFolder(VisualElement into, JsonElement f, int depth)
        {
            var id = G(f, "id"); var name = S(f, "name"); var key = S(f, "systemType"); var count = I(f, "itemCount");
            var under = new VisualElement(); Icon caret = null, picture = null; var open = _expanded.Contains(id);
            void Fill() { SubFolders(under, id, depth + 1); LoadItems(under, id, depth + 1, 1, "all"); }
            void Look() { caret.Name = _expanded.Contains(id) ? "caret-down" : "caret-right"; picture.Name = key.Length > 0 ? IconOfSystem(key) : _expanded.Contains(id) ? "folder-open" : "folder"; }
            void Toggle() { if (_expanded.Remove(id)) { Forget(under); under.Clear(); } else { _expanded.Add(id); Fill(); } Look(); SaveView(); }
            var made = SlRow(into, depth, key.Length > 0 ? IconOfSystem(key) : open ? "folder-open" : "folder", key.Length > 0 ? "lv-accent" : "lv-sun", name, count + (count == 1 ? " item" : " itens"), id, "folder", open, Toggle);
            caret = made.Caret; picture = made.Picture; var row = made.Row; row.userData = "drop-folder:" + id; _data[id] = f; if (key.Length == 0) TreeDrag(row, id); _toggles[id] = Toggle;
            row.RegisterCallback<PointerDownEvent>(e => { if (e.button == 1 && !(e.target is Button)) { ContextAt = e.position; OpenFolderMenu(id, name, ParentOf(f), e.position); e.StopPropagation(); } });
            into.Add(under); _nodes[id] = under; if (open) Fill();
        }

        private void SubFolders(VisualElement into, Guid parent, int depth)
        {
            foreach (var f in _folders.Where(x => ParentOf(x) == parent).OrderBy(x => S(x, "name"), Comparer<string>.Create(ByName))) SlFolder(into, f, depth);
        }

        private void Forget(VisualElement under) { foreach (var element in under.Query<VisualElement>().ToList()) if (element.name != null && element.name.StartsWith("r-", StringComparison.Ordinal) && Guid.TryParse(element.name.Substring(2), out var id)) { RowIds.Remove(id); _rows.Remove(id); _kinds.Remove(id); _data.Remove(id); _picked.Remove(id); _toggles.Remove(id); _nodes.Remove(id); } }

        /// <summary>Opens or closes a folder of the tree.</summary>
        public void ToggleNode(Guid folder) { if (_toggles.TryGetValue(folder, out var toggle)) toggle(); else { if (!_expanded.Remove(folder)) _expanded.Add(folder); Show("arvore"); } }

        public bool Expanded(Guid folder) => _expanded.Contains(folder);
        /// <summary>The rows shown under an open folder of the tree (for the checks).</summary>
        public int Under(Guid folder) => _nodes.TryGetValue(folder, out var node) ? node.childCount : 0;

        // ---- items ----

        /// <summary>The items of a folder (null: the ones outside every folder), a page at a time; «Ver mais» asks for the next page. <paramref name="view"/> is all, unfiled or returned.</summary>
        private void LoadItems(VisualElement into, Guid? folder, int depth, int page, string view)
        {
            Get(ListPath(view, folder, "", _sort, page, TreePage, _dir), root =>
            {
                foreach (var item in Arr(root, "items")) SlItem(into, item, depth);
                var total = I(root, "total"); var shown = page * TreePage;
                if (total > shown)
                {
                    VisualElement more = null; more = UiKit.Button("Ver mais (" + (total - shown) + ")", () => { more.RemoveFromHierarchy(); LoadItems(into, folder, depth, page + 1, view); }, "lv-btn-flat"); more.style.marginLeft = 30 + depth * 16; more.style.alignSelf = Align.FlexStart; into.Add(more);
                }
                else if (page == 1 && into.childCount == 0 && folder != null) { var empty = UiKit.Text("Pasta vazia.", "lv-small", "lv-muted"); empty.style.marginLeft = 34 + depth * 16; into.Add(empty); }
            });
        }

        private void SlItem(VisualElement into, JsonElement item, int depth, string where = "")
        {
            var id = G(item, "itemId"); var name = S(item, "name"); var category = S(item, "category");
            var flags = (Flag(item, "favorite") ? "★ " : "") + (Flag(item, "hasUpdate") ? "versão nova · " : "") + (S(item, "origin") is "returned" or "recovered" ? "devolvido · " : "");
            var made = SlRow(into, depth, IconOfCategory(category), "lv-accent", name, flags + CategoryWords(category) + where, id, "item", false, null); var row = made.Row; var data = item; _data[id] = item;
            row.RegisterCallback<PointerDownEvent>(e => { if (e.button == 1 && !(e.target is Button)) { ContextAt = e.position; OpenItemMenu(data, e.position, () => Refresh()); e.StopPropagation(); } else if (e.button == 0 && e.clickCount == 2 && !(e.target is Button)) Activate(data); });
            TreeDrag(row, id);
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

        private void SlPlace(VisualElement into, Guid id, string name, string icon, Action<VisualElement, int> populate)
        {
            var under = new VisualElement(); Icon caret = null, picture = null; var open = _expanded.Contains(id);
            void Look() { caret.Name = _expanded.Contains(id) ? "caret-down" : "caret-right"; }
            void Toggle() { if (_expanded.Remove(id)) { Forget(under); under.Clear(); } else { _expanded.Add(id); populate(under, 1); } Look(); SaveView(); }
            var made = SlRow(into, 0, icon, "lv-accent", name, "", id, "place", open, Toggle); caret = made.Caret; picture = made.Picture; _toggles[id] = Toggle;
            if (id == TrashId) made.Row.userData = "drop-trash";
            into.Add(under); _nodes[id] = under; if (open) populate(under, 1);
        }

        /// <summary>
        /// «Roupa atual»: what the body wears now (the clothes of each slot and the attachments), a button that saves it as a look, and the saved looks with «Vestir». It reads the avatar and the saved looks
        /// the avatar window already keeps; there is no second wardrobe.
        /// </summary>
        private void PopulateOutfit(VisualElement into, int depth)
        {
            var save = UiKit.Button("Salvar como visual…", () => { ContextAt = new Vector2(420, 160); AskName("Nome do visual", "Meu visual", value => Change("POST", AvatarRoute + "/looks", new { name = value }, "Visual «" + value + "» salvo.", () => Refresh())); }, "lv-btn-flat"); save.name = "outfit-save"; save.style.marginLeft = 34 + depth * 16; save.style.alignSelf = Align.FlexStart; into.Add(save);
            Get(AvatarRoute, avatar =>
            {
                foreach (var worn in Arr(avatar, "equippedItems").Where(w => S(w, "itemKey").Length > 0 && S(w, "itemKey") != "none" && S(w, "slot") is not ("hair" or "eyes")))
                {
                    var slot = S(worn, "slot"); var key = S(worn, "itemKey"); var piece = LifeVerse.Shared.Avatar.AvatarRules.Find(slot, key);
                    var made = SlRow(into, depth, "avatar", "lv-accent", piece?.Label ?? "Peça própria", AvatarStudioWindow.SlotWords(slot), Guid.NewGuid(), "worn", false, null);
                    if (BodyPartWear.CanTakeOff(slot, key, S(avatar, "baseModel")))
                    {
                        var required = Array.IndexOf(LifeVerse.Shared.Avatar.AvatarRules.RequiredSlots, slot) >= 0; var raw = avatar.GetRawText(); var label = piece?.Label ?? "A peça";
                        var take = UiKit.Button("Tirar", () => TakeOffSlot(raw, slot, label), "lv-btn-flat"); take.tooltip = required ? "Este lugar nunca fica vazio: volta a peça básica do corpo." : "Deixa este lugar vazio."; take.name = "take-off-" + slot;
                        made.Row.Add(UiKit.Spacer()); made.Row.Add(take);
                    }
                }
                Get(AttachmentsWindow.Route, root =>
                {
                    var attached = AttachmentData.ParseList(root.GetRawText(), out _).Where(x => x.Equipped).ToList();
                    foreach (var a in attached)
                    {
                        var data = a; var made = SlRow(into, depth, "avatar", "lv-accent", string.IsNullOrWhiteSpace(a.Name) ? "Objeto" : a.Name, a.PointName, a.InventoryItemId, "worn", false, null);
                        made.Row.Add(UiKit.Spacer()); made.Row.Add(UiKit.Button("Tirar", () => this.Then(_c.Api.ApiAsync("DELETE", AttachmentsWindow.Route + "/" + data.Id, null), r => { if (r.Status >= 200 && r.Status < 300) { _c.AttachmentsChanged?.Invoke(); Say(data.Name + " tirado do corpo.", false); Refresh(); } else Say(AttachmentsWindow.Explain(r.Body) ?? UiTasks.Explain(r.Status, r.Body), true); }), "lv-btn-flat"));
                    }
                    Get(AvatarRoute + "/looks", looks =>
                    {
                        var saved = Items(looks); if (saved.Count > 0) { var heading = UiKit.Text("Visuais salvos", "lv-small", "lv-muted"); heading.style.marginLeft = 34 + depth * 16; heading.style.marginTop = 4; into.Add(heading); }
                        foreach (var look in saved)
                        {
                            var id = G(look, "id"); var name = S(look, "name"); var made = SlRow(into, depth, "star", "lv-sun", name, "", id, "look", false, null);
                            made.Row.Add(UiKit.Spacer()); made.Row.Add(UiKit.Button("Vestir", () => Change("POST", AvatarRoute + "/looks/" + id + "/apply", "{}", name + " vestido.", () => { _c.AttachmentsChanged?.Invoke(); Refresh(); }), "lv-btn-flat"));
                            made.Row.Add(Sure("Apagar", () => "Apagar o visual " + name + "?", () => Change("DELETE", AvatarRoute + "/looks/" + id, null, "Visual apagado.", () => Refresh()), "lv-btn-flat"));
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

        private void PopulateTrash(VisualElement into, int depth)
        {
            Get(Inv + "/trash", bin => Get(ListPath("trash", null, "", "", 1, TreePage), root =>
            {
                foreach (var f in Arr(bin, "folders"))
                {
                    var id = G(f, "id"); var name = S(f, "name"); var made = SlRow(into, depth, "folder", "lv-sun", name, I(f, "items") + " itens", id, "binned-folder", false, null);
                    made.Row.Add(UiKit.Spacer()); made.Row.Add(UiKit.Button("Restaurar", () => Change("POST", Inv + "/folders/" + id + "/restore", "{}", name + " voltou da lixeira.", () => Refresh()), "lv-btn-flat"));
                }
                foreach (var item in Arr(root, "items"))
                {
                    var id = G(item, "itemId"); var name = S(item, "name"); var made = SlRow(into, depth, IconOfCategory(S(item, "category")), "lv-accent", name, CategoryWords(S(item, "category")), id, "binned", false, null);
                    made.Row.Add(UiKit.Spacer()); made.Row.Add(UiKit.Button("Restaurar", () => Change("POST", Inv + "/items/" + id + "/restore", "{}", name + " voltou da lixeira.", () => Refresh()), "lv-btn-flat"));
                    made.Row.Add(Sure("Apagar de vez", () => "Apagar " + name + " para sempre?", () => Change("DELETE", Inv + "/items/" + id + "/purge", null, name + " foi apagado.", () => Refresh()), "lv-btn-flat"));
                }
                if (into.childCount == 0) { var empty = UiKit.Text("A lixeira está vazia.", "lv-small", "lv-muted"); empty.style.marginLeft = 34 + depth * 16; into.Add(empty); }
            }));
        }

        // ---- search and recents ----

        private void SearchResults(VisualElement into)
        {
            var words = _find.ToLowerInvariant(); var folders = _folders.Where(f => S(f, "name").ToLowerInvariant().Contains(words)).OrderBy(f => PathOf(G(f, "id")), Comparer<string>.Create(ByName)).ToList();
            foreach (var f in folders)
            {
                var id = G(f, "id"); var key = S(f, "systemType"); var made = SlRow(into, 0, key.Length > 0 ? IconOfSystem(key) : "folder", key.Length > 0 ? "lv-accent" : "lv-sun", PathOf(id), I(f, "itemCount") + " itens", id, "folder", false, () => ShowFolder(id));
                made.Row.userData = "drop-folder:" + id; var data = f; made.Row.RegisterCallback<PointerDownEvent>(e => { if (e.button == 1 && !(e.target is Button)) { ContextAt = e.position; OpenFolderMenu(id, S(data, "name"), ParentOf(data), e.position); e.StopPropagation(); } });
            }
            Get(ListPath("all", null, _find, _sort, 1, 100, _dir), root =>
            {
                var items = Arr(root, "items"); foreach (var item in items) SlItem(into, item, 0, Has(item, "folderId") && _folders.Count > 0 ? " · " + PathOf(G(item, "folderId")) : "");
                if (items.Count == 0 && folders.Count == 0) into.Add(UiKit.Text("Nada encontrado para «" + _find + "».", "lv-small", "lv-muted"));
                else if (I(root, "total") > items.Count) into.Add(UiKit.Text("Mostrando " + items.Count + " de " + I(root, "total") + ": refine a busca.", "lv-small", "lv-muted"));
            });
        }

        /// <summary>Clears the search and shows a folder open in the tree.</summary>
        public void ShowFolder(Guid folder)
        {
            var at = ParentOf(_folders.FirstOrDefault(f => G(f, "id") == folder)); var seen = new HashSet<Guid>();
            while (at is { } parent && seen.Add(parent)) { _expanded.Add(parent); at = ParentOf(_folders.FirstOrDefault(f => G(f, "id") == parent)); }
            _expanded.Add(folder); _find = ""; if (_searchBox != null) _searchBox.SetValueWithoutNotify(""); _tab = "mine"; Redraw();
        }

        private void Recent(VisualElement into) => Get(ListPath("recent", null, "", "", 1, 100), root =>
        {
            var items = Arr(root, "items"); foreach (var item in items) SlItem(into, item, 0, Has(item, "folderId") && _folders.Count > 0 ? " · " + PathOf(G(item, "folderId")) : "");
            if (items.Count == 0) into.Add(UiKit.Text("Você ainda não usou nenhum item.", "lv-small", "lv-muted"));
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
                ("Parte do corpo: pele", true, () => CreateThing("bodypart", "Pele nova", "{\"part\":\"skin\",\"color\":\"#E0B090\"}", here)), ("Parte do corpo: olhos", true, () => CreateThing("bodypart", "Olhos novos", "{\"part\":\"eyes\",\"color\":\"#3A6EA5\"}", here)));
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
                ("Atualizar", true, () => Refresh()), ("Mostrar os recentes", true, () => SetTab("recent")), ("Esvaziar a lixeira…", true, () => Confirm("Apagar para sempre tudo o que está na lixeira?", () => Change("POST", Inv + "/trash/empty", "{}", "Lixeira esvaziada.", () => Refresh()))));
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
