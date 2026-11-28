using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using LifeVerse.Unity.Audio;
using LifeVerse.Unity.UI;
using LifeVerse.Unity.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Backdrop = LifeVerse.Unity.Prototypes.BuildEditor.Backdrop;

namespace LifeVerse.Unity.Prototypes.AssetUpload
{
    /// <summary>
    /// Photographs the prototype of the upload windows on a real GPU, inside the editor (without -batchmode):
    ///   Unity.exe -projectPath unity/UnityClient -executeMethod LifeVerse.Unity.EditorTools.EditorChecks.Play -lifeverse-editor-run OUT.log -lifeverse-upload-prototypes C:\out
    /// It makes the twenty-two states at 1920×1080, four of them at other resolutions, the side-by-side comparisons and a report of what does not fit. The game itself is not started.
    /// </summary>
    public sealed class Runner : MonoBehaviour
    {
        private static readonly string[] Sheets = { "Assets/LifeVerse/Prototypes/BuildEditor/BuildEditorProto.uss", "Assets/LifeVerse/Prototypes/AssetUpload/AssetUploadProto.uss" };
        private static readonly (int Width, int Height)[] Others = { (1280, 720), (1366, 768), (2560, 1440), (3840, 2160), (2560, 1080), (5120, 1440) };
        private static readonly int[] AtOthers = { 2, 10, 13, 17 };
        private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            var args = Environment.GetCommandLineArgs(); var index = Array.IndexOf(args, "-lifeverse-upload-prototypes"); if (index < 0 || index + 1 >= args.Length) return;
            new GameObject("Upload prototypes").AddComponent<Runner>()._folder = args[index + 1];
        }

        private string _folder; private Dictionary<string, MapWindow> _maps; private readonly StringBuilder _report = new StringBuilder(); private int _problems;
        private readonly Dictionary<string, Render> _renders = new Dictionary<string, Render>();

        private IEnumerator Start()
        {
            string failure = null; var steps = new Stack<IEnumerator>(); steps.Push(Run());
            while (steps.Count > 0)
            {
                object current;
                try { if (!steps.Peek().MoveNext()) { steps.Pop(); continue; } current = steps.Peek().Current; } catch (Exception exception) { failure = exception.ToString(); break; }
                if (current is IEnumerator inner) { steps.Push(inner); continue; }
                yield return current;
            }
            Console.WriteLine(failure == null ? "event=upload_prototypes result=passed problems=" + _problems : "event=upload_prototypes result=failed error=" + failure.Replace('\n', ' '));
            CheckRun.Quit(failure == null ? 0 : 1);
        }

        private void Note(string line) { _report.AppendLine(line); Console.WriteLine("event=upload_prototype_note " + line); }

        private static Vector2 PanelOf(int width, int height) => new Vector2(width, height) / new UserSettings().EffectiveScale(height);

        private static float HeightOf(MapWindow map, Scenario s, Vector2 panel) => Controls.Height(map, s, Mathf.Min(panel.y - 16f, map.Key == "material" ? map.Size.y : float.MaxValue));

        private static string Key(Scenario s, int width, int height) => s.Number + "@" + width + "x" + height;

