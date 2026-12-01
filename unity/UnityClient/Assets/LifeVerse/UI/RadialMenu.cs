using System;
using System.Collections.Generic;
using LifeVerse.Shared.Gameplay;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>One action of the ring; <paramref name="Hint"/> is the explanation shown when the cursor rests on it (why it is unavailable, when it is).</summary>
    public sealed record RadialItem(string Label, Action Run, bool Enabled = true, string Hint = null);

    /// <summary>
    /// The radial menu: a ring of up to eight actions around the pointer (more are split in pages of eight with a "Próxima" in the middle), chosen by moving to a slice and clicking, by
    /// the number keys 1 to 8, or by Tab and the arrows. The geometry (which slice a point is in, where each label goes, keeping the ring on the screen, the pages) is the shared
    /// <see cref="RadialMath"/> of the Godot client. Escape or a click outside closes it.
    /// </summary>
    public sealed class RadialMenu : VisualElement
    {
        /// <summary>The size of the ring (1 = 300 px across at Full HD), how opaque its slices are and how much the slice under the cursor glows (Configurações › Interface).</summary>
        public static float Scale = 1f, Opacity = .88f, Glow = .6f;
        /// <summary>How quickly the ring opens (1 = 0.16 s; 0 opens at once, as with "Reduzir movimento") and whether resting on a slice explains it.</summary>
        public static float Speed = 1f; public static bool Tooltips = true, ReduceMotion;
        public static float OpenSeconds => ReduceMotion || Speed <= .01f ? 0f : .16f / Mathf.Clamp(Speed, .25f, 3f);
        /// <summary>The words of the tip of a slice: its hint, or why it cannot be used.</summary>
        public static string TipOf(RadialItem item) => item == null ? "" : !string.IsNullOrEmpty(item.Hint) ? item.Hint : item.Enabled ? item.Label : item.Label + ": indisponível agora.";
        private Label _tip; public string TipText => _tip != null && _tip.style.display == DisplayStyle.Flex ? _tip.text : "";
        public static float Inner => 46f * Scale;
        public static float Outer => 150f * Scale;
        /// <summary>How much this ring grew to fit its words (1 to 1.3): long labels get a bigger ring, never a smaller font.</summary>
        private float _fit = 1f;
        public float RingInner => Inner * _fit;
        public float RingOuter => Outer * _fit;
        /// <summary>The size of the words of the slices (14 px at 100%, following the size chosen for the ring; never under 13).</summary>
        public static float FontSize => Mathf.Max(13f, Mathf.Round(14f * Mathf.Clamp(Scale, .9f, 1.3f)));

        /// <summary>
        /// The box a label of a slice may use, so it stays inside its slice: as wide as the slice is at the middle of the ring (the chord), as tall as most of the ring's thickness, with the
        /// words broken in up to two lines. The geometry is the same for every page of the ring.
        /// </summary>
        public static Vector2 LabelBox(int count, float inner, float outer)
        {
            var middle = (inner + outer) / 2f; var thickness = outer - inner;
            var chord = count <= 1 ? thickness * 1.6f : 2f * middle * Mathf.Sin(Mathf.PI / count);
            return new Vector2(Mathf.Clamp(chord * .9f, 56f, thickness * 1.45f), thickness * .62f);
        }

        /// <summary>The width of a text in the ring's bold font, estimated per letter (wide letters count more), slightly generous so a word never ends up broken.</summary>
        public static float TextWidth(string text, float font)
        {
            var w = 0f; foreach (var c in text ?? "") w += char.IsUpper(c) || c == 'm' || c == 'w' || c == 'M' || c == 'W' ? .82f : c == 'i' || c == 'l' || c == 'j' || c == 't' || c == 'f' || c == 'r' || c == '.' || c == ',' || c == ' ' ? .36f : .6f;
            return w * font * 1.1f;   // measured against the real font in the screenshots: a margin so the widest words (teletransporte) never touch the edge
        }

        /// <summary>The most a ring may grow: half again its size, and a small ring (chosen in the settings) up to the size of the largest one, so long words still fit with a readable font.</summary>
        public static float MaxFit => Mathf.Max(1.5f, Mathf.Min(2.5f, 1.5f / Mathf.Max(.1f, Scale)));

        /// <summary>The ring's pages with at most <paramref name="max"/> slices each (the middle of the ring turns the page).</summary>
        public static List<List<RadialItem>> PagesOf(IReadOnlyList<RadialItem> items, int max)
        {
            var pages = new List<List<RadialItem>>(); var rest = new List<RadialItem>(items);
            while (rest.Count > max) { pages.Add(rest.GetRange(0, max)); rest.RemoveRange(0, max); }   // "Próxima" is the middle of the ring, not a slice: a page holds all its slices
            pages.Add(rest); return pages;
        }

        /// <summary>Whether every label fits a slice of a ring with <paramref name="count"/> slices grown by <paramref name="fit"/>: no word wider than the box, and its lines no taller than the box.</summary>
        public static bool Fits(IReadOnlyList<RadialItem> items, int count, float fit)
        {
            var box = LabelBox(count, Inner * fit, Outer * fit); var font = FontSize; var space = TextWidth(" ", font); var lineHeight = font * 1.3f;
            foreach (var item in items)
            {
                var lines = 1; var line = 0f;
                foreach (var word in (item?.Label ?? "").Split(' '))
                {
                    var w = TextWidth(word, font); if (w > box.x) return false;
                    if (line > 0f && line + space + w > box.x) { lines++; line = w; } else line += (line > 0f ? space : 0f) + w;
                }
                if (lines > 2 || lines * lineHeight > box.y) return false;
            }
            return true;
        }

        /// <summary>
        /// The pages and the size of the ring for these actions: as many slices per page as possible (12, then 8, then 6), each time the smallest growth (up to <see cref="MaxFit"/>)
        /// at which every word fits whole. Fewer slices per page make each slice wider, so long words never have to be broken or the font made smaller.
        /// </summary>
        public static List<List<RadialItem>> Paged(IReadOnlyList<RadialItem> items, out float fit)
        {
            foreach (var max in new[] { RadialMath.MaxSlices, 8, 6 })
            {
                var pages = PagesOf(items, max); var count = 1; foreach (var page in pages) count = Mathf.Max(count, page.Count);
                for (var f = 1f; f <= MaxFit + .001f; f += .05f) if (Fits(items, count, f)) { fit = f; return pages; }
            }
            fit = MaxFit; return PagesOf(items, 6);
        }

        /// <summary>How much the ring grows for these actions (1 when everything fits as it is).</summary>
        public static float FitFor(IReadOnlyList<RadialItem> items) { if (items == null || items.Count == 0) return 1f; Paged(items, out var fit); return fit; }

        private readonly List<List<RadialItem>> _pages = new List<List<RadialItem>>(); private int _page; private Vector2 _centre; private int _hover = -1;
        private readonly List<Label> _labels = new List<Label>(), _keys = new List<Label>();
        public bool IsOpen => parent != null;
        public int Page => _page;
        public int PageCount => _pages.Count;
        public int Hover => _hover;
        public IReadOnlyList<RadialItem> Slices => _pages.Count == 0 ? Array.Empty<RadialItem>() : _pages[_page];
        public Vector2 Centre => _centre;

        public RadialMenu()
        {
            name = "radial"; AddToClassList("lv-radial"); style.position = Position.Absolute; style.left = style.top = style.right = style.bottom = 0; pickingMode = PickingMode.Position; focusable = true;
            generateVisualContent += Draw; RegisterCallback<CustomStyleResolvedEvent>(_ => MarkDirtyRepaint());
            RegisterCallback<PointerMoveEvent>(e => SetHover(SliceAt(e.localPosition)));
            RegisterCallback<PointerDownEvent>(e => { if (e.button == 0) Choose(SliceAt(e.localPosition), e.localPosition); else Close(); e.StopPropagation(); });
            RegisterCallback<KeyDownEvent>(OnKey);
        }

        public static float AngleOf(int index, int count) => RadialMath.SliceCenter(index, count);

        /// <summary>The slice a point is over, or -1 (in the middle, outside the ring).</summary>
        public int SliceAt(Vector2 position)
        {
            var count = Slices.Count; if (count == 0) return -1; var offset = position - _centre;
            return RadialMath.SliceAt(new System.Numerics.Vector2(offset.x, offset.y), count, RingInner, RingOuter);
        }

        public void Open(UiRoot ui, IReadOnlyList<RadialItem> items, Vector2 where)
        {
            _pages.Clear(); foreach (var page in Paged(items, out _fit)) _pages.Add(page); _page = 0; _hover = -1; if (_tip != null) _tip.style.display = DisplayStyle.None;
            var screen = new Vector2(Mathf.Max(ui.Root.layout.width, 640f), Mathf.Max(ui.Root.layout.height, 480f)); var kept = RadialMath.KeepOnScreen(new System.Numerics.Vector2(where.x, where.y), RingOuter, new System.Numerics.Vector2(screen.x, screen.y)); _centre = new Vector2(kept.X, kept.Y);
            if (parent == null) ui.WindowLayer.Add(this); Rebuild(); MarkDirtyRepaint(); Focus();
            var seconds = OpenSeconds; style.transformOrigin = new TransformOrigin(_centre.x, _centre.y);
            if (seconds > 0f) { style.opacity = 0f; style.scale = new Scale(new Vector3(.85f, .85f, 1f)); experimental.animation.Start(0f, 1f, Mathf.RoundToInt(seconds * 1000f), (e, v) => { e.style.opacity = v; var k = .85f + .15f * v; e.style.scale = new Scale(new Vector3(k, k, 1f)); }); }
            else { style.opacity = 1f; style.scale = new Scale(Vector3.one); }
        }

        public void Close() { RemoveFromHierarchy(); }

        private void Rebuild()
        {
            foreach (var label in _labels) label.RemoveFromHierarchy(); _labels.Clear(); foreach (var key in _keys) key.RemoveFromHierarchy(); _keys.Clear();
            var items = Slices;
            var box = LabelBox(items.Count, RingInner, RingOuter); var font = FontSize;
            for (var i = 0; i < items.Count; i++)
            {
                // the words stay inside their slice: a box as wide as the slice, broken in up to two lines, centred a little outside the middle of the ring (where the slice is widest)
                var p = RadialMath.LabelPosition(i, items.Count, RingInner + (RingOuter - RingInner) * .56f); var label = new Label(items[i].Label); label.pickingMode = PickingMode.Ignore; label.style.position = Position.Absolute;
                label.style.width = box.x; label.style.height = box.y; label.style.unityTextAlign = TextAnchor.MiddleCenter; label.style.whiteSpace = WhiteSpace.Normal; label.style.overflow = Overflow.Hidden; label.style.textOverflow = TextOverflow.Ellipsis;
                label.style.left = _centre.x + p.X - box.x / 2f; label.style.top = _centre.y + p.Y - box.y / 2f; label.style.fontSize = font; label.style.paddingLeft = label.style.paddingRight = label.style.paddingTop = label.style.paddingBottom = 0; label.style.marginLeft = label.style.marginRight = label.style.marginTop = label.style.marginBottom = 0;
                label.AddToClassList("lv-radial-label"); label.AddToClassList("lv-bold"); label.EnableInClassList("lv-radial-off", !items[i].Enabled); Add(label); _labels.Add(label);
                // the number of the key (1 to 8) is a small mark by the inner edge of the slice, so it never pushes the words out
                var k = RadialMath.LabelPosition(i, items.Count, RingInner + 11f * Mathf.Max(1f, _fit)); var key = new Label((i + 1).ToString()); key.pickingMode = PickingMode.Ignore; key.style.position = Position.Absolute; key.style.width = 18; key.style.height = 16; key.style.unityTextAlign = TextAnchor.MiddleCenter;
                key.style.left = _centre.x + k.X - 9f; key.style.top = _centre.y + k.Y - 8f; key.style.fontSize = 11; key.style.opacity = .75f; key.style.paddingLeft = key.style.paddingRight = key.style.paddingTop = key.style.paddingBottom = 0; key.AddToClassList("lv-radial-label"); Add(key); _keys.Add(key);
            }
            if (_pages.Count > 1) { var more = new Label("Próxima ▸ (" + (_page + 1) + "/" + _pages.Count + ")"); more.pickingMode = PickingMode.Ignore; more.style.position = Position.Absolute; var w = RingInner * 1.6f; more.style.left = _centre.x - w / 2f; more.style.top = _centre.y - 16; more.style.fontSize = 12; more.style.width = w; more.style.height = 32; more.style.whiteSpace = WhiteSpace.Normal; more.style.unityTextAlign = TextAnchor.MiddleCenter; more.AddToClassList("lv-radial-label"); Add(more); _labels.Add(more); }
        }

        private void SetHover(int index)
        {
            if (index == _hover) return; _hover = index; MarkDirtyRepaint();
            for (var i = 0; i < _labels.Count; i++) _labels[i].EnableInClassList("lv-radial-hot", i == index && i < Slices.Count && Slices[i].Enabled);
            if (_tip == null) { _tip = new Label { pickingMode = PickingMode.Ignore }; _tip.AddToClassList("lv-glass"); _tip.AddToClassList("lv-small"); _tip.style.position = Position.Absolute; _tip.style.maxWidth = 260; _tip.style.whiteSpace = WhiteSpace.Normal; _tip.style.unityTextAlign = TextAnchor.MiddleCenter; }
            if (_tip.parent != this) Add(_tip);
            var show = Tooltips && index >= 0 && index < Slices.Count; _tip.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (show) { _tip.text = TipOf(Slices[index]); _tip.style.left = _centre.x - 130; _tip.style.width = 260; _tip.style.top = _centre.y + RingOuter + 8; }
        }

        /// <summary>Runs a slice (or, in the middle of a ring with pages, goes to the next page). Returns whether something was run.</summary>
        public bool Choose(int index, Vector2? at = null)
        {
            if (index < 0) { if (at is { } p && _pages.Count > 1 && (p - _centre).magnitude < RingInner) { _page = (_page + 1) % _pages.Count; _hover = -1; Rebuild(); MarkDirtyRepaint(); return false; } if (at != null) Close(); return false; }
            var item = Slices[index]; if (!item.Enabled) return false; Close(); item.Run(); return true;
        }

        private void OnKey(KeyDownEvent e)
        {
            if (e.keyCode == KeyCode.Escape) { Close(); e.StopPropagation(); return; }
            if (e.keyCode == KeyCode.Tab || e.keyCode == KeyCode.RightArrow || e.keyCode == KeyCode.DownArrow) { SetHover(RadialMath.Step(_hover, 1, Slices.Count)); e.StopPropagation(); }
            else if (e.keyCode == KeyCode.LeftArrow || e.keyCode == KeyCode.UpArrow) { SetHover(RadialMath.Step(_hover, -1, Slices.Count)); e.StopPropagation(); }
            else if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { Choose(_hover); e.StopPropagation(); }
            else if (e.keyCode >= KeyCode.Alpha1 && e.keyCode <= KeyCode.Alpha8) { Choose(RadialMath.SliceForKey(e.keyCode - KeyCode.Alpha0, Slices.Count)); e.StopPropagation(); }
        }

        private static readonly CustomStyleProperty<Color> FillProperty = new CustomStyleProperty<Color>("--lv-radial-fill"), HoverProperty = new CustomStyleProperty<Color>("--lv-radial-hover"), LineProperty = new CustomStyleProperty<Color>("--lv-radial-line");

        private void Draw(MeshGenerationContext context)
        {
            var count = Slices.Count; if (count == 0) return; var painter = context.painter2D;
            var paper = customStyle.TryGetValue(FillProperty, out var p) ? p : new Color(.97f, .95f, .89f); var chosen = customStyle.TryGetValue(HoverProperty, out var h) ? h : new Color(.08f, .42f, .39f); var wood = customStyle.TryGetValue(LineProperty, out var w) ? w : new Color(.61f, .42f, .27f); var sun = new Color(.89f, .6f, .18f);
            for (var i = 0; i < count; i++)
            {
                var centre = AngleOf(i, count); var half = Mathf.PI / count; var enabled = Slices[i].Enabled;
                var hot = i == _hover && enabled; painter.fillColor = hot ? chosen : new Color(paper.r, paper.g, paper.b, Opacity); painter.strokeColor = hot ? Color.Lerp(wood, sun, Glow) : wood; painter.lineWidth = hot ? 1.5f + 2f * Glow : 1.5f;
                painter.BeginPath(); painter.Arc(_centre, RingOuter, new Angle(centre - half + .01f, AngleUnit.Radian), new Angle(centre + half - .01f, AngleUnit.Radian)); painter.Arc(_centre, RingInner, new Angle(centre + half - .01f, AngleUnit.Radian), new Angle(centre - half + .01f, AngleUnit.Radian), ArcDirection.CounterClockwise); painter.ClosePath(); painter.Fill(); painter.Stroke();
            }
        }
    }
}
