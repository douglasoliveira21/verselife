using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using LifeVerse.Unity.UI;
using LifeVerse.Unity.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Backdrop = LifeVerse.Unity.Prototypes.BuildEditor.Backdrop;

namespace LifeVerse.Unity.Prototypes.ProfileIsland
{
    /// <summary>
    /// Photographs the prototype of the profile, the island picture and the places search on a real GPU, inside the editor (without -batchmode):
    ///   Unity.exe -projectPath unity/UnityClient -executeMethod LifeVerse.Unity.EditorTools.EditorChecks.Play -lifeverse-editor-run OUT.log -lifeverse-profile-prototypes C:\out
    /// Six screens at 1920×1080 (day and night papers), three of them at other resolutions, and a report of what does not fit. The game itself is not started.
    /// </summary>
    public sealed class Runner : MonoBehaviour
    {
        private const string Sheet = "Assets/LifeVerse/Prototypes/ProfileIsland/ProfileIslandProto.uss";
        private static readonly (int Width, int Height)[] Others = { (1280, 720), (1366, 768), (2560, 1440), (3840, 2160), (2560, 1080) };
        private static readonly string[] AtOthers = { "ilha-geral", "busca-lugares", "perfil", "perfil-editar" };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            var args = Environment.GetCommandLineArgs(); var index = Array.IndexOf(args, "-lifeverse-profile-prototypes"); if (index < 0 || index + 1 >= args.Length) return;
            new GameObject("Profile prototypes").AddComponent<Runner>()._folder = args[index + 1];
        }