        private IEnumerator Run()
        {
            Application.targetFrameRate = 30;
            _maps = Map.Load(); Directory.CreateDirectory(_folder);
            Fill();
            yield return SoundData();
            // the previews come first: the studio is alone with its own lights
            var studio = new Studio();
            foreach (var s in Scenario.All) yield return Preview(studio, s, 1920, 1080);
            foreach (var (width, height) in Others) foreach (var number in AtOthers) yield return Preview(studio, Scenario.All[number - 1], width, height);
            Joints(studio.Joints);
            studio.Dispose(); yield return null;

            var backdrop = new Backdrop(); yield return backdrop.Build();
            var backgrounds = new Dictionary<(int, int), Texture2D>();
            foreach (var (width, height) in new[] { (1920, 1080) }.Concat(Others))
                yield return backdrop.Shoot(new Vector3(.4f, 1f, 0f), new Vector3(.4f, 3f, -8.6f), width, height, new UserSettings().EffectiveScale(height), (picture, _) => backgrounds[(width, height)] = picture);

            var crops = new Dictionary<int, (Texture2D Picture, Vector2 Size, float Offset)>();
            foreach (var s in Scenario.All) yield return Shot(s, 1920, 1080, backgrounds[(1920, 1080)], Path.Combine(_folder, $"{s.Number:00}-{s.Id}.jpg"), crops);
            foreach (var (width, height) in Others)
                foreach (var number in AtOthers) { var s = Scenario.All[number - 1]; yield return Shot(s, width, height, backgrounds[(width, height)], Path.Combine(_folder, "resolucoes", $"{s.Number:00}-{s.Id}-{width}x{height}.jpg"), null); }
            foreach (var s in Scenario.All)
                yield return Picture(1920, 1080, 1f, Comparison.Build(_maps, s, crops[s.Number].Picture, crops[s.Number].Size, crops[s.Number].Offset), Path.Combine(_folder, "comparativos", $"{s.Number:00}-{s.Id}.png"), false, null);

            foreach (var map in _maps.Values.Where(m => m.Key != "default-perms" && m.Key != "upload-folders" && m.Key != "animation-anim"))
            {
                var states = Scenario.All.Where(s => s.Window == map.Key).ToList();
                var controls = map.Widgets.Where(w => w.Type != "panel" && w.Type != "view_border" && w.Type != "icon" && !w.Type.StartsWith("layout", StringComparison.Ordinal) && w.Type != "last_tab" && w.Type != "scroll_container").ToList();
                var never = controls.Where(w => !states.Any(s => Controls.Visible(w, s))).Select(w => w.Name).Distinct().ToList();
                Note($"janela {map.Key}: {controls.Count} controles; sem aparecer em nenhum estado: {never.Count}: {string.Join(", ", never)}");
                var unnamed = controls.Where(w => (w.Type == "check_box" || w.Type == "button") && states.Any(s => Controls.Visible(w, s) && !s.Values.ContainsKey(w.Name)) && string.IsNullOrEmpty(Texts.Of(w)) && w.Name != "play_btn" && w.Name != "pause_btn" && w.Name != "stop_btn").Select(w => w.Name).Distinct().ToList();
                if (unnamed.Count > 0) { _problems += unnamed.Count; Note("sem texto em português: " + string.Join(", ", unnamed)); }
            }
            Note("janelas do mapa sem estado nesta fase: default-perms, upload-folders, animation-anim");
            Note("problemas=" + _problems);
            File.WriteAllText(Path.Combine(_folder, "relatorio.txt"), _report.ToString());
        }

        // ---- the sample data ----------------------------------------------------------------------------------------------------------

        private void Fill()
        {
            var levels = new[] { "high", "medium", "low", "lowest" }; var counts = Enumerable.Range(0, 4).Select(i => Studio.Count(Studio.Bench(i))).ToArray();
            var pieces = Studio.Bench(0); var size = Studio.SizeOf(pieces); var round = pieces.Count(p => p.Round); var boxes = pieces.Count - round;
            var tokens = new Dictionary<string, string>
            {
                ["{phys_tris}"] = (boxes * 12 + round * 28).ToString("N0", Portuguese), ["{phys_verts}"] = (boxes * 8 + round * 16).ToString("N0", Portuguese), ["{hulls}"] = pieces.Count.ToString(Portuguese),
                // the height is Z, as in the build tool
                ["{size}"] = $"{size.x.ToString("0.00", Portuguese)} × {size.z.ToString("0.00", Portuguese)} × {size.y.ToString("0.00", Portuguese)} m",
            };
            foreach (var s in Scenario.All)
            {
                foreach (var key in s.Values.Keys.ToList()) foreach (var token in tokens) s.Values[key] = s.Values[key].Replace(token.Key, token.Value);
                if (s.Window != "model" || s.Tab != "Level of Detail") continue;
                for (var i = 0; i < 4; i++)
                {
                    s.Values[levels[i] + "_triangles"] = counts[i].Triangles.ToString("N0", Portuguese); s.Values[levels[i] + "_vertices"] = counts[i].Vertices.ToString("N0", Portuguese); s.Values[levels[i] + "_status"] = "";
                    if (i > 0) s.Values["lod_triangle_limit_" + levels[i]] = counts[i].Triangles.ToString(Portuguese);
                }
            }
            var planks = BuiltInTextures.Get("planks");
            Data.Materials.Clear();
            string Of(Func<Piece, bool> which) { var set = pieces.Where(which).ToList(); return $"{set.Count} peças · {Studio.Count(set).Triangles.ToString("N0", Portuguese)} triângulos"; }
            Data.Materials.Add(("Madeira", Of(p => p.Name.StartsWith("assento", StringComparison.Ordinal) || p.Name.StartsWith("encosto", StringComparison.Ordinal)) + $"\n{planks.width} × {planks.height} px · cor base", planks, new Color(.86f, .66f, .46f)));
            Data.Materials.Add(("Metal", Of(p => p.Round) + "\nsem textura", null, new Color(.36f, .38f, .4f)));
            Data.Materials.Add(("Tecido", Of(p => p.Name == "almofada") + "\nsem textura", null, new Color(.08f, .42f, .39f)));
        }

