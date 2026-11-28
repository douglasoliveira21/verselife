using System;
using System.Collections.Generic;
using UnityEngine;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// Where everything of the upload windows goes, as in the official Second Life viewer (the file is written by unity/tools/sl-build-map/upload_layout.py from
    /// docs/design/asset-upload-coordinate-map.json). Rectangles are reference pixels from the window's top-left corner, for the window at its designed size.
    /// </summary>
    public static class UploadLayout
    {
        /// <summary>The model window: where the tab pages begin and end, where its footer begins and where its right column begins.</summary>
        public const float TabsTop = 160f, FooterTop = 606f, RightColumn = 920f, RightControls = 660f;
        /// <summary>How much the model window can be made shorter than designed: the tab pages scroll and the preview shrinks, the buttons stay.</summary>
        public const float MaxMissing = 296f;
        private static Dictionary<string, BuildSheet> _sheets;

        public static BuildSheet Sheet(string key)
        {
            if (_sheets == null) _sheets = BuildLayout.Parse(Resources.Load<TextAsset>("LifeVerse/UI/UploadLayout")?.text ?? throw new InvalidOperationException("UploadLayout.json não encontrado"));
            return _sheets[key];
        }

        /// <summary>
        /// The rectangle a component of the model window takes when the window is <paramref name="width"/> × <paramref name="height"/>. Heights too small to read grow around the
        /// viewer's visual centre. A wider window gives its width to the preview; a taller one to the preview and the lists; a shorter one takes it from them, and the footer and
        /// the buttons move up with the bottom edge, as the viewer's "follows" rules do.
        /// </summary>
        public static Rect Model(BuildSlot slot, Vector2 designed, float width, float height)
        {
            var r = slot.Area; var name = slot.Name;
            switch (slot.Type)
            {
                case "text": { var h = Mathf.Max(r.height, 19f); if (r.height < 19f) r.y = r.center.y - h / 2f; r.height = h; break; }
                case "check_box": if (r.height < 22f) r.y = r.center.y - 11f; r.height = 22f; break;
                case "spinner": { var h = Mathf.Clamp(r.height, 23f, 29f); r.y = r.center.y - h / 2f; r.height = h; break; }
                case "combo_box": { var h = Mathf.Clamp(r.height, 27f, 30f); r.y = r.center.y - h / 2f; r.height = h; break; }
                case "line_editor": { var h = Mathf.Max(r.height, 26f); r.y = r.center.y - h / 2f; r.height = h; break; }
                case "slider": r.height = Mathf.Max(r.height, 20f); break;
            }
            // the words of the weights share one row: each is given its own slot
            if (name.EndsWith("_weight", StringComparison.Ordinal)) r.width = Mathf.Min(r.width, 186f);
            // in the viewer the counts of a level begin under the end of the browse button: here each keeps to its side
            if (name.StartsWith("lod_browse_", StringComparison.Ordinal)) r.width = Mathf.Min(r.width, 601f - r.x);
            if (name.EndsWith("_triangles", StringComparison.Ordinal) && name != "physics_triangles" || name == "triangles") { r.x += 8f; r.width -= 8f; }
            if (r.xMax > designed.x - 6f) r.width = Mathf.Max(10f, designed.x - 6f - r.x);
            var dh = height - designed.y; var dw = Mathf.Max(0f, width - designed.x); var y = slot.Area.y;
            if (name == "preview_panel") { r.height = Mathf.Max(120f, r.height + dh); r.width += dw; }
            else if (slot.Area.x >= RightColumn) { if (y >= RightControls) r.y += dh; }
            else if (y >= FooterTop) r.y += dh;
            else if (dh > 0f && (name == "log_text" || name == "joints_list" || name == "log_tab_border")) r.height += dh;
            else if (dh > 0f && (name == "conflicts_description" || name == "verbose_logging")) r.y += dh;
            else if (name.EndsWith("tab_border", StringComparison.Ordinal) || name == "border") r.height = Mathf.Min(r.height + Mathf.Max(0f, dh), FooterTop + Mathf.Max(0f, dh) - r.y);
            // two rectangles of the viewer end a few pixels under their window: they end with it here
            if ((slot.Type == "text" || slot.Type == "button") && y >= FooterTop - 10f && r.yMax > height - 4f) { if (slot.Type == "button") r.y = height - 4f - r.height; else r.height = height - 4f - r.y; }
            return r;
        }
    }
}
