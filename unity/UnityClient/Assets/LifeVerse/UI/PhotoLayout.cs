using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>A picture shown in a square, cut at the centre; while there is none it shows an icon and a few words in its place.</summary>
    public sealed class SquarePhoto : VisualElement
    {
        private readonly VisualElement _empty;
        public bool HasPicture { get; private set; }

        public SquarePhoto(string icon, float iconSize = 54f, string title = null, params string[] lines)
        {
            AddToClassList("lv-photo");
            _empty = new VisualElement { name = "photo-empty", pickingMode = PickingMode.Ignore }; _empty.AddToClassList("lv-photo-empty"); _empty.Add(new Icon(icon, iconSize));
            if (!string.IsNullOrEmpty(title)) _empty.Add(Words(title, "lv-photo-title"));
            foreach (var line in lines) if (!string.IsNullOrEmpty(line)) _empty.Add(Words(line, "lv-small", "lv-muted"));
            Add(_empty);
        }

        private static Label Words(string text, params string[] classes) { var label = UiKit.Text(text, classes); label.style.whiteSpace = WhiteSpace.Normal; return label; }

        public void Show(Texture2D picture)
        {
            if (picture == null) return;
            HasPicture = true; style.backgroundImage = new StyleBackground(picture); style.unityBackgroundScaleMode = ScaleMode.ScaleAndCrop; _empty.style.display = DisplayStyle.None;
        }

        public void SetSide(float side) { style.width = side; style.height = side; }

        /// <summary>The words over the bottom of the picture: a name and what the picture is.</summary>
        public Label Caption(string name, string note)
        {
            var band = new VisualElement { pickingMode = PickingMode.Ignore }; band.AddToClassList("lv-photo-caption");
            var title = UiKit.Text(name, "lv-photo-name", "lv-one-line"); band.Add(title); if (!string.IsNullOrEmpty(note)) band.Add(UiKit.Text(note, "lv-small", "lv-one-line")); Add(band); return title;
        }
    }

    /// <summary>
    /// A page of two columns that fills a window: a square picture on the left, as large as the room allows (with what goes under it), and on the right a list that scrolls over a footer that stays in sight.
    /// In a window too narrow for both, one stands over the other and the page scrolls.
    /// </summary>
    public sealed class PhotoColumns : VisualElement
    {
        public const float Gap = 18f, MinForm = 300f, MinSide = 200f, MaxSide = 480f;
        public readonly SquarePhoto Photo;
        public readonly VisualElement Below = new VisualElement { name = "photo-below" }, Footer = new VisualElement { name = "photo-footer" };
        public readonly ScrollView Form = new ScrollView { name = "photo-form" };
        private readonly ScrollView _scroll = new ScrollView { name = "photo-page" };
        private readonly VisualElement _row = new VisualElement(), _left = new VisualElement(), _right = new VisualElement();
        private Vector4 _applied;
        /// <summary>Told the height of the page and the side of the picture each time they change.</summary>
        public Action<float, float> Arranged;
        public float Side { get; private set; }
        public bool Stacked { get; private set; }

        public PhotoColumns(SquarePhoto photo)
        {
            Photo = photo; name = "photo-columns"; style.flexGrow = 1; style.flexShrink = 1; style.minHeight = 0; style.overflow = Overflow.Hidden;
            // the page is as large as the room it is given, never as large as what it holds
            _scroll.style.position = Position.Absolute; _scroll.style.left = 0; _scroll.style.right = 0; _scroll.style.top = 0; _scroll.style.bottom = 0;
            _row.style.flexDirection = FlexDirection.Row; _left.style.flexShrink = 0; _left.Add(Photo); _left.Add(Below);
            _right.style.minWidth = 0; _right.style.minHeight = 0; Form.style.minHeight = 0; Footer.AddToClassList("lv-footer"); _right.Add(Form); _right.Add(Footer);
            _row.Add(_left); _row.Add(_right); _scroll.Add(_row); Add(_scroll);
            SetSizes(MinSide, false, 0f);
            RegisterCallback<GeometryChangedEvent>(_ => Arrange()); Below.RegisterCallback<GeometryChangedEvent>(_ => Arrange());
        }

        /// <summary>The side of the picture in a page of a size, with so much standing under it, and whether the columns go one over the other.</summary>
        public static (float Side, bool Stacked) Measure(float width, float height, float below)
        {
            var stacked = width < MinSide + Gap + MinForm; var room = stacked ? width - 12f : Mathf.Min(width - Gap - MinForm, height - below);
            return (Mathf.Floor(Mathf.Clamp(room, MinSide, MaxSide)), stacked);
        }

        private void Arrange()
        {
            var width = layout.width; var height = layout.height; if (!float.IsFinite(width) || !float.IsFinite(height) || width < 1f || height < 1f) return;
            var below = float.IsFinite(Below.layout.height) ? Mathf.Ceil(Below.layout.height) : 0f;
            var (side, stacked) = Measure(width, height, below + 4f); var tall = Mathf.Max(height, side + below + 4f);
            var wanted = new Vector4(side, stacked ? 1f : 0f, tall, height);
            // what stands under the picture may change with its side: a difference of a pixel or two is left as it is, so the two do not chase each other
            if (wanted.y == _applied.y && Mathf.Abs(wanted.w - _applied.w) < .5f && Mathf.Abs(wanted.x - _applied.x) <= 2f && Mathf.Abs(wanted.z - _applied.z) <= 2f) return; _applied = wanted;
            SetSizes(side, stacked, tall); Arranged?.Invoke(height, side);
        }

        private void SetSizes(float side, bool stacked, float tall)
        {
            Side = side; Stacked = stacked; Photo.SetSide(side); _left.style.width = side;
            _row.style.flexDirection = stacked ? FlexDirection.Column : FlexDirection.Row; _row.style.height = stacked || tall <= 0f ? new StyleLength(StyleKeyword.Auto) : new StyleLength(tall);
            _right.style.marginLeft = stacked ? 0f : Gap; _right.style.flexGrow = stacked ? 0 : 1; _right.style.flexShrink = stacked ? 0 : 1; Form.style.flexGrow = stacked ? 0 : 1;
        }
    }
}
