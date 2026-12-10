using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using LifeVerse.Shared.Items;
using LifeVerse.Unity.Avatar;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// Phase 5 of the full inventory: what each row says at a glance (worn now, and what the person may not do with it), the properties beside the tree without another window,
    /// how fresh the tree is (live, updating, or without the live link), and more than one window of the inventory, each with its own place and view, where a drag from one
    /// to a folder of the other moves the item and every window shows the change at once.
    /// </summary>
    public sealed partial class InventoryManagerWindow
    {
        /// <summary>At most this many windows of the inventory at once (Second Life opens as many as wanted; three keep the screen usable).</summary>
        public const int MaxWindows = 3;
        private static readonly List<InventoryManagerWindow> OpenWindows = new List<InventoryManagerWindow>();
        private readonly int _number = 1;
        /// <summary>Which window of the inventory this is: 1 for the main one, 2 and 3 for the others.</summary>
        public int Number => _number;
        private string ViewKey => _number > 1 ? "lv.inventory.view." + _number : "lv.inventory.view";

        /// <summary>The words that tell what the person may not do with an item ("não copia · não transfere"); empty when they may do everything.</summary>
        public static string LimitWords(int rights)
        {
            var list = new List<string>();
            if (!ItemRights.Has(rights, Right.Copy)) list.Add("não copia"); if (!ItemRights.Has(rights, Right.Modify)) list.Add("não modifica"); if (!ItemRights.Has(rights, Right.Transfer)) list.Add("não transfere");
            return string.Join(" · ", list);
        }

        /// <summary>The id of the window of the inventory with this number, and the name the Hud gives it.</summary>
        public static string WindowId(int number) => number > 1 ? "inventory-manager-" + number : "inventory-manager";
        public static string HudId(int number) => number > 1 ? "inventory-" + number : "inventory";
        public static string TitleOf(int number) => number > 1 ? "Inventário " + number : "Inventário";

        /// <summary>The next free number for another window, or 0 when <see cref="MaxWindows"/> are open.</summary>
        public static int NextNumber(IEnumerable<int> open) { var taken = new HashSet<int>(open); for (var n = 2; n <= MaxWindows; n++) if (!taken.Contains(n)) return n; return 0; }

        /// <summary>The windows of the inventory open now (for the checks and for telling the others about a change).</summary>
        public static IReadOnlyList<InventoryManagerWindow> Windows { get { lock (OpenWindows) return OpenWindows.Where(w => w.panel != null).ToList(); } }

        private void TrackWindow()
        {
            RegisterCallback<AttachToPanelEvent>(_ => { lock (OpenWindows) if (!OpenWindows.Contains(this)) OpenWindows.Add(this); });
            RegisterCallback<DetachFromPanelEvent>(_ => { lock (OpenWindows) OpenWindows.Remove(this); });
        }

        /// <summary>Opens one more window of the inventory (up to <see cref="MaxWindows"/>); a drag from one to a folder of the other moves what is carried.</summary>
        public void OpenAnother()
        {
            if (_c.OpenAnotherInventory == null) { Say("Outra janela do inventário só dentro do jogo.", true); return; }
            var opened = _c.OpenAnotherInventory();
            Say(opened > 0 ? "«" + TitleOf(opened) + "» aberta: arraste itens e pastas de uma janela para uma pasta da outra." : "Já há " + MaxWindows + " janelas do inventário abertas.", opened <= 0);
        }

        /// <summary>A change made in this window reached the server: the other windows read the tree again (the live event comes too, a moment later, and joins the same reading).</summary>
        private void TellOtherWindows() { foreach (var other in Windows) if (other != this) other.Changed(); }

        // ---- worn and rights in each row ----

        private readonly HashSet<Guid> _worn = new HashSet<Guid>();
        /// <summary>The items the avatar wears now (attachments, clothes and layers of the skin), as the platform says.</summary>
        public IReadOnlyCollection<Guid> Worn => _worn;
        public int WornReads { get; private set; }

        private void LoadWorn()
        {
            var found = new HashSet<Guid>(); var answers = 0;
            void Done() { if (++answers < 2) return; _worn.Clear(); _worn.UnionWith(found); WornReads++; _tree?.Query<LineElement>().ForEach(r => { if (r.Line != null && r.Line.IsRow) MarkWorn(r.Line.Id, r); });   /* every row on screen, also when two rows show the same id */ }
            this.Then(_c.Api.ApiAsync("GET", AttachmentsWindow.Route), r => { if (r.Status == 200) foreach (var a in AttachmentData.ParseList(r.Body, out _)) if (a.Equipped && a.InventoryItemId != Guid.Empty) found.Add(a.InventoryItemId); Done(); });
            this.Then(_c.Api.ApiAsync("GET", LayersRoute), r => { if (r.Status == 200) foreach (var l in Arr(Json.One(r.Body).Element, "layers")) if (G(l, "itemId") != Guid.Empty) found.Add(G(l, "itemId")); Done(); });
        }

        /// <summary>What the window knows of a row (for the checks when one fails): its kind, whether it is worn, and each element on screen showing it.</summary>
        public string DescribeRow(Guid id)
        {
            var shown = _tree == null ? new List<string>() : _tree.Query<LineElement>().ToList().Where(r => r.Line != null && r.Line.Id == id).Select(r => r.name + ":" + r.Line.Kind + (r.Q<Label>("worn-tag") != null ? "+tag" : "")).ToList();
            var at = _flat.FindIndex(l => l.IsRow && l.Id == id);
            return "kind=" + (_kinds.TryGetValue(id, out var k) ? k : "-") + " worn=" + _worn.Contains(id) + " index=" + at + "/" + _flat.Count + " shown=[" + string.Join(",", shown) + "]";
        }

        /// <summary>Puts (or takes off) the word "vestido" at the end of the row of an item.</summary>
        private void MarkWorn(Guid id, VisualElement row)
        {
            if (row == null) return;
            var tag = row.Q<Label>("worn-tag"); var kind = row is LineElement shown && shown.Line != null ? shown.Line.Kind : _kinds.TryGetValue(id, out var known) ? known : ""; var on = kind == "item" && _worn.Contains(id);   // the row's own kind: a worn layer is also listed in «Roupa atual» with the same id
            if (on && tag == null) { tag = UiKit.Text("vestido", "lv-small", "lv-chip"); tag.name = "worn-tag"; tag.tooltip = "No seu avatar agora"; tag.style.marginLeft = 6; tag.style.flexShrink = 0; row.Add(tag); }
            else if (!on) tag?.RemoveFromHierarchy();
        }

        // ---- the properties beside the tree ----

        private bool _side; private VisualElement _sidePane; private Guid _sideShown;
        /// <summary>Whether the properties are shown beside the tree.</summary>
        public bool SidePanel => _side;
        /// <summary>The item the side panel shows now (empty when none).</summary>
        public Guid SideShown => _sideShown;
        /// <summary>The small picture the side panel shows now (null when none, for the checks).</summary>
        public Texture SideThumbnail => _sidePane?.Q<Image>("inventory-side-thumb")?.image;

        /// <summary>Shows or hides the properties beside the tree (remembered on this computer).</summary>
        public void SetSidePanel(bool on) { _side = on; SaveView(); if (Section == "arvore") Show("arvore"); }

        private VisualElement SidePane()
        {
            _sidePane = new ScrollView { name = "inventory-side" }; _sidePane.AddToClassList("lv-inventory-side");
            _sidePane.style.width = 230; _sidePane.style.flexShrink = 0; _sidePane.style.minHeight = 0; _sidePane.style.marginLeft = 6; _sidePane.style.paddingLeft = 8; _sidePane.style.borderLeftWidth = 1; _sidePane.style.borderLeftColor = new Color(1f, 1f, 1f, .12f);
            ShowSide(_sideShown); return _sidePane;
        }

        /// <summary>The side panel shows the item picked last (or says what to do).</summary>
        private void ShowSide(Guid id)
        {
            if (_sidePane == null) return; var body = (_sidePane as ScrollView)?.contentContainer ?? _sidePane; body.Clear();
            if (id == Guid.Empty || !_data.TryGetValue(id, out var item) || !_kinds.TryGetValue(id, out var kind) || kind != "item")
            {
                _sideShown = Guid.Empty; var hint = UiKit.Text("Escolha um item para ver as propriedades aqui.", "lv-small", "lv-muted"); hint.style.whiteSpace = WhiteSpace.Normal; body.Add(hint); return;
            }
            _sideShown = id; var title = UiKit.Text(S(item, "name"), "lv-bold"); title.style.whiteSpace = WhiteSpace.Normal; title.style.marginBottom = 4; body.Add(title);
            if (ThumbnailCache.Wanted(S(item, "category"), S(item, "mimeType"), I(item, "size")))
            {
                // the small picture of a texture or photo, read once and kept (ThumbnailCache): picking it again, here or in another window, does not download it again
                var thumb = new Image { name = "inventory-side-thumb", scaleMode = ScaleMode.ScaleToFit }; thumb.style.width = 120; thumb.style.height = 120; thumb.style.alignSelf = Align.Center; thumb.style.marginBottom = 6; body.Add(thumb);
                ThumbnailCache.Get(this, _c.Api, G(item, "assetId"), picture => { if (_sideShown != id) return; if (picture != null) thumb.image = picture; else thumb.RemoveFromHierarchy(); });
            }
            FillProperties(body, item, true);
        }

        // ---- how fresh the tree is ----

        private Label _sync; private DateTime _syncedAt; private bool _reading;
        /// <summary>What the bottom bar says about the tree now (for the checks).</summary>
        public string SyncText => _sync?.text ?? "";

        private Label SyncLabel()
        {
            _sync = UiKit.Text("", "lv-small", "lv-muted"); _sync.name = "inventory-sync"; _sync.style.marginRight = 6; _sync.style.flexShrink = 1; PaintSync();
            _sync.schedule.Execute(PaintSync).Every(1000); return _sync;
        }

        /// <summary>The words for the state of the tree: updating, live (and since when), without the live link (then Atualizar reads it again), or just when it was read (live link not known).</summary>
        public static string SyncWords(bool reading, bool? live, DateTime syncedAt, DateTime now)
        {
            if (reading) return "Atualizando…";
            var when = syncedAt == default ? "" : (now - syncedAt).TotalSeconds < 60 ? " · agora" : " · às " + syncedAt.ToString("HH:mm");
            return live == false ? "Sem ligação ao vivo" + when + " (use Atualizar)" : live == true ? "Ao vivo" + when : "Atualizado" + when;
        }

        private void PaintSync()
        {
            if (_sync == null) return; var live = _c.LiveConnected?.Invoke();
            _sync.text = SyncWords(_reading || _liveTimer != null && _liveTimer.isActive, live, _syncedAt, DateTime.Now);
            _sync.tooltip = live == false ? "As mudanças feitas noutra sessão só aparecem ao atualizar." : "Mudanças feitas noutra janela ou sessão aparecem sozinhas.";
            _sync.EnableInClassList("lv-warn", live == false);
        }
    }
}
