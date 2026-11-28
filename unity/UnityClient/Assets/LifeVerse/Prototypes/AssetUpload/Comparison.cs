using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.Prototypes.AssetUpload
{
    /// <summary>
    /// One state side by side: on the left the original window rebuilt from the coordinates of its files (plain grey boxes and the original English words — it is NOT a capture of
    /// the viewer), on the right the capture of the prototype; the same numbers mark the same components, and the list says where each is and why anything differs.
    /// </summary>
    public static class Comparison
    {
        private static readonly Color Back = new Color(.11f, .11f, .12f), Frame = new Color(.27f, .27f, .28f), Bar = new Color(.19f, .19f, .2f), Slot = new Color(.16f, .16f, .17f), Edge = new Color(.52f, .52f, .54f), Ink = new Color(.9f, .9f, .9f), Faint = new Color(.66f, .66f, .68f), Marker = new Color(.12f, .37f, .82f);

        private static VisualElement Box(float x, float y, float w, float h, Color? back, Color? border = null, float radius = 2f)
        {
            var box = new VisualElement(); Controls.Absolute(box, x, y, w, h); if (back.HasValue) box.style.backgroundColor = back.Value;
            if (border.HasValue) { box.style.borderLeftWidth = box.style.borderRightWidth = box.style.borderTopWidth = box.style.borderBottomWidth = 1; box.style.borderLeftColor = box.style.borderRightColor = box.style.borderTopColor = box.style.borderBottomColor = border.Value; }
            box.style.borderTopLeftRadius = box.style.borderTopRightRadius = box.style.borderBottomLeftRadius = box.style.borderBottomRightRadius = radius; box.style.overflow = Overflow.Hidden; return box;
        }

        private static Label Write(VisualElement into, string text, float x, float y, float w, float h, int size, Color colour, bool wrap = false, bool bold = false)
        {
            var label = new Label(text); Controls.Absolute(label, x, y, w, h); label.style.fontSize = size; label.style.color = colour; label.style.whiteSpace = wrap ? WhiteSpace.Normal : WhiteSpace.NoWrap; label.style.overflow = Overflow.Hidden;
            label.style.marginLeft = label.style.marginTop = label.style.marginRight = label.style.marginBottom = 0; label.style.paddingLeft = label.style.paddingTop = label.style.paddingRight = label.style.paddingBottom = 0; if (bold) label.AddToClassList("lv-bold"); into.Add(label); return label;
        }

        private static void Mark(VisualElement stage, int number, float x, float y) { var marker = new Label(number.ToString()); marker.AddToClassList("bp-marker"); marker.style.left = x; marker.style.top = y; stage.Add(marker); }

        /// <param name="capture">The window of the prototype cut out of its photo; its size is <paramref name="shown"/> in panel units.</param>
        public static VisualElement Build(Dictionary<string, MapWindow> maps, Scenario s, Texture2D capture, Vector2 shown, float offset)
        {
            var stage = new VisualElement(); Controls.Absolute(stage, 0, 0, 1920, 1080); stage.style.backgroundColor = Back;
            Write(stage, $"{s.Number:00} · {s.Title}", 20, 12, 1600, 32, 24, Ink, false, true);
            var map = s.Window == null ? null : maps[s.Window];
            if (map == null)
            {
                // nothing of the kind in the original (or, for the menu, only a list of entries)
                var fit = Mathf.Min(1f, 1150f / shown.x, 940f / shown.y);
                Write(stage, s.Extension == "menu" ? "Original: menu Build › Upload (lido de menu_viewer.xml; não é captura)" : "Não existe no Second Life", 20, 56, 620, 22, 15, Faint);
                var left = Box(20, 92, 600, 560, Frame, Edge, 4f); stage.Add(left);
                if (s.Extension == "menu")
                {
                    var rows = new[] { ("Image...", "Ctrl+U"), ("Sound (L$[COST])...", ""), ("Animation (L$[COST])...", ""), ("Model...", "Ctrl+Alt+U"), ("Material...", ""), ("Bulk...", "") };
                    Write(left, "Build  ›  Upload", 16, 12, 560, 26, 17, Ink, false, true);
                    for (var i = 0; i < rows.Length; i++) { left.Add(Box(14, 52 + i * 38, 440, 32, Slot, Edge, 3f)); Write(left, rows[i].Item1, 24, 58 + i * 38, 300, 22, 14, Ink); Write(left, rows[i].Item2, 340, 58 + i * 38, 110, 22, 14, Faint); Mark(stage, i + 1, 24 + 454, 92 + 56 + i * 38); }
                    Write(left, "O \"+\" do inventário tem o mesmo submenu (menu_inventory_add.xml).", 16, 300, 560, 40, 13, Faint, true);
                }
                else Write(left, s.Extension == "queue" ? "O envio em lote original é só a confirmação do preço (estado 19): não há lista de arquivos, progresso nem repetição." : s.Extension == "progress" ? "O original mostra uma caixa com a mensagem \"Uploading…\" e, no fim, avisos. As dezesseis etapas são as pedidas na especificação." : s.Extension == "done" ? "No original o item aparece no inventário e, quando é o caso, um aviso do preço cobrado." : "No original o erro chega como um aviso com a mensagem do servidor.", 20, 24, 560, 200, 16, Ink, true);
                var picture = Box(660, 92, shown.x * fit, shown.y * fit, null); picture.style.backgroundImage = new StyleBackground(capture); stage.Add(picture);
                Write(stage, "Captura do protótipo na Unity", 660, 56, 500, 22, 15, Faint);
                if (s.Extension == "menu")
                {
                    var notes = new[] { "As seis entradas do original, na mesma ordem, mais \"Textura\" como extensão.", "Atalhos iguais: Ctrl+U e Ctrl+Alt+U.", "No LifeVerse não há barra de menus: a proposta é um menu \"Construir\" e o botão \"+\" do inventário. Precisa da sua aprovação.", "Preços de exemplo." };
                    for (var i = 0; i < notes.Length; i++) Write(stage, "•  " + notes[i], 20, 680 + i * 52, 600, 48, 15, Ink, true);
                }
                else Write(stage, "Tudo nesta tela é extensão do LifeVerse e depende da sua aprovação. Valores de exemplo.", 20, 680, 600, 60, 15, Ink, true);
                return stage;
            }

            var tall = Controls.Height(map, s, map.Key == "material" ? map.ContentHeight : float.MaxValue);
            // a wide window takes the whole width, side by side, with the list under the two; a narrow one leaves room for the list at the right
            var wide = map.Size.x > 800f;
            var scale = wide ? Mathf.Min(1f, 920f / Mathf.Max(map.Size.x, shown.x), 610f / Mathf.Max(map.ContentHeight, shown.y)) : Mathf.Min(1f, 930f / Mathf.Max(map.ContentHeight, shown.y), 620f / map.Size.x, 620f / shown.x);
            var leftX = 24f; var rightX = leftX + (wide ? Mathf.Max(map.Size.x, shown.x) : map.Size.x) * scale + 30f;
            Write(stage, map.Size.x * scale > 340f ? "Original (reconstrução pelos XML, não é captura)" : "Pelos XML, não é captura", leftX, 56, map.Size.x * scale + 20, 20, 13, Faint);
            Write(stage, "Captura do protótipo LifeVerse na Unity", rightX, 56, 500, 20, 13, Faint);
            var original = Rebuilt(map, s); original.style.transformOrigin = new TransformOrigin(0, 0); original.style.scale = new Scale(new Vector3(scale, scale, 1f)); original.style.left = leftX; original.style.top = 92; stage.Add(original);
            var shot = Box(rightX, 92, shown.x * scale, shown.y * scale, null); shot.style.backgroundImage = new StyleBackground(capture); stage.Add(shot);

            var listTop = wide ? 92f + Mathf.Max(map.ContentHeight, shown.y) * scale + 22f : 92f;
            var listX = wide ? 24f : rightX + Mathf.Max(shown.x, map.Size.x) * scale + 30f; var width = wide ? 604f : 1920f - listX - 20f; var y = listTop; var number = 0;
            var height = shown.y; var missing = Mathf.Max(0f, map.ContentHeight + Controls.ExtraHeight(s) - height);
            foreach (var (name, note) in s.Compare)
            {
                var w = map.Find(name); if (w == null) continue; number++;
                var r = Controls.Place(w, map, missing);
                Mark(stage, number, leftX + w.Lv.x * scale - 20f, 92 + w.Lv.y * scale - 8f);
                var visible = r.y < height - 4f;   // a scrolled part of the capture has no place to mark
                if (visible) Mark(stage, number, rightX + (offset + r.x) * scale - 20f, 92 + r.y * scale - 8f);
                var o = w.Original; var grown = Mathf.Abs(r.height - w.Lv.height) >= 2f ? $" Altura {w.Lv.height:0} → {r.height:0} px." : "";
                var moved = Vector2.Distance(r.position, w.Lv.position) >= 2f && grown.Length == 0 ? $" Posição pelo mapa: x {w.Lv.x:0}, y {w.Lv.y:0}." : "";
                var lines = Mathf.Max(1, Mathf.CeilToInt(((wide ? 150f : 110f) + note.Length) * 6.4f / (width - 22f)));
                if (wide && y + 21f + lines * 18f > 1010f) { listX += width + 22f; y = listTop; }   // three columns under the windows
                Write(stage, $"{number}.  «{name}»", listX, y, width, 20, 15, Ink, false, true); y += 21f;
                var detail = $"original x {o.x:0}, y {o.y:0}, {o.width:0} × {o.height:0} → LifeVerse x {r.x:0}, y {r.y:0}, {r.width:0} × {r.height:0}." + grown + moved + (note.Length > 0 ? " " + char.ToUpper(note[0]) + note.Substring(1) + "." : "");
                lines = Mathf.Max(1, Mathf.CeilToInt(detail.Length * 6.4f / (width - 22f)));
                Write(stage, detail, listX + 22, y, width - 22, lines * 18 + 2, 13, Faint, true); y += lines * 18f + 12f;
            }
            Write(stage, $"Escala {Map.Scale:0.00} sobre a janela original ({map.OriginalSize.x:0} × {map.OriginalSize.y:0}). Em todos: cores, letras, cantos e ícones do LifeVerse; textos em português. Os números azuis marcam o mesmo componente nos dois lados. Valores de exemplo." + (scale < .999f ? $" As duas janelas aparecem a {scale * 100f:0}%." : ""), wide ? 24f : listX, wide ? 1030f : Mathf.Min(1010f, Mathf.Max(y + 16f, 930f)), wide ? 1870f : width, wide ? 40f : 66f, 13, Faint, true);
            return stage;
        }

        private static VisualElement Rebuilt(MapWindow map, Scenario s)
        {
            var full = map.ContentHeight; var frame = Box(0, 0, map.Size.x, full, Frame, Edge, 4f);
            if (map.Key != "bulk") { var bar = Box(0, 0, map.Size.x, Controls.TitleHeight, Bar); Write(bar, map.Title.Length > 0 && !map.Title.StartsWith("[", StringComparison.Ordinal) ? map.Title : map.Key.ToUpperInvariant().Replace('-', ' '), 12, 9, map.Size.x - 24, 20, 13, Ink); frame.Add(bar); }
            foreach (var w in map.Widgets)
            {
                if (!Controls.Visible(w, s) || w.Type == "panel" && w.Name != "preview_panel" || w.Type == "icon" || w.Type == "layout_stack" || w.Type == "layout_panel" || w.Type == "last_tab" || w.Type == "scroll_container") continue;
                var r = w.Lv; var words = (w.Label ?? "").Replace("[AMOUNT]", "10").Replace("[COUNT]", "6").Replace("[COST]", "90").Replace("[FEE]", s.Number == 9 ? "14" : "TBD").Replace("[X] X [Y] X [Z]", "X × Y × Z");
                if (r.xMax > map.Size.x - 2f) r.width = map.Size.x - 2f - r.x;
                // the words the code of the viewer writes into the columns of the weights
                if (w.Name == "price_breakdown_labels") words = "Download:\nPhysics:\nInstances:\nTextures:\nModel:"; else if (w.Name == "price_breakdown") words = "—\n—\n—\n—\n—"; else if (w.Name == "physics_breakdown_labels") words = "Base Hull:\nMesh:\nAnalysed:"; else if (w.Name == "physics_breakdown") words = "—\n—\n—";
                words = words.Replace("[ST]", "—").Replace("[EQ]", "—").Replace("[PH]", "—").Replace("[SIM]", "—").Replace("[TRIANGLES]", "—").Replace("[POINTS]", "—").Replace("[HULLS]", "—").Replace("[CONFLICTS]", "0").Replace("[JOINTS_COUNT]", "0").Replace("[JOINT]", "mPelvis");
                VisualElement e;
                switch (w.Type)
                {
                    case "text": e = Box(r.x, r.y, r.width, Mathf.Max(r.height, 17f), null); var written = Write(e, words, 0, 0, r.width, Mathf.Max(r.height, 17f), 12, Ink, r.height > 30f); if (words.Contains("\n")) written.style.whiteSpace = WhiteSpace.PreWrap; break;
                    case "check_box": e = Box(r.x, r.y, Mathf.Max(r.width, 160f), Mathf.Max(r.height, 17f), null); e.Add(Box(0, 1, 14, 14, s.Checked.Contains(w.Name) ? Edge : Slot, Edge)); Write(e, words, 20, 0, 400, 17, 12, Ink); break;
                    case "button": e = Box(r.x, r.y, r.width, r.height, Bar, Edge, 5f); Write(e, w.Name == "play_btn" ? "▶" : w.Name == "pause_btn" ? "II" : w.Name == "stop_btn" ? "■" : words, 4, (r.height - 16f) / 2f, r.width - 6, 16, 12, Ink); break;
                    case "combo_box": e = Box(r.x, r.y, r.width, r.height, Slot, Edge, 4f); Write(e, Texts.Original(w, s.Values.TryGetValue(w.Name, out var chosen) ? chosen : ""), 5, 4, r.width - 22, 16, 12, Ink); Write(e, "▾", r.width - 16, 4, 14, 16, 12, Ink); break;
                    case "spinner": e = Box(r.x, r.y, r.width, r.height, null); var lw = words.Length > 0 ? r.width * .55f : 0f; if (lw > 0f) Write(e, words, 0, 4, lw, 16, 12, Ink); e.Add(Box(lw, 1, r.width - lw, r.height - 2, Slot, Edge)); break;
                    case "line_editor": case "scroll_list": case "text_editor": case "texture_picker": case "color_swatch": e = Box(r.x, r.y, r.width, r.height, Slot, Edge); break;
                    case "slider": e = Box(r.x, r.y, r.width, Mathf.Max(r.height, 16f), null); e.Add(Box(0, 6, r.width, 4, Slot, Edge)); e.Add(Box(r.width * .3f, 1, 12, 14, Edge, null, 6f)); break;
                    case "drawn": case "panel": e = Box(r.x, r.y, r.width, r.height, Slot, Edge); Write(e, "área desenhada pelo código", 10, 10, r.width - 16, 18, 12, Faint); break;
                    case "view_border": e = Box(r.x, r.y, Mathf.Max(r.width, 1f), Mathf.Max(1f, Mathf.Min(r.height, full - r.y - 2f)), null, Edge); break;
                    default: continue;
                }
                if (s.Off.Contains(w.Name) || !w.EnabledAtLoad && !s.On.Contains(w.Name)) e.style.opacity = .45f;
                frame.Add(e);
            }
            if (map.Key == "model")
            {
                var at = map.Find("import_tab").Lv; var names = new[] { "Level of Detail", "Physics", "Upload options", "Overrides", "Log" };
                for (var i = 0; i < names.Length; i++) { var tab = Box(at.x + 4 + i * 170, at.y + 2, 166, 27, names[i] == s.Tab ? Frame : Slot, Edge, 4f); Write(tab, names[i], 10, 5, 150, 18, 12, Ink); frame.Add(tab); }
            }
            return frame;
        }
    }
}
