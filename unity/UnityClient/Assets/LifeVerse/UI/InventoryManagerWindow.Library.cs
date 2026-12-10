using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// «Biblioteca» at the foot of the tree, as the Library of the Second Life viewer: folders and things shared by everybody, only read here. «Copiar» (or a double click) makes an
    /// ordinary item of the person from it, in the folder picked in the inventory or in the system folder of its kind. An administrator fills it from the panel; it starts empty.
    /// Read from <c>/api/v1/inventory/library</c>.
    /// </summary>
    public sealed partial class InventoryManagerWindow
    {
        public static readonly Guid LibraryId = new Guid("11fe0000-0000-4000-8000-0000000000b4");
        /// <summary>The last copy taken from the Library (for the checks): the entry and what the server answered.</summary>
        public (Guid Entry, int Status) LastLibraryCopy { get; private set; }

        private void PopulateLibrary(TreeNode into, int depth) => TreeGet(into, Inv + "/library", root =>   // quiet: a platform without the Library yet shows nothing below it
        {
            var all = Arr(root, "folders").ToList();
            if (all.Count == 0 && I(root, "topItems") == 0) { MutedNote(into, "A biblioteca está vazia por enquanto.", depth); return; }
            FillLibrary(into, all, null, depth);
        }, true);

        /// <summary>The folders of the Library under <paramref name="parent"/> by name, then its things a page at a time.</summary>
        private void FillLibrary(TreeNode into, List<JsonElement> all, Guid? parent, int depth)
        {
            foreach (var f in all.Where(f => ParentOf(f) == parent).OrderBy(f => S(f, "name"), Comparer<string>.Create(ByName))) LibraryFolderRow(into, all, f, depth);
            LibraryItems(into.Part(), parent, depth, 1);
        }

        private void LibraryFolderRow(TreeNode into, List<JsonElement> all, JsonElement f, int depth)
        {
            var id = G(f, "id"); var count = I(f, "itemCount");
            if (!into.Alive) return; var model = into.Model; TreeNode under = null;
            void Toggle() { if (_expanded.Remove(id)) { _picked.ExceptWith(model.Forget(under)); under = under.Renew(); model.Nodes[id] = under; } else { _expanded.Add(id); FillLibrary(under, all, id, depth + 1); } model.Changed(); SaveView(); Touch(); }
            string Picture() => _expanded.Contains(id) ? "folder-open" : "folder";
            var line = SlRow(into, depth, Picture(), "lv-accent", S(f, "name"), count > 0 ? count + (count == 1 ? " item" : " itens") : "", id, "library-folder", Toggle);
            line.IconNow = Picture; line.IsOpen = () => _expanded.Contains(id); line.Tooltip = "Pasta da biblioteca pública (só leitura).";
            model.Data[id] = f; model.Toggles[id] = Toggle;
            under = into.Part(); model.Nodes[id] = under; if (_expanded.Contains(id)) FillLibrary(under, all, id, depth + 1);
        }

        private void LibraryItems(TreeNode into, Guid? folder, int depth, int page)
        {
            var part = into.Part(); var tail = into.Part();
            TreeGet(part, Inv + "/library/items?page=" + page + "&pageSize=" + TreePage + (folder is { } f ? "&folderId=" + f : ""), root =>
            {
                foreach (var item in Arr(root, "items")) LibraryRow(part, item, depth);
                if (!Flag(root, "hasMore")) return;
                TreeLine more = null; var asked = false;
                void Next() { if (asked || !tail.Alive) return; asked = true; tail.Remove(more); LibraryItems(into, folder, depth, page + 1); Touch(); }
                more = Note(tail, () => { var button = UiKit.Button("Ver mais", Next, "lv-btn-flat"); button.name = "library-more"; button.style.marginLeft = 30 + depth * 16; button.style.alignSelf = Align.Center; return button; });
                more.WhenSeen = Next;
            }, true);
        }

        private void LibraryRow(TreeNode into, JsonElement item, int depth)
        {
            var id = G(item, "entryId"); var name = S(item, "name"); var category = S(item, "category");
            var limits = LimitWords((int)I(item, "ownerRights")); if (limits.Length > 0) limits = " · " + limits;
            var line = SlRow(into, depth, IconOfCategory(category), "lv-accent", name, "biblioteca · " + CategoryWords(category) + limits, id, "library", null); if (!into.Alive) return;
            into.Model.Data[id] = item;
            line.Tooltip = "Da biblioteca pública: aqui só se lê. «Copiar» põe uma cópia sua no inventário (na pasta marcada, ou na pasta do tipo dele).";
            line.Extra = row => { row.Add(UiKit.Spacer()); var copy = UiKit.Button("Copiar", () => CopyFromLibrary(id, name), "lv-btn-flat"); copy.name = "library-copy"; copy.tooltip = "Copiar para o meu inventário"; row.Add(copy); };
            line.Down = e => { if (e.button == 0 && e.clickCount == 2 && !(e.target is Button)) CopyFromLibrary(id, name); };
        }

        /// <summary>Copies a thing of the Library into the inventory: into the folder picked now, or (none picked) into the system folder of its kind.</summary>
        public void CopyFromLibrary(Guid entry, string name)
        {
            var folder = TargetFolder();
            this.Then(_c.Api.ApiAsync("POST", Inv + "/library/" + entry + "/copy", JsonSerializer.Serialize(new { folderId = folder })), r =>
            {
                LastLibraryCopy = (entry, r.Status);
                if (r.Status >= 200 && r.Status < 300) { Say("«" + name + "» copiado para o seu inventário.", false); TellOtherWindows(); Refresh(); }
                else Say(Words(r.Status, r.Body), true);
            });
        }
    }
}
