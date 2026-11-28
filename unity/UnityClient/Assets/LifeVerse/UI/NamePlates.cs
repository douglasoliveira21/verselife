using System.Collections.Generic;
using LifeVerse.Unity.Avatar;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// The name plates over the avatars, in the Varanda design: a paper pill with the person's face (its ring is the status: green online, grey away,
    /// red busy), the name, the group the person shows over it, and the waves of the voice while the person speaks. The plate follows the head on screen; when and whether a name shows is the avatar's own rule (distance, facing,
    /// the "show names" options), so this only draws.
    /// </summary>
    public sealed class NamePlates
    {
        private sealed class Plate { public VisualElement Root; public VisualElement Dot; public Label Name, Title; public Icon Waves; }
        /// <summary>"Mostrar títulos": the group and cargo title over the name.</summary>
        public static bool ShowTitles = true;
        public int TitlesShown { get; private set; }
        private readonly UiRoot _ui; private readonly Dictionary<int, Plate> _plates = new Dictionary<int, Plate>();
        public static readonly Color Online = new Color(.12f, .58f, .38f), Away = new Color(.89f, .6f, .18f), Busy = new Color(.84f, .27f, .24f);
        public int Shown { get; private set; }

        public NamePlates(UiRoot ui) { _ui = ui; AvatarView.PlatesDrawn = true; }

        public static Color StatusColour(string presence) => presence switch { "away" => Away, "busy" => Busy, _ => Online };

        private Plate Make()
        {
            var p = new Plate { Root = new VisualElement { pickingMode = PickingMode.Ignore, name = "name-plate" } }; p.Root.AddToClassList("lv-plate");
            p.Root.style.position = Position.Absolute; p.Root.style.flexDirection = FlexDirection.Row; p.Root.style.alignItems = Align.Center;
            p.Dot = Faces.Make("", "lv-face-tiny"); p.Dot.style.borderTopWidth = p.Dot.style.borderBottomWidth = p.Dot.style.borderLeftWidth = p.Dot.style.borderRightWidth = 2; p.Root.Add(p.Dot);
            p.Name = new Label { pickingMode = PickingMode.Ignore }; p.Name.AddToClassList("lv-plate-name"); p.Root.Add(p.Name);
            p.Waves = new Icon("waves", 16) { name = "waves" }; p.Waves.style.marginLeft = 6; p.Root.Add(p.Waves);
            p.Title = new Label { pickingMode = PickingMode.Ignore, name = "plate-title" }; p.Title.AddToClassList("lv-plate-title"); p.Title.style.position = Position.Absolute; p.Title.style.bottom = Length.Percent(100); p.Title.style.left = Length.Percent(50); p.Title.style.translate = new Translate(Length.Percent(-50), 0);   // as wide as its words, centred over the name
            p.Title.style.unityTextAlign = TextAnchor.MiddleCenter; p.Title.style.whiteSpace = WhiteSpace.NoWrap; p.Root.Add(p.Title);
            _ui.HudLayer.Add(p.Root); p.Root.SendToBack(); return p;
        }

        /// <summary>Places every plate for this frame. <paramref name="ownPresence"/> colours one's own dot; the others show online.</summary>
        public void Tick(PlayerViews views, Camera camera, int selfPeer, string ownPresence)
        {
            Shown = 0; TitlesShown = 0; var seen = new HashSet<int>(); var scale = Mathf.Max(.01f, _ui.Panel.scale);
            if (views != null && camera != null)
                foreach (var peer in views.Peers)
                {
                    var view = views.ViewOf(peer); if (view == null || !view.NameShown || view.NameTag == null) continue;
                    var screen = camera.WorldToScreenPoint(view.NameTag.position); if (screen.z <= 0f) continue;
                    if (!_plates.TryGetValue(peer, out var plate)) _plates[peer] = plate = Make(); seen.Add(peer); Shown++;
                    if (plate.Name.text != view.DisplayName) { plate.Name.text = view.DisplayName; Faces.Set(plate.Dot, view.DisplayName); } var ring = peer == selfPeer ? StatusColour(ownPresence) : Online; plate.Dot.style.borderTopColor = plate.Dot.style.borderBottomColor = plate.Dot.style.borderLeftColor = plate.Dot.style.borderRightColor = ring;
                    plate.Waves.style.display = view.Speaking ? DisplayStyle.Flex : DisplayStyle.None; plate.Waves.Colour = Online;
                    var title = view.Appearance != null ? view.Appearance.GroupLabel ?? "" : ""; var showTitle = ShowTitles && title.Length > 0; plate.Title.text = title; plate.Title.style.display = showTitle ? DisplayStyle.Flex : DisplayStyle.None; if (showTitle) TitlesShown++;
                    var size = plate.Root.layout; var x = screen.x / scale - (float.IsNaN(size.width) ? 0f : size.width / 2f); var y = (Screen.height - screen.y) / scale - (float.IsNaN(size.height) ? 0f : size.height);
                    plate.Root.style.left = x; plate.Root.style.top = y; plate.Root.style.display = DisplayStyle.Flex;
                }
            foreach (var pair in _plates) if (!seen.Contains(pair.Key)) pair.Value.Root.style.display = DisplayStyle.None;
        }

        public void Clear() { foreach (var p in _plates.Values) p.Root.RemoveFromHierarchy(); _plates.Clear(); }
    }
}
