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
    /// The menu of the right button in the inventory: a small window at the cursor with the actions that fit the item (or folder), under the headings Usar, Organizar and Item, the ones
    /// that cannot be used now greyed out with the reason. Which actions fit is decided by <see cref="InventoryContextActions"/>; every action calls what the inventory, the build tools or
    /// the attachments already do. Copiar/Recortar keep the entry on a clipboard of the inventory, and Colar on a folder puts a copy there or moves it there. Esc closes the menu.
    /// </summary>
    public sealed partial class InventoryManagerWindow
    {
        /// <summary>What was copied or cut (an item or a folder), waiting for «Colar» on a folder.</summary>
        public static (Guid Id, bool Folder, bool Cut, string Name) Clipboard { get => _clipboard; private set { _clipboard = value; ClipboardIsLink = false; _clipAll = value.Id == Guid.Empty ? new List<(Guid, string, string)>() : new List<(Guid, string, string)> { (value.Id, value.Folder ? "folder" : "item", value.Name) }; } }
        private static (Guid Id, bool Folder, bool Cut, string Name) _clipboard;
        /// <summary>Everything that was copied or cut together (several marked rows): items, folders and links, in the order of the tree.</summary>
        public static IReadOnlyList<(Guid Id, string Kind, string Name)> ClipboardAll => _clipAll;
        private static List<(Guid Id, string Kind, string Name)> _clipAll = new List<(Guid, string, string)>();

        /// <summary>
        /// Copiar/Recortar of several rows at once. A copy takes the items that may be copied and the folders (a folder is copied whole on «Colar»); links are not copied
        /// (copy the original). A cut takes everything except the system folders. Says what was left out.
        /// </summary>
        public void SetClipboard(IReadOnlyList<(Guid Id, string Kind, string Name)> rows, bool cut)
        {
            var taken = new List<(Guid Id, string Kind, string Name)>(); var left = 0;
            foreach (var row in rows)
            {
                var ok = row.Kind == "folder" ? !(cut && IsSystemFolder(row.Id)) : row.Kind == "link" ? cut : row.Kind == "item" && (cut || !_data.TryGetValue(row.Id, out var data) || LifeVerse.Shared.Items.ItemRights.Has((int)I(data, "ownerRights"), LifeVerse.Shared.Items.Right.Copy));   // a row not drawn now: the platform checks the right
                if (ok) taken.Add(row); else left++;
            }
            if (taken.Count == 0) { Say(cut ? "Nada disso pode ser recortado (pastas do sistema não mudam de lugar)." : "Nada disso pode ser copiado (links e itens sem o direito de cópia ficam de fora).", true); return; }
            var first = taken[0]; Clipboard = (first.Id, first.Kind == "folder", cut, first.Name); ClipboardIsLink = first.Kind == "link" && taken.Count == 1; _clipAll = taken;
            var what = taken.Count == 1 ? "«" + first.Name + "»" : taken.Count + " coisas";
            Say(what + (cut ? " recortado" : " copiado") + (taken.Count > 1 ? "s" : "") + (left > 0 ? " (" + left + " ficaram de fora: " + (cut ? "pastas do sistema" : "links e itens sem cópia") + ")" : "") + ": use Colar numa pasta.", false);
        }

        /// <summary>The marked rows when <paramref name="id"/> is one of several marked, otherwise just that row (for Copiar/Recortar of the menu).</summary>
        private List<(Guid Id, string Kind, string Name)> RowsFor(Guid id)
        {
            var ids = _picked.Contains(id) && _picked.Count > 1 ? RowOrder().Where(_picked.Contains).ToList() : new List<Guid> { id };
            return ids.Where(g => _kinds.ContainsKey(g)).Select(g => (g, _kinds[g], _data.TryGetValue(g, out var d) ? S(d, "name") : "")).ToList();
        }
        /// <summary>Whether what was cut is a link (it is moved, never copied).</summary>
        public static bool ClipboardIsLink { get; private set; }
        /// <summary>The item a «Colar como link» would point at (a copied or cut item; for a link on the clipboard, nothing).</summary>
        private static bool ClipboardHoldsItem => Clipboard.Id != Guid.Empty && !Clipboard.Folder && !ClipboardIsLink && _clipAll.Count == 1 && _clipAll[0].Kind == "item";
        /// <summary>The menu open now (for the checks), and the actions it offered.</summary>
        public FloatingWindow ContextMenu { get; private set; }
        public IReadOnlyList<InventoryChoice> ContextChoices { get; private set; } = Array.Empty<InventoryChoice>();

        private static bool IsModel(string mime) => (mime ?? "").StartsWith("model/gltf", StringComparison.OrdinalIgnoreCase);

        /// <summary>The menu for an item: reads which items are worn now (the platform's list of attachments), then opens at the cursor.</summary>
        public void OpenItemMenu(JsonElement item, Vector2 at, Action reload) =>
            ItemChoices(item, (choices, worn) => ShowMenu(S(item, "name"), choices, at, action => RunItem(action, item, worn, reload)));

        /// <summary>
        /// An item let go over the own avatar (phase 5 of the full inventory, as in Second Life): it is worn when the menu would offer Vestir, otherwise attached when it would offer Anexar
        /// (a layer of the skin, a part of the body, clothes and objects that can be attached). Anything else says why not. The same rules and rights as the menu, because it is the menu's choice.
        /// </summary>
        public void WearByDrop(JsonElement item, Action reload)
        {
            var name = S(item, "name");
            ItemChoices(item, (choices, worn) =>
            {
                var pick = choices.FirstOrDefault(c => c.Enabled && (c.Action == InventoryAction.Wear || c.Action == InventoryAction.Replace)) ?? choices.FirstOrDefault(c => c.Enabled && c.Action == InventoryAction.Attach);
                LastAvatarDrop = pick?.Action;
                if (pick != null) { RunItem(pick.Action, item, worn, reload); return; }
                var blocked = choices.FirstOrDefault(c => c.Action is InventoryAction.Wear or InventoryAction.Replace or InventoryAction.Attach);
                Say(blocked != null && !string.IsNullOrEmpty(blocked.Hint) ? "«" + name + "»: " + blocked.Hint : worn != null ? "«" + name + "» já está no seu avatar." : "«" + name + "» não se veste nem se anexa: solte-o no chão, num objeto ou numa pasta.", true);
            });
        }

        /// <summary>What the last item let go over the own avatar did (for the checks): Vestir, Anexar, or null when neither.</summary>
        public InventoryAction? LastAvatarDrop { get; private set; }

        /// <summary>The choices of the menu for an item, after reading what the avatar wears now.</summary>
        private void ItemChoices(JsonElement item, Action<IReadOnlyList<InventoryChoice>, AttachmentData> done)
        {
            var id = G(item, "itemId");
            if (LifeVerse.Shared.Avatar.BodyLayerRules.IsLayerCategory(S(item, "category")))
            {
                // a layer of the skin: "worn" is whether the avatar wears it now (the platform's list of layers)
                this.Then(_c.Api.ApiAsync("GET", LayersRoute), r =>
                {
                    var on = r.Status == 200 && Arr(Json.One(r.Body).Element, "layers").Any(l => G(l, "itemId") == id);
                    var layerFacts = new InventoryFacts(S(item, "category"), (int)I(item, "ownerRights"), Attached: on, Favorite: Flag(item, "favorite"), Clipboard: Clipboard.Id != Guid.Empty, Picked: PickedWith(id));
                    done(InventoryContextActions.For(layerFacts), null);
                });
                return;
            }
            this.Then(_c.Api.ApiAsync("GET", AttachmentsWindow.Route), r =>
            {
                AttachmentData worn = null;
                if (r.Status == 200) worn = AttachmentData.ParseList(r.Body, out _).FirstOrDefault(a => a.InventoryItemId == id && a.Equipped);
                var facts = new InventoryFacts(S(item, "category"), (int)I(item, "ownerRights"), false, IsModel(S(item, "mimeType")), worn != null, Flag(item, "favorite"),
                    _c.CurrentIsland() != Guid.Empty && _c.PlaceItem != null, _c.ObjectChosen?.Invoke() == true, Clipboard.Id != Guid.Empty, Active: IsActive(item), Picked: PickedWith(id));
                done(InventoryContextActions.For(facts), worn);
            });
        }

        /// <summary>The menu for a folder.</summary>
        public void OpenFolderMenu(Guid folder, string name, Guid? parent, Vector2 at)
        {
            var data = _folders.FirstOrDefault(f => G(f, "id") == folder); var key = S(data, "systemType");
            var facts = new InventoryFacts("", 0, true, Clipboard: Clipboard.Id != Guid.Empty && Clipboard.Id != folder, SystemFolder: key.Length > 0, ClipboardItem: ClipboardHoldsItem, Outfit: IsOutfit(data), OutfitsFolder: key == "outfits",
                HasSubfolders: _folders.Any(f => ParentOf(f) == folder), Sort: _sort);
            ShowMenu(name, InventoryContextActions.For(facts), at, action => RunFolder(action, folder, name, parent));
        }

        /// <summary>How many rows a Copiar/Recortar on this row takes: all the marked ones when it is one of them.</summary>
        private int PickedWith(Guid id) => _picked.Contains(id) ? Math.Max(1, _picked.Count) : 1;

        /// <summary>Whether a gesture is on (its chat word does it); every other item counts as on. The list of the platform says it as <c>active</c>.</summary>
        public static bool IsActive(JsonElement item) => !(item.ValueKind == JsonValueKind.Object && item.TryGetProperty("active", out var a) && a.ValueKind == JsonValueKind.False);

        /// <summary>The menu for a link: use or show the original, move, rename or delete the link.</summary>
        public void OpenLinkMenu(JsonElement link, Vector2 at)
        {
            var facts = new InventoryFacts(S(link, "category"), 0, Link: true, Broken: Flag(link, "broken"));
            ShowMenu(S(link, "name"), InventoryContextActions.For(facts), at, action => RunLink(action, link));
        }

        /// <summary>Runs one action of the menu on a link.</summary>
        public void RunLink(InventoryAction action, JsonElement link)
        {
            var id = G(link, "linkId"); var name = S(link, "name"); var reload = (Action)(() => Refresh());
            switch (action)
            {
                case InventoryAction.UseOriginal: Activate(Original(link)); break;
                case InventoryAction.ShowOriginal: ShowOriginal(link); break;
                case InventoryAction.Cut: SetClipboard(new List<(Guid, string, string)> { (id, "link", name) }, true); break;
                case InventoryAction.MoveToFolder: AskFolder(name, to => Change("PATCH", Inv + "/links/" + id, to == null ? (object)new { toTop = true } : new { folderId = to.Value }, "Link «" + name + "» mudou de pasta.", reload)); break;
                case InventoryAction.Rename: AskName("Renomear o link", name, value => Change("PATCH", Inv + "/links/" + id, new { name = value }, "Link renomeado.", reload)); break;
                case InventoryAction.Delete: Change("DELETE", Inv + "/links/" + id, null, "Link apagado; o original continua.", reload); break;
            }
        }

        private void ShowMenu(string title, IReadOnlyList<InventoryChoice> choices, Vector2 at, Action<InventoryAction> run)
        {
            ContextMenu?.Close(); ContextChoices = choices;
            var menu = new FloatingWindow(_c.Ui, "inventory-context", title, 260f, -1f, at); menu.MoveTo(at); ContextMenu = menu;
            foreach (var group in new[] { InventoryGroup.Use, InventoryGroup.Organize, InventoryGroup.Item })
            {
                var lines = choices.Where(c => c.Group == group).ToList(); if (lines.Count == 0) continue;
                menu.Body.Add(UiKit.Text(group == InventoryGroup.Use ? "Usar" : group == InventoryGroup.Organize ? "Organizar" : "Item", "lv-small", "lv-bold"));
                foreach (var choice in lines)
                {
                    var action = choice.Action; var button = UiKit.Button(choice.Label, () => { menu.Close(); run(action); }, group == InventoryGroup.Use && lines[0] == choice && choice.Enabled ? "lv-btn-primary" : "lv-btn");   // a greyed-out action never wears the colour of the main one
                    button.SetEnabled(choice.Enabled); if (!string.IsNullOrEmpty(choice.Hint)) button.tooltip = choice.Hint; button.name = "inv-" + action; menu.Body.Add(button);
                }
            }
            menu.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Escape) { menu.Close(); e.StopPropagation(); } }, TrickleDown.TrickleDown);
            CloseOnOutside(menu); menu.Open(); menu.Body.Q<Button>()?.Focus();   // the keyboard starts on the first action; Tab moves, Enter runs, Esc closes
        }

        public const string LayersRoute = "/api/v1/avatar/layers";

        /// <summary>Puts a tattoo, alpha mask or universal layer on the skin, or takes it off; the island hears of the new look.</summary>
        public void WearLayer(Guid id, string name, bool on) => this.Then(_c.Api.ApiAsync(on ? "POST" : "DELETE", LayersRoute + "/" + id, on ? "{}" : null), r =>
        {
            if (r.Status < 200 || r.Status >= 300) { Say(Words(r.Status, r.Body), true); return; }
            Say(on ? "«" + name + "» vestida na pele." : "«" + name + "» tirada da pele.", false); _c.AttachmentsChanged?.Invoke(); Refresh();
        });

        /// <summary>Runs one action of the menu on an item (the platform refuses what the person may not do, and says why).</summary>
        public void RunItem(InventoryAction action, JsonElement item, AttachmentData worn, Action reload)
        {
            var id = G(item, "itemId"); var name = S(item, "name"); var category = S(item, "category"); var dropped = new DroppedItem(id, G(item, "assetId"), name, category);
            void Attach(string mode) => this.Then(_c.Api.ApiAsync("POST", AttachmentsWindow.Route, JsonSerializer.Serialize(new { inventoryItemId = id, point = category is "clothing" or "accessories" ? "chest" : "hand_r", mode })), r =>
            {
                if (r.Status >= 200 && r.Status < 300) { Say(name + (mode == "replace" ? " vestido no lugar do que estava lá." : " anexado ao corpo.") + " Ajuste em Anexos do corpo.", false); _c.AttachmentsChanged?.Invoke(); }
                else Say(AttachmentsWindow.Explain(r.Body) ?? UiTasks.Explain(r.Status, r.Body), true);
            });
            void ShowPreview() { Preview = new ItemPreviewWindow(_c, id, G(item, "assetId"), name, category, S(item, "mimeType"), I(item, "size")); Preview.Open(); }
            switch (action)
            {
                case InventoryAction.Open: if (category == "notecards") OpenText(id, name); else if (category == "callingcards") OpenCard(id, name); else ShowPreview(); break;
                case InventoryAction.Preview: ShowPreview(); break;
                case InventoryAction.Play: if (category == "gestures") RunGesture(id, name); else ShowPreview(); break;
                case InventoryAction.Teleport: GoToLandmark(id, name); break;
                case InventoryAction.StopAnimations: _c.StopGestures(); Say("Animações paradas.", false); break;
                case InventoryAction.Place: if (_c.PlaceItem == null || !_c.PlaceItem(dropped)) Say("Não deu para colocar agora: olhe para o chão de uma ilha onde você pode construir.", true); break;
                case InventoryAction.Edit when LifeVerse.Shared.Avatar.BodyLayerRules.IsLayerCategory(category): new BodyLayerWindow(_c, id, name).Open(); break;
                case InventoryAction.Wear when LifeVerse.Shared.Avatar.BodyLayerRules.IsLayerCategory(category): WearLayer(id, name, true); break;
                case InventoryAction.Detach when LifeVerse.Shared.Avatar.BodyLayerRules.IsLayerCategory(category): WearLayer(id, name, false); break;
                case InventoryAction.Edit: if (category == "bodyparts") { if (_c.OpenAppearance == null) Say("O editor de aparência abre dentro de uma ilha.", true); else _c.OpenAppearance(id); } else if (category == "gestures") SetTrigger(id, name); else if (category == "scripts") OpenText(id, name); else _c.OpenAttachments?.Invoke(); break;
                case InventoryAction.Wear: case InventoryAction.Replace: if (category == "bodyparts") WearBodyPart(id, name); else Attach("replace"); break;
                case InventoryAction.Attach: Attach("add"); break;
                case InventoryAction.AttachHud: if (_c.AttachToHud == null) Say("A HUD só existe dentro de uma ilha.", true); else _c.AttachToHud(id, name); break;
                case InventoryAction.Detach: if (worn != null) this.Then(_c.Api.ApiAsync("DELETE", AttachmentsWindow.Route + "/" + worn.Id, null), r => { if (r.Status >= 200 && r.Status < 300) { Say(name + " tirado do corpo.", false); _c.AttachmentsChanged?.Invoke(); } else Say(AttachmentsWindow.Explain(r.Body) ?? UiTasks.Explain(r.Status, r.Body), true); }); break;
                case InventoryAction.ApplyToObject: if (_c.ApplyTexture == null || !_c.ApplyTexture(dropped)) Say("Escolha um objeto seu no modo Construir para aplicar a imagem.", true); else Say("Imagem «" + name + "» aplicada no objeto escolhido.", false); break;
                case InventoryAction.Copy: SetClipboard(RowsFor(id).Count > 1 ? RowsFor(id) : new List<(Guid, string, string)> { (id, "item", name) }, false); break;
                case InventoryAction.Cut: SetClipboard(RowsFor(id).Count > 1 ? RowsFor(id) : new List<(Guid, string, string)> { (id, "item", name) }, true); break;
                case InventoryAction.Duplicate: Change("POST", Inv + "/items/" + id + "/copy", "{}", "Cópia de «" + name + "» feita.", reload); break;
                case InventoryAction.Rename: AskName("Renomear", name, value => Change("PATCH", Inv + "/items/" + id, new { displayName = value }, "Item renomeado.", reload)); break;
                case InventoryAction.MoveToFolder: AskFolder(name, to => Change("PATCH", Inv + "/items/" + id, to == null ? (object)new { clearFolder = true } : new { folderId = to.Value }, "«" + name + "» mudou de pasta.", reload)); break;
                case InventoryAction.Favorite: Change("POST", Inv + "/items/" + id + "/favorite", "{}", "Nos favoritos.", reload); break;
                case InventoryAction.Unfavorite: Change("DELETE", Inv + "/items/" + id + "/favorite", null, "Tirado dos favoritos.", reload); break;
                case InventoryAction.Properties: ShowProperties(item); break;
                case InventoryAction.Delete: DeleteItem(id, name, reload); break;
                case InventoryAction.Give: new GiveWindow(_c, id, name, false, LifeVerse.Shared.Items.ItemRights.Has((int)I(item, "ownerRights"), LifeVerse.Shared.Items.Right.Copy)).Open(); break;
                case InventoryAction.AttachTo: new AttachPointWindow(_c.Ui, name, (point, pointName) => AttachAt(id, name, point, pointName), ContextAt).Open(); break;
                case InventoryAction.ShowOnMap: ShowLandmarkOnMap(id, name); break;
                case InventoryAction.WearAsTattoo: AskRegion("Vestir «" + name + "» como tatuagem em…", region => TattooFrom(G(item, "assetId"), name, region)); break;
                case InventoryAction.Export: Export(G(item, "assetId"), name, S(item, "mimeType")); break;
                case InventoryAction.Activate: case InventoryAction.Deactivate: Change("PUT", Inv + "/items/" + id + "/active", new { active = action == InventoryAction.Activate }, action == InventoryAction.Activate ? "Gesto «" + name + "» ativado: a palavra do chat volta a fazê-lo." : "Gesto «" + name + "» desativado: a palavra do chat não o faz mais.", reload); break;
                case InventoryAction.PlayInWorld: case InventoryAction.PlayInWorldLoop: PlayInWorld(id, name, action == InventoryAction.PlayInWorldLoop); break;
                case InventoryAction.ApplyMaterial: ReadText(id, text => { if (_c.ApplyMaterial == null || !_c.ApplyMaterial(text, name)) Say("Escolha um objeto seu no modo Construir para aplicar o material.", true); else Say("Material «" + name + "» aplicado no objeto escolhido.", false); }); break;
                case InventoryAction.UseSetting: ReadText(id, text => UseSetting(text, name)); break;
                case InventoryAction.SaveSkyHere: SaveSky(id, name, reload); break;
            }
        }

        /// <summary>Attaches an object to the chosen point of the body (the platform checks the avatar has that point).</summary>
        public void AttachAt(Guid id, string name, string point, string pointName) => this.Then(_c.Api.ApiAsync("POST", AttachmentsWindow.Route, JsonSerializer.Serialize(new { inventoryItemId = id, point, mode = "add" })), r =>
        {
            if (r.Status >= 200 && r.Status < 300) { Say(name + " anexado em " + pointName + ". Ajuste em Anexos do corpo.", false); _c.AttachmentsChanged?.Invoke(); }
            else Say(AttachmentsWindow.Explain(r.Body) ?? UiTasks.Explain(r.Status, r.Body), true);
        });

        /// <summary>Opens the world map on the island and the spot of a landmark.</summary>
        public void ShowLandmarkOnMap(Guid item, string name) => ReadText(item, text =>
        {
            if (!GestureScript.Place(text, out var island, out var x, out var z)) { Say("O marco «" + name + "» não tem um lugar válido.", true); return; }
            if (_c.ShowOnMap == null) { Say("O mapa-múndi abre dentro do jogo.", true); return; }
            _c.ShowOnMap(island, x, z); Say("«" + name + "» no mapa.", false);
        });

        /// <summary>A small window that asks for a region of the body (the three of the skin).</summary>
        private void AskRegion(string title, Action<string> done)
        {
            var window = new FloatingWindow(_c.Ui, "inventory-region", title, 300f, -1f, ContextAt); window.MoveTo(ContextAt);
            foreach (var region in LifeVerse.Shared.Avatar.SkinRules.Regions) { var r = region; var b = UiKit.Button(LifeVerse.Shared.Avatar.SkinRules.RegionLabel(r), () => { window.Close(); done(r); }, "lv-btn-flat"); b.name = "region-" + r; window.Body.Add(b); }
            window.Open();
        }

        /// <summary>
        /// "Vestir como tatuagem": a tattoo with this picture on one region, made for the body worn now (the UV of the avatar), saved in the inventory (it goes to
        /// Roupas › Tatuagens) and put on. The picture is the person's, so the platform lets it be worn.
        /// </summary>
        public void TattooFrom(Guid picture, string name, string region) => this.Then(_c.Api.ApiAsync("GET", "/api/v1/users/me/avatar"), a =>
        {
            Guid? model = null;
            if (a.Status == 200) { try { using var d = JsonDocument.Parse(a.Body); if (d.RootElement.TryGetProperty("customModelId", out var m) && m.ValueKind == JsonValueKind.String && Guid.TryParse(m.GetString(), out var g)) model = g; } catch (JsonException) { } }
            var layer = new LifeVerse.Shared.Avatar.BodyLayer(LifeVerse.Shared.Avatar.BodyLayerRules.Tattoo, LifeVerse.Shared.Avatar.SkinRules.UvOf(model), new Dictionary<string, LifeVerse.Shared.Avatar.BodyLayerRegion> { [region] = new LifeVerse.Shared.Avatar.BodyLayerRegion(picture) });
            var title = "Tatuagem: " + name; if (title.Length > 120) title = title.Substring(0, 120);
            this.Then(_c.Api.ApiAsync("POST", TextItemWindow.Route, JsonSerializer.Serialize(new { kind = "tattoo", name = title, text = LifeVerse.Shared.Avatar.BodyLayerRules.Write(layer) })), r =>
            {
                if (r.Status != 201 && r.Status != 200) { Say(Words(r.Status, r.Body), true); return; }
                var made = Json.One(r.Body).Id("itemId", "id"); if (made == Guid.Empty) { Say("Tatuagem criada em Roupas › Tatuagens; vista-a por lá.", false); Refresh(); return; }
                WearLayer(made, title, true);
            });
        });

        /// <summary>Saves a picture of the inventory to a file of the computer (only what may be copied leaves the game), in the folder of the photos, under «Exportadas».</summary>
        public void Export(Guid asset, string name, string mime) => this.Then(_c.Api.GetBytesAsync("/api/v1/assets/" + asset + "/download"), r =>
        {
            if (r.Status != 200 || r.Bytes == null || r.Bytes.Length == 0) { Say("Não deu para baixar a imagem (" + r.Status + ").", true); return; }
            try
            {
                var folder = System.IO.Path.Combine(DiscoveryWindow.PhotoFolder, "Exportadas"); System.IO.Directory.CreateDirectory(folder);
                var bad = System.IO.Path.GetInvalidFileNameChars(); var safe = new string((name ?? "imagem").Select(ch => bad.Contains(ch) ? '_' : ch).ToArray()).Trim(); if (safe.Length == 0) safe = "imagem"; if (safe.Length > 80) safe = safe.Substring(0, 80);
                var ext = (mime ?? "").Contains("jpeg") ? ".jpg" : (mime ?? "").Contains("webp") ? ".webp" : ".png"; var path = System.IO.Path.Combine(folder, safe + ext);
                for (var n = 2; System.IO.File.Exists(path) && n < 1000; n++) path = System.IO.Path.Combine(folder, safe + " (" + n + ")" + ext);
                System.IO.File.WriteAllBytes(path, r.Bytes); LastExport = path; Say("Imagem salva em " + path, false); _c.Notices.Show("«" + name + "» exportada para a pasta das fotos (Exportadas).", NoticeKind.Good);
            }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException) { Say("Não deu para salvar o arquivo: " + e.Message, true); }
        });

        /// <summary>The file the last «Exportar» wrote (for the checks).</summary>
        public string LastExport { get; private set; }

        /// <summary>«Usar no meu céu»: the hour and the weather of an environment setting, only for this person (the island does not change).</summary>
        public void UseSetting(string text, string name)
        {
            var sky = _c.Sky?.Invoke(); if (sky == null) { Say("Entre numa ilha primeiro.", true); return; }
            float? hour = null; string weather = null;
            try
            {
                using var d = JsonDocument.Parse(string.IsNullOrEmpty(text) ? "{}" : text);
                if (d.RootElement.TryGetProperty("look", out var look) && look.ValueKind == JsonValueKind.Object)
                {
                    if (look.TryGetProperty("hour", out var h) && h.TryGetDouble(out var hv)) hour = (float)hv;
                    if (look.TryGetProperty("weather", out var w) && w.ValueKind == JsonValueKind.String && w.GetString() != "random") weather = w.GetString();
                }
            }
            catch (JsonException) { }
            if (hour == null && weather == null) { Say("A configuração «" + name + "» não tem hora nem clima: grave nela o seu céu atual primeiro.", true); return; }
            if (hour != null) sky.LocalHour = hour; if (weather != null) sky.LocalWeather = weather;
            Say("Céu de «" + name + "» só para você" + (hour != null ? ", " + hour.Value.ToString("0.0") + " h" : "") + (weather != null ? ", " + weather : "") + ". «Céu da ilha» volta ao normal.", false);
        }

        /// <summary>«Gravar o meu céu atual aqui»: the hour and weather the person chose for themselves go into the setting (the platform checks them as island settings).</summary>
        /// <summary>Inventário › Tocar no mundo: the own avatar plays the animation and everyone nearby sees it; LastPlayed says what was asked (for the self-check).</summary>
        public void PlayInWorld(Guid id, string name, bool loop)
        {
            if (_c.PlayInWorld == null) { Say("Entre numa ilha primeiro.", true); return; }
            LastPlayed = null; Say("Preparando «" + name + "»…", false);
            this.Then(_c.PlayInWorld(id, loop), problem =>
            {
                LastPlayed = problem == null ? (id, loop) : ((Guid, bool)?)null;
                if (problem != null) Say(problem, true); else Say(loop ? "«" + name + "» tocando sem parar: quem está perto vê. Ande ou use Parar animações para parar." : "«" + name + "» tocando: quem está perto vê.", false);
            });
        }

        public (Guid Item, bool Loop)? LastPlayed { get; private set; }

        public void SaveSky(Guid id, string name, Action reload)
        {
            var sky = _c.Sky?.Invoke(); if (sky == null) { Say("Entre numa ilha primeiro.", true); return; }
            var look = new Dictionary<string, object>(); if (sky.LocalHour is { } h) look["hour"] = Math.Round((decimal)h, 2);   // decimal: 17.7 stays 17.7 (a float through double becomes 17.699999…)
            if (!string.IsNullOrEmpty(sky.LocalWeather)) look["weather"] = sky.LocalWeather;
            if (look.Count == 0) { Say("Escolha antes uma hora ou um clima só para você (Mundo › Hora e clima só para você).", true); return; }
            Change("PUT", TextItemWindow.Route + "/" + id, new { text = JsonSerializer.Serialize(new { kind = "environment", look }) }, "O seu céu atual foi gravado em «" + name + "».", reload);
        }

        /// <summary>Sends an item to the bin; when links point at it (in outfits too), asks first, as the Second Life viewer does, because they will be broken.</summary>
        public void DeleteItem(Guid id, string name, Action reload) => this.Then(_c.Api.ApiAsync("GET", Inv + "/items/" + id + "/links"), r =>
        {
            void Go() => Change("DELETE", Inv + "/items/" + id, null, name + " foi para a lixeira.", reload);
            var count = r.Status == 200 ? (int)Json.One(r.Body).Number("count") : 0; if (count == 0) { Go(); return; }
            var outfits = Arr(Json.One(r.Body).Element, "outfits").Select(o => o.GetString()).Where(o => !string.IsNullOrEmpty(o)).ToList();
            Confirm(count + (count == 1 ? " link aponta" : " links apontam") + " para «" + name + "»" + (outfits.Count > 0 ? " (aparências: " + string.Join(", ", outfits) + ")" : "") + ". Na lixeira, eles ficam quebrados até o item voltar. Mandar para a lixeira?", Go);
        });

        /// <summary>Runs one action of the menu on a folder.</summary>
        public void RunFolder(InventoryAction action, Guid folder, string name, Guid? parent)
        {
            void Back() { if (Section == "arvore") Refresh(); else Folders(parent); }
            switch (action)
            {
                case InventoryAction.Open: if (Section == "arvore") { if (!_expanded.Contains(folder)) ToggleNode(folder); } else Folders(folder); break;
                case InventoryAction.NewSubfolder: AskName("Nova subpasta em " + name, "", value => Change("POST", Inv + "/folders", new { name = value, parentId = folder }, "Pasta criada.", () => { if (Section == "arvore") { _expanded.Add(folder); Refresh(); } else Folders(folder); })); break;
                case InventoryAction.Cut: SetClipboard(RowsFor(folder).Count > 1 ? RowsFor(folder) : new List<(Guid, string, string)> { (folder, "folder", name) }, true); break;
                case InventoryAction.Copy: SetClipboard(RowsFor(folder).Count > 1 ? RowsFor(folder) : new List<(Guid, string, string)> { (folder, "folder", name) }, false); break;
                case InventoryAction.ExpandAll: ExpandAll(folder, true); break;
                case InventoryAction.CollapseAll: ExpandAll(folder, false); break;
                case InventoryAction.SortByName: SetSort("name"); Say("Em ordem alfabética.", false); break;
                case InventoryAction.SortByDate: SetSort("date"); Say("Os mais novos primeiro.", false); break;
                case InventoryAction.Give: new GiveWindow(_c, folder, name, true, false).Open(); break;
                case InventoryAction.Properties: new FolderPropertiesWindow(_c, folder, name, ContextAt).Open(); break;
                case InventoryAction.Paste: Paste(folder, () => { if (Section == "arvore") { _expanded.Add(folder); Refresh(); } else Folders(folder); }); break;
                case InventoryAction.Rename: AskName("Renomear a pasta", name, value => Change("PATCH", Inv + "/folders/" + folder, new { name = value }, "Pasta renomeada.", Back)); break;
                case InventoryAction.MoveToFolder: AskFolder(name, to => Change("POST", Inv + "/move", new { itemIds = Array.Empty<Guid>(), folderIds = new[] { folder }, targetFolderId = to }, "Pasta movida.", Back)); break;
                case InventoryAction.Delete: Change("DELETE", Inv + "/folders/" + folder, null, name + " foi para a lixeira.", Back); break;
                case InventoryAction.PasteLink: Change("POST", Inv + "/links", new { targetItemId = Clipboard.Id, folderId = (Guid?)folder }, "Link para «" + Clipboard.Name + "» colado em " + name + ".", () => { _expanded.Add(folder); Refresh(); }); break;
                case InventoryAction.WearOutfit: WearOutfit(folder, name, "replace"); break;
                case InventoryAction.AddOutfit: WearOutfit(folder, name, "add"); break;
                case InventoryAction.UpdateOutfit: UpdateOutfit(folder, name); break;
                case InventoryAction.SaveOutfit: SaveOutfit(); break;
            }
        }

        /// <summary>Opens (or closes) a folder of the tree and every folder inside it, in one redraw.</summary>
        public void ExpandAll(Guid folder, bool open)
        {
            var all = new HashSet<Guid> { folder }; var queue = new Queue<Guid>(new[] { folder });
            while (queue.Count > 0) { var at = queue.Dequeue(); foreach (var f in _folders.Where(x => ParentOf(x) == at)) { var id = G(f, "id"); if (all.Add(id)) queue.Enqueue(id); } }
            foreach (var id in all) { if (open) _expanded.Add(id); else _expanded.Remove(id); }
            SaveView(); if (Section == "arvore") Refresh(); else Show("arvore");
            Say(open ? "«" + FolderName(folder) + "» aberta, com " + (all.Count - 1) + " subpasta(s)." : "«" + FolderName(folder) + "» fechada.", false);
        }

        /// <summary>
        /// «Colar» on a folder: what was cut is moved there in one step (items, folders and links together; a cut is pasted once); what was copied gets copies there,
        /// one by one: an item a copy of it, a folder a copy of the folder with what is inside it (<c>POST /folders/{id}/copy</c>).
        /// </summary>
        public void Paste(Guid folder, Action reload)
        {
            var clip = Clipboard; var all = _clipAll.ToList(); if (clip.Id == Guid.Empty || all.Count == 0) { Say("Copie ou recorte algo primeiro.", true); return; }
            string Of(int n) => n == 1 ? "«" + all[0].Name + "»" : n + " coisas";
            if (clip.Cut)
            {
                Clipboard = default;
                var ids = (Func<string, Guid[]>)(kind => all.Where(a => a.Kind == kind).Select(a => a.Id).ToArray());
                Change("POST", Inv + "/move", new { itemIds = ids("item"), folderIds = ids("folder"), linkIds = ids("link"), targetFolderId = (Guid?)folder }, Of(all.Count) + (all.Count == 1 && all[0].Kind == "link" ? " (link)" : "") + " movido" + (all.Count > 1 ? "s" : "") + " para cá.", reload);
                return;
            }
            var done = 0; var failed = new List<string>(); var leftOut = 0;
            void Next(int at)
            {
                if (at >= all.Count)
                {
                    reload?.Invoke();
                    if (failed.Count == 0) Say((done == 1 ? "Cópia de " + Of(1) : done + " cópias") + " colada" + (done == 1 ? "" : "s") + " aqui." + (leftOut > 0 ? " " + leftOut + " item(ns) sem direito de cópia ficaram fora das pastas copiadas." : ""), false);
                    else Say(done + " colado(s); não deu: " + string.Join("; ", failed.Take(3)), true);
                    return;
                }
                var entry = all[at];
                if (entry.Kind == "folder")
                {
                    this.Then(_c.Api.ApiAsync("POST", Inv + "/folders/" + entry.Id + "/copy", JsonSerializer.Serialize(new { targetFolderId = (Guid?)folder })), r =>
                    {
                        if (r.Status >= 200 && r.Status < 300) { done++; leftOut += (int)Json.One(r.Body).Number("leftOut"); } else failed.Add("«" + entry.Name + "»: " + Words(r.Status, r.Body));
                        Next(at + 1);
                    });
                    return;
                }
                this.Then(_c.Api.ApiAsync("POST", Inv + "/items/" + entry.Id + "/copy", "{}"), r =>
                {
                    if (r.Status < 200 || r.Status >= 300) { failed.Add("«" + entry.Name + "»: " + Words(r.Status, r.Body)); Next(at + 1); return; }
                    var made = Json.One(r.Body).Id("itemId", "id"); if (made == Guid.Empty) { done++; Next(at + 1); return; }
                    this.Then(_c.Api.ApiAsync("PATCH", Inv + "/items/" + made, JsonSerializer.Serialize(new { folderId = folder })), moved => { if (moved.Status >= 200 && moved.Status < 300) done++; else failed.Add("«" + entry.Name + "»: " + Words(moved.Status, moved.Body)); Next(at + 1); });
                });
            }
            Next(0);
        }

        /// <summary>A small window that asks for a name (Enter saves, Esc closes).</summary>
        private void AskName(string title, string value, Action<string> done, bool allowEmpty = false)
        {
            var window = new FloatingWindow(_c.Ui, "inventory-name", title, 300f, -1f, ContextAt); window.MoveTo(ContextAt); var field = UiKit.Field("Nome", false, 120, value); window.Body.Add(field);
            void Save() { var text = (field.value ?? "").Trim(); if (text.Length == 0 && !allowEmpty) return; window.Close(); done(text); }
            field.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { Save(); e.StopPropagation(); } else if (e.keyCode == KeyCode.Escape) { window.Close(); e.StopPropagation(); } });
            window.Body.Add(UiKit.Button("Salvar", Save, "lv-btn-primary")); window.Open(); field.Focus();
        }

        /// <summary>A small window to choose a folder (or none).</summary>
        private void AskFolder(string what, Action<Guid?> done) => LoadFolders(() =>
        {
            var window = new FloatingWindow(_c.Ui, "inventory-folder", "Mover «" + what + "» para…", 320f, 380f, ContextAt); window.MoveTo(ContextAt); var list = new ScrollView(); list.style.flexGrow = 1; window.Body.Add(list);
            foreach (var (folderId, path) in FolderOptions(true)) { var to = Guid.TryParse(folderId, out var g) ? g : (Guid?)null; list.Add(UiKit.Button(path, () => { window.Close(); done(to); }, "lv-btn-flat")); }
            window.Open();
        });

        private Vector2 ContextAt = new Vector2(420, 160);
    }
}