        private string _folder; private readonly StringBuilder _report = new StringBuilder(); private int _problems;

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
            Console.WriteLine(failure == null ? "event=profile_prototypes result=passed problems=" + _problems : "event=profile_prototypes result=failed error=" + failure.Replace('\n', ' '));
            CheckRun.Quit(failure == null ? 0 : 1);
        }

        private void Note(string line) { _report.AppendLine(line); Console.WriteLine("event=profile_prototype_note " + line); }

        private IEnumerator Run()
        {
            Application.targetFrameRate = 30; Directory.CreateDirectory(_folder);
            var backdrop = new Backdrop(); yield return backdrop.Build();
            var environment = FindAnyObjectByType<IslandEnvironment>();

            // the sample pictures: square renders of the game's own scenery
            var views = new (Vector3 Look, Vector3 From, float Hour)[]
            {
                (new Vector3(0f, 1.2f, 1f), new Vector3(6.5f, 3.2f, -10f), 16.4f), (new Vector3(-12f, 3f, 14f), new Vector3(17f, 5.5f, -17f), 8f),
                (new Vector3(-6f, 1f, 8f), new Vector3(19f, 20f, -25f), 14f), (new Vector3(-3.2f, 1.1f, 1.2f), new Vector3(-3.4f, 1.8f, -5.4f), 10f),
                (new Vector3(.5f, 1.4f, 2f), new Vector3(-9f, 3.2f, -8f), 16.6f), (new Vector3(2.4f, .9f, 1.1f), new Vector3(2.6f, 1.7f, -4.2f), 12f),
            };
            var photos = new Texture2D[views.Length];
            for (var i = 0; i < views.Length; i++)
            {
                var index = i; environment.Hour = views[i].Hour;
                yield return backdrop.Shoot(views[i].Look, views[i].From, 900, 900, 1f, (picture, _) => photos[index] = picture);
                File.WriteAllBytes(Path.Combine(_folder, $"exemplo-foto-{i + 1}.jpg"), photos[i].EncodeToJPG(85));
            }

            environment.Hour = 15.4f;
            var sizes = new[] { (1920, 1080) }.Concat(Others).ToArray(); var backgrounds = new Dictionary<(int, int), Texture2D>();
            foreach (var (width, height) in sizes)
                yield return backdrop.Shoot(new Vector3(.4f, 1f, 0f), new Vector3(.4f, 3f, -8.6f), width, height, new UserSettings().EffectiveScale(height), (picture, _) => backgrounds[(width, height)] = picture);

            var screens = new Screens(photos);
            var number = 0;
            foreach (var (id, _) in Screens.All) yield return Shot(screens, id, 1920, 1080, true, backgrounds[(1920, 1080)], Path.Combine(_folder, $"{++number:00}-{id}.jpg"), true);
            foreach (var id in new[] { "ilha-geral", "busca-lugares", "perfil" }) yield return Shot(screens, id, 1920, 1080, false, backgrounds[(1920, 1080)], Path.Combine(_folder, "dia", $"{id}-dia.jpg"), false);
            foreach (var (width, height) in Others)
                foreach (var id in AtOthers) yield return Shot(screens, id, width, height, true, backgrounds[(width, height)], Path.Combine(_folder, "resolucoes", $"{id}-{width}x{height}.jpg"), false);
            Note("problemas=" + _problems);
            File.WriteAllText(Path.Combine(_folder, "relatorio.txt"), _report.ToString());
        }

        private IEnumerator Shot(Screens screens, string id, int width, int height, bool night, Texture2D background, string path, bool note)
        {
            var scale = new UserSettings().EffectiveScale(height); var panelSize = new Vector2(width, height) / scale;
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); target.Create();
            var panel = ScriptableObject.CreateInstance<PanelSettings>(); panel.themeStyleSheet = ScriptableObject.CreateInstance<ThemeStyleSheet>(); panel.scaleMode = PanelScaleMode.ConstantPixelSize; panel.scale = scale; panel.targetTexture = target; panel.clearColor = true;
            var host = new GameObject("panel"); var document = host.AddComponent<UIDocument>(); document.panelSettings = panel;
            var root = document.rootVisualElement; root.style.flexGrow = 1; root.AddToClassList("lv-root"); if (night) root.AddToClassList("lv-night");
            var theme = Resources.Load<StyleSheet>("LifeVerse/UI/Theme"); var own = AssetDatabase.LoadAssetAtPath<StyleSheet>(Sheet); if (theme == null || own == null) throw new InvalidOperationException("stylesheet missing");
            root.styleSheets.Add(theme); root.styleSheets.Add(own);
            var stage = new VisualElement { name = "stage" }; stage.style.position = Position.Absolute; stage.style.left = 0; stage.style.top = 0; stage.style.width = panelSize.x; stage.style.height = panelSize.y; stage.style.backgroundImage = new StyleBackground(background); root.Add(stage);
            var window = screens.Make(id, panelSize); var w = window.style.width.value.value; var h = window.style.height.value.value;
            window.style.position = Position.Absolute; window.style.left = Mathf.Round((panelSize.x - w) / 2f); window.style.top = Mathf.Round(Mathf.Max(8f, (panelSize.y - h) / 2f)); stage.Add(window);
            if (note && panelSize.y - h > 90f) { var label = UiKit.Text("Protótipo para aprovação · nomes, números e fotos de exemplo · os botões ainda não funcionam", "pi-note-corner", "lv-small"); stage.Add(label); }
            for (var i = 0; i < 20; i++) yield return null;
            foreach (var problem in Check(window, panelSize)) { if (!problem.StartsWith("rola", StringComparison.Ordinal)) _problems++; Note($"{id}@{width}x{height} {problem}"); }
            var before = RenderTexture.active; RenderTexture.active = target; var shot = new Texture2D(width, height, TextureFormat.RGB24, false); shot.ReadPixels(new Rect(0, 0, width, height), 0, 0); shot.Apply(); RenderTexture.active = before;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))); File.WriteAllBytes(path, shot.EncodeToJPG(90));
            Console.WriteLine("event=profile_prototype_shot name=" + Path.GetFileName(path));
            Destroy(shot); Destroy(host); Destroy(panel.themeStyleSheet); Destroy(panel); target.Release(); Destroy(target);
            yield return null;
        }

        /// <summary>What does not fit: the window out of the screen, controls outside it or over each other, words that are cut and lists that need scrolling.</summary>
        private static IEnumerable<string> Check(VisualElement window, Vector2 panel)
        {
            var found = new List<string>(); var box = window.worldBound;
            if (box.xMin < -1f || box.yMin < -1f || box.xMax > panel.x + 1f || box.yMax > panel.y + 1f) found.Add($"janela sai da tela: {box}");
            var scrolls = window.Query<ScrollView>().ToList();
            bool Scrolled(VisualElement e) => scrolls.Any(s => s.contentContainer.Contains(e));
            bool Inside<T>(VisualElement e) where T : VisualElement { for (var p = e.parent; p != null && p != window; p = p.parent) if (p is T) return true; return false; }
            var leaves = window.Query<VisualElement>().ToList().Where(e => (e is Button || e is Label && !Inside<Button>(e) && !Inside<TextField>(e) && !Inside<Toggle>(e) && !Inside<DropdownField>(e) || e is TextField || e is Toggle || e is DropdownField) && e.resolvedStyle.display != DisplayStyle.None).ToList();
            foreach (var e in leaves)
            {
                var r = e.worldBound; if (r.width < 1f || r.height < 1f) { found.Add("sem tamanho: " + Words(e)); continue; }
                if (r.xMin < box.xMin - 1.5f || r.xMax > box.xMax + 1.5f || !Scrolled(e) && (r.yMin < box.yMin - 1.5f || r.yMax > box.yMax + 1.5f)) found.Add($"fora da janela: {Words(e)} {r}");
                for (var p = e.parent; p != null && p != window; p = p.parent) if (p.resolvedStyle.width > 0f && !Scrolled(e) && (r.xMax > p.worldBound.xMax + 2f || r.yMax > p.worldBound.yMax + 2f)) { found.Add($"passa da sua caixa: {Words(e)} {r} em {p.worldBound}"); break; }
            }
            bool Over(VisualElement e) { for (var p = e; p != null && p != window; p = p.parent) if (p.ClassListContains("pi-corner") || p.ClassListContains("pi-caption") || p.ClassListContains("pi-avatar")) return true; return false; }
            for (var i = 0; i < leaves.Count; i++)
                for (var j = i + 1; j < leaves.Count; j++)
                {
                    var a = leaves[i]; var b = leaves[j]; if (a.Contains(b) || b.Contains(a) || Over(a) || Over(b) || Scrolled(a) != Scrolled(b)) continue;
                    var x = Mathf.Min(a.worldBound.xMax, b.worldBound.xMax) - Mathf.Max(a.worldBound.xMin, b.worldBound.xMin); var y = Mathf.Min(a.worldBound.yMax, b.worldBound.yMax) - Mathf.Max(a.worldBound.yMin, b.worldBound.yMin);
                    if (x > 3f && y > 3f) found.Add($"sobrepostos ({x:0}×{y:0}): {Words(a)} e {Words(b)}");
                }
            foreach (var text in window.Query<TextElement>().ToList())
            {
                if (string.IsNullOrEmpty(text.text) || text.contentRect.width < 1f) continue;
                if (text.resolvedStyle.whiteSpace == WhiteSpace.Normal)
                {
                    var tall = text.MeasureTextSize(text.text, text.contentRect.width + 2f, VisualElement.MeasureMode.Exactly, 0f, VisualElement.MeasureMode.Undefined).y;
                    if (tall > text.contentRect.height + 2f) found.Add($"texto cortado na altura: «{text.text}» precisa de {tall:0}, tem {text.contentRect.height:0}");
                    continue;
                }
                var need = text.MeasureTextSize(text.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x;
                if (need > text.contentRect.width + 1.5f) found.Add($"texto cortado: «{text.text}» precisa de {need:0}, tem {text.contentRect.width:0}");
            }
            foreach (var s in scrolls)
            {
                var over = s.contentContainer.layout.height - s.contentViewport.layout.height; if (over > 1f) found.Add($"rola {over:0}: lista em {s.worldBound}");
            }
            return found;
        }

        private static string Words(VisualElement e)
        {
            var text = e is TextElement t ? t.text : e is TextField f ? f.label : e is Toggle o ? o.label : e is DropdownField d ? d.label : "";
            return $"{e.GetType().Name} «{(text ?? "").Replace('\n', ' ')}»";
        }
    }
}