        private void Joints(List<string> joints)
        {
            foreach (var s in Scenario.All.Where(s => s.Look == Look.BodyRig))
            {
                s.Values["joints_rows"] = string.Join("|", joints.Take(9)); s.Values["conflicts_description"] = s.Values["conflicts_description"].Replace("{joints}", joints.Count.ToString(Portuguese));
                if (joints.Count > 0) s.Values["pos_overrides_descr"] = $"Posições trocadas da junta «{joints[0]}»:";
            }
        }

        private IEnumerator SoundData()
        {
            var path = Path.Combine(Application.streamingAssetsPath, "audio", "keyboard_typing.mp3");
            var decode = AudioDecode.DecodeAsync(File.ReadAllBytes(path), "teclado"); while (!decode.IsCompleted) yield return null;
            var clip = decode.Result; if (clip == null) throw new InvalidOperationException("the sample sound could not be read");
            var samples = new float[clip.samples * clip.channels]; clip.GetData(samples, 0);
            var peaks = new float[140]; var each = Mathf.Max(1, samples.Length / peaks.Length); var loudest = .0001f;
            for (var i = 0; i < peaks.Length; i++) { for (var j = i * each; j < Mathf.Min((i + 1) * each, samples.Length); j++) peaks[i] = Mathf.Max(peaks[i], Mathf.Abs(samples[j])); loudest = Mathf.Max(loudest, peaks[i]); }
            Data.Peaks = peaks.Select(p => p / loudest).ToArray();
            Data.SoundInfo = $"{clip.length.ToString("0.0", Portuguese)} s · {(clip.frequency / 1000f).ToString("0.#", Portuguese)} kHz · {(clip.channels == 1 ? "mono" : "estéreo")} · MP3 · {(new FileInfo(path).Length / 1024f).ToString("N0", Portuguese)} KB";
        }

        /// <summary>A see-through emblem made here: a ring, a leaf and soft edges.</summary>
        private static Texture2D Emblem()
        {
            const int size = 256; var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                {
                    var p = new Vector2(x - size / 2f + .5f, y - size / 2f + .5f); var d = p.magnitude;
                    var ring = Mathf.Clamp01(1.5f - Mathf.Abs(d - 108f) / 10f * 1.5f + .5f) * (Mathf.Abs(d - 108f) < 12f ? 1f : 0f);
                    var q = new Vector2(p.x * .72f + p.y * .72f, -p.x * .72f + p.y * .72f); var leaf = Mathf.Clamp01((1f - (q.x * q.x / (78f * 78f) + q.y * q.y / (34f * 34f))) * 14f);
                    var glow = Mathf.Clamp01(1f - d / 96f) * .45f;
                    var colour = leaf > 0f ? Color.Lerp(new Color(.08f, .42f, .39f), new Color(.35f, .7f, .55f), (q.x + 80f) / 160f) : ring > 0f ? new Color(.71f, .28f, .18f) : new Color(.97f, .8f, .5f);
                    colour.a = Mathf.Max(ring, Mathf.Max(leaf, glow)); texture.SetPixel(x, y, colour);
                }
            texture.Apply(); return texture;
        }

        /// <summary>The picture over the chequered ground the viewer draws behind see-through pictures, centred and square.</summary>
        private static Texture2D OnChequer(Texture2D picture, int width, int height)
        {
            var result = new Texture2D(width, height, TextureFormat.RGB24, false) { wrapMode = TextureWrapMode.Clamp }; var side = Mathf.Min(width, height) - 16; var left = (width - side) / 2; var bottom = (height - side) / 2;
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                {
                    var ground = (x / 12 + y / 12) % 2 == 0 ? new Color(.62f, .62f, .62f) : new Color(.45f, .45f, .45f); var u = (x - left) / (float)side; var v = (y - bottom) / (float)side;
                    if (u >= 0f && u <= 1f && v >= 0f && v <= 1f) { var c = picture.GetPixelBilinear(u, v); ground = Color.Lerp(ground, c, c.a); } else ground = new Color(.1f, .15f, .18f);
                    result.SetPixel(x, y, ground);
                }
            result.Apply(); return result;
        }

