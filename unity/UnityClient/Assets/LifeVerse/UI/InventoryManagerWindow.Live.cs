using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// What keeps «Meu inventário» true and comfortable: it reads the tree again (keeping the scroll and the pick) when the server says the inventory changed somewhere else (<c>inventory_changed</c>,
    /// for example from the other session of the same person), it remembers the tab, the order and the open folders on this computer, its small menus close when the click is outside them and
    /// move with the arrows, and «Propriedades» shows what the server knows about the item.
    /// </summary>
    public sealed partial class InventoryManagerWindow
    {
        private const string ViewKey = "lv.inventory.view";
        private bool _liveOn; private IVisualElementScheduledItem _liveTimer;
        /// <summary>How many times the tree was read again because the server said so (for the checks).</summary>
        public int LiveRefreshes { get; private set; }

        // ---- the live event ----

        private void FollowChanges()
        {
            if (_liveOn) return; _liveOn = true;
            _c.FollowWhileShown(this, (type, data) => { if (type == "inventory_changed") Changed(); });
        }

        /// <summary>The inventory changed elsewhere: read it again soon (changes that arrive together become one reading).</summary>
        public void Changed()
        {
            if (_carryMoved) return;   // not under the hand of a drag
            _liveTimer?.Pause(); _liveTimer = schedule.Execute(() => { LiveRefreshes++; if (Section == "arvore") Refresh(); else Show(Section); }); _liveTimer.ExecuteLater(400);
        }

        /// <summary>Reads the folders and draws the tree again, keeping the scroll place and what was picked.</summary>
        public void Refresh()
        {
            var scroll = _tree?.parent as ScrollView; var at = scroll != null ? scroll.scrollOffset : Vector2.zero;
            LoadFolders(() => { Redraw(); if (scroll != null) schedule.Execute(() => scroll.scrollOffset = at).ExecuteLater(350); });
        }

        // ---- view preferences, on this computer ----

        private void LoadView()
        {
            try
            {
                var json = PlayerPrefs.GetString(ViewKey, ""); if (json.Length == 0) return;
                using var d = JsonDocument.Parse(json); var r = d.RootElement;
                if (S(r, "tab") == "recent") _tab = "recent"; if (r.TryGetProperty("sort", out _)) { _sort = S(r, "sort"); _dir = S(r, "dir"); }
                foreach (var id in Arr(r, "open")) if (Guid.TryParse(id.GetString(), out var g)) _expanded.Add(g);
            }
            catch (Exception e) when (e is JsonException || e is InvalidOperationException) { }
        }

        private void SaveView()
        {
            try { PlayerPrefs.SetString(ViewKey, JsonSerializer.Serialize(new { tab = _tab, sort = _sort, dir = _dir, open = _expanded.Take(200).ToArray() }, Options)); } catch (Exception e) when (e is InvalidOperationException) { }
        }

        // ---- small menus ----

        /// <summary>Closes a small window when a click lands outside it, and keeps it wholly on screen.</summary>
        private void CloseOnOutside(FloatingWindow menu)
        {
            var root = _c.Ui.Root; if (root == null) return; EventCallback<PointerDownEvent> outside = null;
            outside = e => { if (!(e.target is VisualElement hit && (hit == menu || menu.Contains(hit)))) menu.Close(); };
            schedule.Execute(() => { if (menu.parent != null) root.RegisterCallback(outside, TrickleDown.TrickleDown); }).ExecuteLater(30);
            menu.Closed += () => root.UnregisterCallback(outside, TrickleDown.TrickleDown);
            schedule.Execute(() =>
            {
                var host = _c.Ui.WindowLayer.layout; var height = menu.resolvedStyle.height; var top = menu.resolvedStyle.top;
                if (host.height > 1 && height > 0 && top + height > host.height - 8f) menu.style.top = Mathf.Max(4f, host.height - height - 8f);
            }).ExecuteLater(60);
            menu.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode != KeyCode.DownArrow && e.keyCode != KeyCode.UpArrow) return;
                var buttons = menu.Body.Query<Button>().ToList().Where(b => b.enabledSelf).ToList(); if (buttons.Count == 0) return;
                var at = buttons.FindIndex(b => b.focusController?.focusedElement == b); var next = e.keyCode == KeyCode.DownArrow ? (at + 1) % buttons.Count : (at <= 0 ? buttons.Count - 1 : at - 1);
                buttons[next].Focus(); e.StopPropagation();
            });
        }

        // ---- properties ----

        /// <summary>What the server knows about an item, in one small window (the rights and the history open from there).</summary>
        public FloatingWindow ShowProperties(JsonElement item)
        {
            var id = G(item, "itemId"); var name = S(item, "name"); var window = new FloatingWindow(_c.Ui, "inventory-properties", "Propriedades: " + name, 360f, -1f, ContextAt); window.MoveTo(ContextAt);
            void Add(string label, string value) { if (string.IsNullOrWhiteSpace(value)) return; var line = UiKit.Row(UiKit.Text(label, "lv-small", "lv-muted"), UiKit.Spacer(), UiKit.Text(value, "lv-small")); line.style.marginBottom = 2; window.Body.Add(line); }
            Add("Nome", name); Add("Tipo", CategoryWords(S(item, "category"))); Add("Formato", S(item, "mimeType")); Add("Tamanho", Size(I(item, "size"))); Add("Versão", I(item, "version") > 0 ? I(item, "version").ToString() : "");
            Add("Pasta", Has(item, "folderId") && _folders.Count > 0 ? PathOf(G(item, "folderId")) : "fora das pastas"); Add("Origem", S(item, "origin")); Add("Você criou", Flag(item, "isCreator") ? "sim" : "não");
            Add("Recebido em", When(Date(item, "createdAt"))); if (Has(item, "lastUsedAt")) Add("Usado em", When(Date(item, "lastUsedAt")));
            Add("Você pode", RightsWords((int)I(item, "ownerRights"))); Add("Quem receber poderá", RightsWords((int)I(item, "nextOwnerRights"))); if (Flag(item, "favorite")) Add("Favorito", "sim");
            window.Body.Add(UiKit.Button("Direitos e histórico…", () => new ItemWindow(_c, id, name, G(item, "assetId")).Open(), "lv-btn-primary"));
            window.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Escape) { window.Close(); e.StopPropagation(); } }, TrickleDown.TrickleDown); window.Open(); return window;
        }
    }
}
