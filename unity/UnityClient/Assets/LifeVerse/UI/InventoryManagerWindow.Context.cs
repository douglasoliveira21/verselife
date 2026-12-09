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
        public static (Guid Id, bool Folder, bool Cut, string Name) Clipboard { get; private set; }
        /// <summary>The menu open now (for the checks), and the actions it offered.</summary>
        public FloatingWindow ContextMenu { get; private set; }
        public IReadOnlyList<InventoryChoice> ContextChoices { get; private set; } = Array.Empty<InventoryChoice>();

        private static bool IsModel(string mime) => (mime ?? "").StartsWith("model/gltf", StringComparison.OrdinalIgnoreCase);

        /// <summary>The menu for an item: reads which items are worn now (the platform's list of attachments), then opens at the cursor.</summary>
        public void OpenItemMenu(JsonElement item, Vector2 at, Action reload)
        {
            var id = G(item, "itemId");
            this.Then(_c.Api.ApiAsync("GET", AttachmentsWindow.Route), r =>
            {
                AttachmentData worn = null;
                if (r.Status == 200) worn = AttachmentData.ParseList(r.Body, out _).FirstOrDefault(a => a.InventoryItemId == id && a.Equipped);
                var facts = new InventoryFacts(S(item, "category"), (int)I(item, "ownerRights"), false, IsModel(S(item, "mimeType")), worn != null, Flag(item, "favorite"),
                    _c.CurrentIsland() != Guid.Empty && _c.PlaceItem != null, _c.ObjectChosen?.Invoke() == true, Clipboard.Id != Guid.Empty);
                ShowMenu(S(item, "name"), InventoryContextActions.For(facts), at, action => RunItem(action, item, worn, reload));
            });
        }

        /// <summary>The menu for a folder.</summary>
        public void OpenFolderMenu(Guid folder, string name, Guid? parent, Vector2 at)
        {
            var system = S(_folders.FirstOrDefault(f => G(f, "id") == folder), "systemType").Length > 0;
            var facts = new InventoryFacts("", 0, true, Clipboard: Clipboard.Id != Guid.Empty && Clipboard.Id != folder, SystemFolder: system);
            ShowMenu("📁 " + name, InventoryContextActions.For(facts), at, action => RunFolder(action, folder, name, parent));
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
                    var action = choice.Action; var button = UiKit.Button(choice.Label, () => { menu.Close(); run(action); }, group == InventoryGroup.Use && lines[0] == choice ? "lv-btn-primary" : "lv-btn");
                    button.SetEnabled(choice.Enabled); if (!string.IsNullOrEmpty(choice.Hint)) button.tooltip = choice.Hint; button.name = "inv-" + action; menu.Body.Add(button);
                }
            }
            menu.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Escape) { menu.Close(); e.StopPropagation(); } }, TrickleDown.TrickleDown);
            CloseOnOutside(menu); menu.Open(); menu.Body.Q<Button>()?.Focus();   // the keyboard starts on the first action; Tab moves, Enter runs, Esc closes
        }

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
                case InventoryAction.Open: if (category == "notecards") OpenText(id, name); else ShowPreview(); break;
                case InventoryAction.Preview: ShowPreview(); break;
                case InventoryAction.Play: if (category == "gestures") RunGesture(id, name); else ShowPreview(); break;
                case InventoryAction.Teleport: GoToLandmark(id, name); break;
                case InventoryAction.StopAnimations: _c.StopGestures(); Say("Animações paradas.", false); break;
                case InventoryAction.Place: if (_c.PlaceItem == null || !_c.PlaceItem(dropped)) Say("Não deu para colocar agora: olhe para o chão de uma ilha onde você pode construir.", true); break;
                case InventoryAction.Edit: if (category == "bodyparts") { if (_c.OpenAppearance == null) Say("O editor de aparência abre dentro de uma ilha.", true); else _c.OpenAppearance(id); } else if (category == "gestures") SetTrigger(id, name); else if (category == "scripts") OpenText(id, name); else _c.OpenAttachments?.Invoke(); break;
                case InventoryAction.Wear: case InventoryAction.Replace: if (category == "bodyparts") WearBodyPart(id, name); else Attach("replace"); break;
                case InventoryAction.Attach: Attach("add"); break;
                case InventoryAction.AttachHud: if (_c.AttachToHud == null) Say("A HUD só existe dentro de uma ilha.", true); else _c.AttachToHud(id, name); break;
                case InventoryAction.Detach: if (worn != null) this.Then(_c.Api.ApiAsync("DELETE", AttachmentsWindow.Route + "/" + worn.Id, null), r => { if (r.Status >= 200 && r.Status < 300) { Say(name + " tirado do corpo.", false); _c.AttachmentsChanged?.Invoke(); } else Say(AttachmentsWindow.Explain(r.Body) ?? UiTasks.Explain(r.Status, r.Body), true); }); break;
                case InventoryAction.ApplyToObject: if (_c.ApplyTexture == null || !_c.ApplyTexture(dropped)) Say("Escolha um objeto seu no modo Construir para aplicar a imagem.", true); else Say("Imagem «" + name + "» aplicada no objeto escolhido.", false); break;
                case InventoryAction.Copy: Clipboard = (id, false, false, name); Say("«" + name + "» copiado: use Colar numa pasta.", false); break;
                case InventoryAction.Cut: Clipboard = (id, false, true, name); Say("«" + name + "» recortado: use Colar numa pasta.", false); break;
                case InventoryAction.Duplicate: Change("POST", Inv + "/items/" + id + "/copy", "{}", "Cópia de «" + name + "» feita.", reload); break;
                case InventoryAction.Rename: AskName("Renomear", name, value => Change("PATCH", Inv + "/items/" + id, new { displayName = value }, "Item renomeado.", reload)); break;
                case InventoryAction.MoveToFolder: AskFolder(name, to => Change("PATCH", Inv + "/items/" + id, to == null ? (object)new { clearFolder = true } : new { folderId = to.Value }, "«" + name + "» mudou de pasta.", reload)); break;
                case InventoryAction.Favorite: Change("POST", Inv + "/items/" + id + "/favorite", "{}", "Nos favoritos.", reload); break;
                case InventoryAction.Unfavorite: Change("DELETE", Inv + "/items/" + id + "/favorite", null, "Tirado dos favoritos.", reload); break;
                case InventoryAction.Properties: ShowProperties(item); break;
                case InventoryAction.Delete: Change("DELETE", Inv + "/items/" + id, null, name + " foi para a lixeira.", reload); break;
            }
        }

        /// <summary>Runs one action of the menu on a folder.</summary>
        public void RunFolder(InventoryAction action, Guid folder, string name, Guid? parent)
        {
            void Back() { if (Section == "arvore") Refresh(); else Folders(parent); }
            switch (action)
            {
                case InventoryAction.Open: if (Section == "arvore") { if (!_expanded.Contains(folder)) ToggleNode(folder); } else Folders(folder); break;
                case InventoryAction.NewSubfolder: AskName("Nova subpasta em " + name, "", value => Change("POST", Inv + "/folders", new { name = value, parentId = folder }, "Pasta criada.", () => { if (Section == "arvore") { _expanded.Add(folder); Refresh(); } else Folders(folder); })); break;
                case InventoryAction.Cut: Clipboard = (folder, true, true, name); Say("Pasta «" + name + "» recortada: use Colar noutra pasta.", false); break;
                case InventoryAction.Paste: Paste(folder, () => { if (Section == "arvore") { _expanded.Add(folder); Refresh(); } else Folders(folder); }); break;
                case InventoryAction.Rename: AskName("Renomear a pasta", name, value => Change("PATCH", Inv + "/folders/" + folder, new { name = value }, "Pasta renomeada.", Back)); break;
                case InventoryAction.MoveToFolder: AskFolder(name, to => Change("POST", Inv + "/move", new { itemIds = Array.Empty<Guid>(), folderIds = new[] { folder }, targetFolderId = to }, "Pasta movida.", Back)); break;
                case InventoryAction.Delete: Change("DELETE", Inv + "/folders/" + folder, null, name + " foi para a lixeira.", Back); break;
            }
        }

        /// <summary>«Colar» on a folder: a copy of what was copied is made and put there; what was cut is moved there. A cut is pasted once.</summary>
        public void Paste(Guid folder, Action reload)
        {
            var clip = Clipboard; if (clip.Id == Guid.Empty) { Say("Copie ou recorte algo primeiro.", true); return; }
            if (clip.Cut) { Clipboard = default; Change("POST", Inv + "/move", new { itemIds = clip.Folder ? Array.Empty<Guid>() : new[] { clip.Id }, folderIds = clip.Folder ? new[] { clip.Id } : Array.Empty<Guid>(), targetFolderId = (Guid?)folder }, "«" + clip.Name + "» movido para cá.", reload); return; }
            this.Then(_c.Api.ApiAsync("POST", Inv + "/items/" + clip.Id + "/copy", "{}"), r =>
            {
                if (r.Status < 200 || r.Status >= 300) { Say(Words(r.Status, r.Body), true); return; }
                var made = Json.One(r.Body).Id("itemId", "id"); if (made == Guid.Empty) { Say("Cópia feita, mas sem saber onde: veja em Tudo.", false); reload?.Invoke(); return; }
                Change("PATCH", Inv + "/items/" + made, new { folderId = folder }, "Cópia de «" + clip.Name + "» colada aqui.", reload);
            });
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