        private IEnumerator Preview(Studio studio, Scenario s, int width, int height)
        {
            var scale = new UserSettings().EffectiveScale(height); var panel = PanelOf(width, height); Vector2 area;
            if (s.Extension == "material3d") area = new Vector2(360f, 340f);
            else if (s.Window != null && s.Look != Look.None) { var map = _maps[s.Window]; var rect = Controls.PreviewRect(map, s, HeightOf(map, s, panel)); area = rect.size; }
            else yield break;
            var w = Mathf.Max(64, Mathf.RoundToInt((area.x - 4f) * scale)); var h = Mathf.Max(64, Mathf.RoundToInt((area.y - 4f) * scale)); var render = new Render();
            switch (s.Look)
            {
                case Look.Bench: case Look.BenchEdges: case Look.BenchHulls: case Look.BenchHullsOnly: case Look.BenchTextured: yield return studio.ShootBench(s.Look, w, h, render); break;
                case Look.BodyRig: case Look.BodyIdle: case Look.BodyWalk: yield return studio.ShootBody(s.Look, w, h, render); break;
                case Look.Picture: render.Picture = OnChequer(BuiltInTextures.Get("tiles"), w, h); break;
                case Look.PictureAlpha:
                    var emblem = Emblem(); var bytes = emblem.EncodeToPNG().Length; render.Picture = OnChequer(emblem, w, h);
                    Data.PictureInfo = $"Formato: PNG\nOriginal: {emblem.width} × {emblem.height}\nFinal: {emblem.width} × {emblem.height}\nArquivo: {(bytes / 1024f).ToString("N0", Portuguese)} KB\nTransparência: sim\nEspaço de cor: sRGB\nTipo: cor"; break;
                case Look.Prim: yield return studio.ShootShape(PrimitiveType.Cube, Studio.Surface(Color.white, .3f, 0f, BuiltInTextures.Get("planks")), w, h, render); break;
                default:
                    if (s.Extension == "material3d") yield return studio.ShootShape(PrimitiveType.Sphere, Studio.Surface(new Color(.9f, .72f, .52f), .35f, 0f, BuiltInTextures.Get("planks")), w, h, render);
                    break;
            }
            _renders[Key(s, width, height)] = render;
        }

        // ---- the photos ----------------------------------------------------------------------------------------------------------------

