using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// Dragging in «Meu inventário»: an item or a folder (or everything picked, when the row dragged is part of the pick) is carried with the left button and let go on a folder (it moves there),
    /// on «Lixeira» (it goes to the bin), on the Conteúdo tab of an object, on the own avatar (worn or attached) or in the world (one item only, as before). The row under the cursor is lit green when it accepts the drop and red when
    /// it does not (a folder cannot go into itself or into what is inside it; system folders and the places that are not folders do not move). Esc cancels.
    /// </summary>
    public sealed partial class InventoryManagerWindow
    {
        private Label _carry; private Guid _carried; private Vector2 _carryFrom; private bool _carryMoved; private VisualElement _lit; private List<Guid> _carriedSet = new List<Guid>();
        private static readonly Color Ok = new Color(.2f, .75f, .45f, .35f), Bad = new Color(.9f, .3f, .3f, .3f);

        /// <summary>Whether the folders may be moved into <paramref name="target"/> (null: the top): not into themselves, not into what they hold. <paramref name="parentOf"/> gives the parent of a folder.</summary>
        public static bool CanMoveFolders(IEnumerable<Guid> moving, Guid? target, Func<Guid, Guid?> parentOf)
        {
            if (target == null) return true; var set = new HashSet<Guid>(moving); var seen = new HashSet<Guid>(); Guid? at = target;
            while (at is { } id && seen.Add(id)) { if (set.Contains(id)) return false; at = parentOf(id); }
            return true;
        }

        /// <summary>What a drop on a point means: "folder:&lt;id&gt;", "trash", "content", "world" or "" (nowhere).</summary>
        public static string DropTarget(VisualElement picked)
        {
            for (var e = picked; e != null; e = e.parent)
            {
                if (e.userData is string tag) { if (tag.StartsWith("drop-folder:", StringComparison.Ordinal)) return "folder:" + tag.Substring("drop-folder:".Length); if (tag == "drop-trash") return "trash"; if (tag == "drop-content") return "content"; }
                if (e is FloatingWindow) return "";   // over a window that takes no drop
            }
            return "world";
        }

        /// <summary>Lets a line of the tree be dragged; the element is reused for other lines while scrolling, so the line is read at the press and the carried id kept until the release.</summary>
        private void TreeDrag(VisualElement row)
        {
            TreeLine LineOf() => (row as LineElement)?.Line;
            row.RegisterCallback<PointerDownEvent>(e =>
            {
                var line = LineOf(); if (line == null || !line.IsRow || !line.Drag || e.button != 0 || e.target is Button || e.target is Toggle) return; _carried = line.Id; _carryFrom = e.position; _carryMoved = false; row.CapturePointer(e.pointerId);
            });
            row.RegisterCallback<PointerMoveEvent>(e =>
            {
                var id = _carried; if (id == Guid.Empty || !row.HasPointerCapture(e.pointerId)) return;
                if (!_carryMoved)
                {
                    if (((Vector2)e.position - _carryFrom).sqrMagnitude < 36f) return; _carryMoved = true;
                    _carriedSet = (_picked.Contains(id) ? RowOrder().Where(_picked.Contains) : new[] { id }).Where(g => _kinds.TryGetValue(g, out var k) && (k == "item" || k == "link" || (k == "folder" && !IsSystemFolder(g)))).ToList(); if (_carriedSet.Count == 0) _carriedSet.Add(id);
                }
                Carry(e.position, row.panel?.Pick(e.position));
            });
            row.RegisterCallback<PointerUpEvent>(e =>
            {
                if (_carried == Guid.Empty || !row.HasPointerCapture(e.pointerId)) return; _carried = Guid.Empty; row.ReleasePointer(e.pointerId); var moved = _carryMoved; _carryMoved = false; Unlight(); _carry?.RemoveFromHierarchy();
                if (moved) DropCarried(row.panel?.Pick(e.position), e.ctrlKey || e.commandKey);
            });
            row.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Escape && _carryMoved) CancelCarry(row); });
        }

        private void CancelCarry(VisualElement row) { _carried = Guid.Empty; _carryMoved = false; Unlight(); _carry?.RemoveFromHierarchy(); row.ReleasePointer(0); Say("Arrastar cancelado.", false); }

        private bool Accepts(string target)
        {
            if (target == "trash") return _carriedSet.All(g => !(_kinds.TryGetValue(g, out var k) && k == "folder" && IsSystemFolder(g)));
            if (target.StartsWith("folder:", StringComparison.Ordinal))
            {
                var folder = Guid.Parse(target.Substring(7)); var folders = _carriedSet.Where(g => _kinds.TryGetValue(g, out var k) && k == "folder").ToList();
                if (folders.Count > 0 && !CanMoveFolders(folders, folder, f => ParentOf(_folders.FirstOrDefault(x => G(x, "id") == f)))) return false;
                return true;
            }
            if (target == "content" || target == "world") return _carriedSet.Count == 1 && _kinds.TryGetValue(_carriedSet[0], out var kind) && kind == "item";
            return false;
        }

        private void Carry(Vector2 at, VisualElement under)
        {
            if (_carry == null) { _carry = UiKit.Text("", "lv-glass", "lv-small"); _carry.style.position = Position.Absolute; _carry.pickingMode = PickingMode.Ignore; _carry.style.paddingLeft = _carry.style.paddingRight = 8; }
            if (_carry.parent == null) _c.Ui.WindowLayer.Add(_carry);
            var target = DropTarget(under); var ok = target.Length > 0 && Accepts(target);
            var first = _data.TryGetValue(_carriedSet[0], out var d) ? S(d, "name") : "";
            _carry.text = "📦 " + first + (_carriedSet.Count > 1 ? " e mais " + (_carriedSet.Count - 1) : "") + "  →  " + Describe(target, ok); _carry.style.left = at.x + 12; _carry.style.top = at.y + 8;
            Unlight(); if (target.StartsWith("folder:", StringComparison.Ordinal) || target == "trash")
            {
                // the row under the cursor, in this window or in another window of the inventory
                VisualElement row = null; for (var e = under; e != null && row == null; e = e.parent) if (e.userData is string tag && (tag == "drop-trash" || tag.StartsWith("drop-folder:", StringComparison.Ordinal))) row = e;
                if (row != null) { row.style.backgroundColor = ok ? Ok : Bad; _lit = row; }
            }
        }

        private string Describe(string target, bool ok)
        {
            if (target == "trash") return ok ? "solte para mandar à lixeira" : "pastas do sistema não vão à lixeira";
            if (target.StartsWith("folder:", StringComparison.Ordinal)) return ok ? "solte para mover para " + (target.Length > 7 ? FolderName(Guid.Parse(target.Substring(7))) : "o início") : "uma pasta não vai para dentro dela mesma";
            if (target == "content") return ok ? "solte no conteúdo do objeto" : "só um item de cada vez";
            if (target == "world") return !ok ? "só um item de cada vez vai para o mundo ou para o avatar" : _c.OverOwnAvatar() ? "solte no seu avatar para vestir ou anexar" : "solte no mundo";
            return "solte numa pasta, na lixeira ou no mundo";
        }

        private void Unlight() { if (_lit != null) { _lit.style.backgroundColor = StyleKeyword.Null; _lit = null; } }

        /// <summary>Takes these rows in the hand as a drag that already moved (what the pointer does before <see cref="DropCarried"/>; used by the self-check).</summary>
        public void StartCarry(IEnumerable<Guid> ids) { _carriedSet = ids.Where(_kinds.ContainsKey).ToList(); }

        /// <summary>Lets go of what is carried on a point (the element under the cursor).</summary>
        public void DropCarried(VisualElement under, bool ctrl)
        {
            var target = DropTarget(under); if (target.Length == 0) { Say("Solte numa pasta, na lixeira, no conteúdo de um objeto ou no mundo.", false); return; }
            if (!Accepts(target)) { Say(Describe(target, false) + ".", true); return; }
            var items = _carriedSet.Where(g => _kinds[g] == "item").ToArray(); var folders = _carriedSet.Where(g => _kinds[g] == "folder").ToArray(); var links = _carriedSet.Where(g => _kinds[g] == "link").ToArray(); var reload = (Action)(() => Refresh());
            if (target == "trash")
            {
                foreach (var i in items) Change("DELETE", Inv + "/items/" + i, null, null, null); foreach (var f in folders) Change("DELETE", Inv + "/folders/" + f, null, null, null); foreach (var l in links) Change("DELETE", Inv + "/links/" + l, null, null, null);
                Say((items.Length + folders.Length) + " na lixeira" + (links.Length > 0 ? ", " + links.Length + " link(s) apagado(s)" : "") + ".", false); schedule.Execute(reload).ExecuteLater(600); return;
            }
            if (target.StartsWith("folder:", StringComparison.Ordinal))
            {
                var to = Guid.Parse(target.Substring(7)); _expanded.Add(to);
                Change("POST", Inv + "/move", new { itemIds = items, folderIds = folders, linkIds = links, targetFolderId = (Guid?)to }, (items.Length + folders.Length + links.Length) + " movido(s) para " + PathOf(to) + ".", reload); return;
            }
            if (links.Length > 0 && items.Length == 0) { Say("Um link só muda de pasta ou vai embora; para usar o original, clique duas vezes no link.", true); return; }
            var item = _data[items[0]]; var dropped = new DroppedItem(items[0], G(item, "assetId"), S(item, "name"), S(item, "category"));
            Drop(dropped, under, ctrl, reload);
        }
    }
}
