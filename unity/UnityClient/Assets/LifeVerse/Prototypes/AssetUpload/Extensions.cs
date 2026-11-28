using System.Collections.Generic;
using System.Linq;
using LifeVerse.Unity.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.Prototypes.AssetUpload
{
    /// <summary>Real numbers the runner reads from the sample files before drawing.</summary>
    public static class Data
    {
        public static float[] Peaks = System.Array.Empty<float>();
        public static string SoundInfo = "";
        public static readonly List<(string Name, string Detail, Texture2D Picture, Color Colour)> Materials = new List<(string, string, Texture2D, Color)>();
        public static string PictureInfo = "";
    }

    /// <summary>What the upload of the original does not have (or has only as a plain message). Each is tagged "Extensão" and waits for the owner's approval.</summary>
    public static class Extensions
    {
        private static VisualElement Box(string kind) => Controls.Box(kind);
        private static Label Line(string text, params string[] classes) => Controls.Line(text, classes);
        private static T At<T>(VisualElement into, T element, float x, float y, float width, float height) where T : VisualElement { Controls.Absolute(element, x, y, width, height); element.AddToClassList("bp-control"); into.Add(element); return element; }

        private static Button Button(string text, bool primary = false, string icon = null)
        {
            var button = new Button { text = icon == null ? text : "" }; button.AddToClassList("lv-btn"); button.AddToClassList("bp-btn"); if (primary) button.AddToClassList("lv-btn-primary");
            if (icon != null) { button.AddToClassList("bp-icon-btn"); button.tooltip = text; button.Add(new Icon(icon, 15)); }
            return button;
        }

        private static VisualElement Bar(float done, string kind = "au-fill") { var track = Box("au-track"); var fill = Box(kind); fill.style.width = Length.Percent(done * 100f); fill.style.height = Length.Percent(100f); track.Add(fill); return track; }

        // ---- the camera of the model preview ---------------------------------------------------------------------------------------------

        public static void CameraTools(VisualElement window, Rect preview)
        {
            var strip = Box("au-strip"); Controls.Absolute(strip, preview.xMax - 238f, preview.y + 6f, 232f, 34f); strip.name = "camera-tools"; window.Q("body").Add(strip);
            foreach (var (tip, icon) in new[] { ("Restaurar câmera", "reset"), ("Centralizar", "focus"), ("Iluminação", "sun"), ("Grade", "grid"), ("Eixos", "move-all") }) { var b = Button(tip, false, icon); b.style.width = 28; b.style.height = 26; b.style.marginRight = 3; strip.Add(b); }
            strip.Add(Controls.Tag("Extensão"));
        }

        // ---- panels beside a window ----------------------------------------------------------------------------------------------------

        public static VisualElement Materials(float height)
        {
            var frame = Controls.Frame("window-materials", "Materiais", "texture", 262f, height, true, out var body);
            var y = Controls.TitleHeight + 10f;
            foreach (var (name, detail, picture, colour) in Data.Materials)
            {
                var swatch = Box("bp-swatch"); swatch.style.backgroundColor = colour; if (picture != null) swatch.style.backgroundImage = new StyleBackground(picture); At(body, swatch, 12, y, 54, 54);
                At(body, Line(name, "bp-title"), 76, y, 172, 20);
                var words = Line(detail, "bp-soft", "au-lines"); At(body, words, 76, y + 20, 176, 38);
                At(body, Button("Trocar textura…"), 76, y + 62, 172, 27);
                y += 108f;
            }
            At(body, Button("Material do inventário…"), 12, y + 4, 238, 29);
            At(body, Line("Dados da malha de exemplo.", "bp-soft"), 12, height - 30, 238, 20);
            return frame;
        }

        public static VisualElement Channels(float height)
        {
            var frame = Controls.Frame("window-channels", "Canais", "eye", 262f, height, true, out var body);
            At(body, Line("Mostrar", "bp-title"), 12, 48, 230, 20);
            var places = new[] { ("RGBA", 12f, 74f, 114f), ("RGB", 132f, 74f, 114f), ("R", 12f, 106f, 54f), ("G", 72f, 106f, 54f), ("B", 132f, 106f, 54f), ("Alfa", 192f, 106f, 54f) };
            foreach (var (name, x, y, w) in places) { var b = Button(name); if (name == "RGBA") b.AddToClassList("lv-btn-selected"); At(body, b, x, y, w, 27); }
            At(body, Controls.Check("Imagem processada", false), 12, 144, 230, 22);
            At(body, Controls.Check("Fundo quadriculado", true), 12, 170, 230, 22);
            At(body, Line("Zoom", "bp-soft"), 12, 200, 60, 20); At(body, Controls.Slider(.4f, new Rect(0, 0, 170, 20), false), 72, 200, 170, 20);
            At(body, Line("Dados", "bp-title"), 12, 236, 230, 20);
            At(body, Line(Data.PictureInfo, "au-lines"), 12, 260, 240, 150);
            return frame;
        }

        public static VisualElement Shapes(float height)
        {
            var frame = Controls.Frame("window-shapes", "Formas", "cube", 240f, height, true, out var body); var y = 48f;
            foreach (var (name, on) in new[] { ("Plano", false), ("Cubo", true), ("Esfera", false), ("Cilindro", false) }) { var b = Button(name); if (on) b.AddToClassList("lv-btn-selected"); At(body, b, 12, y, 216, 31); y += 38f; }
            At(body, Line("Arraste para girar.", "bp-soft"), 12, y + 6, 216, 20);
            return frame;
        }

        public static VisualElement Material3D(Render render, float height)
        {
            var frame = Controls.Frame("window-material3d", "Prévia do material", "eye", 384f, Mathf.Min(560f, height), true, out var body);
            At(body, Controls.Preview(render, new Rect(0, 0, 360, 340)), 12, 46, 360, 340);
            var x = 12f; foreach (var (name, on) in new[] { ("Esfera", true), ("Cubo", false), ("Plano", false), ("Cilindro", false) }) { var b = Button(name); if (on) b.AddToClassList("lv-btn-selected"); At(body, b, x, 396, 86, 29); x += 91f; }
            At(body, Line("Luz", "bp-soft"), 12, 438, 60, 27); At(body, Controls.Combo("Estúdio"), 72, 437, 300, 29);
            At(body, Line("Arraste para girar · a roda aproxima", "bp-soft"), 12, 478, 360, 20);
            return frame;
        }

        /// <summary>Playing the file before sending it, under the original's sound window.</summary>
        public static void SoundStrip(VisualElement body, MapWindow map, float height)
        {
            var top = map.ContentHeight - 4f; var width = map.Size.x;
            At(body, Box("bp-line"), 12, top, width - 24, 1);
            var head = Line("Ouvir antes de enviar", "bp-title"); At(body, head, 14, top + 8, 200, 22); var tag = Controls.Tag("Extensão"); At(body, tag, width - 100, top + 8, 86, 22);
            var wave = new VisualElement(); wave.AddToClassList("au-wave"); wave.generateVisualContent += context =>
            {
                var p = context.painter2D; var area = wave.contentRect; var peaks = Data.Peaks; if (peaks.Length == 0) return;
                p.lineWidth = Mathf.Max(1f, area.width / peaks.Length * .6f);
                for (var i = 0; i < peaks.Length; i++) { var x = (i + .5f) * area.width / peaks.Length; var h = Mathf.Max(1f, peaks[i] * area.height * .46f); p.strokeColor = i < peaks.Length * .3f ? new Color(.08f, .42f, .39f) : new Color(.55f, .5f, .43f); p.BeginPath(); p.MoveTo(new Vector2(x, area.height / 2f - h)); p.LineTo(new Vector2(x, area.height / 2f + h)); p.Stroke(); }
            };
            At(body, wave, 14, top + 36, width - 28, 56);
            var play = Button("Reproduzir", true, "play"); At(body, play, 14, top + 100, 36, 30);
            var stop = Button("Parar"); stop.text = ""; stop.AddToClassList("bp-icon-btn"); stop.Add(Box("au-stop")); At(body, stop, 54, top + 100, 36, 30);
            At(body, Button("Reiniciar", false, "reset"), 94, top + 100, 36, 30);
            At(body, Controls.Check("Repetir", false), 142, top + 104, 90, 22);
            At(body, Line("Volume", "bp-soft"), 238, top + 105, 60, 20); At(body, Controls.Slider(.7f, new Rect(0, 0, width - 316, 20), false), 300, top + 105, width - 316, 20);
            At(body, Line(Data.SoundInfo, "bp-soft"), 14, top + 138, width - 28, 20);
        }

        // ---- the menu ------------------------------------------------------------------------------------------------------------------

        private static VisualElement Menu(string heading, float width, params (string Icon, string Text, string Detail, string Kind)[] rows)
        {
            var menu = Box("au-menu"); menu.style.width = width;
            if (heading != null) { var head = Line(heading, "bp-title"); head.style.height = 28; head.style.marginLeft = 8; menu.Add(head); }
            foreach (var (icon, text, detail, kind) in rows)
            {
                var row = Box("au-menu-row"); if (kind == "on") row.AddToClassList("au-menu-row-on"); row.AddToClassList("bp-control"); row.name = text;
                var mark = new Icon(icon, 16); mark.style.marginRight = 9; mark.style.flexShrink = 0; row.Add(mark); var words = Line(text); words.style.flexGrow = 1; row.Add(words);
                if (kind == "ext") row.Add(Controls.Tag("Extensão"));
                if (detail.Length > 0) { var small = Line(detail, "bp-soft"); small.style.marginLeft = 10; row.Add(small); }
                if (kind == "on" || kind == "sub") { var arrow = new Icon("caret-right", 10); arrow.style.marginLeft = 8; row.Add(arrow); }
                menu.Add(row);
            }
            return menu;
        }

        public static readonly (string Icon, string Text, string Detail, string Kind)[] UploadEntries =
        {
            ("image", "Imagem…", "Ctrl+U · VC$ 10", ""), ("texture", "Textura…", "VC$ 10", "ext"), ("volume", "Som…", "VC$ 10", ""), ("run", "Animação…", "VC$ 10", ""),
            ("cube", "Modelo 3D…", "Ctrl+Alt+U", ""), ("layers", "Material…", "por textura", ""), ("copy-plus", "Em lote…", "", ""),
        };

        public static void Menus(VisualElement stage)
        {
            var build = Menu("Construir", 250, ("hammer", "Abrir a construção", "B", ""), ("download", "Enviar", "", "on"), ("link", "Vincular", "Ctrl+L", ""), ("unlink", "Desvincular", "Ctrl+Shift+L", ""), ("settings", "Opções…", "", ""));
            build.name = "menu-build"; build.style.left = 470; build.style.top = 300; stage.Add(build);
            var upload = Menu(null, 372, UploadEntries); upload.name = "menu-upload"; upload.style.left = 724; upload.style.top = 332; stage.Add(upload);
            var inventory = Controls.Frame("window-inventory-menu", "Inventário  ·  botão +", "bag", 410f, 340f, false, out var body); inventory.style.position = Position.Absolute; inventory.style.left = 1210; inventory.style.top = 250;
            var list = Menu("Enviar para a pasta aberta", 386, UploadEntries); list.style.left = 12; list.style.top = 46; list.AddToClassList("au-menu-flat"); body.Add(list); stage.Add(inventory);
        }

        // ---- the queue, progress, done and error ----------------------------------------------------------------------------------------

        public static VisualElement Queue()
        {
            var frame = Controls.Frame("window-queue", "Fila de envio", "layers", 1180f, 500f, true, out var body);
            var columns = new[] { ("Nome", 14f, 250f), ("Tipo", 270f, 100f), ("Tamanho", 376f, 90f), ("Estado", 472f, 190f), ("Progresso", 668f, 220f), ("Preço", 894f, 90f), ("", 990f, 176f) };
            foreach (var (name, x, w) in columns) if (name.Length > 0) At(body, Line(name, "bp-soft"), x, 44, w, 20);
            At(body, Box("bp-line"), 14, 68, 1152, 1);
            var rows = new[]
            {
                ("banco-do-deck.glb", "Modelo", "6,6 MB", "Enviando", .62f, "VC$ 14", ""), ("azulejos.png", "Imagem", "184 KB", "No inventário", 1f, "VC$ 10", "ok"), ("selo-lifeverse.png", "Imagem", "92 KB", "No inventário", 1f, "VC$ 10", "ok"),
                ("teclado.wav", "Som", "1,2 MB", "Na fila", 0f, "VC$ 10", ""), ("acenar.bvh", "Animação", "48 KB", "Na fila", 0f, "VC$ 10", ""), ("ceu-pintado.tga", "Imagem", "48 MB", "Recusado: passa de 20 MB", 0f, "—", "error"),
            };
            var y = 78f;
            foreach (var (file, kind, size, state, done, price, mark) in rows)
            {
                At(body, Controls.Check(file, mark != "error"), 14, y + 6, 250, 22); At(body, Line(kind), 270, y + 6, 100, 22); At(body, Line(size), 376, y + 6, 90, 22);
                var words = Line(state); if (mark == "ok") words.AddToClassList("au-good-text"); if (mark == "error") words.AddToClassList("au-bad-text"); At(body, words, 472, y + 6, 190, 22);
                At(body, Bar(done, mark == "error" ? "au-fill-bad" : "au-fill"), 668, y + 12, 220, 10); At(body, Line(price), 894, y + 6, 90, 22);
                At(body, Button("Renomear", false, "code"), 1046, y + 2, 34, 30); At(body, Button("Tentar de novo", false, "reset"), 1086, y + 2, 34, 30); At(body, Button("Remover", false, "close"), 1126, y + 2, 34, 30);
                y += 44f;
            }
            At(body, Box("bp-line"), 14, y + 8, 1152, 1);
            At(body, Line("Pasta de destino", "bp-soft"), 14, y + 24, 130, 29); At(body, Controls.Combo("Inventário › Envios"), 150, y + 24, 330, 29);
            At(body, Controls.Check("Reduzir texturas a no máximo 1024 px", false), 500, y + 28, 360, 22);
            At(body, Line("A cobrar agora: VC$ 30 · já cobrado: VC$ 20 (não se cobra de novo)", "bp-title"), 14, y + 70, 640, 24);
            At(body, Button("Adicionar arquivos…"), 760, y + 68, 180, 32); At(body, Button("Cancelar fila"), 948, y + 68, 110, 32); At(body, Button("Enviar", true), 1066, y + 68, 100, 32);
            At(body, Line("Valores de exemplo. No Second Life o envio em lote é só a confirmação do preço (estado 19).", "bp-soft"), 14, 468, 900, 20);
            return frame;
        }

        private static readonly string[] Steps = { "Seleção do arquivo", "Inspeção local", "Validação preliminar", "Pré-visualização", "Configuração", "Processamento", "Cotação", "Sua confirmação", "Envio", "Validação no servidor", "Processamento no servidor", "Armazenamento", "Registro dos dados", "Cobrança", "Item no inventário", "Disponível" };

        public static VisualElement Progress()
        {
            var frame = Controls.Frame("window-progress", "Enviando «banco-do-deck»", "download", 640f, 470f, true, out var body);
            for (var i = 0; i < Steps.Length; i++)
            {
                var x = i < 8 ? 18f : 330f; var y = 50f + i % 8 * 32f;
                var dot = Box(i < 8 ? "au-dot-done" : i == 8 ? "au-dot-now" : "au-dot"); if (i < 8) dot.Add(new Icon("ok", 12)); At(body, dot, x, y + 2, 18, 18);
                At(body, Line((i + 1) + ". " + Steps[i], i == 8 ? "bp-title" : i > 8 ? "bp-soft" : "bp-text"), x + 28, y, 270, 22);
            }
            At(body, Line("Envio: 4,1 MB de 6,6 MB · 62 %", "bp-title"), 18, 320, 604, 22); At(body, Bar(.62f), 18, 348, 604, 14);
            At(body, Line("VC$ 14 reservados. Só são cobrados se o servidor aceitar o arquivo.", "bp-soft"), 18, 372, 604, 20);
            At(body, Button("Cancelar o envio"), 466, 414, 156, 32); At(body, Button("Continuar em segundo plano"), 232, 414, 224, 32);
            return frame;
        }

        private static VisualElement Result(string name, string heading, string icon, string kind, string title, string text, string[] lines, (string Text, bool Primary)[] buttons)
        {
            var frame = Controls.Frame(name, heading, icon, 600f, 330f, true, out var body);
            var seal = Box(kind); seal.Add(new Icon(kind == "au-seal" ? "ok" : "alert", 30)); At(body, seal, 24, 58, 58, 58);
            At(body, Line(title, "au-big"), 102, 60, 474, 28); At(body, Line(text, "bp-text", "bp-text-wrap"), 102, 90, 474, 40);
            for (var i = 0; i < lines.Length; i++) At(body, Line(lines[i]), 102, 144 + i * 26, 474, 22);
            var x = 576f; foreach (var (words, primary) in buttons.Reverse()) { var w = 40f + words.Length * 8.4f; x -= w; At(body, Button(words, primary), x, 274, w, 33); x -= 10f; }
            return frame;
        }

        public static VisualElement Done() => Result("window-done", "Envio concluído", "download", "au-seal", "«banco-do-deck» está no inventário", "O modelo já pode ser colocado numa ilha.",
            new[] { "Pasta: Inventário › Modelos", "Cobrado: VC$ 14 (exemplo) · saldo: VC$ 486", "Níveis de detalhe: 4 · cascos: 16" }, new[] { ("Fechar", false), ("Abrir no inventário", false), ("Colocar na ilha", true) });

        public static VisualElement Error() => Result("window-error", "Envio não concluído", "alert", "au-seal-bad", "O servidor recusou o arquivo", "Parou na etapa 10, validação no servidor: uma textura tem 8192 px e o limite configurado é 2048.",
            new[] { "Nada foi cobrado: a reserva de VC$ 14 voltou.", "Os seus ajustes foram mantidos.", "Código do envio: EXEMPLO-0001" }, new[] { ("Fechar", false), ("Voltar aos ajustes", false), ("Tentar de novo", true) });
    }
}