        private IEnumerator Shot(Scenario s, int width, int height, Texture2D background, string path, Dictionary<int, (Texture2D, Vector2, float)> crops)
        {
            var scale = new UserSettings().EffectiveScale(height); var panel = PanelOf(width, height); var render = _renders.TryGetValue(Key(s, width, height), out var r) ? r : null;
            var stage = new VisualElement { name = "stage" }; Controls.Absolute(stage, 0, 0, panel.x, panel.y); stage.style.backgroundImage = new StyleBackground(background);
            void Put(VisualElement window, float x, float y) { window.style.position = Position.Absolute; window.style.left = Mathf.Round(x); window.style.top = Mathf.Round(y); stage.Add(window); }
            VisualElement Centred(VisualElement window) { Put(window, (panel.x - window.style.width.value.value) / 2f, (panel.y - window.style.height.value.value) / 2f); return window; }

            if (s.Window != null)
            {
                var map = _maps[s.Window]; var tall = HeightOf(map, s, panel); var main = Controls.Window(map, s, tall, s.Extension == "material3d" ? null : render);
                if (map.Key == "model") Extensions.CameraTools(main, Controls.PreviewRect(map, s, tall));
                var side = s.Extension == "materials" ? Extensions.Materials(tall) : s.Extension == "channels" ? Extensions.Channels(tall) : s.Extension == "shapes" ? Extensions.Shapes(tall) : s.Extension == "material3d" ? Extensions.Material3D(render, tall) : null;
                var sideWidth = side == null ? 0f : side.style.width.value.value + 12f; var left = (panel.x - map.Size.x - sideWidth) / 2f; var top = Mathf.Max(8f, (panel.y - tall) / 2f);
                var first = s.Extension == "material3d";
                Put(main, first ? left + sideWidth : left, top); if (side != null) Put(side, first ? left : left + map.Size.x + 12f, top);
                if (tall < map.ContentHeight + Controls.ExtraHeight(s) - .5f && !(map.Key == "material" && height >= 1080)) Note($"{Path.GetFileNameWithoutExtension(path)} janela ajustada à altura: {tall:0} de {map.ContentHeight + Controls.ExtraHeight(s):0}");
            }
            else if (s.Extension == "menu") Extensions.Menus(stage);
            else Centred(s.Extension == "queue" ? Extensions.Queue() : s.Extension == "progress" ? Extensions.Progress() : s.Extension == "done" ? Extensions.Done() : Extensions.Error());
            // on the smaller screens the windows reach the corner: the note stays only on the reference photos
            if (crops != null) { var note = new Label("Protótipo para aprovação · valores de exemplo · os controles ainda não funcionam"); note.AddToClassList("bp-note"); note.AddToClassList("lv-small"); note.style.right = 14; note.style.bottom = 10; stage.Add(note); }
            Action<Texture2D, VisualElement> cut = null;
            if (crops != null) cut = (shot, root) =>
            {
                var boxes = stage.Children().Where(c => c.ClassListContains("lv-window") || c.ClassListContains("au-menu")).Select(c => c.worldBound).ToList();
                var xMin = boxes.Min(b => b.xMin); var yMin = boxes.Min(b => b.yMin); var xMax = Mathf.Min(panel.x, boxes.Max(b => b.xMax)); var yMax = Mathf.Min(panel.y, boxes.Max(b => b.yMax));
                var px = Mathf.Max(0, Mathf.FloorToInt(xMin * scale)); var py = Mathf.Max(0, Mathf.FloorToInt(yMin * scale)); var pw = Mathf.Min(width - px, Mathf.CeilToInt((xMax - xMin) * scale)); var ph = Mathf.Min(height - py, Mathf.CeilToInt((yMax - yMin) * scale));
                var piece = new Texture2D(pw, ph, TextureFormat.RGB24, false) { wrapMode = TextureWrapMode.Clamp }; piece.SetPixels(shot.GetPixels(px, height - py - ph, pw, ph)); piece.Apply();
                // where the window of the map begins inside the cut: another panel may stand at its left
                var main = s.Window == null ? null : stage.Q("window-" + _maps[s.Window].Key);
                crops[s.Number] = (piece, new Vector2(pw, ph) / scale, main == null ? 0f : main.worldBound.xMin - xMin);
            };
            yield return Picture(width, height, scale, stage, path, true, cut);
        }

