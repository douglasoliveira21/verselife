using System;
using System.Collections.Generic;
using System.Linq;
using LifeVerse.Unity.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.Prototypes.AssetUpload
{
    /// <summary>
    /// Draws a window of the map with the LifeVerse look, every component where the map says. Heights too small to read grow around the original's visual centre. When the
    /// screen is shorter than the window, the picture of the preview shrinks (or the part above the buttons scrolls) and the footer moves up with the bottom edge, as the
    /// original's "follows" rules do when a window is resized. Nothing here does anything when pressed: it is a prototype.
    /// </summary>
    public static class Controls
    {
        public const float TitleHeight = 36f;
        private static readonly string[] Tabs = { "Level of Detail", "Physics", "Upload options", "Overrides", "Log" };
        private static readonly string[] TabNames = { "Nível de detalhe", "Física", "Opções de envio", "Substituições", "Registro" };

        /// <summary>How tall the window is on a screen with this much room (panel units).</summary>
        public static float Height(MapWindow map, Scenario s, float room)
        {
            var whole = map.Key == "material" ? map.Size.y : map.ContentHeight + ExtraHeight(s);
            return Mathf.Min(whole, room);
        }

        public static float ExtraHeight(Scenario s) => s.Extension == "sound" ? 176f : 0f;

        /// <summary>How much of the map's height has to be taken out.</summary>
        private static float Missing(MapWindow map, Scenario s, float height) => Mathf.Max(0f, map.ContentHeight + ExtraHeight(s) - height);

        private static bool Squeezable(string key) => key == "model" || key == "animation-bvh" || key == "image" || key == "material";

        private static float FooterTop(string key) => key == "model" ? 606f : key == "animation-bvh" ? 840f : key == "image" ? 590f : key == "material" ? 1150f : float.MaxValue;

        /// <summary>The rectangle a component takes on screen, relative to the window.</summary>
        public static Rect Place(Widget w, MapWindow map, float missing)
        {
            var r = w.Lv;
            switch (w.Type)
            {
                case "text": { var h = Mathf.Max(r.height, 19f); if (r.height < 19f) r.y = r.center.y - h / 2f; r.height = h; break; }
                case "check_box": if (r.height < 22f) r.y = r.center.y - 11f; r.height = 22f; break;
                case "spinner": { var h = Mathf.Clamp(r.height, 23f, 29f); r.y = r.center.y - h / 2f; r.height = h; break; }
                case "combo_box": { var h = Mathf.Clamp(r.height, 27f, 30f); r.y = r.center.y - h / 2f; r.height = h; break; }
                case "line_editor": { var h = Mathf.Max(r.height, 26f); r.y = r.center.y - h / 2f; r.height = h; break; }
                case "slider": r.height = Mathf.Max(r.height, 20f); break;
                case "color_swatch": if (r.height > r.width) r.height = r.width; break;
                case "texture_picker": r.height = Mathf.Min(r.height, r.width - 3f); break;
            }
            // the model window keeps the words of the weights in one row: each is given its own slot
            if (w.Window == "model" && w.Name.EndsWith("_weight", StringComparison.Ordinal)) r.width = Mathf.Min(r.width, 186f);
            if (w.Window == "material" && w.Name.EndsWith("_upload_fee", StringComparison.Ordinal)) r.y += 6f;   // under the picture, which is square here
            // in the original the level counts begin under the end of the browse button: here each keeps to its side
            if (w.Window == "model" && w.Name.StartsWith("lod_browse_", StringComparison.Ordinal)) r.width = Mathf.Min(r.width, 601f - r.x);
            if (w.Window == "model" && w.Name.EndsWith("_triangles", StringComparison.Ordinal) && w.Name != "physics_triangles") { r.x += 8f; r.width -= 8f; }
            if (missing > 0f && Squeezable(w.Window))
            {
                if (w.Name == "preview_panel" || w.Name == "mPreviewRect") r.height = Mathf.Max(120f, r.height - missing);
                else if (w.Window == "model" && w.Lv.x >= 920f) { if (w.Lv.y >= 660f) r.y -= missing; }
                else if (w.Lv.y >= FooterTop(w.Window)) r.y -= missing;
            }
            if (r.xMax > map.Size.x - 6f) r.width = Mathf.Max(10f, map.Size.x - 6f - r.x);
            // two original rectangles end a few pixels under their window: they end with it here
            var bottom = map.ContentHeight - (Squeezable(w.Window) ? missing : 0f) - 4f;
            if ((w.Type == "text" || w.Type == "button") && r.yMax > bottom) { if (w.Type == "button") r.y = bottom - r.height; else r.height = bottom - r.y; }
            return r;
        }

        public static Rect PreviewRect(MapWindow map, Scenario s, float height)
        {
            var w = map.Find("preview_panel") ?? map.Find("mPreviewRect"); return w == null ? default : Place(w, map, Missing(map, s, height));
        }

        public static bool Visible(Widget w, Scenario s)
        {
            if (w.Tab != "(janela)" && w.Window == "model" && w.Tab != s.Tab) return false;
            // the official build of the viewer shows the Havok analysis and the third step; the other panel is for builds without that library
            if (w.Id.Contains("physics analysis vhacd")) return false;
            if (w.Name == "Retain%" || w.Name == "Retain%_label") return false;
            // "close holes" is a setting of the other decomposition library: its place is empty in this one
            if (w.Name == "Close Holes (Slow)") return false;
            if (s.Hide.Contains(w.Name)) return false;
            if (w.Name.EndsWith("_cancel", StringComparison.Ordinal) && w.Name != "cancel") return s.Show.Contains(w.Name);
            return w.VisibleAtLoad || s.Show.Contains(w.Name);
        }

        public static VisualElement Box(string kind) { var box = new VisualElement(); if (!string.IsNullOrEmpty(kind)) box.AddToClassList(kind); return box; }
        public static Label Line(string text, params string[] classes) { var label = new Label(text) { pickingMode = PickingMode.Ignore }; label.AddToClassList("bp-text"); foreach (var c in classes) label.AddToClassList(c); return label; }

        public static VisualElement Absolute(VisualElement e, float x, float y, float width, float height) { e.style.position = Position.Absolute; e.style.left = x; e.style.top = y; e.style.width = width; e.style.height = height; return e; }

        // ---- the window frame ----------------------------------------------------------------------------------------------------------

        public static VisualElement Frame(string name, string heading, string icon, float width, float height, bool extension, out VisualElement body)
        {
            var frame = new VisualElement { name = name }; frame.AddToClassList("lv-window"); frame.AddToClassList("lv-window-front"); frame.style.width = width; frame.style.height = height;
            var shadow = new VisualElement(); shadow.AddToClassList("lv-window-shadow"); frame.Add(shadow);
            var bar = new VisualElement(); bar.AddToClassList("lv-window-title"); bar.style.position = Position.Absolute; bar.style.left = 0; bar.style.right = 0; bar.style.top = 0; bar.style.height = TitleHeight;
            var mark = new Icon(icon, 17); mark.style.marginRight = 8; mark.style.alignSelf = Align.Center; mark.style.flexShrink = 0; bar.Add(mark);
            var title = new Label(heading); title.AddToClassList("lv-title-text"); bar.Add(title);
            if (extension) bar.Add(Tag("Extensão"));
            foreach (var glyph in new[] { "minus", "close" }) { var button = new Button(); button.AddToClassList("lv-btn"); button.AddToClassList(glyph == "close" ? "lv-close" : "lv-window-button"); button.Add(new Icon(glyph, 13)); bar.Add(button); }
            frame.Add(bar);
            // the coordinates are measured from the outer corner: the 1 px border of the frame is taken back
            body = new VisualElement { name = "body" }; Absolute(body, -1, -1, width, height); frame.Add(body);
            return frame;
        }

        public static VisualElement Tag(string text) { var tag = Line(text, "au-tag"); tag.tooltip = "Não existe no Second Life: é do LifeVerse e depende da sua aprovação"; return tag; }

        public static VisualElement Window(MapWindow map, Scenario s, float height, Render render)
        {
            var icon = map.Key == "model" ? "download" : map.Key == "image" ? "image" : map.Key == "sound" ? "volume" : map.Key == "material" ? "texture" : map.Key == "bulk" ? "layers" : "run";
            var frame = Frame("window-" + map.Key, s.Heading, icon, map.Size.x, height, false, out var body);
            if (map.Key == "bulk") frame.Q(className: "lv-window-title").RemoveFromHierarchy();   // the original is a box without a title bar
            var missing = Missing(map, s, height);

            // what scrolls when the window is too short: the tab of the model window and the channels of the material
            VisualElement scrolled = null; var from = 0f; var to = 0f; var cut = map.Key == "model" || map.Key == "material" ? missing : 0f;
            if (map.Key == "material") { from = TitleHeight; to = FooterTop("material"); }
            if (map.Key == "model") { from = 160f; to = 606f; }
            if (cut > 0f)
            {
                var scroll = new ScrollView(ScrollViewMode.Vertical) { name = "middle-scroll" }; scroll.AddToClassList("bp-scroll"); scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden; scroll.verticalScrollerVisibility = ScrollerVisibility.AlwaysVisible;
                Absolute(scroll, 0, from, map.Key == "model" ? 926f : map.Size.x, to - from - cut); scrolled = new VisualElement(); scrolled.style.height = to - from; scrolled.style.flexShrink = 0; scroll.Add(scrolled); body.Add(scroll);
            }

            foreach (var w in map.Widgets)
            {
                if (!Visible(w, s)) continue;
                var element = Build(w, s, map, missing, render); if (element == null) continue;
                var inside = scrolled != null && w.Lv.y >= from - 1f && w.Lv.y < to && (map.Key != "model" || w.Lv.x < 920f);
                if (inside) { element.style.top = element.style.top.value.value - from; scrolled.Add(element); } else body.Add(element);
            }
            if (map.Key == "model") TabBar(map, s, body);
            if (s.Extension == "sound") Extensions.SoundStrip(body, map, height);
            return frame;
        }

        private static void TabBar(MapWindow map, Scenario s, VisualElement body)
        {
            var at = map.Find("import_tab").Lv; var bar = Box("bp-row"); Absolute(bar, at.x + 4, at.y, at.width - 8, 30); bar.name = "tabs";
            for (var i = 0; i < Tabs.Length; i++)
            {
                var tab = new Button { text = TabNames[i] }; tab.AddToClassList("lv-btn"); tab.AddToClassList("bp-tab"); tab.style.width = 168; tab.style.height = 29; tab.style.marginRight = 3; if (Tabs[i] == s.Tab) tab.AddToClassList("lv-btn-selected"); bar.Add(tab);
            }
            var line = Box("bp-tab-line"); Absolute(line, at.x + 4, at.y + 29, at.width - 8, 2); body.Add(line); body.Add(bar);
        }

        // ---- the components ------------------------------------------------------------------------------------------------------------

        private static VisualElement Build(Widget w, Scenario s, MapWindow map, float missing, Render render)
        {
            var rect = Place(w, map, missing); var text = Texts.Of(w) ?? ""; var value = s.Values.TryGetValue(w.Name, out var v) ? v : null; VisualElement element; var control = true;
            switch (w.Type)
            {
                case "panel": if (w.Name != "preview_panel") return null; element = Preview(render, rect); break;
                case "drawn": element = Preview(render, rect); break;
                case "view_border":
                    control = false;
                    if (rect.height < 3f) { rect.height = 1f; element = Box("bp-line"); } else { element = Box("au-frame"); if (map.Key == "model" && w.Name.EndsWith("tab_border", StringComparison.Ordinal)) rect.height = Mathf.Min(rect.height, 606f - rect.y); }
                    if (w.Name == "price_breakdown_border") { rect.height = 1f; }
                    break;
                case "text":
                    var words = value ?? text; if (words.Length == 0) return null;
                    var label = Line(words); if (words.Contains("\n") || rect.height > 38f) label.AddToClassList("au-lines");
                    if (w.Name.EndsWith("step_name", StringComparison.Ordinal) || w.Name == "method_label" || w.Name == "second_step_label") label.AddToClassList("bp-title");
                    if (w.Name == "info_text" || w.Name == "unsaved_changes" || w.Name.EndsWith("_upload_fee", StringComparison.Ordinal)) label.AddToClassList("bp-soft");
                    if (w.Name == "info_text" || w.Name == "textures_2k_warning") label.AddToClassList("bp-text-wrap");
                    if (w.Name == "new_folder_textbox") label.AddToClassList("au-link");
                    if (w.Name == "upload_cost" || w.Name == "upload_fee" || w.Name == "total_upload_fee") label.AddToClassList("bp-title");
                    element = label; break;
                case "line_editor": element = Field(value ?? ""); break;
                case "button":
                    if (w.Name == "play_btn" || w.Name == "pause_btn" || w.Name == "stop_btn") { element = Transport(w.Name); break; }
                    var button = new Button { text = value ?? text }; button.AddToClassList("lv-btn"); button.AddToClassList("bp-btn");
                    if (w.Name == "ok_btn" || w.Name == "calculate_btn" || w.Name == "upload_btn" || w.Name == "save") button.AddToClassList("lv-btn-primary");
                    element = button; break;
                case "check_box": element = Check(text, s.Checked.Contains(w.Name)); break;
                case "spinner": element = Spinner(w, text, value ?? "", rect); break;
                case "combo_box": element = Combo(value ?? Texts.Choice(w)); break;
                case "slider": element = Slider(float.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var at) ? at : .35f, rect, s.Extension == "loop" && w.Name == "playback_slider"); break;
                case "scroll_list": element = List(w, s); break;
                case "text_editor": element = Box("bp-list"); break;
                case "texture_picker": element = Tile(w); break;
                case "color_swatch": element = Box("bp-swatch"); element.style.backgroundColor = w.Name.StartsWith("emissive", StringComparison.Ordinal) ? Color.black : Color.white; break;
                case "icon": if (!w.Name.StartsWith("status_icon_", StringComparison.Ordinal)) return null; element = Box(""); element.Add(new Icon("ok", 18)); element.AddToClassList("au-good"); control = false; break;
                default: return null;
            }
            element.name = w.Id; element.AddToClassList("bp-w"); if (control) element.AddToClassList("bp-control");
            element.style.left = rect.x; element.style.top = rect.y; element.style.height = rect.height;
            if (w.Type == "check_box") element.style.maxWidth = map.Size.x - rect.x - 6f; else element.style.width = rect.width;
            if (control && (s.Off.Contains(w.Name) || !w.EnabledAtLoad && !s.On.Contains(w.Name))) element.AddToClassList("bp-off");
            return element;
        }

        private static VisualElement Field(string value) { var box = Box("bp-field"); var label = Line(value); label.style.flexShrink = 1; label.style.textOverflow = TextOverflow.Ellipsis; box.Add(label); return box; }

        public static VisualElement Check(string text, bool on)
        {
            var row = Box("bp-row"); var box = Box("bp-check-box"); if (on) box.AddToClassList("bp-check-on"); row.Add(box); var label = Line(text); label.style.flexShrink = 1; row.Add(label); return row;
        }

        public static VisualElement Combo(string value) { var box = Box("bp-combo"); box.Add(Line(value)); box.Add(Box("bp-caret")); return box; }

        private static VisualElement Spinner(Widget w, string text, string value, Rect rect)
        {
            var row = Box("bp-row");
            if (text.Length > 0) { var label = Line(text); label.style.flexGrow = 1; label.style.flexShrink = 1; row.Add(label); }
            var arrows = Box("bp-arrows"); foreach (var name in new[] { "caret-up", "caret-down" }) { var arrow = Box("bp-arrow"); arrow.Add(new Icon(name, 9)); arrows.Add(arrow); } row.Add(arrows);
            var field = Box("bp-field"); field.style.alignSelf = Align.Stretch; field.Add(Line(value));
            if (text.Length > 0) { field.style.width = Mathf.Min(74f, rect.width * .45f); field.style.flexShrink = 0; } else { field.style.flexGrow = 1; field.style.flexShrink = 1; }
            row.Add(field); return row;
        }

        private static VisualElement Transport(string name)
        {
            var button = new Button { tooltip = name == "play_btn" ? "Reproduzir" : name == "pause_btn" ? "Pausar" : "Parar" }; button.AddToClassList("lv-btn"); button.AddToClassList("bp-btn"); button.AddToClassList("bp-icon-btn");
            if (name == "play_btn") button.Add(new Icon("play", 15));
            else if (name == "stop_btn") button.Add(Box("au-stop"));
            else { var bars = Box("bp-row"); bars.Add(Box("au-pause")); bars.Add(Box("au-pause")); button.Add(bars); }
            return button;
        }

        public static VisualElement Slider(float at, Rect rect, bool range)
        {
            var box = new VisualElement(); box.style.justifyContent = Justify.Center; box.Add(Box("bp-slider-track"));
            if (range) { var span = Box("au-range"); Absolute(span, rect.width * .2f, rect.height / 2f - 3f, rect.width * .6f, 6f); span.tooltip = "Trecho que se repete (extensão)"; box.Add(span); }
            var knob = Box("bp-slider-knob"); knob.style.left = at * (rect.width - 16f); knob.style.top = (rect.height - 16f) / 2f; box.Add(knob); return box;
        }

        private static VisualElement List(Widget w, Scenario s)
        {
            var list = Box("bp-list"); var rows = w.Name == "joints_list" ? s.Values.TryGetValue("joints_rows", out var j) ? j.Split('|') : new string[0] : w.Name == "pos_overrides_list" ? new[] { "Nenhuma posição trocada" } : new string[0];
            foreach (var (row, i) in rows.Select((r, i) => (r, i))) { var line = Box("bp-list-row"); if (i == 0 && w.Name == "joints_list") line.AddToClassList("bp-list-row-on"); line.Add(Line(row)); list.Add(line); }
            return list;
        }

        private static VisualElement Tile(Widget w)
        {
            var box = Box("bp-tile"); var picture = Box("bp-tile-picture");
            var id = w.Name.StartsWith("base", StringComparison.Ordinal) ? "planks" : w.Name.StartsWith("metallic", StringComparison.Ordinal) ? "noise" : w.Name.StartsWith("normal", StringComparison.Ordinal) ? "stripes" : null;
            if (id != null) picture.style.backgroundImage = new StyleBackground(LifeVerse.Unity.World.BuiltInTextures.Get(id));
            else { picture.style.alignItems = Align.Center; picture.style.justifyContent = Justify.Center; picture.Add(Line("Nenhuma", "bp-soft")); }
            box.Add(picture); return box;
        }

        /// <summary>A rendered preview with what is drawn over it.</summary>
        public static VisualElement Preview(Render render, Rect rect)
        {
            var box = Box("au-preview"); if (render?.Picture == null) return box;
            box.style.backgroundImage = new StyleBackground(render.Picture);
            var inner = new Vector2(rect.width - 4f, rect.height - 4f);
            Vector2 At(Vector2 f) => new Vector2(f.x * inner.x, f.y * inner.y);
            // the lines are drawn in groups: one element cannot hold the mesh of many thousands of them
            for (var start = 0; start < render.Lines.Count; start += 1500)
            {
                var from = start; var overlay = new VisualElement { pickingMode = PickingMode.Ignore }; Absolute(overlay, 0, 0, inner.x, inner.y);
                overlay.generateVisualContent += context =>
                {
                    var p = context.painter2D; p.strokeColor = render.Faces.Count > 0 ? new Color(.95f, .55f, .2f, .95f) : render.Points.Count > 0 ? new Color(.35f, .95f, .85f, .95f) : new Color(.93f, .9f, .8f, .85f); p.lineWidth = render.Points.Count > 0 ? 2f : 1f;
                    p.BeginPath(); for (var i = from; i < Mathf.Min(from + 1500, render.Lines.Count); i++) { p.MoveTo(At(render.Lines[i].A)); p.LineTo(At(render.Lines[i].B)); } p.Stroke();
                };
                box.Add(overlay);
            }
            if (render.Faces.Count > 0 || render.Points.Count > 0)
            {
                var marks = new VisualElement { pickingMode = PickingMode.Ignore }; Absolute(marks, 0, 0, inner.x, inner.y);
                marks.generateVisualContent += context =>
                {
                    var p = context.painter2D; p.fillColor = new Color(.95f, .55f, .2f, .22f);
                    foreach (var face in render.Faces) { p.BeginPath(); p.MoveTo(At(face[0])); for (var i = 1; i < face.Length; i++) p.LineTo(At(face[i])); p.ClosePath(); p.Fill(); }
                    p.fillColor = new Color(1f, .85f, .35f, 1f);
                    foreach (var point in render.Points) { p.BeginPath(); p.Arc(At(point), 2.4f, new Angle(0f), new Angle(360f)); p.Fill(); }
                };
                box.Add(marks);
            }
            return box;
        }
    }
}
