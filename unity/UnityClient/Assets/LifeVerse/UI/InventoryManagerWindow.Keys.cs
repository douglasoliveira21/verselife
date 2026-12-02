using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// The keyboard of «Meu inventário», active while the tree has the focus (a click on a row gives it): arrows move the pick (Shift extends it; Left and Right close and open a folder), Enter
    /// opens, F2 renames, Delete sends to the bin, Ctrl+A picks all, Ctrl+C, Ctrl+X and Ctrl+V copy, cut and paste, Ctrl+F goes to the search box and Esc clears the pick. While a field is being
    /// written in the keys are the field's. Ctrl+I (the window itself) stays with the game's menu.
    /// </summary>
    public sealed partial class InventoryManagerWindow
    {
        private bool _keysOn;

        private void RegisterKeys()
        {
            if (_keysOn) return; _keysOn = true;
            RegisterCallback<KeyDownEvent>(e =>
            {
                if (Section != "arvore" || e.target is TextField || (e.target as VisualElement)?.GetFirstAncestorOfType<TextField>() != null) return;
                if (Key(e.keyCode, e.ctrlKey || e.commandKey, e.shiftKey)) e.StopPropagation();
            });
        }

        /// <summary>The row after (or before) another in a list of rows; stays at the ends. With no starting row it begins at the first (or last).</summary>
        public static Guid Step(IReadOnlyList<Guid> order, Guid from, int delta)
        {
            if (order.Count == 0) return Guid.Empty; var at = from == Guid.Empty ? -1 : order.ToList().IndexOf(from);
            if (at < 0) return delta >= 0 ? order[0] : order[order.Count - 1];
            return order[Math.Max(0, Math.Min(order.Count - 1, at + delta))];
        }

        /// <summary>Runs a key on the tree; true when it was one the tree uses.</summary>
        public bool Key(KeyCode key, bool ctrl, bool shift)
        {
            if (Section != "arvore" || _tree == null) return false;
            var first = _picked.Count == 0 ? Guid.Empty : RowOrder().FirstOrDefault(_picked.Contains);
            switch (key)
            {
                case KeyCode.UpArrow: case KeyCode.DownArrow:
                {
                    var next = Step(RowOrder(), _anchor == Guid.Empty ? first : _anchor, key == KeyCode.DownArrow ? 1 : -1); if (next == Guid.Empty) return true;
                    if (shift) { var keep = _anchor; Pick(next, ctrl, true); if (keep != Guid.Empty) _anchor = keep; } else Pick(next, false, false);
                    if (_rows.TryGetValue(next, out var row)) (_tree.parent as ScrollView)?.ScrollTo(row); return true;
                }
                case KeyCode.RightArrow: if (first != Guid.Empty && _toggles.ContainsKey(first) && !_expanded.Contains(first)) _toggles[first](); return true;
                case KeyCode.LeftArrow: if (first != Guid.Empty && _toggles.ContainsKey(first) && _expanded.Contains(first)) _toggles[first](); return true;
                case KeyCode.Return: case KeyCode.KeypadEnter:
                    if (first == Guid.Empty) return true;
                    if (_toggles.ContainsKey(first)) _toggles[first](); else if (_kinds.TryGetValue(first, out var kind) && kind == "item" && _data.TryGetValue(first, out var item)) Activate(item);
                    return true;
                case KeyCode.F2: RenamePicked(first); return true;
                case KeyCode.Delete: case KeyCode.Backspace: if (key == KeyCode.Delete) TrashAction(); return key == KeyCode.Delete;
                case KeyCode.Escape: if (_picked.Count == 0) return false; _picked.Clear(); Paint(); return true;
                case KeyCode.A when ctrl: foreach (var id in RowOrder()) if (_kinds.TryGetValue(id, out var k) && (k == "item" || k == "folder")) _picked.Add(id); Paint(); return true;
                case KeyCode.F when ctrl: _searchBox?.Focus(); return true;
                case KeyCode.C when ctrl: case KeyCode.X when ctrl: CopyPicked(first, key == KeyCode.X); return true;
                case KeyCode.V when ctrl: PastePicked(first); return true;
            }
            return false;
        }

        private void RenamePicked(Guid id)
        {
            if (id == Guid.Empty || !_data.TryGetValue(id, out var data)) return; var name = S(data, "name");
            if (_kinds[id] == "folder") { if (IsSystemFolder(id)) { Say(Words(400, "{\"error\":\"system_folder\"}"), true); return; } AskName("Renomear a pasta", name, value => Change("PATCH", Inv + "/folders/" + id, new { name = value }, "Pasta renomeada.", () => Refresh())); }
            else if (_kinds[id] == "item") AskName("Renomear", name, value => Change("PATCH", Inv + "/items/" + id, new { displayName = value }, "Item renomeado.", () => Refresh()));
        }

        private void CopyPicked(Guid id, bool cut)
        {
            if (id == Guid.Empty || !_data.TryGetValue(id, out var data) || !_kinds.TryGetValue(id, out var kind)) return; var name = S(data, "name");
            if (kind == "folder") { if (!cut) { Say("Pastas só podem ser recortadas e coladas.", true); return; } if (IsSystemFolder(id)) { Say(Words(400, "{\"error\":\"system_folder\"}"), true); return; } Clipboard = (id, true, true, name); }
            else if (kind == "item") { if (!cut && !LifeVerse.Shared.Items.ItemRights.Has((int)I(data, "ownerRights"), LifeVerse.Shared.Items.Right.Copy)) { Say("Este item não pode ser copiado.", true); return; } Clipboard = (id, false, cut, name); }
            else return;
            Say("«" + name + "» " + (cut ? "recortado" : "copiado") + (_picked.Count > 1 ? " (só o primeiro dos marcados)" : "") + ": use Ctrl+V numa pasta.", false);
        }

        private void PastePicked(Guid id)
        {
            if (Clipboard.Id == Guid.Empty) { Say("Copie ou recorte algo primeiro.", true); return; }
            Guid? folder = null;
            if (id != Guid.Empty && _kinds.TryGetValue(id, out var kind)) folder = kind == "folder" ? id : kind == "item" && _data.TryGetValue(id, out var item) && Has(item, "folderId") ? G(item, "folderId") : (Guid?)null;
            if (folder == null) { Say("Escolha a pasta onde colar.", true); return; }
            var target = folder.Value; Paste(target, () => { _expanded.Add(target); Refresh(); });
        }
    }
}