        private IEnumerator Picture(int width, int height, float scale, VisualElement stage, string path, bool check, Action<Texture2D, VisualElement> cut)
        {
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); target.Create();
            var panel = ScriptableObject.CreateInstance<PanelSettings>(); panel.themeStyleSheet = ScriptableObject.CreateInstance<ThemeStyleSheet>(); panel.scaleMode = PanelScaleMode.ConstantPixelSize; panel.scale = scale; panel.targetTexture = target; panel.clearColor = true;
            var host = new GameObject("panel"); var document = host.AddComponent<UIDocument>(); document.panelSettings = panel;
            var root = document.rootVisualElement; root.style.flexGrow = 1; root.AddToClassList("lv-root");
            var theme = Resources.Load<StyleSheet>("LifeVerse/UI/Theme"); if (theme == null) throw new InvalidOperationException("theme missing"); root.styleSheets.Add(theme);
            foreach (var sheet in Sheets) { var own = AssetDatabase.LoadAssetAtPath<StyleSheet>(sheet); if (own == null) throw new InvalidOperationException("stylesheet missing: " + sheet); root.styleSheets.Add(own); }
            root.Add(stage);
            for (var i = 0; i < 20; i++) yield return null;
            if (check) foreach (var problem in Check(stage, new Vector2(width, height) / scale)) { _problems++; Note($"{Path.GetFileNameWithoutExtension(path)} {problem}"); }
            var before = RenderTexture.active; RenderTexture.active = target; var shot = new Texture2D(width, height, TextureFormat.RGB24, false); shot.ReadPixels(new Rect(0, 0, width, height), 0, 0); shot.Apply(); RenderTexture.active = before;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))); File.WriteAllBytes(path, path.EndsWith(".png", StringComparison.Ordinal) ? shot.EncodeToPNG() : shot.EncodeToJPG(90));
            cut?.Invoke(shot, root);
            Console.WriteLine("event=upload_prototype_shot name=" + Path.GetFileName(path));
            Destroy(shot); Destroy(host); Destroy(panel.themeStyleSheet); Destroy(panel); target.Release(); Destroy(target);
            yield return null;
        }

        /// <summary>What does not fit: windows out of the screen, components outside their window or over each other and words that are cut.</summary>
        private static IEnumerable<string> Check(VisualElement stage, Vector2 panel)
        {
            var found = new List<string>();
            var windows = stage.Children().Where(c => c.ClassListContains("lv-window") || c.ClassListContains("au-menu")).ToList();
            for (var i = 0; i < windows.Count; i++)
                for (var j = i + 1; j < windows.Count; j++)
                    if (!windows[i].ClassListContains("au-menu") && !windows[j].ClassListContains("au-menu") && windows[i].worldBound.Overlaps(windows[j].worldBound)) found.Add($"janelas sobrepostas: {windows[i].name} e {windows[j].name}");
            foreach (var window in windows)
            {
                var box = window.worldBound;
                if (box.xMin < -1f || box.yMin < -1f || box.xMax > panel.x + 1f || box.yMax > panel.y + 1f) found.Add($"janela {window.name} sai da tela: {box}");
                var scroll = window.Q<ScrollView>("middle-scroll");
                bool Scrolled(VisualElement e) => scroll != null && scroll.Contains(e);
                var controls = window.Query(className: "bp-control").ToList();
                foreach (var c in controls)
                {
                    var r = c.worldBound; if (r.width < 1f || r.height < 1f) { found.Add("sem tamanho: " + Short(c.name)); continue; }
                    if (r.xMin < box.xMin - 1.5f || r.xMax > box.xMax + 1.5f || !Scrolled(c) && (r.yMin < box.yMin - 1.5f || r.yMax > box.yMax + 1.5f)) found.Add($"fora da janela {window.name}: {Short(c.name)} {r}");
                }
                for (var i = 0; i < controls.Count; i++)
                    for (var j = i + 1; j < controls.Count; j++)
                    {
                        var a = controls[i].worldBound; var b = controls[j].worldBound; var w = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin); var h = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
                        // text boxes of the map are as wide as the original ones, which overlap their neighbours: only the words themselves count
                        if (controls[i] is Label left && !left.ClassListContains("au-lines")) w = Mathf.Min(a.xMin + Measure(left), b.xMax) - Mathf.Max(a.xMin, b.xMin);
                        if (controls[j] is Label right && !right.ClassListContains("au-lines")) w = Mathf.Min(w, Mathf.Min(b.xMin + Measure(right), a.xMax) - Mathf.Max(a.xMin, b.xMin));
                        if (w > 3f && h > 3f && Scrolled(controls[i]) == Scrolled(controls[j]) && !controls[i].Contains(controls[j]) && !controls[j].Contains(controls[i])) found.Add($"sobrepostos em {window.name} ({w:0}×{h:0}): {Short(controls[i].name)}{Words(controls[i])} e {Short(controls[j].name)}{Words(controls[j])}");
                    }
                foreach (var label in window.Query<Label>(className: "bp-text").ToList())
                {
                    if (string.IsNullOrEmpty(label.text) || label.ClassListContains("bp-text-wrap") || label.ClassListContains("au-lines") || label.resolvedStyle.textOverflow == TextOverflow.Ellipsis) continue;
                    var need = Measure(label); var has = label.contentRect.width;
                    if (need > has + 1.5f) found.Add($"texto cortado em {window.name}: «{label.text}» precisa de {need:0}, tem {has:0}");
                }
            }
            return found;
        }

        private static float Measure(Label label) => label.MeasureTextSize(label.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x;
        private static string Words(VisualElement e) { var text = e is Label l ? l.text : e is Button b ? b.text : e.Q<Label>()?.text; return string.IsNullOrEmpty(text) ? "" : $" «{text.Replace('\n', ' ')}»"; }
        private static string Short(string id) { var parts = (id ?? "").Split('/'); return parts[parts.Length - 1]; }
    }
}
