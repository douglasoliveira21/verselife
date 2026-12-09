using System;
using LifeVerse.Shared.Avatar;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// "Anexar à HUD": a small drawing of the screen with the eight points where they really are (the four corners, the top and bottom middle, and the two centres side by side),
    /// so the choice is made by place and not by reading. Each button says its point in two short lines and how many HUDs are already there.
    /// </summary>
    public static class HudPointPicker
    {
        /// <summary>Where each point sits on the drawing (0..1 of its width and height) and the two lines it shows.</summary>
        public static readonly (string Point, float X, float Y, string Top, string Bottom)[] Places =
        {
            ("hud_top_left", 0f, 0f, "Superior", "esquerdo"), ("hud_top", .5f, 0f, "Superior", "centro"), ("hud_top_right", 1f, 0f, "Superior", "direito"),
            ("hud_center", .5f, .5f, "Centro", "1"), ("hud_center2", .5f, .5f, "Centro", "2"),
            ("hud_bottom_left", 0f, 1f, "Inferior", "esquerdo"), ("hud_bottom", .5f, 1f, "Inferior", "centro"), ("hud_bottom_right", 1f, 1f, "Inferior", "direito"),
        };

        public const float ScreenWidth = 360f, ScreenHeight = 202f, ButtonWidth = 104f, ButtonHeight = 44f, Gap = 8f, Border = 2f;

        /// <summary>Opens the choice; <paramref name="worn"/> (optional) says how many HUDs are already at a point.</summary>
        public static FloatingWindow Open(UiRoot ui, string title, Action<string> chosen, Vector2? at = null, Func<string, int> worn = null)
        {
            var window = new FloatingWindow(ui, "hud-point", title, ScreenWidth + 2f * Border + 40f, -1f, at ?? new Vector2(420, 160)); if (at is { } p) window.MoveTo(p);
            window.AddToClassList("lv-hud-point");
            window.Body.Add(UiKit.Text("Clique no lugar da tela onde a HUD vai ficar.", "lv-small", "lv-muted"));
            var screen = new VisualElement { name = "hud-point-screen" }; screen.AddToClassList("lv-hud-screen"); screen.style.width = ScreenWidth + 2f * Border; screen.style.height = ScreenHeight + 2f * Border; window.Body.Add(screen);   // the border is outside the drawing, so the buttons have the whole of it
            foreach (var (point, x, y, top, bottom) in Places)
            {
                var key = point; var name = (AttachmentPoints.Find(key)?.Name ?? key).Replace("HUD · ", "");
                var button = UiKit.Button(top + "\n" + bottom, () => { window.Close(); chosen(key); }); button.name = "hud-point-" + key; button.AddToClassList("lv-hud-spot");
                var count = worn?.Invoke(key) ?? 0; button.tooltip = name + (count == 0 ? "" : count == 1 ? " (já tem 1 HUD)" : " (já tem " + count + " HUDs)");
                if (count > 0) { var badge = UiKit.Text(count.ToString(), "lv-hud-spot-count"); badge.pickingMode = PickingMode.Ignore; button.Add(badge); }
                var left = x * (ScreenWidth - ButtonWidth); var topPx = y * (ScreenHeight - ButtonHeight);
                if (key == "hud_center") left -= (ButtonWidth + Gap) / 2f; else if (key == "hud_center2") left += (ButtonWidth + Gap) / 2f;   // the two centres side by side
                button.style.position = Position.Absolute; button.style.left = left; button.style.top = topPx; button.style.width = ButtonWidth; button.style.height = ButtonHeight;
                screen.Add(button);
            }
            window.Body.Add(UiKit.Row(UiKit.Spacer(), UiKit.Button("Cancelar", window.Close, "lv-btn-flat")));
            window.Open(); return window;
        }
    }
}
