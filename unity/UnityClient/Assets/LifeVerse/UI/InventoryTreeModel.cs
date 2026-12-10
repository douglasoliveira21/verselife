using System;
using System.Collections.Generic;
using System.Text.Json;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// One line of the tree of «Meu inventário»: a row (a folder, an item, a link, a place) or something else between the rows (a «Ver mais», a note, a heading). The line is only data; the list
    /// draws it into one of a few row elements it reuses while scrolling, so a folder with thousands of items costs the rows on screen and not one element per item.
    /// </summary>
    public sealed class TreeLine
    {
        public Guid Id; public int Depth; public string Icon = "", IconClass = "", Label = "", Meta = "", Kind = "", Tooltip = "", DropTag;
        /// <summary>The picture now, when it changes with the folder open or closed (null: <see cref="Icon"/>).</summary>
        public Func<string> IconNow;
        /// <summary>Opens or closes it (null: not a folder).</summary>
        public Action Toggle;
        public Func<bool> IsOpen;
        /// <summary>What else a press on the row does (the menu of the right button, the double click of an item).</summary>
        public Action<PointerDownEvent> Down;
        /// <summary>Whether it can be dragged to a folder, the bin, an object or the world.</summary>
        public bool Drag;
        /// <summary>Buttons at the end of the row (Restaurar, Vestir…), made each time the row is drawn.</summary>
        public Action<VisualElement> Extra;
        /// <summary>A line that is not a row: makes its element (made once and kept).</summary>
        public Func<VisualElement> Custom;
        /// <summary>Runs once, the first time the line comes on screen (the next page of a folder).</summary>
        public Action WhenSeen;
        public VisualElement Made;
        public bool Seen;
        public bool IsRow => Custom == null;
    }

    /// <summary>A part of the tree that fills itself (the contents of an open folder, of the bin…): lines and smaller parts, in order. A part closed or drawn again stops taking answers.</summary>
    public sealed class TreeNode
    {
        public readonly TreeModel Model; public readonly TreeNode Parent; public readonly List<object> Children = new List<object>(); private bool _dead;
        public TreeNode(TreeModel model, TreeNode parent) { Model = model; Parent = parent; }
        public bool Alive => !_dead && !Model.Dead && (Parent == null || Parent.Alive);
        public TreeNode Part() { var part = new TreeNode(Model, this); Children.Add(part); return part; }
        public void Add(TreeLine line) { if (Alive) { Children.Add(line); Model.Changed(); } }
        public void Insert(int at, TreeLine line) { if (Alive) { Children.Insert(Math.Max(0, Math.Min(at, Children.Count)), line); Model.Changed(); } }
        public bool Remove(TreeLine line) { var removed = Children.Remove(line); if (removed) Model.Changed(); return removed; }

        /// <summary>Puts an empty part in the place of this one (a folder closed): answers still on their way for this one land nowhere.</summary>
        public TreeNode Renew()
        {
            var fresh = new TreeNode(Model, Parent); _dead = true;
            if (Parent != null) { var at = Parent.Children.IndexOf(this); if (at >= 0) Parent.Children[at] = fresh; }
            Model.Changed(); return fresh;
        }
    }

    /// <summary>
    /// The whole tree as data: the lines in their parts, and what is known about each row (its kind, what the server said, how it opens). A new reading builds a new model beside the one on
    /// screen and takes its place only when every answer arrived, so the rows do not blink and the scroll stays where it was.
    /// </summary>
    public sealed class TreeModel
    {
        public readonly TreeNode Root;
        public readonly Dictionary<Guid, string> Kinds = new Dictionary<Guid, string>();
        public readonly Dictionary<Guid, JsonElement> Data = new Dictionary<Guid, JsonElement>();
        public readonly Dictionary<Guid, Action> Toggles = new Dictionary<Guid, Action>();
        public readonly Dictionary<Guid, TreeNode> Nodes = new Dictionary<Guid, TreeNode>();
        /// <summary>Answers still on their way.</summary>
        public int Pending;
        public bool Dead;
        /// <summary>Grows at each change (the list draws again only when it changed).</summary>
        public int Version { get; private set; }

        public TreeModel() { Root = new TreeNode(this, null); }
        public void Changed() => Version++;

        /// <summary>The lines in the order they are seen, top to bottom.</summary>
        public void Flatten(List<TreeLine> into)
        {
            into.Clear(); var stack = new Stack<(TreeNode Node, int At)>(); stack.Push((Root, 0));
            while (stack.Count > 0)
            {
                var (node, at) = stack.Pop();
                for (var i = at; i < node.Children.Count; i++)
                {
                    if (node.Children[i] is TreeLine line) { into.Add(line); continue; }
                    stack.Push((node, i + 1)); stack.Push(((TreeNode)node.Children[i], 0)); break;
                }
            }
        }

        /// <summary>Forgets the rows of a part (a folder closed); gives the ids that went.</summary>
        public List<Guid> Forget(TreeNode node)
        {
            var gone = new List<Guid>(); var stack = new Stack<TreeNode>(); stack.Push(node);
            while (stack.Count > 0)
                foreach (var child in stack.Pop().Children)
                {
                    if (child is TreeNode part) { stack.Push(part); continue; }
                    var line = (TreeLine)child; if (!line.IsRow) continue;
                    if (Kinds.TryGetValue(line.Id, out var owner) && owner != line.Kind) continue;   // the same id shown elsewhere as something else (a worn layer is also an item in its folder): that one stays
                    gone.Add(line.Id); Kinds.Remove(line.Id); Data.Remove(line.Id); Toggles.Remove(line.Id); Nodes.Remove(line.Id);
                }
            return gone;
        }
    }
}
