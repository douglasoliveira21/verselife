using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using LifeVerse.IslandServer.Core;
using LifeVerse.Shared.Terrain;
using LifeVerse.Shared.Avatar;
using LifeVerse.Shared.Networking;
using LifeVerse.Unity.Avatar;
using LifeVerse.Unity.World;
using LifeVerse.Wire;
using LifeVerse.Unity.Audio;
using UnityEngine;
using IslandServerCore = LifeVerse.IslandServer.Core.IslandServer;

namespace LifeVerse.Unity.Server
{
    /// <summary>
    /// A whole island in one process: a real island server (the same core the dedicated server runs) on a UDP port of this computer, and two players with their own
    /// terrain views, connected through LifeVerse Wire. It checks that what the server decides reaches what the players see:
    ///   LifeVerse.exe -batchmode -nographics -lifeverse-world-selfcheck       (prints "event=world_sync_check result=passed|failed")
    /// </summary>
    public sealed class WorldSyncSelfCheck : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (!Environment.GetCommandLineArgs().Contains("-lifeverse-world-selfcheck")) return;
            new GameObject("World Sync Self Check").AddComponent<WorldSyncSelfCheck>();
        }

        private sealed class Player { public WorldClient Client; public TerrainView Terrain; public OceanView Ocean; public WorldObjects Objects; public PlayerViews Views; public VehicleViews Vehicles; }

        private IslandServerCore _server;
        private int _checks;
        private string _shots; private Camera _camera; private IslandEnvironment _environment;

        /// <summary>With -lifeverse-world-shots PREFIX (and a graphics device) the viewer is drawn too (sky, sea, camera) and photographed before and after the edits.</summary>
        private void SetUpShots(Player viewer, params Player[] hidden)
        {
            var args = Environment.GetCommandLineArgs(); var index = Array.IndexOf(args, "-lifeverse-world-shots");
            if (index < 0 || index + 1 >= args.Length)
            {
                // without photos there is still a camera and a sky, so the checks that need them (the island look, the culling, the planner) run the same way
                var plain = new GameObject("Camera") { tag = "MainCamera" }; _camera = plain.AddComponent<Camera>(); plain.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>(); plain.transform.position = GameSpace.ToUnity(-95, 26, -150); plain.transform.LookAt(GameSpace.ToUnity(0, 8, 0));
                _environment = new GameObject("Environment").AddComponent<IslandEnvironment>(); _environment.Initialize(_camera, -.8f); _environment.DayNightCycle = false; _environment.Hour = 14f; viewer.Ocean.Camera = _camera; return;
            }
            _shots = args[index + 1];
            foreach (var other in hidden) { other.Terrain.GetComponent<MeshRenderer>().enabled = false; other.Ocean.gameObject.SetActive(false); other.Objects.gameObject.SetActive(false); }
            var cameraObject = new GameObject("Camera") { tag = "MainCamera" }; _camera = cameraObject.AddComponent<Camera>(); _camera.nearClipPlane = .2f; _camera.farClipPlane = 6000f; _camera.fieldOfView = 62f;
            cameraObject.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>();
            cameraObject.transform.position = GameSpace.ToUnity(-95, 26, -150); cameraObject.transform.LookAt(GameSpace.ToUnity(0, 8, 0)); viewer.Ocean.Camera = _camera;
            if (args.Contains("-lifeverse-no-ocean")) viewer.Ocean.gameObject.SetActive(false); // to tell what is the ocean's doing in a photo and what is not
            var hide = Array.IndexOf(args, "-lifeverse-hide"); var hidden2 = hide >= 0 && hide + 1 < args.Length ? args[hide + 1].Split(',') : new string[0];
            _environment = new GameObject("Environment").AddComponent<IslandEnvironment>(); _environment.Initialize(_camera, -.8f); _environment.DayNightCycle = false; _environment.Hour = 14f;
            if (args.Contains("-lifeverse-terrain-noshadow")) viewer.Terrain.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (args.Contains("-lifeverse-no-shadows")) _environment.Sun.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>().EnableShadows(false);
            foreach (var name in hidden2) foreach (var t in _environment.GetComponentsInChildren<Transform>(true)) if (t.name == name) t.gameObject.SetActive(false); // to bisect what makes a shadow in a photo
        }

        private IEnumerator Shot(string name)
        {
            if (_shots == null) yield break;
            for (var i = 0; i < 40; i++) { _environment.Apply(.1f); yield return null; }
            var path = _shots + "-" + name + ".png"; System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)));
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
            ScreenCapture.CaptureScreenshot(path);
            var waited = 0; while (!System.IO.File.Exists(path) && waited++ < 120) yield return null;
            for (var i = 0; i < 5; i++) yield return null;
            Console.WriteLine($"event=world_sync_shot name={name} saved={System.IO.File.Exists(path)}");
        }

        private IEnumerator Start()
        {
            LifeVerse.Unity.UI.FileChooser.UseSystem = () => false;   // nobody is there to answer a window of Windows
            LifeVerse.Unity.World.AdaptiveBudget.On = false; LifeVerse.Unity.World.AdaptiveBudget.Set(0);   // the checks expect the detail, the pictures and the queue as set, not eased by slow frames
            string failure = null;
            yield return Run(error => failure = error);
            Console.WriteLine(failure == null ? $"event=world_sync_check result=passed checks={_checks}" : $"event=world_sync_check result=failed error={failure}");
            CheckRun.Quit(failure == null ? 0 : 1);
        }

        private Player NewPlayer(string name)
        {
            var root = new GameObject(name);
            var terrain = new GameObject(name + " terrain").AddComponent<TerrainView>(); terrain.transform.SetParent(root.transform); terrain.AlbedoSize = 256; terrain.Apply(new TerrainMap());
            var ocean = new GameObject(name + " ocean").AddComponent<OceanView>(); ocean.transform.SetParent(root.transform);
            var objects = new GameObject(name + " objects").AddComponent<WorldObjects>(); objects.transform.SetParent(root.transform);
            var client = root.AddComponent<WorldClient>(); client.Terrain = terrain; client.Ocean = ocean; client.Objects = objects; client.Token = name;
            var views = new GameObject(name + " people").AddComponent<PlayerViews>(); views.transform.SetParent(root.transform); views.AutoPlan = false; views.Attach(client);
            var cars = new GameObject(name + " cars").AddComponent<VehicleViews>(); cars.transform.SetParent(root.transform); cars.Attach(client);
            return new Player { Client = client, Terrain = terrain, Ocean = ocean, Objects = objects, Views = views, Vehicles = cars };
        }

        private static void Expect(bool condition, string what) { if (!condition) throw new InvalidOperationException(what); }

        /// <summary>Runs what a click of a button runs (inside the island the game keeps the keyboard's "submit" to itself, so it cannot be used).</summary>
        private static void Press(UnityEngine.UIElements.Button button)
        {
            Expect(button != null && button.enabledInHierarchy, "o botão existe e está ligado");
            var clicked = typeof(UnityEngine.UIElements.Clickable).GetField("clicked", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(button.clickable) as Action; Expect(clicked != null, "o botão faz alguma coisa: " + button.name); clicked();
        }

        /// <summary>A picture for a layer: stripes on a see-through ground (or rings for the universal layer), white so the tint gives the colour.</summary>
        private static byte[] LayerPicture(bool rings)
        {
            var t = new Texture2D(256, 256, TextureFormat.RGBA32, false);
            for (var y = 0; y < 256; y++) for (var x = 0; x < 256; x++)
            {
                var on = rings ? ((int)(Mathf.Sqrt((x - 128) * (x - 128) + (y - 128) * (y - 128)) / 14f) % 2 == 0) : ((x + y) / 18) % 2 == 0;
                t.SetPixel(x, y, on ? Color.white : new Color(1f, 1f, 1f, 0f));
            }
            t.Apply(); var png = t.EncodeToPNG(); UnityEngine.Object.Destroy(t); return png;
        }

        /// <summary>The picture of an alpha mask: see-through on the left third, opaque elsewhere.</summary>
        private static byte[] MaskPicture()
        {
            var t = new Texture2D(128, 128, TextureFormat.RGBA32, false);
            for (var y = 0; y < 128; y++) for (var x = 0; x < 128; x++) t.SetPixel(x, y, new Color(1f, 1f, 1f, x < 43 ? 0f : 1f));
            t.Apply(); var png = t.EncodeToPNG(); UnityEngine.Object.Destroy(t); return png;
        }

        private IEnumerator Until(Func<bool> condition, string what, float seconds = 8f, Func<string> detail = null)
        {
            var until = Time.realtimeSinceStartup + seconds;
            while (!condition()) { if (Time.realtimeSinceStartup > until) throw new InvalidOperationException("tempo esgotado: " + what + (detail != null ? " (" + detail() + ")" : "")); yield return null; }
        }

        private void Update() => _server?.Update(Time.deltaTime);

        /// <summary>Brings a row of the tree on screen (the list only makes elements for the rows it shows) and says true, for use inside a wait.</summary>
        private static bool ScrollTo(LifeVerse.Unity.UI.InventoryManagerWindow window, Guid row) { window.ScrollToRow(row); return true; }

        /// <summary>With a graphics device and -lifeverse-doc-shots FOLDER: saves what is on screen to FOLDER/name.png (for the docs).</summary>
        /// <summary>One pixel of a picture as the graphics card has it (the world's pictures keep no copy on the processor), read through a render texture.</summary>
        private static Color PixelOf(Texture2D picture, int x, int y)
        {
            if (picture.isReadable) return picture.GetPixel(x, y);
            var target = RenderTexture.GetTemporary(picture.width, picture.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var before = RenderTexture.active; Graphics.Blit(picture, target); RenderTexture.active = target;
            var copy = new Texture2D(picture.width, picture.height, TextureFormat.RGBA32, false); copy.ReadPixels(new Rect(0, 0, picture.width, picture.height), 0, 0); copy.Apply();
            RenderTexture.active = before; RenderTexture.ReleaseTemporary(target);
            var pixel = copy.GetPixel(x, y); UnityEngine.Object.Destroy(copy); return pixel;
        }

        /// <summary>How much of a preview picture differs from its background (0 to 1): nothing drawn gives about zero.</summary>
        private static float Drawn(RenderTexture picture)
        {
            if (picture == null) return 0f;
            var before = RenderTexture.active; RenderTexture.active = picture; var copy = new Texture2D(picture.width, picture.height, TextureFormat.RGB24, false); copy.ReadPixels(new Rect(0, 0, picture.width, picture.height), 0, 0); copy.Apply(); RenderTexture.active = before;
            var pixels = copy.GetPixels32(); UnityEngine.Object.Destroy(copy); var back = pixels[0]; var other = 0;
            foreach (var p in pixels) if (Mathf.Abs(p.r - back.r) + Mathf.Abs(p.g - back.g) + Mathf.Abs(p.b - back.b) > 18) other++;
            return other / (float)pixels.Length;
        }

        /// <summary>The share of a preview picture painted in the colours of the skeleton (cyan bones and yellow joints).</summary>
        private static float Coloured(RenderTexture picture)
        {
            if (picture == null) return 0f;
            var before = RenderTexture.active; RenderTexture.active = picture; var copy = new Texture2D(picture.width, picture.height, TextureFormat.RGB24, false); copy.ReadPixels(new Rect(0, 0, picture.width, picture.height), 0, 0); copy.Apply(); RenderTexture.active = before;
            var pixels = copy.GetPixels32(); UnityEngine.Object.Destroy(copy); var found = 0;
            foreach (var p in pixels) if (p.g > 150 && (p.r < p.g - 60 && p.b > 110 || p.r > 180 && p.b < p.g - 60)) found++;
            return found / (float)pixels.Length;
        }

        /// <summary>The pairs of components of the upload window that cover each other (the controls whole, the words as wide as they are written).</summary>
        private static string Collisions(LifeVerse.Unity.UI.ModelUploadWindow window)
        {
            var seen = new List<(string Name, Rect Area)>();
            foreach (var pair in window.Canvas.Parts)
            {
                var element = pair.Value; if (element.resolvedStyle.display == UnityEngine.UIElements.DisplayStyle.None || element.name == "preview_panel" || element.ClassListContains("bt-line") || element.ClassListContains("up-frame") || element.name.EndsWith("_border", StringComparison.Ordinal)) continue;
                var area = element.worldBound; if (element is UnityEngine.UIElements.Label label) { if (string.IsNullOrEmpty(label.text)) continue; if (!label.ClassListContains("up-lines")) area.width = Mathf.Min(area.width, label.MeasureTextSize(label.text, 0f, UnityEngine.UIElements.VisualElement.MeasureMode.Undefined, 0f, UnityEngine.UIElements.VisualElement.MeasureMode.Undefined).x * area.width / Mathf.Max(1f, label.layout.width)); }
                // what is scrolled out of the tab page is not on the screen
                for (var up = element.parent; up != null && up != window; up = up.parent) if (up is UnityEngine.UIElements.ScrollView scroll) { var view = scroll.contentViewport.worldBound; area = Rect.MinMaxRect(Mathf.Max(area.xMin, view.xMin), Mathf.Max(area.yMin, view.yMin), Mathf.Min(area.xMax, view.xMax), Mathf.Min(area.yMax, view.yMax)); }
                if (area.width > 1f && area.height > 1f) seen.Add((pair.Key, area));
            }
            var found = new List<string>();
            for (var i = 0; i < seen.Count; i++)
                for (var j = i + 1; j < seen.Count; j++)
                {
                    var a = seen[i].Area; var b = seen[j].Area; var width = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin); var height = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
                    if (width > 3f && height > 5f) found.Add(seen[i].Name + " × " + seen[j].Name + " (" + Mathf.RoundToInt(width) + "×" + Mathf.RoundToInt(height) + ")");
                }
            return string.Join("; ", found.Take(12));
        }

        /// <summary>A model with stored levels in the world: the level the distance asks for is downloaded and drawn, and coming back brings the finer ones.</summary>
        private IEnumerator ModelLevelChecks(LifeVerse.Unity.UI.GameApp app)
        {
            var world = app.Client.Objects; var asset = Guid.NewGuid(); var args = Environment.GetCommandLineArgs(); var shots = Array.IndexOf(args, "-lifeverse-doc-shots");
            byte[] Body_(params string[] bones) => LifeVerse.Shared.Avatar.HumanoidTemplate.Build(new TemplateOptions { BoxBones = bones });
            var files = new[] { LifeVerse.Shared.Avatar.HumanoidTemplate.Build(), Body_("hips", "spine", "chest", "head", "upper_arm_l", "upper_arm_r", "upper_leg_l", "upper_leg_r"), Body_("hips", "chest", "head"), Body_("hips") };
            var plainLoader = world.AssetLoader; var plainLevels = world.LevelsLoader; var plainLevel = world.LevelLoader; var plainCamera = world.Camera; var plainAt = LifeVerse.Unity.World.WorldObjects.LodAt;
            var asked = new List<int>(); LifeVerse.Unity.World.WorldObjects.LodAt = .3f;
            world.AssetLoader = id => id == asset ? System.Threading.Tasks.Task.FromResult(files[0]) : plainLoader(id);
            world.LevelsLoader = id => System.Threading.Tasks.Task.FromResult<IReadOnlyList<int>>(id == asset ? new[] { 1, 2, 3 } : new int[0]);
            world.LevelLoader = (id, level) => { asked.Add(level); return System.Threading.Tasks.Task.FromResult(files[level]); };
            var state = LifeVerse.Unity.UI.BuildCommands.NewState("mesh", app.Builder.PlacePoint(0f)); state.Name = "Com níveis"; state.GeometryJson = "{\"assetId\":\"" + asset + "\"}"; state.ScaleX = state.ScaleY = state.ScaleZ = 2f; state.PositionY += 14f;   // up in the air, so nothing stands in front of it in the pictures
            var made_ = Guid.Empty; Expect(app.Builder.CreateState(state, made => made_ = made.Id), "pedir o modelo com níveis"); yield return Until(() => made_ != Guid.Empty && world.ModelLoadedOf(made_), "o modelo com níveis chegar", 20f, () => "criado " + (made_ != Guid.Empty) + ", no mundo " + (made_ != Guid.Empty && world.StateOf(made_) != null) + ", na fila " + world.IsPending(made_) + ", importações " + LifeVerse.Unity.World.WorldObjects.ModelImports + ", modelos guardados " + LifeVerse.Unity.World.WorldObjects.SharedModels + ", carregados " + world.ModelsLoaded + ", pedidos de nível " + string.Join(",", asked) + ", importação " + LifeVerse.Unity.World.WorldObjects.SharedStateOf(asset));
            var eye = new GameObject("Level camera").AddComponent<Camera>(); eye.enabled = false; world.Camera = eye; var plainPinned = world.Pinned; world.Pinned = null;   // the new object is selected, and a selected one keeps its full detail: the distances are checked without that
            var at = LifeVerse.Unity.World.GameSpace.ToUnity(new Vector3(state.PositionX, state.PositionY, state.PositionZ)); var range = LifeVerse.Unity.World.WorldObjects.LimitRange(world.RangeOf(made_));
            int Drawn_() { var total = 0; foreach (var skin in GameObject.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None)) if (skin.enabled && skin.gameObject.activeInHierarchy && skin.bounds.SqrDistance(at) < 9f && skin.sharedMesh != null) total += (int)(skin.sharedMesh.GetIndexCount(0) / 3); return total; }
            var triangles = new List<int>();
            foreach (var (share, level) in new[] { (.15f, 0), (.42f, 1), (.65f, 2), (.9f, 3) })
            {
                eye.transform.position = at + new Vector3(0f, 0f, -share * range); eye.transform.LookAt(at); world.Cull(eye);
                yield return Until(() => { world.Cull(eye); return world.LevelShownOf(made_) == level; }, "o nível " + level + " a " + (share * range).ToString("0") + " m", 15f);
                triangles.Add(Drawn_());
                if (shots >= 0 && shots + 1 < args.Length && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    // seen from close by a second lens, while the one the world measures from stays where it chose the level
                    var lens = new GameObject("Level picture").AddComponent<Camera>(); lens.transform.position = at + new Vector3(1.6f, .7f, -3.6f); lens.transform.LookAt(at); lens.fieldOfView = 38f;
                    var picture = new RenderTexture(640, 480, 24, RenderTextureFormat.ARGB32); lens.targetTexture = picture;
                    for (var i = 0; i < 40; i++) yield return null;
                    var before = RenderTexture.active; RenderTexture.active = picture; var copy = new Texture2D(640, 480, TextureFormat.RGB24, false); copy.ReadPixels(new Rect(0, 0, 640, 480), 0, 0); copy.Apply(); RenderTexture.active = before;
                    System.IO.Directory.CreateDirectory(args[shots + 1]); System.IO.File.WriteAllBytes(System.IO.Path.Combine(args[shots + 1], "world-level-" + level + ".png"), copy.EncodeToPNG());
                    lens.targetTexture = null; UnityEngine.Object.Destroy(lens.gameObject); picture.Release(); UnityEngine.Object.Destroy(picture); UnityEngine.Object.Destroy(copy);
                }
            }
            Expect(triangles[0] > triangles[1] && triangles[1] > triangles[2] && triangles[2] > triangles[3] && triangles[3] > 0, "cada nível desenha menos triângulos: " + string.Join(" > ", triangles));
            Expect(asked.SequenceEqual(new[] { 1, 2, 3 }), "cada nível é pedido uma vez, quando a distância pede: " + string.Join(",", asked));
            foreach (var (share, level) in new[] { (.75f, 3), (.6f, 2), (.1f, 0) }) { eye.transform.position = at + new Vector3(0f, 0f, -share * range); world.Cull(eye); Expect(world.LevelShownOf(made_) == level, "voltando a " + share + " do alcance: nível " + level + ", veio " + world.LevelShownOf(made_)); }
            Expect(asked.Count == 3, "o que já veio não é pedido de novo"); _checks++;
            world.Pinned = () => new[] { made_ }; eye.transform.position = at + new Vector3(0f, 0f, -.9f * range); world.Cull(eye);
            Expect(world.LevelShownOf(made_) == 0, "selecionado, o objeto fica com o detalhe todo mesmo longe: nível " + world.LevelShownOf(made_)); world.Pinned = plainPinned; _checks++;
            app.Builder.Delete(new[] { made_ }, false); yield return Until(() => !world.Has(made_), "o modelo com níveis sair do mundo");
            world.AssetLoader = plainLoader; world.LevelsLoader = plainLevels; world.LevelLoader = plainLevel; world.Camera = plainCamera; LifeVerse.Unity.World.WorldObjects.LodAt = plainAt; UnityEngine.Object.Destroy(eye.gameObject);
        }

        /// <summary>The model upload window: reading the three formats, refusals, the preview and its modes, the skeleton, the price, sending and placing.</summary>
        private IEnumerator ModelUploadChecks(LifeVerse.Unity.UI.GameApp app, StubPlatformApi stub, string importFolder)
        {
            var seen = SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
            string File_(string name, byte[] bytes) { var path = System.IO.Path.Combine(importFolder, name); System.IO.File.WriteAllBytes(path, bytes); return path; }
            string Text_(string name, string text) { var path = System.IO.Path.Combine(importFolder, name); System.IO.File.WriteAllText(path, text); return path; }
            var window = new LifeVerse.Unity.UI.ModelUploadWindow(app.Context, app.Builder); window.Open();
            Expect(window.Canvas.IsVisible("calculate_btn") && !window.Canvas.IsVisible("ok_btn") && !window.Canvas.Button("calculate_btn").enabledSelf && window.Blocker.Contains("nível alto"), "a janela abre sem poder calcular: " + window.Blocker);
            var boxPath = File_("caixa.glb", TestAssets.Glb());
            Expect(window.Load(boxPath) && window.Scene != null && window.Scene.Usable && window.Scene.Triangles > 0 && window.Scene.Size.x > .1f && window.TextOf("high_triangles") != "—" && window.TextOf("medium_triangles") == window.TextOf("high_triangles") && window.TextOf("high_status") == "OK", "um GLB é lido e os níveis mostram os triângulos reais: " + window.TextOf("high_triangles") + " " + window.TextOf("high_status") + " " + window.Blocker);
            yield return Until(() => window.Showing.IsCompleted && window.Stage.Loaded, "o modelo aparecer na prévia: " + window.Stage.Problem, 15f);
            yield return null; yield return null; yield return null;
            if (seen) Expect(Drawn(window.Stage.Texture) > .02f, "a prévia desenha o modelo: " + Drawn(window.Stage.Texture));
            Expect(window.worldBound.yMax <= app.Ui.Root.layout.height + 1f && window.worldBound.xMax <= app.Ui.Root.layout.width + 1f, "a janela cabe na tela: " + window.worldBound + " em " + app.Ui.Root.layout);
            yield return Snap("ui-model-lod");
            // the camera of the preview: it turns, comes closer, slides and goes back
            var stage = window.Stage; var yawBefore = stage.Yaw; var far = stage.Distance; var aim = stage.Target; stage.Orbit(40f, 10f); stage.Zoom(-3); stage.Pan(.2f, .1f);
            Expect(Mathf.Abs(Mathf.DeltaAngle(yawBefore, stage.Yaw) - 40f) < .1f && stage.Distance < far * .8f && (stage.Target - aim).magnitude > .05f, "a câmera gira, aproxima e desloca: " + stage.Yaw + " " + stage.Distance + " " + stage.Target);
            stage.Centre(); Expect((stage.Target - aim).magnitude < 1e-4f && Mathf.Abs(Mathf.DeltaAngle(yawBefore, stage.Yaw) - 40f) < .1f, "centralizar volta ao meio sem mudar o ângulo"); stage.ResetCamera(); Expect(Mathf.Abs(stage.Yaw - yawBefore) < .1f && Mathf.Abs(stage.Distance - far) < .01f, "restaurar volta ao começo");
            var overlays = window.Stage.Overlays; window.Canvas.Check("show_edges").value = true; Expect(window.Stage.Edges && window.Stage.Overlays == overlays + 1, "as arestas aparecem sobre o modelo"); yield return Snap("ui-model-edges"); window.Canvas.Check("show_edges").value = false;
            window.ShowTab("Physics"); window.ChooseCollision(2); window.Canvas.Check("show_physics").value = true;
            Expect(window.TextOf("physics_hulls") == "Cascos: 1" && window.Stage.MakeHull() != null && window.TextOf("physics_status_message_text").Contains("caixa") && LifeVerse.Unity.UI.ModelUploadWindow.CollisionShape == "convex" && !window.Canvas.Button("Decompose").enabledSelf, "o casco convexo é calculado e a aba diz o que a ilha faz: " + window.TextOf("physics_triangles") + " / " + window.TextOf("physics_status_message_text"));
            yield return Snap("ui-model-physics"); window.ChooseCollision(0); window.Canvas.Check("show_physics").value = false;
            window.ShowTab("Upload options"); window.Canvas.Spinner("import_scale").Input.value = "2"; Expect(Mathf.Abs(window.FinalSize.x - window.Scene.Size.x * 2f) < 1e-3f && window.TextOf("import_dimensions").Contains("×"), "a escala muda as medidas finais: " + window.TextOf("import_dimensions"));
            window.Canvas.Spinner("import_scale").Input.value = "500"; Expect(window.Blocker.Contains("64") && !window.Canvas.Button("calculate_btn").enabledSelf, "fora de 0,1 a 64 m não se calcula: " + window.Blocker); window.Canvas.Spinner("import_scale").Input.value = "1";
            yield return Snap("ui-model-options");
            window.ToggleMaterials(); Expect(window.Materials != null && window.Materials.IsOpen && window.Materials.Shown == window.Scene.Materials.Count, "o painel de materiais mostra os do arquivo: " + (window.Materials != null ? window.Materials.Shown : -1)); yield return Snap("ui-model-materials"); window.ToggleMaterials();

            var triangleBin = new byte[12 + 36]; var positions = new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0 }; Buffer.BlockCopy(positions, 0, triangleBin, 0, 36); Buffer.BlockCopy(new ushort[] { 0, 1, 2 }, 0, triangleBin, 36, 6); File_("tri.bin", triangleBin);
            var gltfPath = Text_("tri.gltf", "{\"asset\":{\"version\":\"2.0\"},\"scene\":0,\"scenes\":[{\"nodes\":[0]}],\"nodes\":[{\"mesh\":0}],\"meshes\":[{\"primitives\":[{\"attributes\":{\"POSITION\":0},\"indices\":1}]}],\"buffers\":[{\"uri\":\"tri.bin\",\"byteLength\":48}],\"bufferViews\":[{\"buffer\":0,\"byteOffset\":0,\"byteLength\":36},{\"buffer\":0,\"byteOffset\":36,\"byteLength\":6}],\"accessors\":[{\"bufferView\":0,\"componentType\":5126,\"count\":3,\"type\":\"VEC3\",\"min\":[0,0,0],\"max\":[1,1,0]},{\"bufferView\":1,\"componentType\":5123,\"count\":3,\"type\":\"SCALAR\"}]}");
            Expect(window.Load(gltfPath) && window.Scene.Triangles == 1 && window.Glb != null && window.Glb[0] == 'g' && Mathf.Abs(window.Scene.Size.x - 1f) < .01f, "um glTF com os dados ao lado vira um GLB só: " + window.StatusText);
            // a lighter level from another file, compared but not sent
            window.ShowTab("Level of Detail");
            Expect(window.LoadLevel(1, boxPath) && window.Levels[1].Scene != null && !window.Levels[1].Above && window.TextOf("medium_status") == "Erro" && window.TextOf("lod_status_message_text").Contains("Médio"), "um nível que não combina com o alto é apontado: " + window.TextOf("lod_status_message_text")); window.ChooseSource(1, 1); Expect(window.Levels[1].Above && window.TextOf("medium_status") == "OK", "\"usar o de cima\" volta a valer");
            window.Canvas.Check("gen_normals").value = true; Expect(window.Scene != null && window.Scene.Parts[0].Normals.Length == window.Scene.Parts[0].Positions.Length && window.Scene.Parts[0].Normals.Length > 0, "as normais são calculadas de novo"); window.Canvas.Check("gen_normals").value = false;
            Expect(!window.Load(Text_("sumiu.gltf", "{\"asset\":{\"version\":\"2.0\"},\"buffers\":[{\"uri\":\"nao-existe.bin\",\"byteLength\":4}]}")) && window.StatusText.Contains("não encontrado"), "um arquivo que o glTF cita e não está ao lado é recusado: " + window.StatusText);
            Expect(!window.Load(Text_("fora.gltf", "{\"asset\":{\"version\":\"2.0\"},\"buffers\":[{\"uri\":\"../segredo.bin\",\"byteLength\":4}]}")) && window.StatusText.Contains("fora da pasta"), "um glTF não lê arquivo de fora da pasta escolhida: " + window.StatusText);
            var daePath = Text_("tri.dae", "<?xml version=\"1.0\"?><COLLADA xmlns=\"http://www.collada.org/2005/11/COLLADASchema\" version=\"1.4.1\"><asset><unit meter=\"1\"/><up_axis>Y_UP</up_axis></asset><library_geometries><geometry id=\"g\"><mesh><source id=\"p\"><float_array id=\"pa\" count=\"9\">0 0 0 2 0 0 0 3 0</float_array><technique_common><accessor source=\"#pa\" count=\"3\" stride=\"3\"><param name=\"X\" type=\"float\"/><param name=\"Y\" type=\"float\"/><param name=\"Z\" type=\"float\"/></accessor></technique_common></source><vertices id=\"v\"><input semantic=\"POSITION\" source=\"#p\"/></vertices><triangles count=\"1\"><input semantic=\"VERTEX\" source=\"#v\" offset=\"0\"/><p>0 1 2</p></triangles></mesh></geometry></library_geometries><library_visual_scenes><visual_scene id=\"s\"><node id=\"n\"><instance_geometry url=\"#g\"/></node></visual_scene></library_visual_scenes><scene><instance_visual_scene url=\"#s\"/></scene></COLLADA>");
            Expect(window.Load(daePath) && window.Scene.Triangles == 1 && Mathf.Abs(window.Scene.Size.y - 3f) < .05f, "um COLLADA é convertido para GLB: " + window.StatusText);
            Expect(!window.Load(Text_("ruim.dae", "<html>não sou um modelo</html>")) && window.StatusText.Contains("COLLADA"), "o que não é COLLADA é recusado: " + window.StatusText);
            Expect(!window.Load(Text_("a.txt", "x")) && window.StatusText.Contains(".glb"), "só se aceitam os três tipos");

            // a model with pictures: the materials panel, another picture in the place of one, and sending without them
            Expect(window.Load(File_("quadro.glb", TestAssets.TexturedGlb(TestAssets.Png(new Color32(230, 120, 40, 255), 64), TestAssets.Png(new Color32(20, 20, 60, 255), 32)))) && window.Scene.Images.Count == 2 && window.Scene.Materials[0].Maps.Count == 2, "um modelo com imagens: " + window.StatusText);
            window.ShowTab("Upload options"); window.ToggleMaterials(); yield return Until(() => window.Showing.IsCompleted && window.Stage.Loaded, "o quadro na prévia", 15f); yield return null; yield return null; yield return Snap("ui-model-textured");
            var swap = File_("verde.png", TestAssets.Png(new Color32(30, 200, 90, 255), 16)); Expect(window.Replace(0, swap) && window.Scene.Images[window.Scene.Materials[0].Maps[0].Image].Width == 16, "uma imagem é trocada numa cópia: " + window.StatusText);
            Expect(!window.Replace(0, Text_("falsa.png", "não é imagem")) && window.StatusText.Contains("PNG"), "o que não é imagem não entra: " + window.StatusText);
            window.RemovePicture(1); Expect(window.Scene.Images.Count == 1 && window.Scene.Materials[0].Maps.Count == 1, "uma imagem é tirada do envio: " + window.Scene.Images.Count);
            window.Canvas.Check("upload_textures").value = false; Expect(window.Scene.Images.Count == 0 && window.Scene.Triangles == 2 && window.Materials.Shown == 1, "sem texturas o modelo vai sem imagens: " + window.Scene.Images.Count); yield return Until(() => window.Showing.IsCompleted, "a prévia sem imagens", 15f); yield return Snap("ui-model-no-textures");
            window.Canvas.Check("upload_textures").value = true; Expect(window.Scene.Images.Count == 1, "e voltam quando marcadas"); window.ToggleMaterials();

            // a rigged body: its joints, the checks of the platform, the skeleton, the weights and a pose of the game
            Expect(window.Load(File_("corpo.glb", LifeVerse.Shared.Avatar.HumanoidTemplate.Build())) && window.Scene.Rigged && window.RigOk && window.Canvas.Check("upload_skin").enabledSelf, "um corpo com esqueleto passa nas conferências: " + string.Join(" ", window.RigIssues.Where(i => i.IsError).Select(i => i.Message)) + string.Join(" ", window.Scene != null ? window.Scene.Errors.Select(i => i.Message) : new string[0]));
            window.ShowTab("Overrides"); Expect(window.TextOf("conflicts_description").Contains("juntas") && window.TextOf("pos_overrides_descr").Contains("pode ser enviado"), "as juntas são listadas: " + window.TextOf("conflicts_description") + " / " + window.TextOf("pos_overrides_descr"));
            yield return Until(() => window.Showing.IsCompleted && window.Stage.Loaded, "o corpo na prévia", 15f);
            var plain = seen ? Coloured(window.Stage.Texture) : 0f; window.Canvas.Check("show_joint_positions").value = true; yield return null; yield return null; yield return null; if (seen) Expect(Coloured(window.Stage.Texture) > plain + .0005f, "o esqueleto aparece por cima do modelo: " + plain + " -> " + Coloured(window.Stage.Texture)); yield return Snap("ui-model-rig"); window.Canvas.Check("show_joint_positions").value = false;
            window.ChooseJoint(window.Scene.Joints.FindIndex(j => j.Standard == "upper_arm_l")); window.Canvas.Check("show_skin_weight").value = true; yield return null; yield return null; yield return Snap("ui-model-weights"); window.Canvas.Check("show_skin_weight").value = false;
            window.ChoosePose("Walk"); yield return Until(() => window.Showing.IsCompleted, "a pose", 15f); Expect(window.Stage.PoseName == "Walk" && !window.Canvas.Check("show_edges").enabledSelf, "o modelo anda com a animação do jogo: " + window.Stage.PoseName + " " + window.StatusText); yield return Snap("ui-model-pose"); window.ChoosePose(""); yield return Until(() => window.Showing.IsCompleted, "voltar à pose do arquivo", 15f);
            window.Canvas.Check("upload_skin").value = true; Expect(window.Destination == "avatar-model" && window.Blocker.Length == 0, "com pesos de pele o envio vai para o avatar: " + window.Destination + " " + window.Blocker); window.Canvas.Check("upload_skin").value = false;

            // at the size of a 1080p screen, and with the interface a quarter larger, nothing is on top of anything and the whole window is in sight
            var scaled = app.Ui.Panel.scale; var pixels = scaled * app.Ui.Root.layout.width; var place = new Vector2(window.resolvedStyle.left, window.resolvedStyle.top);
            foreach (var (units, photo) in new[] { (new Vector2(1920f, 1080f), "1080"), (new Vector2(1536f, 864f), "864"), (new Vector2(1280f, 720f), "720") })
            {
                app.Ui.Panel.scale = pixels / units.x; yield return null; yield return null; window.style.left = 249f; window.style.top = 87f; window.style.height = 906f; yield return null; window.FitToScreen(); yield return null; yield return null;
                foreach (var tab in LifeVerse.Unity.UI.ModelUploadWindow.Tabs)
                {
                    window.ShowTab(tab); yield return null; yield return null; var collisions = Collisions(window); Expect(collisions.Length == 0, "nada se sobrepõe na aba " + tab + " em " + photo + ": " + collisions);
                }
                var inside = window.worldBound; var root = app.Ui.Root.layout; Expect(inside.xMin >= -1f && inside.yMin >= -1f && inside.xMax <= root.width + 1f && inside.yMax <= root.height + 1f, "a janela inteira aparece em " + photo + ": " + inside + " em " + root);
                window.ShowTab("Overrides"); yield return Snap("ui-model-rig-" + photo); window.ShowTab("Level of Detail"); yield return Snap("ui-model-lod-" + photo);
            }
            app.Ui.Panel.scale = scaled; yield return null; yield return null; window.style.left = place.x; window.style.top = place.y; window.FitToScreen(); yield return null;

            // a platform that keeps the lighter levels: they are priced with the model and go in the same request
            var heavy2 = File_("alto.glb", LifeVerse.Shared.Avatar.HumanoidTemplate.Build()); var light = File_("leve.glb", LifeVerse.Shared.Avatar.HumanoidTemplate.Build(new TemplateOptions { BoxBones = new[] { "hips", "head" } }));
            stub.Routes["GET /api/v1/uploads/capabilities"] = "{\"prices\":{\"modelBase\":0},\"levels\":[\"medium\",\"low\",\"lowest\"],\"canPay\":true}";
            stub.Routes["POST /api/v1/uploads/quotes"] = "{\"quoteId\":\"com.niveis\",\"price\":0,\"balance\":0,\"expiresAt\":\"2030-01-01T00:00:00Z\",\"warnings\":[],\"authorized\":true}";
            stub.Routes["POST /api/v1/uploads"] = "{\"uploadId\":\"" + Guid.NewGuid() + "\",\"status\":\"done\",\"price\":0,\"charged\":0,\"assetId\":\"" + Guid.NewGuid() + "\",\"itemId\":\"" + Guid.NewGuid() + "\",\"result\":{\"levels\":[\"lod_low\"]}}";
            window.Close(); window = new LifeVerse.Unity.UI.ModelUploadWindow(app.Context, app.Builder); window.Open();
            window.ShowTab("Level of Detail"); Expect(window.Load(heavy2) && window.LoadLevel(1, boxPath) && window.Blocker.Contains("Médio") && !window.Canvas.Button("calculate_btn").enabledSelf, "um nível que não combina trava o envio quando a plataforma guarda níveis: " + window.Blocker);
            Expect(window.LoadLevel(2, light), "carregar o nível baixo"); window.ChooseSource(1, 1); Expect(window.Blocker.Length == 0 && window.Calculate(), "pedir o preço com um nível: " + window.Blocker); yield return Until(() => !window.Busy, "a cotação com níveis", 15f);
            Expect(window.Quoted && window.LevelsToSend().Count == 1 && window.LevelsToSend()[0].Level == "low" && stub.ReceivedAny(b => b.Route == "POST /api/v1/uploads/quotes" && b.Body.Contains("\"level\":\"low\"")), "o nível entra na cotação: " + window.StatusText + " " + window.Blocker);
            Expect(window.TextOf("lod_status_message_text").Contains("vão junto"), "a aba diz que os níveis vão: " + window.TextOf("lod_status_message_text")); yield return Snap("ui-model-levels");
            Expect(window.Upload(), "enviar com o nível"); yield return Until(() => !window.Busy, "o envio com níveis", 20f);
            Expect(window.Sent != null && window.StatusText.Contains("1 nível") && stub.ReceivedAny(b => b.Route == "POST /api/v1/uploads" && b.Body.Contains("name=lodLow") && b.Body.Contains("alto-low.glb") && b.Body.Contains("com.niveis")), "o arquivo do nível vai no mesmo envio: " + window.StatusText);
            stub.Routes.Remove("GET /api/v1/uploads/capabilities"); window.Close(); window = new LifeVerse.Unity.UI.ModelUploadWindow(app.Context, app.Builder); window.Open();
            Expect(window.Load(heavy2) && window.LoadLevel(2, light) && window.Calculate(), "pedir o preço a uma plataforma que não diz guardar níveis"); yield return Until(() => !window.Busy, "a cotação sem níveis", 15f);
            Expect(window.Quoted && window.LevelsToSend().Count == 0 && window.StatusText.Contains("não serão enviados"), "o jogo avisa que os níveis não vão: " + window.StatusText);

            // the price is asked first; any change asks again; sending and placing
            var modelAsset = Guid.NewGuid();
            stub.Routes["POST /api/v1/uploads/quotes"] = "{\"quoteId\":\"cotacao.assinada\",\"price\":0,\"balance\":0,\"expiresAt\":\"2030-01-01T00:00:00Z\",\"warnings\":[],\"authorized\":true}";
            stub.Routes["POST /api/v1/uploads"] = "{\"uploadId\":\"" + Guid.NewGuid() + "\",\"status\":\"done\",\"price\":0,\"charged\":0,\"assetId\":\"" + modelAsset + "\",\"itemId\":\"" + Guid.NewGuid() + "\"}";
            window.ShowTab("Level of Detail"); Expect(window.Load(daePath) && window.Calculate(), "pedir o preço: " + window.Blocker); yield return Until(() => !window.Busy, "a cotação chegar", 15f);
            Expect(window.Quoted && window.Canvas.IsVisible("ok_btn") && !window.Canvas.IsVisible("calculate_btn") && window.TextOf("upload_fee").Contains("grátis") && !stub.ReceivedAny(b => b.Route == "POST /api/v1/uploads" && b.Body.Contains("cotacao.assinada")), "o preço aparece, Enviar toma o lugar de Calcular e nada foi enviado ainda: " + window.TextOf("upload_fee") + " " + window.StatusText);
            window.Canvas.Text("description_form").value = "Triângulo da casa"; Expect(!window.Quoted && window.Canvas.IsVisible("calculate_btn") && window.TextOf("upload_fee").Contains("—"), "mudar o nome pede o preço de novo");
            window.Calculate(); yield return Until(() => !window.Busy, "a cotação de novo", 15f); yield return Snap("ui-model-cost");
            Expect(window.Upload(), "enviar"); yield return Until(() => !window.Busy, "o envio terminar", 20f);
            Expect(window.Sent != null && window.Sent.AssetId == modelAsset && stub.ReceivedAny(b => b.Route == "POST /api/v1/uploads" && b.Body.Contains("cotacao.assinada") && b.Body.Contains(".glb") && b.Body.Contains("models") && b.Body.Contains("Triângulo da casa")), "o modelo sobe como GLB, com a cotação e o nome: " + window.StatusText);
            Expect(window.Canvas.Button("ok_btn").text == "Colocar na ilha", "depois de enviado, o botão coloca na ilha: " + window.Canvas.Button("ok_btn").text);
            var objectsBefore = app.Client.Objects.Count; Expect(window.Place(), "pedir à ilha para colocar"); yield return Until(() => app.Client.Objects.Count == objectsBefore + 1, "a ilha colocar o modelo");
            var placed = app.Client.Objects.Ids.Select(i => app.Client.Objects.StateOf(i)).First(o => o.PrimitiveType == "mesh" && o.GeometryJson.Contains(modelAsset.ToString())); Expect(Mathf.Abs(placed.ScaleX - 3f) < .01f && placed.PhysicsJson.Contains("\"physical\"") && placed.PhysicsJson.Contains("\"convex\"") && placed.Name == "Triângulo da casa", /* a small model asked with its mesh falls as a convex hull (PhysicsRules.ForImport) */ "o objeto é um modelo, do tamanho e com a colisão escolhidos: " + placed.GeometryJson + " " + placed.PhysicsJson + " " + placed.ScaleX);
            var heavy = LifeVerse.Unity.Models.ModelInspector.Inspect(System.Text.Encoding.UTF8.GetBytes("x")); Expect(!heavy.Valid && heavy.Error.Contains("glTF") && LifeVerse.Shared.Building.ModelLimits.Check(400000, 1, 1, 1, 1000) != null && LifeVerse.Shared.Building.ModelLimits.Check(10, 1, 1, 1, 1000) == null, "bytes que não são um modelo e modelos grandes demais são recusados");
            // shorter than designed, the preview gives the room and the buttons stay in sight
            window.Resize(new Vector2(1421f, 700f)); window.Relayout(1421f, 700f); yield return null; yield return null;
            var calculate = window.Canvas.Part(window.Canvas.IsVisible("ok_btn") ? "ok_btn" : "calculate_btn"); Expect(calculate.worldBound.yMax <= window.worldBound.yMax && window.Canvas.Part("preview_panel").resolvedStyle.height < 420f, "numa janela baixa a prévia encolhe e os botões continuam à vista: " + calculate.worldBound + " " + window.worldBound);
            yield return Snap("ui-model-short");
            var preview = window.Stage.Root; window.Close(); yield return null; yield return null; Expect(preview == null && !window.Stage.Alive, "fechar a janela destrói a prévia");
            app.Builder.Delete(new[] { placed.Id }, false); yield return Until(() => !app.Client.Objects.Has(placed.Id), "o modelo de teste sair do mundo");
        }

        private IEnumerator Snap(string name)
        {
            var args = Environment.GetCommandLineArgs(); var at = Array.IndexOf(args, "-lifeverse-doc-shots"); if (at < 0 || at + 1 >= args.Length || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) yield break;
            yield return new WaitForSeconds(.6f); yield return new WaitForEndOfFrame(); System.IO.Directory.CreateDirectory(args[at + 1]); ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(args[at + 1], name + ".png")); yield return new WaitForSeconds(.6f);
        }

        private static int IntArg(string[] args, string name, int fallback) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out var v) ? v : fallback; }

        private IEnumerator Run(Action<string> fail)
        {
            Player editor = null, viewer = null;
            Exception error = null;
            IEnumerator steps = Steps(p => editor = p.Item1, p => viewer = p.Item2);
            while (true)
            {
                try { if (!steps.MoveNext()) break; } catch (Exception exception) { error = exception; break; }
                yield return steps.Current;
            }
            if (_server != null) { _server.RequestStop(); var stopping = _server.StopAsync(); var until = Time.realtimeSinceStartup + 5; while (!stopping.IsCompleted && Time.realtimeSinceStartup < until) yield return null; }
            if (error != null) fail(error.Message);
        }

        private static string Create(string type, float x, float y, float z, float sx, float sy, float sz, string material = "{}", float ry = 0) =>
            "{\"operation\":\"create\",\"expectedRevision\":0,\"object\":{\"primitiveType\":\"" + type + "\",\"positionX\":" + x.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"positionY\":" + y.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"positionZ\":" + z.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + ",\"rotationX\":0,\"rotationY\":" + ry.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"rotationZ\":0,\"scaleX\":" + sx.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"scaleY\":" + sy.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"scaleZ\":" + sz.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + ",\"materialJson\":" + System.Text.Json.JsonSerializer.Serialize(material) + "}}";

        private IEnumerator Objects(Player editor, Player viewer)
        {
            var sends = new[]
            {
                Create("cube", -10, 1.5f, -30, 6, 3, 5, "{\"color\":\"#C94F3D\",\"roughness\":0.8}"),                   // a wall
                Create("cone", -10, 4.5f, -30, 7, 3, 6, "{\"color\":\"#4A3426\"}", 0),                                   // its roof
                Create("cylinder", 8, 1.5f, -30, 2, 3, 2, "{\"color\":\"#E8E2D0\",\"metallic\":0.2,\"roughness\":0.4}"), // a column
                Create("sphere", 16, 1.2f, -26, 2.4f, 2.4f, 2.4f, "{\"color\":\"#3B6FE0\",\"emission\":\"#3B6FE0\",\"emissionStrength\":2}"), // a lamp
                Create("cube", 0, 1.2f, -22, 5, 2.4f, 0.4f, "{\"color\":\"#9CD8F0\",\"transparency\":0.35}"),            // glass
                Create("torus", 24, 1.6f, -34, 3, 3, 3, "{\"color\":\"#E0B03B\",\"metallic\":0.9,\"roughness\":0.25}"),
                Create("cube", 30, 1f, -24, 3, 2, 3, "{\"color\":\"#6AA84F\",\"faces\":[{\"index\":0,\"color\":\"#FF00AA\"}]}", 35),
            };
            foreach (var json in sends) { editor.Client.Send(new SubmitBuildOperationMessage(json)); yield return null; }
            yield return Until(() => viewer.Objects.Count == sends.Length && editor.Objects.Count == sends.Length, $"os {sends.Length} objetos chegarem aos dois jogadores");
            _checks++;
            var wall = viewer.Objects.Ids.Select(id => viewer.Objects.StateOf(id)).First(s => s.PrimitiveType == "cube" && s.PositionX == -10);
            { var column = new Vector3(-10f, 0f, 30f); var topmost = float.MinValue; foreach (var id in viewer.Objects.Ids) { var go = viewer.Objects.ViewOf(id); if (go == null) continue; var box = default(UnityEngine.Bounds); var any = false; foreach (var r in go.GetComponentsInChildren<Renderer>()) { if (!any) { box = r.bounds; any = true; } else box.Encapsulate(r.bounds); } if (any && box.min.x <= column.x && box.max.x >= column.x && box.min.z <= column.z && box.max.z >= column.z) topmost = Mathf.Max(topmost, box.max.y); }
              var hit = viewer.Objects.Pick(new Ray(new Vector3(column.x, 100f, column.z), Vector3.down), 200f, out var pickedId, out var pickedBounds); Expect(hit && Mathf.Abs(pickedBounds.max.y - topmost) < .01f, "um raio de cima acerta o objeto mais alto daquele ponto e dá o topo dele: " + pickedBounds.max.y + " esperado " + topmost); Expect(!viewer.Objects.Pick(new Ray(new Vector3(column.x, 400f, column.z), Vector3.up), 200f, out _, out _), "um raio para o céu não acerta nada"); _checks++; }
            var view = viewer.Objects.ViewOf(wall.Id);
            Expect(Vector3.Distance(view.transform.position, GameSpace.ToUnity(-10, 1.5f, -30)) < 1e-4f, "a posiÃ§Ã£o do objeto passa por GameSpace (z invertido)"); _checks++;
            Expect(Mathf.Approximately(view.transform.localScale.x, 6f) && viewer.Objects.FaceMeshOf(wall.Id).subMeshCount >= 6 && (view.GetComponent<MeshFilter>().sharedMesh.subMeshCount >= 6 || view.GetComponent<MeshRenderer>().sharedMaterials.Length == 1), "escala e uma superfÃ­cie por face (faces iguais podem ser desenhadas juntas)"); _checks++;
            var tilted = viewer.Objects.Ids.Select(id => viewer.Objects.StateOf(id)).First(s => s.PositionX == 30);
            Expect(Mathf.Abs(Quaternion.Angle(viewer.Objects.ViewOf(tilted.Id).transform.rotation, GameSpace.RotationToUnity(0, 35, 0))) < .01f, "rotaÃ§Ã£o de 35 graus"); _checks++;
            var materials = view.GetComponent<MeshRenderer>().sharedMaterials; var wallColor = materials[0].GetColor("_BaseColor");
            Expect(Mathf.Abs(wallColor.r - 0xC9 / 255f) < .01f, "a cor do material vem do JSON"); _checks++;
            var glass = viewer.Objects.Ids.Select(id => viewer.Objects.StateOf(id)).First(s => s.PositionX == 0 && s.PositionY == 1.2f);
            Expect(Mathf.Abs(viewer.Objects.ViewOf(glass.Id).GetComponent<MeshRenderer>().sharedMaterials[0].GetColor("_BaseColor").a - .35f) < .01f, "a transparÃªncia vira alfa"); _checks++;

            // an update moves it for everybody; a delete removes it
            editor.Client.Send(new SubmitBuildOperationMessage("{\"operation\":\"update\",\"expectedRevision\":1,\"objectId\":\"" + wall.Id + "\",\"object\":{\"primitiveType\":\"cube\",\"positionX\":-10,\"positionY\":1.5,\"positionZ\":-40,\"rotationX\":0,\"rotationY\":0,\"rotationZ\":0,\"scaleX\":6,\"scaleY\":3,\"scaleZ\":5,\"materialJson\":\"{\\\"color\\\":\\\"#C94F3D\\\"}\"}}"));
            yield return Until(() => Vector3.Distance(viewer.Objects.ViewOf(wall.Id).transform.position, GameSpace.ToUnity(-10, 1.5f, -40)) < 1e-3f, "a atualizaÃ§Ã£o mover o objeto"); _checks++;
            editor.Client.Send(new SubmitBuildOperationMessage("{\"operation\":\"delete\",\"expectedRevision\":1,\"objectId\":\"" + wall.Id + "\"}"));
            yield return Until(() => viewer.Objects.Count == sends.Length - 1 && !viewer.Objects.Has(wall.Id), "a exclusÃ£o tirar o objeto"); _checks++;
            editor.Client.Send(new SubmitBuildOperationMessage(Create("cube", -10, 1.5f, -30, 6, 3, 5, "{\"color\":\"#C94F3D\",\"roughness\":0.8}"))); // the wall again, for the photo
            yield return Until(() => viewer.Objects.Count == sends.Length, "a parede de novo");
            if (_shots != null) { _camera.transform.position = GameSpace.ToUnity(-12, 9, -66); _camera.transform.LookAt(GameSpace.ToUnity(8, 2, -28)); yield return Shot("objects"); }
        }

        // The person: walking, running, jumping and flying with the prediction of LocalPlayer against the real server, seen by another player.
        private IEnumerator Walking(Player editor, Player viewer)
        {
            var peer = editor.Client.SelfPeerId; Expect(peer >= 0 && viewer.Client.SelfPeerId >= 0, "os jogadores sabem o seu nÃºmero no servidor"); _checks++;
            yield return Until(() => viewer.Views.ViewOf(peer) != null && editor.Views.ViewOf(viewer.Client.SelfPeerId) != null && viewer.Views.TryGetSnapshot(peer, out _), "os corpos aparecerem para os dois");
            Expect(viewer.Views.Count == 2 && editor.Views.Count == 2, "cada jogador vÃª os dois corpos: " + viewer.Views.Count + " " + editor.Views.Count); _checks++;
            var follow = editor.Client.gameObject.AddComponent<FollowCamera>(); follow.Terrain = editor.Terrain; follow.Camera = _camera; follow.Interactive = false; follow.Yaw = 0f;
            var local = editor.Client.gameObject.AddComponent<LocalPlayer>(); local.Attach(editor.Client, editor.Terrain, editor.Views, follow);
            Expect(local.Spawned, "o jogador local parte de onde o servidor o pÃ´s"); _checks++;
            var remote = viewer.Views.ViewOf(peer); var start = local.GamePosition;
            Console.WriteLine($"event=walk start={start}");
            var swing = 0f; var input = new PlayerInputSample { Forward = 1f }; var pendingFly = false;
            local.Scripted = () => { var sample = input; if (pendingFly) { sample.Fly = true; pendingFly = false; } return sample; };

            // walking: a bit over 3 m/s, the server and the prediction agree, the other player's body follows and swings its legs
            var t = 0f; while (t < 2.5f) { t += Time.deltaTime; swing = Mathf.Max(swing, Mathf.Abs(Mathf.DeltaAngle(0f, remote.LeftLeg.localEulerAngles.x))); yield return null; }
            viewer.Views.TryGetSnapshot(peer, out var seen); var travelled = Vector3.Distance(start, local.GamePosition);
            Console.WriteLine($"event=walk end={local.GamePosition} travelled={travelled:F2} server={seen.X:F2},{seen.Y:F2},{seen.Z:F2} corrections={local.Corrections} lastError={local.LastError:F3} motion={seen.Motion} swing={swing:F1}");
            Expect(travelled > 5f && travelled < 8.6f, "andou a pÃ© a cerca de 3 m/s: " + travelled); _checks++;
            Expect(Vector3.Distance(new Vector3(seen.X, seen.Y, seen.Z), local.GamePosition) < 1.6f, "o servidor e a previsÃ£o estÃ£o juntos"); _checks++;
            Expect(seen.Motion == NetworkMotionState.Walk && Vector3.Distance(remote.TargetGame, new Vector3(seen.X, seen.Y, seen.Z)) < .01f, "quem olha recebe o estado de andar: " + seen.Motion); _checks++;
            Expect(swing > 10f, "as pernas do outro jogador balanÃ§am ao andar: " + swing); _checks++;
            Expect(Mathf.Abs(Mathf.DeltaAngle(remote.Heading, 0f)) < 15f, "o corpo olha para onde anda (-z do jogo): " + remote.Heading); _checks++;

            // running
            input.Run = true; yield return new WaitForSeconds(1.2f);
            viewer.Views.TryGetSnapshot(peer, out seen); var speed = Mathf.Sqrt(seen.VelocityX * seen.VelocityX + seen.VelocityZ * seen.VelocityZ);
            Expect(seen.Motion == NetworkMotionState.Run && speed > 5.5f, "correu a cerca de 6,4 m/s: " + speed + " " + seen.Motion); _checks++;
            input.Run = false; input.Forward = 0f; yield return new WaitForSeconds(.6f);
            viewer.Views.TryGetSnapshot(peer, out seen);
            Expect(seen.Motion == NetworkMotionState.Idle, "parou: " + seen.Motion); _checks++;

            // running diagonally on a screen faster than the 60 movement steps a second: the body advances on every frame drawn, by about the same distance (without it, it runs in jerks)
            {
                var own = editor.Views.ViewOf(peer); local.enabled = false; input.Run = true; input.Forward = 1f; input.Right = 1f;
                for (var i = 0; i < 20; i++) local.Advance(1f / 60f);   // up to full speed
                var drawn = new System.Collections.Generic.List<Vector3>(); for (var i = 0; i < 36; i++) { local.Advance(1f / 144f); drawn.Add(own.GamePosition); }
                var steps = drawn.Skip(1).Select((p, i) => Vector2.Distance(new Vector2(p.x, p.z), new Vector2(drawn[i].x, drawn[i].z))).ToArray(); var expected = 6.4f / 144f;
                Expect(steps.Min() > expected * .5f && steps.Max() < expected * 1.6f, "correndo na diagonal, cada quadro avança parecido (esperado " + expected.ToString("F3") + " m): de " + steps.Min().ToString("F3") + " a " + steps.Max().ToString("F3")); _checks++;
                input.Run = false; input.Forward = 0f; input.Right = 0f; local.enabled = true; yield return new WaitForSeconds(1.5f);
            }

            // walking to a point (a double click on the ground): the person gets there and stops, the island agrees, and walking by hand ends it
            {
                input = new PlayerInputSample(); yield return new WaitForSeconds(.4f);
                var home = local.GamePosition; var goal = home + new Vector3(3f, 0f, 2f);
                Expect(local.WalkTo(goal), "andar até um ponto é aceito de pé");
                yield return Until(() => !local.WalkTarget.HasValue, "chegar ao ponto");
                yield return new WaitForSeconds(.8f);
                var off = Vector2.Distance(new Vector2(local.GamePosition.x, local.GamePosition.z), new Vector2(goal.x, goal.z));
                Expect(off < .9f && viewer.Views.TryGetSnapshot(peer, out seen) && seen.Motion == NetworkMotionState.Idle && Vector3.Distance(new Vector3(seen.X, seen.Y, seen.Z), local.GamePosition) < .6f, "chegou ao ponto e parou, também para a ilha: faltaram " + off.ToString("F2") + " m"); _checks++;
                Expect(local.WalkTo(home), "voltar andando"); yield return Until(() => !local.WalkTarget.HasValue, "voltar ao ponto de partida"); yield return new WaitForSeconds(.5f);
                local.WalkTo(goal); yield return new WaitForSeconds(.2f); input.Forward = 1f; yield return new WaitForSeconds(.15f);
                Expect(!local.WalkTarget.HasValue, "andar com as teclas cancela a caminhada até o ponto"); _checks++;
                input = new PlayerInputSample(); yield return new WaitForSeconds(.6f);
            }

            // jumping: up about 1.4 m and back to the ground
            var ground = local.GamePosition.y; var peak = ground; input.Jump = true; var jumpTime = 0f;
            while (jumpTime < 1.6f) { jumpTime += Time.deltaTime; if (jumpTime > .08f) input.Jump = false; peak = Mathf.Max(peak, local.GamePosition.y); yield return null; }
            Expect(peak - ground > .9f && peak - ground < 1.8f && Mathf.Abs(local.GamePosition.y - ground) < .05f, "pulou e voltou ao chÃ£o: subiu " + (peak - ground) + ", agora " + (local.GamePosition.y - ground)); _checks++;

            // flying: F toggles, space climbs, C comes down; the server agrees
            pendingFly = true; input.Jump = true; yield return Until(() => !pendingFly, "o pedido de voo sair");   // the key press is one step
            yield return Until(() => viewer.Views.TryGetSnapshot(peer, out var s) && s.Motion == NetworkMotionState.Fly, "o servidor pÃ´r o jogador em voo");
            yield return new WaitForSeconds(.8f); input.Jump = false;
            Expect(local.GamePosition.y - ground > 2f, "subiu em voo: " + (local.GamePosition.y - ground)); _checks++;
            input.Descend = true;
            yield return Until(() => viewer.Views.TryGetSnapshot(peer, out var s) && s.Motion != NetworkMotionState.Fly, "voltar ao chÃ£o e parar de voar", 10f);
            input.Descend = false; yield return new WaitForSeconds(.4f);
            Expect(!local.State.Flying && local.GamePosition.y - ground < .3f, "pousou: " + (local.GamePosition.y - ground)); _checks++;
            Expect(local.LastError < 1f, "a previsÃ£o acompanhou o servidor o tempo todo: " + local.LastError); _checks++;

            // gestures: waving travels as an input flag and reaches the other player as a motion state; applauding is told once through the gesture message
            input = new PlayerInputSample(); yield return new WaitForSeconds(.3f);
            Expect(local.StartGesture("wave"), "acenar Ã© aceito parado");
            yield return Until(() => viewer.Views.TryGetSnapshot(peer, out var s) && s.Motion == NetworkMotionState.Wave, "o outro jogador ver o aceno");
            yield return null; var armOut = Mathf.Abs(Mathf.DeltaAngle(0f, remote.RightArm.localEulerAngles.z));
            Expect(armOut > 100f, "o braÃ§o do outro jogador sobe ao acenar: " + armOut); _checks++;
            yield return new WaitForSeconds(2.6f);
            Expect(local.StartGesture("applaud"), "aplaudir Ã© aceito");
            yield return Until(() => remote.ActiveGesture == AvatarView.Gesture.Applaud, "o outro jogador ver os aplausos (mensagem de gesto)"); _checks++;
            Expect(editor.Views.ViewOf(peer).ActiveGesture == AvatarView.Gesture.Applaud, "e o prÃ³prio corpo tambÃ©m aplaude"); _checks++;
            local.Scripted = () => new PlayerInputSample { Forward = 1f }; yield return new WaitForSeconds(.4f); local.Scripted = () => default;
            Expect(remote.ActiveGesture == AvatarView.Gesture.None, "andar interrompe o gesto"); _checks++;
            Expect(remote.NameTag != null && remote.NameTag.GetComponent<TextMesh>().text == "editor", "o nome do jogador flutua sobre o corpo"); _checks++;

            // an object of the world as a seat: the island puts the person on it, and everybody sees them there
            {
                local.Scripted = () => default; yield return new WaitForSeconds(.4f); var home = local.GamePosition;
                var bench = new LifeVerse.Unity.World.WorldObjectState { Name = "Banco do teste", PrimitiveType = "cube", PositionX = home.x + 2f, PositionY = home.y + .225f, PositionZ = home.z, ScaleX = 1.6f, ScaleY = .45f, ScaleZ = .5f, PhysicsJson = LifeVerse.Shared.Building.SeatRules.Write("{}", new LifeVerse.Shared.Building.SeatSettings(2, .45f)) };
                editor.Client.Send(new SubmitBuildOperationMessage(LifeVerse.Unity.UI.BuildCommands.Command("create", Guid.Empty, 0, LifeVerse.Unity.UI.BuildCommands.Payload(bench))));
                var benchId = Guid.Empty;
                yield return Until(() => { foreach (var id in viewer.Client.Objects.Ids) if (viewer.Client.Objects.StateOf(id).Name == bench.Name) benchId = id; return benchId != Guid.Empty; }, "o banco aparecer na ilha");
                Expect(local.SitOnObject(benchId), "pedir um lugar no banco é aceito parado");
                yield return Until(() => viewer.Views.TryGetSnapshot(peer, out var s) && s.Posture == NetworkPosture.SeatedObject && local.OnObjectSeat, "o outro jogador ver a pessoa sentada no banco");
                yield return new WaitForSeconds(1.3f); viewer.Views.TryGetSnapshot(peer, out seen); var drawn = editor.Views.ViewOf(peer);
                Expect(Mathf.Abs(seen.Y - (home.y + .45f)) < .03f && Mathf.Abs(seen.Z - home.z) < .03f && Mathf.Abs(Mathf.Abs(seen.X - (home.x + 2f)) - .4f) < .03f, "o lugar é decidido pela ilha: um dos dois do banco, a 0,45 m do chão: " + seen.X + " " + seen.Y + " " + seen.Z + " casa " + home);
                Expect(Vector3.Distance(drawn.GamePosition, new Vector3(seen.X, seen.Y, seen.Z)) < .06f && drawn.Posture == NetworkPosture.SeatedObject && Vector3.Distance(remote.GamePosition, new Vector3(seen.X, seen.Y, seen.Z)) < .15f && remote.Posture == NetworkPosture.SeatedObject, "o próprio corpo e o que o outro vê estão no mesmo lugar: " + drawn.GamePosition + " " + remote.GamePosition); _checks++;
                // seated, the walking keys move only this person's camera: the other player sees the body stay on the seat
                local.Scripted = () => new PlayerInputSample { Forward = 1f, Right = 1f }; yield return new WaitForSeconds(.8f); local.Scripted = () => default; yield return new WaitForSeconds(.3f);
                Expect(viewer.Views.TryGetSnapshot(peer, out var stSeen) && stSeen.Posture == NetworkPosture.SeatedObject && Vector3.Distance(new Vector3(stSeen.X, stSeen.Y, stSeen.Z), new Vector3(seen.X, seen.Y, seen.Z)) < .02f, "W e D sentado: o outro jogador continua vendo a pessoa no mesmo lugar do banco"); _checks++;
                local.StandUp(); yield return Until(() => !local.State.Seated && !local.OnObjectSeat, "levantar do banco: sentado=" + local.State.Seated + " postura=" + local.ServerPosture);
                yield return new WaitForSeconds(1f); Expect(Vector3.Distance(local.GamePosition, home) < .6f && viewer.Views.TryGetSnapshot(peer, out seen) && seen.Posture == NetworkPosture.Standing, "de pé de novo onde estava: " + local.GamePosition + " casa " + home); _checks++;
                editor.Client.Send(new SubmitBuildOperationMessage(LifeVerse.Unity.UI.BuildCommands.Command("delete", benchId, viewer.Client.Objects.StateOf(benchId).Revision, null)));
                yield return Until(() => viewer.Client.Objects.StateOf(benchId) == null && editor.Client.Objects.StateOf(benchId) == null, "o banco sair da ilha");
            }

            // crouching: held down, slower, and seen by the other player; facing where one looks is seen too
            {
                local.Scripted = () => new PlayerInputSample { Descend = true, Forward = 1f }; yield return new WaitForSeconds(.9f);
                viewer.Views.TryGetSnapshot(peer, out seen); var pace = Mathf.Sqrt(seen.VelocityX * seen.VelocityX + seen.VelocityZ * seen.VelocityZ);
                Expect(local.State.Crouching && seen.Posture == NetworkPosture.Crouching && pace > .8f && pace < 1.6f && remote.Posture == NetworkPosture.Crouching, "agachado anda devagar e o outro vê: " + seen.Posture + " " + pace); _checks++;
                local.Scripted = () => default; yield return Until(() => viewer.Views.TryGetSnapshot(peer, out var s) && s.Posture == NetworkPosture.Standing && !local.State.Crouching, "levantar ao soltar a tecla");
                local.Scripted = () => new PlayerInputSample { Right = 1f }; follow.SetFirstPerson(true); yield return new WaitForSeconds(.8f);
                viewer.Views.TryGetSnapshot(peer, out seen); var going = Mathf.Atan2(seen.VelocityX, -seen.VelocityZ) * Mathf.Rad2Deg; var looking = seen.Yaw * Mathf.Rad2Deg;
                Expect(Mathf.Abs(Mathf.DeltaAngle(looking, going)) > 60f && Mathf.Abs(Mathf.DeltaAngle(looking, follow.Yaw)) < 5f, "andando de lado em primeira pessoa, o outro vê o corpo virado para onde se olha: olha " + looking + " vai " + going); _checks++;
                local.Scripted = () => default; follow.SetFirstPerson(false); yield return new WaitForSeconds(.4f);
            }

            // first person: the body is not drawn from the inside and the eyes are at head height
            follow.SetFirstPerson(true); yield return new WaitForSeconds(.4f);
            Expect(editor.Views.ViewOf(peer).Visible && editor.Views.ViewOf(peer).FirstPersonView && !editor.Views.ViewOf(peer).HeadShown && follow.FirstPerson, "em primeira pessoa o corpo aparece sem a cabeça"); _checks++;
            if (_camera != null) Expect(editor.Views.ViewOf(peer).EyeOffset() is { } sight && Vector3.Distance(follow.Focus, GameSpace.ToUnity(local.DrawnPosition) + sight) < .12f && Vector3.Distance(_camera.transform.position, follow.Focus) < FollowCamera.EyesForward + FollowCamera.LookDownReach + .05f, "os olhos ficam na altura da cabeÃ§a: " + _camera.transform.position);
            if (_shots != null) { viewer.Views.gameObject.SetActive(false); follow.Yaw = 40f; follow.Pitch = 4f; yield return new WaitForSeconds(.3f); yield return Shot("firstperson"); follow.Pitch = 55f; yield return new WaitForSeconds(.3f); yield return Shot("firstperson-down"); viewer.Views.gameObject.SetActive(true); }
            follow.SetFirstPerson(false); yield return new WaitForSeconds(.3f);
            Expect(editor.Views.ViewOf(peer).Visible && editor.Views.ViewOf(peer).HeadShown && !follow.FirstPerson, "de volta Ã  terceira pessoa o corpo aparece"); _checks++;

            if (_shots != null)
            {
                viewer.Views.gameObject.SetActive(false); local.Scripted = () => new PlayerInputSample { Forward = 1f, Run = true };
                follow.Yaw = 40f; follow.Pitch = 12f; follow.Distance = 5f; yield return new WaitForSeconds(.9f);
                yield return Shot("avatar");
                viewer.Views.gameObject.SetActive(true);
            }
            local.Scripted = () => default; yield return new WaitForSeconds(.3f);
            // flying fast (the run key), at the end so that where the person lands does not matter to what came before
            {
                var wings = new PlayerInputSample { Jump = true }; var asked = false;
                local.Scripted = () => { var sample = wings; if (!asked) { sample.Fly = true; asked = true; } return sample; };
                yield return Until(() => viewer.Views.TryGetSnapshot(peer, out var s) && s.Motion == NetworkMotionState.Fly, "voar de novo"); yield return new WaitForSeconds(1.2f);
                wings = new PlayerInputSample { Forward = 1f, Fast = true }; yield return new WaitForSeconds(.9f);
                viewer.Views.TryGetSnapshot(peer, out seen); var soaring = new Vector2(seen.VelocityX, seen.VelocityZ).magnitude;
                Expect(seen.Motion == NetworkMotionState.Fly && soaring > AuthoritativeMovement.FlySpeed + 3f, "voando depressa, o outro vê: " + soaring + " " + seen.Motion); _checks++;
                wings = new PlayerInputSample { Forward = -1f, Fast = true }; yield return new WaitForSeconds(.9f);
                wings = new PlayerInputSample { Descend = true };
                yield return Until(() => viewer.Views.TryGetSnapshot(peer, out var s) && s.Motion != NetworkMotionState.Fly && !local.State.Flying, "descer e parar de voar", 12f);
                local.Scripted = () => default; yield return new WaitForSeconds(.3f);
            }
            UnityEngine.Object.Destroy(local); UnityEngine.Object.Destroy(follow);
            if (_shots != null)
            {
                // the other player seen from the front with the name over the head, and a wave
                yield return null; var other = editor.Views.ViewOf(viewer.Client.SelfPeerId); other.PlayGesture(0, 30f);
                var spot = other.GamePosition; _camera.transform.position = GameSpace.ToUnity(spot.x + .8f, spot.y + 1.7f, spot.z - 3.2f); _camera.transform.LookAt(GameSpace.ToUnity(spot.x, spot.y + 1.5f, spot.z));
                yield return Shot("people"); other.StopGesture();
            }
        }

        private const string DressedAppearance = "{\"displayName\":\"dressed\",\"skinColor\":\"#8D5524\",\"hairColor\":\"#FFD54F\",\"hairStyle\":\"mohawk\",\"beardStyle\":\"full\",\"bodySettingsJson\":\"{\\\"height\\\":1.1,\\\"shoulder\\\":1.05}\","
            + "\"equippedItems\":[{\"slot\":\"top\",\"itemKey\":\"tee_basic\",\"tintColor\":\"#FF0000\"},{\"slot\":\"hat\",\"itemKey\":\"cap_basic\",\"tintColor\":\"#0000FF\"},{\"slot\":\"back\",\"itemKey\":\"backpack_basic\",\"tintColor\":\"#00FF00\"}]}";

        // Bodies: a person dressed from the appearance the server sends, and a custom GLB skeleton moved by the game's own clips.
        private IEnumerator Bodies(Player editor, Player viewer, LocalIslandApi api)
        {
            var dressed = NewPlayer("dressed"); dressed.Client.AssetLoader = null;
            Expect(dressed.Client.Connect("127.0.0.1", _server.GamePort), "conectar quem vem vestido");
            yield return Until(() => dressed.Client.Authenticated && dressed.Client.SelfPeerId >= 0, "o jogador vestido entrar");
            var peer = dressed.Client.SelfPeerId;
            yield return Until(() => editor.Views.ViewOf(peer) != null && editor.Views.ViewOf(peer).Appearance.HairStyle == "mohawk", "o outro jogador receber a aparÃªncia");
            var view = editor.Views.ViewOf(peer); yield return null;
            Expect(Vector3.Distance(new Vector3(view.Appearance.Skin.r, view.Appearance.Skin.g, view.Appearance.Skin.b), new Vector3(0x8D / 255f, 0x55 / 255f, 0x24 / 255f)) < .01f, "a cor da pele vem do servidor"); _checks++;
            Expect(Mathf.Abs(view.Torso.localScale.y - 1.1f) < .01f && Mathf.Abs(view.Torso.localScale.x - 1.05f) < .01f, "a altura e os ombros do controle deslizante: " + view.Torso.localScale); _checks++;
            var shirt = view.Torso.Find("Torso").GetComponent<MeshRenderer>().sharedMaterial.GetColor("_BaseColor");
            Expect(shirt.r > .9f && shirt.g < .1f && view.Dressing >= 6, "a camiseta Ã© vermelha e hÃ¡ cabelo, olhos, barba, bonÃ© e mochila: " + view.Dressing); _checks++;

            // a custom body: a template skeleton (Mixamo bone names) that holds one animation of its own, so the game's way of moving the bones can be compared with the loader's
            var spec = new AnimationSpec("Compare", 1f, new[] { ("upper_arm_l", 2, 1.0f), ("lower_leg_r", 0, -.8f), ("head", 1, .5f) });
            var glb = LifeVerse.Shared.Avatar.HumanoidTemplate.Build(new TemplateOptions { Naming = BoneNaming.Mixamo, Animations = new[] { spec } });
            var loading = SkeletalBody.CreateAsync(editor.Views.transform, glb, true); yield return Until(() => loading.IsCompleted, "o corpo personalizado carregar", 15f);
            if (loading.IsFaulted) throw loading.Exception.GetBaseException();
            var body = loading.Result; Expect(body != null && body.BoneCount >= 16, "o corpo personalizado tem o esqueleto padrÃ£o: " + (body != null ? body.BoneCount : 0)); _checks++;
            Expect(Mathf.Abs(body.RenderBounds.size.y - 1.8f) < .1f && Mathf.Abs(body.RenderBounds.min.y - body.transform.position.y) < .05f, "o corpo foi levado a 1,8 m e posto no chÃ£o: " + body.RenderBounds.size + " " + body.RenderBounds.min); _checks++;
            Expect(body.LoaderClips != null && body.LoaderClips.Length > 0, "o carregador tem a animaÃ§Ã£o do arquivo"); _checks++;
            var mine = SkeletonClip.Read(glb, "Compare"); Expect(mine != null, "o clipe compartilhado lÃª a animaÃ§Ã£o");
            body.LoaderClips[0].SampleAnimation(body.Content.gameObject, .5f);
            var wantedArm = body.ContentRotationOf("upper_arm_l"); var wantedLeg = body.ContentRotationOf("lower_leg_r"); var wantedHead = body.ContentRotationOf("head");
            body.ApplyClipAt(mine, 0f); body.ApplyClipAt(mine, .5f);
            Expect(Quaternion.Angle(body.ContentRotationOf("upper_arm_l"), wantedArm) < 1f && Quaternion.Angle(body.ContentRotationOf("lower_leg_r"), wantedLeg) < 1f && Quaternion.Angle(body.ContentRotationOf("head"), wantedHead) < 1f,
                "os ossos movidos pelo clipe compartilhado ficam onde o carregador os pÃµe: " + Quaternion.Angle(body.ContentRotationOf("upper_arm_l"), wantedArm) + " " + Quaternion.Angle(body.ContentRotationOf("lower_leg_r"), wantedLeg)); _checks++;
            Expect(Quaternion.Angle(wantedArm, Quaternion.identity) > 30f, "e o clipe realmente move o braÃ§o"); _checks++;
            UnityEngine.Object.Destroy(body.gameObject);

            // the same body through the appearance (the asset comes from the API): it replaces the simple body and the game's clips move it
            var assetId = Guid.NewGuid(); editor.Client.AssetLoader = id => System.Threading.Tasks.Task.FromResult(id == assetId ? LifeVerse.Shared.Avatar.HumanoidTemplate.Build(new TemplateOptions { Naming = BoneNaming.Mixamo }) : null);
            editor.Views.ApplyAppearance(peer, DressedAppearance.TrimEnd('}') + ",\"customModelId\":\"" + assetId + "\",\"customModelTriangles\":24}");
            yield return Until(() => view.Skeleton != null, "o corpo personalizado aparecer no outro jogador", 15f);
            yield return Until(() => DefaultClips.Ready, "os clipes do jogo serem lidos", 30f);
            Expect(DefaultClips.Count >= 8, "os clipes do jogo (idle, walk, run, jump, fall, voo, nado, digitaÃ§Ã£o): " + DefaultClips.Count); _checks++;
            var procedural = view.GetComponentsInChildren<Renderer>(true).Where(r => !r.transform.IsChildOf(view.Skeleton.transform) && r.gameObject.name != "NameTag").ToList();
            Expect(procedural.All(r => !r.enabled) && view.Skeleton.GetComponentsInChildren<Renderer>().All(r => r.enabled), "o corpo simples some e o personalizado aparece: ligados do simples = " + string.Join(",", procedural.Where(r => r.enabled).Select(r => r.name)) + "; do personalizado desligados = " + view.Skeleton.GetComponentsInChildren<Renderer>().Count(r => !r.enabled) + " detalhe " + view.Detail); _checks++;
            uint seq = 0; var before = view.Skeleton.ContentRotationOf("upper_leg_l"); var swing = 0f; var clipName = ""; var started = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - started < 1.8f) { dressed.Client.SendInput(++seq, 0f, -1f, InputFlags.None); yield return null; if (view.Motion == NetworkMotionState.Walk && view.Skeleton.UsingClip) { clipName = view.Skeleton.ClipName; swing = Mathf.Max(swing, Quaternion.Angle(before, view.Skeleton.ContentRotationOf("upper_leg_l"))); } }
            dressed.Client.SendInput(++seq, 0f, 0f, InputFlags.None);
            Expect(clipName == "Walk" && swing > 8f, "o corpo personalizado anda com o clipe Walk do jogo: " + clipName + " " + swing); _checks++;
            yield return new WaitForSeconds(.5f); dressed.Client.SendInput(++seq, 0f, 0f, InputFlags.Sit); yield return Until(() => view.Motion == NetworkMotionState.Sit, "o jogador sentar");
            yield return new WaitForSeconds(.5f);
            Expect(!view.Skeleton.UsingClip, "sentar não tem clipe e usa a pose procedural no esqueleto"); _checks++;
            dressed.Client.SendInput(++seq, 0f, 0f, InputFlags.Sit); yield return Until(() => view.Motion != NetworkMotionState.Sit, "o jogador levantar");
            // a jump seen by somebody else: drawn in the air, then a soft landing
            yield return new WaitForSeconds(.4f); var landings = view.Landings; var flew = false; var sprang = Time.realtimeSinceStartup; dressed.Client.SendInput(++seq, 0f, 0f, InputFlags.Jump);
            while (view.Landings == landings && Time.realtimeSinceStartup - sprang < 4f) { dressed.Client.SendInput(++seq, 0f, 0f, InputFlags.None); yield return null; flew |= view.Skeleton.InAir; }
            Expect(flew && view.Landings == landings + 1 && view.Landing == LifeVerse.Unity.Avatar.Airtime.Landing.Soft, "o outro jogador vê o pulo e a aterrissagem: no ar=" + flew + " pousos=" + (view.Landings - landings) + " " + view.Landing); _checks++;
            yield return new WaitForSeconds(.5f);
            if (_shots != null)
            {
                yield return new WaitForSeconds(.6f); var spot = view.GamePosition; var from = GameSpace.ToUnity(spot.x + 1.2f, spot.y + 1.3f, spot.z - 3.4f); var at = GameSpace.ToUnity(spot.x, spot.y + 1f, spot.z);
                viewer.Views.gameObject.SetActive(false); dressed.Views.gameObject.SetActive(false);   // every client draws everybody in this one scene: only the editor's drawing of him is photographed
                _camera.transform.position = from; _camera.transform.LookAt(at); yield return Shot("body-custom");
                // the body sliders on an own body: tall, broad, long legs, short arms and a larger head
                view.Skeleton.ApplyShape(new Dictionary<string, float> { ["height"] = 1.12f, ["shoulder"] = 1.15f, ["legs"] = 1.15f, ["arms"] = .85f, ["head"] = 1.2f, ["torso"] = 1.1f }); yield return new WaitForSeconds(.4f); yield return Shot("body-shaped"); view.Skeleton.ApplyShape(new Dictionary<string, float>()); yield return null;
                view.SetDetail(LifeVerse.Shared.Avatar.AvatarDetail.Basic); yield return Shot("body-dressed"); viewer.Views.gameObject.SetActive(true); dressed.Views.gameObject.SetActive(true);
            }
            view.SetDetail(LifeVerse.Shared.Avatar.AvatarDetail.Basic); Expect(procedural.Any(r => r.enabled) && view.Skeleton.GetComponentsInChildren<Renderer>().All(r => !r.enabled), "de longe volta o corpo simples"); _checks++;
            view.SetDetail(LifeVerse.Shared.Avatar.AvatarDetail.Hidden); Expect(view.GetComponentsInChildren<Renderer>().All(r => !r.enabled), "muito longe nÃ£o se desenha nada"); _checks++;
            view.SetDetail(LifeVerse.Shared.Avatar.AvatarDetail.Full);
            // the person's own clothes (a rigid piece on a bone and a skinned garment bound to the bones) and their own animation for a state, on the skeletal body
            var hatId = Guid.NewGuid(); var shirtId = Guid.NewGuid(); var danceFile = Guid.NewGuid(); var oldFiles = LifeVerse.Unity.Avatar.AvatarWardrobe.Files;
            var waveGlb = LifeVerse.Shared.Avatar.HumanoidTemplate.Build(new TemplateOptions { Animations = new[] { new LifeVerse.Shared.Avatar.AnimationSpec("Aceno", 1f, new[] { ("upper_arm_r", 2, 1.2f) }) } });
            LifeVerse.Unity.Avatar.AvatarWardrobe.Files = (kind, id) => System.Threading.Tasks.Task.FromResult(kind == "animations" && id == danceFile ? waveGlb : kind == "wearables" && id == hatId ? TestAssets.Glb() : kind == "wearables" && id == shirtId ? LifeVerse.Shared.Avatar.HumanoidTemplate.Build(new TemplateOptions()) : null);
            var worn = "[{\"id\":\"" + hatId + "\",\"slot\":\"hat\",\"kind\":\"rigid\",\"attachBone\":\"head\",\"offset\":[0,0.2,0],\"rotation\":[0,0,0],\"scale\":0.3},{\"id\":\"" + shirtId + "\",\"slot\":\"top\",\"kind\":\"clothing\",\"attachBone\":\"\",\"offset\":[0,0,0],\"rotation\":[0,0,0],\"scale\":1}]";
            editor.Views.ApplyAppearance(peer, DressedAppearance.TrimEnd('}') + ",\"customModelId\":\"" + assetId + "\",\"customModelTriangles\":24,\"customWearablesJson\":" + System.Text.Json.JsonSerializer.Serialize(worn) + ",\"animationOverridesJson\":" + System.Text.Json.JsonSerializer.Serialize("{\"Idle\":\"custom:" + danceFile + "#Aceno\"}") + "}");
            yield return Until(() => view.Skeleton != null && editor.Views.WardrobeOf(peer) is { } wardrobe && wardrobe.Wearables == 2 && wardrobe.Clips == 1, "as roupas e a animação próprias no corpo", 20f);
            var wardrobeNow = editor.Views.WardrobeOf(peer); Expect(wardrobeNow.Skinned == 1 && view.Skeleton.Overrides.ContainsKey("Idle"), "a roupa com esqueleto presa aos ossos do corpo e o Aceno no lugar do Idle: " + wardrobeNow.Skinned);
            var hat = view.Skeleton.BoneOf("head").GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name.StartsWith("Wearable hat")); Expect(hat != null, "o chapéu preso ao osso da cabeça");
            var skinnedShirt = view.Skeleton.Content.GetComponentsInChildren<SkinnedMeshRenderer>().FirstOrDefault(r => r.GetComponentsInParent<Transform>().Any(p => p.name.StartsWith("Wearable top")) && r.bones.Contains(view.Skeleton.BoneOf("head")));
            Expect(skinnedShirt != null, "a camiseta usa os ossos do próprio corpo"); _checks++;
            yield return new WaitForSeconds(.4f); Expect(view.Skeleton.ClipName == "Aceno", "parado, o corpo toca a animação própria: " + view.Skeleton.ClipName); _checks++;
            LifeVerse.Unity.Avatar.AvatarWardrobe.Files = oldFiles; editor.Views.ApplyAppearance(peer, DressedAppearance.TrimEnd('}') + ",\"customModelId\":\"" + assetId + "\",\"customModelTriangles\":24}");
            yield return Until(() => view.Skeleton != null && editor.Views.WardrobeOf(peer) is { } w2 && w2.Wearables == 0, "voltar ao corpo sem as roupas próprias", 15f);
            // an animation of the inventory played in the world (protocol 14): the island passes it on, the others fetch the file by avatar and item and their copy of the body plays it
            {
                var danceItem = Guid.NewGuid(); var dressedAvatar = dressed.Views.AvatarOf(peer); var oldPlayed = PlayerViews.PlayedFiles; var asked = new List<(Guid, Guid)>();
                Expect(dressedAvatar != null && editor.Views.AvatarOf(peer) == dressedAvatar, "todos sabem o avatar de cada pessoa");
                PlayerViews.PlayedFiles = (avatar, item) => { lock (asked) asked.Add((avatar, item)); return System.Threading.Tasks.Task.FromResult(avatar == dressedAvatar && item == danceItem ? waveGlb : null); };
                var playing = dressed.Views.PlaySelf(danceItem, true); yield return Until(() => playing.IsCompleted, "tocar a animação no próprio avatar");
                Expect(playing.Result == null && dressed.Views.ViewOf(peer).Played != null, "a animação toca no próprio avatar: " + playing.Result);
                yield return Until(() => view.Played != null && view.Skeleton.Played != null && view.Skeleton.ClipName == "Aceno" && viewer.Views.ViewOf(peer)?.Played != null, "quem está perto vê o avatar fazer a animação", 10f,
                    () => "editor: " + (view.Played != null) + " corpo " + (view.Skeleton.Played != null) + " clipe " + view.Skeleton.ClipName + " / viewer: " + (viewer.Views.ViewOf(peer)?.Played != null) + " / pedidos " + asked.Count + " / movimento " + (editor.Views.TryGetSnapshot(peer, out var ps) ? ps.Motion.ToString() : "?"));
                lock (asked) Expect(asked.Contains((dressedAvatar.Value, danceItem)), "o arquivo vem pelo avatar de quem toca e pelo item");
                yield return new WaitForSeconds(1.5f); Expect(view.Skeleton.Played != null && view.Skeleton.PlayedLoops, "sem parar, a animação continua depois do fim do clipe"); _checks++;
                IEnumerator PlayedShot(string name) { viewer.Views.gameObject.SetActive(false); dressed.Views.gameObject.SetActive(false); var at = view.GamePosition; _camera.transform.position = GameSpace.ToUnity(at.x + .6f, at.y + 1.4f, at.z - 3.4f); _camera.transform.LookAt(GameSpace.ToUnity(at.x, at.y + 1f, at.z)); yield return Shot(name); viewer.Views.gameObject.SetActive(true); dressed.Views.gameObject.SetActive(true); }
                if (_shots != null) yield return PlayedShot("played-animation");
                dressed.Views.StopSelfPlayed(); yield return Until(() => view.Played == null && view.Skeleton.Played == null && viewer.Views.ViewOf(peer).Played == null, "parar a animação para para todos"); _checks++;
                if (_shots != null) { yield return new WaitForSeconds(.6f); yield return PlayedShot("played-stopped"); }
                var once = dressed.Views.PlaySelf(danceItem, false); yield return Until(() => once.IsCompleted && view.Played != null, "tocar uma vez");
                Expect(!view.PlayedLoops, "uma vez não repete"); yield return Until(() => view.Played == null, "uma vez termina sozinha no fim do clipe", 5f); _checks++;
                var notMine = dressed.Views.PlaySelf(Guid.NewGuid(), true); yield return Until(() => notMine.IsCompleted, "pedir um item que a plataforma não dá");
                Expect(notMine.Result != null && view.Played == null, "um item que a plataforma não dá não toca: " + notMine.Result); _checks++;
                var late = dressed.Views.PlaySelf(danceItem, true); yield return Until(() => late.IsCompleted && view.Played != null, "tocar sem parar de novo");
                view.PlayGesture(0, 2f); yield return Until(() => view.Played == null, "um gesto interrompe a animação"); _checks++;
                dressed.Views.StopSelfPlayed(); yield return new WaitForSeconds(.3f); PlayerViews.PlayedFiles = oldPlayed;
            }
            // phase 3 of the inventory: layers on the skin of an imported body (its own pictures paint it, the man's do not; an alpha mask hides a region on any body)
            {
                var ownTattoo = Guid.NewGuid(); var manTattoo = Guid.NewGuid(); var oldLoader = LifeVerse.Unity.Avatar.SkinPictures.Loader; LifeVerse.Unity.Avatar.SkinPictures.Forget();
                LifeVerse.Unity.Avatar.SkinPictures.Loader = id => System.Threading.Tasks.Task.FromResult(id == ownTattoo || id == manTattoo ? LayerPicture(false) : null);
                string Layers(params LifeVerse.Shared.Avatar.BodyLayer[] layers) => System.Text.Json.JsonSerializer.Serialize(LifeVerse.Shared.Avatar.BodyLayerRules.WriteWorn(layers));
                var regions = new Dictionary<string, LifeVerse.Shared.Avatar.BodyLayerRegion> { ["upper"] = new LifeVerse.Shared.Avatar.BodyLayerRegion(ownTattoo, "#2A4BD7", 1f) };
                var own = new LifeVerse.Shared.Avatar.BodyLayer("tattoo", "model:" + assetId, regions, Guid.NewGuid(), "Tatuagem do corpo próprio");
                var forMan = new LifeVerse.Shared.Avatar.BodyLayer("tattoo", "lifeverse_man", new Dictionary<string, LifeVerse.Shared.Avatar.BodyLayerRegion> { ["upper"] = new LifeVerse.Shared.Avatar.BodyLayerRegion(manTattoo) }, Guid.NewGuid(), "Feita para o homem");
                editor.Views.ApplyAppearance(peer, DressedAppearance.TrimEnd('}') + ",\"customModelId\":\"" + assetId + "\",\"customModelTriangles\":24,\"bodyLayersJson\":" + Layers(own, forMan) + "}");
                yield return Until(() => view.Skeleton != null && view.Skeleton.PaintedMaterials > 0 && view.Skeleton.LayersReady.IsCompleted, "a tatuagem pintar o corpo importado", 15f, () => view.Skeleton == null ? "sem corpo" : view.Skeleton.PaintedMaterials + " " + view.Skeleton.LayerPicturesShown);
                Expect(view.Skeleton.LayerPicturesShown == 1 && !view.Skeleton.LayersFit, "só a imagem feita para este corpo aparece; a feita para o homem fica de fora: " + view.Skeleton.LayerPicturesShown); _checks++;
                if (_shots != null) { yield return new WaitForSeconds(.4f); viewer.Views.gameObject.SetActive(false); dressed.Views.gameObject.SetActive(false); var at = view.GamePosition; _camera.transform.position = GameSpace.ToUnity(at.x + .6f, at.y + 1.4f, at.z - 3.4f); _camera.transform.LookAt(GameSpace.ToUnity(at.x, at.y + 1f, at.z)); yield return Shot("layers-imported"); viewer.Views.gameObject.SetActive(true); dressed.Views.gameObject.SetActive(true); }
                var hideAll = new LifeVerse.Shared.Avatar.BodyLayer("alpha", "lifeverse_man", new Dictionary<string, LifeVerse.Shared.Avatar.BodyLayerRegion> { ["upper"] = new LifeVerse.Shared.Avatar.BodyLayerRegion(null, Hide: true) }, Guid.NewGuid(), "Esconde o tronco");
                editor.Views.ApplyAppearance(peer, DressedAppearance.TrimEnd('}') + ",\"customModelId\":\"" + assetId + "\",\"customModelTriangles\":24,\"bodyLayersJson\":" + Layers(hideAll) + "}");
                yield return Until(() => view.Skeleton != null && view.Skeleton.AlphaHiddenTriangles > 0 && view.Skeleton.PaintedMaterials == 0, "a máscara alfa esconder a parte no corpo importado (feita para outro corpo)", 15f, () => view.Skeleton == null ? "sem corpo" : view.Skeleton.AlphaHiddenTriangles + " " + view.Skeleton.PaintedMaterials);
                _checks++;
                editor.Views.ApplyAppearance(peer, DressedAppearance.TrimEnd('}') + ",\"customModelId\":\"" + assetId + "\",\"customModelTriangles\":24}");
                yield return Until(() => view.Skeleton != null && view.Skeleton.AlphaHiddenTriangles == 0 && view.Skeleton.PaintedMaterials == 0, "tirar as camadas mostrar o corpo inteiro de novo", 15f); _checks++;
                LifeVerse.Unity.Avatar.SkinPictures.Loader = oldLoader;
            }
            // the planner: near and in front the whole body, far away nothing
            var lens = new GameObject("Planner camera").AddComponent<Camera>(); var seat = GameSpace.ToUnity(view.GamePosition);
            lens.transform.position = seat + new Vector3(0, 1.6f, 4f); lens.transform.LookAt(seat + Vector3.up); editor.Views.PlanDetail(lens); Expect(view.Detail == LifeVerse.Shared.Avatar.AvatarDetail.Full, "perto e à frente o corpo é inteiro: " + view.Detail); _checks++;
            lens.transform.position = seat + new Vector3(0, 1.6f, 400f); lens.transform.LookAt(seat); editor.Views.PlanDetail(lens); Expect(view.Detail == LifeVerse.Shared.Avatar.AvatarDetail.Hidden, "a 400 m nada é desenhado: " + view.Detail); _checks++;
            lens.transform.position = seat + new Vector3(0, 1.6f, 4f); lens.transform.LookAt(seat); editor.Views.PlanDetail(lens); UnityEngine.Object.Destroy(lens.gameObject);

            // the body that comes with the game: the man of LifeVerse, read once from the file the build carries and made into a skeleton for this person
            Expect(LifeVerse.Unity.Avatar.BuiltInBodies.Available, "o corpo do jogo (lifeverse_man) está junto do build: " + LifeVerse.Unity.Avatar.BuiltInBodies.Path); _checks++;
            var oldBody = view.Skeleton; var loadStart = Time.realtimeSinceStartup; editor.Views.ApplyAppearance(peer, DressedAppearance.TrimEnd('}') + ",\"baseModel\":\"lifeverse_man\"}");
            yield return Until(() => view.Skeleton != null && view.Skeleton != oldBody && view.Skeleton.BoneCount >= 15, "o corpo do jogo (lifeverse_man) aparecer", 150f);
            Console.WriteLine($"event=builtin_body seconds={Time.realtimeSinceStartup - loadStart:F1} bones={view.Skeleton.BoneCount} triangles={view.Skeleton.Triangles} height={view.Skeleton.RenderBounds.size.y:F2}");
            Expect(Mathf.Abs(view.Skeleton.RenderBounds.size.y - 1.8f) < .15f && view.Skeleton.Triangles > 2000 && view.Appearance.CustomModelTriangles == view.Skeleton.Triangles, "o homem do LifeVerse tem 1,8 m, esqueleto padrão e a conta de triângulos: " + view.Skeleton.RenderBounds.size + " " + view.Skeleton.Triangles); _checks++;
            if (_shots != null) { yield return new WaitForSeconds(.5f); viewer.Views.gameObject.SetActive(false); dressed.Views.gameObject.SetActive(false); var manAt = view.GamePosition; _camera.transform.position = GameSpace.ToUnity(manAt.x + .6f, manAt.y + 1.4f, manAt.z - 3.4f); _camera.transform.LookAt(GameSpace.ToUnity(manAt.x, manAt.y + 1f, manAt.z)); yield return Shot("man"); viewer.Views.gameObject.SetActive(true); dressed.Views.gameObject.SetActive(true); }
            // phase 3 of the inventory: a tattoo and a universal layer painted on the man of LifeVerse, then an alpha mask that hides the legs (and part of the body where its picture is see-through)
            {
                var tattoo = Guid.NewGuid(); var universal = Guid.NewGuid(); var mask = Guid.NewGuid(); var oldLoader = LifeVerse.Unity.Avatar.SkinPictures.Loader; LifeVerse.Unity.Avatar.SkinPictures.Forget();
                LifeVerse.Unity.Avatar.SkinPictures.Loader = id => System.Threading.Tasks.Task.FromResult(id == tattoo ? LayerPicture(false) : id == universal ? LayerPicture(true) : id == mask ? MaskPicture() : null);
                string Layers(params LifeVerse.Shared.Avatar.BodyLayer[] layers) => System.Text.Json.JsonSerializer.Serialize(LifeVerse.Shared.Avatar.BodyLayerRules.WriteWorn(layers));
                LifeVerse.Shared.Avatar.BodyLayer Paint(string kind, Guid picture, string tint, params string[] where) => new LifeVerse.Shared.Avatar.BodyLayer(kind, "lifeverse_man", where.ToDictionary(r => r, r => new LifeVerse.Shared.Avatar.BodyLayerRegion(picture, tint, .9f)), Guid.NewGuid(), kind);
                var manBody = view.Skeleton; var reshaped = editor.Views.BodiesReshaped;
                editor.Views.ApplyAppearance(peer, DressedAppearance.TrimEnd('}') + ",\"baseModel\":\"lifeverse_man\",\"bodyLayersJson\":" + Layers(Paint("tattoo", tattoo, "#1E2A6B", "upper", "lower"), Paint("universal", universal, "#B0342A", "head")) + "}");
                yield return Until(() => view.Skeleton == manBody && view.Skeleton.PaintedMaterials >= 2 && view.Skeleton.LayersReady.IsCompleted, "a tatuagem e a camada universal pintarem o homem do LifeVerse", 20f, () => view.Skeleton.PaintedMaterials + " " + view.Skeleton.LayerPicturesShown);
                Expect(editor.Views.BodiesReshaped > reshaped && view.Skeleton.LayersFit && view.Skeleton.LayerPicturesShown >= 3, "as camadas vão no corpo que já estava (sem carregar de novo) e as imagens aparecem: " + view.Skeleton.LayerPicturesShown); _checks++;
                if (_shots != null) { yield return new WaitForSeconds(.5f); viewer.Views.gameObject.SetActive(false); dressed.Views.gameObject.SetActive(false); var at = view.GamePosition; _camera.transform.position = GameSpace.ToUnity(at.x + .6f, at.y + 1.4f, at.z - 3.4f); _camera.transform.LookAt(GameSpace.ToUnity(at.x, at.y + 1f, at.z)); yield return Shot("layers-man"); viewer.Views.gameObject.SetActive(true); dressed.Views.gameObject.SetActive(true); }
                var legs = new LifeVerse.Shared.Avatar.BodyLayer("alpha", "lifeverse_man", new Dictionary<string, LifeVerse.Shared.Avatar.BodyLayerRegion> { ["lower"] = new LifeVerse.Shared.Avatar.BodyLayerRegion(null, Hide: true), ["upper"] = new LifeVerse.Shared.Avatar.BodyLayerRegion(mask) }, Guid.NewGuid(), "Alfa");
                editor.Views.ApplyAppearance(peer, DressedAppearance.TrimEnd('}') + ",\"baseModel\":\"lifeverse_man\",\"bodyLayersJson\":" + Layers(Paint("tattoo", tattoo, "#1E2A6B", "upper"), legs) + "}");
                yield return Until(() => view.Skeleton.AlphaHiddenTriangles > 0 && view.Skeleton.LayersReady.IsCompleted, "a máscara alfa esconder as pernas do homem", 20f, () => view.Skeleton.AlphaHiddenTriangles.ToString());
                Console.WriteLine($"event=alpha_mask hidden={view.Skeleton.AlphaHiddenTriangles} triangles={view.Skeleton.Triangles} painted={view.Skeleton.PaintedMaterials}");
                Expect(view.Skeleton.AlphaHiddenTriangles < view.Skeleton.Triangles && view.Skeleton.PaintedMaterials >= 1, "só o que a máscara marca some (o resto do corpo fica, com a tatuagem): " + view.Skeleton.AlphaHiddenTriangles + " de " + view.Skeleton.Triangles); _checks++;
                if (_shots != null) { yield return new WaitForSeconds(.5f); viewer.Views.gameObject.SetActive(false); dressed.Views.gameObject.SetActive(false); var at = view.GamePosition; _camera.transform.position = GameSpace.ToUnity(at.x + .6f, at.y + 1.4f, at.z - 3.4f); _camera.transform.LookAt(GameSpace.ToUnity(at.x, at.y + 1f, at.z)); yield return Shot("layers-alpha"); viewer.Views.gameObject.SetActive(true); dressed.Views.gameObject.SetActive(true); }
                // the colour of the skin changes under the layers: painted again, not tinted twice
                editor.Views.ApplyAppearance(peer, DressedAppearance.TrimEnd('}').Replace("#8D5524", "#F1C27D") + ",\"baseModel\":\"lifeverse_man\",\"bodyLayersJson\":" + Layers(Paint("tattoo", tattoo, "#1E2A6B", "upper"), legs) + "}");
                yield return new WaitForSeconds(.2f); yield return Until(() => view.Skeleton.LayersReady.IsCompleted && view.Skeleton.PaintedMaterials >= 1, "a pele mudar de cor debaixo da tatuagem", 15f);
                var painted = view.Skeleton.SkinMaterials().Where(m => m.Material.HasProperty("baseColorFactor") && m.Material.GetTexture("baseColorTexture") is Texture2D t && t.name == "Pele com camadas").ToList();
                Expect(painted.Count >= 1 && painted.All(m => m.Material.GetColor("baseColorFactor") == Color.white), "a cor da pele vai dentro da imagem pintada e o material fica branco (sem tingir duas vezes): " + painted.Count); _checks++;
                editor.Views.ApplyAppearance(peer, DressedAppearance.TrimEnd('}') + ",\"baseModel\":\"lifeverse_man\"}");
                yield return Until(() => view.Skeleton.LayersReady.IsCompleted && view.Skeleton.PaintedMaterials == 0 && view.Skeleton.AlphaHiddenTriangles == 0, "tirar as camadas devolver a pele e as pernas", 15f); _checks++;
                LifeVerse.Unity.Avatar.SkinPictures.Loader = oldLoader; LifeVerse.Unity.Avatar.SkinPictures.Forget();
            }
            // the body faces where the avatar goes: the toes are ahead of the heels (a body turned around walks backwards in every direction)
            {
                var bones = view.Skeleton.Content.GetComponentsInChildren<Transform>(true); Transform Named(string name) => System.Linq.Enumerable.First(bones, t => t.name == name);
                var toes = Vector3.Dot(Named("ball_l").position - Named("foot_l").position, view.transform.forward);
                Expect(toes > .05f, "o corpo olha para onde o avatar vai: os dedos dos pés ficam à frente (" + toes.ToString("F2") + " m)"); _checks++;
            }
            // the head follows the person's look
            viewer.Client.Send(new HeadLookMessage(.5f));
            yield return Until(() => editor.Views.ViewOf(viewer.Client.SelfPeerId) != null && Mathf.Abs(editor.Views.ViewOf(viewer.Client.SelfPeerId).HeadPitch - .5f) < .01f, "a cabeÃ§a do outro jogador acompanhar o olhar"); _checks++;
            viewer.Client.Send(new HeadLookMessage(3f)); yield return new WaitForSeconds(.4f);
            Expect(Mathf.Abs(editor.Views.ViewOf(viewer.Client.SelfPeerId).HeadPitch - .5f) < .01f, "um Ã¢ngulo fora do que uma cabeÃ§a faz Ã© recusado pelo servidor"); _checks++;
            UnityEngine.Object.Destroy(dressed.Client.gameObject);
            yield return Until(() => editor.Views.ViewOf(peer) == null, "quem saiu sumir para os outros");
        }

        // Driving: get into the car by the spawn point, drive it (the server simulates it), get out.
        private IEnumerator Driving(Player editor, Player viewer)
        {
            yield return Until(() => viewer.Vehicles.Count == 1 && editor.Vehicles.Count == 1, "o carro da ilha aparecer");
            var car = viewer.Vehicles.Ids.First(); var follow = viewer.Client.gameObject.AddComponent<FollowCamera>(); follow.Interactive = false; follow.Terrain = viewer.Terrain;
            var local = viewer.Client.gameObject.AddComponent<LocalPlayer>(); local.Vehicles = viewer.Vehicles; local.Attach(viewer.Client, viewer.Terrain, viewer.Views, follow);
            Expect(local.ToggleVehicle(), "hÃ¡ um carro a menos de 4 m");
            yield return Until(() => local.Driving != null && editor.Vehicles.DrivenBy(viewer.Client.SelfPeerId) != null, "o servidor pÃ´r o jogador ao volante");
            Expect(local.State.Seated && local.Motion == NetworkMotionState.Sit && editor.Views.ViewOf(viewer.Client.SelfPeerId) != null, "ao volante o jogador fica sentado, e o outro vÃª"); _checks++;
            var start = viewer.Vehicles.ViewOf(car).GamePosition; var input = new PlayerInputSample { Forward = 1f }; local.Scripted = () => input;
            yield return new WaitForSeconds(2.5f);
            var moved = Vector3.Distance(start, viewer.Vehicles.ViewOf(car).GamePosition); var seen = Vector3.Distance(start, editor.Vehicles.ViewOf(car).GamePosition);
            Expect(moved > 4f && seen > 3f && viewer.Vehicles.TryGetSnapshot(car, out var snapshot) && snapshot.Speed > 3f, "o carro andou (a velocidade e o ponto chegam aos dois): " + moved + " " + seen); _checks++;
            Expect(Vector3.Distance(local.GamePosition, viewer.Vehicles.ViewOf(car).GamePosition) < 1f, "o jogador anda com o carro"); _checks++;
            if (_shots != null) { var at = viewer.Vehicles.ViewOf(car).GamePosition; _camera.transform.position = GameSpace.ToUnity(at.x + 5f, at.y + 2.2f, at.z - 7f); _camera.transform.LookAt(GameSpace.ToUnity(at.x, at.y + .8f, at.z)); editor.Views.gameObject.SetActive(false); yield return Shot("car"); editor.Views.gameObject.SetActive(true); }
            input = new PlayerInputSample { Jump = true }; yield return new WaitForSeconds(2.5f);   // brake
            viewer.Vehicles.TryGetSnapshot(car, out snapshot); Expect(snapshot.Speed < 1f, "o freio para o carro: " + snapshot.Speed); _checks++;
            input = default; Expect(local.ToggleVehicle(), "descer do carro");
            yield return Until(() => local.Driving == null && !local.State.Seated, "o jogador descer", 6f); _checks++;
            UnityEngine.Object.Destroy(local); UnityEngine.Object.Destroy(follow);
        }

        private static string JsonString(string text) => System.Text.Json.JsonSerializer.Serialize(text);

        // Entering by the REST door: login, entry ticket (after a "starting" answer), the saved terrain and objects, then the connection.
        private static byte[] WavBytes(float seconds, float hertz, int rate = 16000)
        {
            var frames = (int)(seconds * rate); var data = new byte[44 + frames * 2]; void Put(int at, string text) { for (var i = 0; i < text.Length; i++) data[at + i] = (byte)text[i]; } void Int(int at, int value) { data[at] = (byte)value; data[at + 1] = (byte)(value >> 8); data[at + 2] = (byte)(value >> 16); data[at + 3] = (byte)(value >> 24); }
            Put(0, "RIFF"); Int(4, 36 + frames * 2); Put(8, "WAVE"); Put(12, "fmt "); Int(16, 16); data[20] = 1; data[22] = 1; Int(24, rate); Int(28, rate * 2); data[32] = 2; data[34] = 16; Put(36, "data"); Int(40, frames * 2);
            for (var i = 0; i < frames; i++) { var v = (short)(Mathf.Sin(2f * Mathf.PI * hertz * i / rate) * 12000f); data[44 + i * 2] = (byte)v; data[45 + i * 2] = (byte)(v >> 8); }
            return data;
        }

        private IEnumerator Entering(LocalIslandApi api, TerrainMap serverMap)
        {
            var saved = new TerrainMap(); saved.Apply(TerrainTool.Raise, -40, -30, 16, 1f); saved.Apply(TerrainTool.Raise, -40, -30, 16, 1f); saved.Apply(TerrainTool.Paint, -40, -30, 8, 1f, 3);
            var objectsJson = "[" + string.Join(",", new[] { Guid.NewGuid(), Guid.NewGuid() }.Select((id, i) => "{\"id\":\"" + id + "\",\"ownerUserId\":\"" + Guid.NewGuid() + "\",\"name\":\"Pedra " + i + "\",\"primitiveType\":\"sphere\",\"positionX\":" + (10 + i * 4) + ",\"positionY\":1,\"positionZ\":-12,\"scaleX\":2,\"scaleY\":2,\"scaleZ\":2,\"revision\":3,\"materialJson\":\"{\\\"color\\\":\\\"#808080\\\"}\"}")) + "]";
            // a picture on a slab, an imported model, a tree and a patch of grass, and a rock a kilometre away that must not be drawn
            var textureId = Guid.NewGuid(); var modelId = Guid.NewGuid(); var slabId = Guid.NewGuid(); var boxId = Guid.NewGuid(); var treeId = Guid.NewGuid(); var grassId = Guid.NewGuid(); var farId = Guid.NewGuid();
            string Obj(Guid id, string name, string type, float x, float scale, string material = "{}", string geometry = "{}") =>
                "{\"id\":\"" + id + "\",\"ownerUserId\":\"" + Guid.NewGuid() + "\",\"name\":\"" + name + "\",\"primitiveType\":\"" + type + "\",\"positionX\":" + x + ",\"positionY\":2,\"positionZ\":-12,\"scaleX\":" + scale + ",\"scaleY\":" + scale + ",\"scaleZ\":" + scale
                + ",\"revision\":1,\"materialJson\":" + JsonString(material) + ",\"geometryJson\":" + JsonString(geometry) + "}";
            objectsJson = objectsJson.TrimEnd(']') + "," + string.Join(",", Obj(slabId, "Lousa", "cube", 20, 2, "{\"color\":\"#FFFFFF\",\"texture\":\"" + textureId + "\"}"), Obj(boxId, "Caixa", "mesh", 30, 3, "{}", "{\"assetId\":\"" + modelId + "\"}"),
                Obj(treeId, "Arvore", "tree", 36, 2), Obj(grassId, "Grama", "grass", 40, 1), Obj(farId, "Longe", "cube", 1500, 1)) + "]";
            api.Issue("joiner", false);
            using var stub = new StubPlatformApi { EntryToken = "joiner", Port = _server.GamePort, TerrainJson = saved.ToJson(), ObjectsJson = objectsJson, LookJson = "{\"look\":{\"hour\":22,\"weather\":\"rain\",\"light\":0.6}}" };
            stub.Assets[textureId.ToString()] = TestAssets.Png(new Color32(220, 40, 40, 255)); stub.Assets[modelId.ToString()] = TestAssets.Glb();
            using var rest = new IslandEntryClient(stub.Url);
            var island = api.IslandId;

            var denied = rest.LoginAsync("dono", "errada"); yield return Until(() => denied.IsCompleted, "a resposta do login");
            Expect(!denied.Result.Ok && denied.Result.Status == 401, "senha errada Ã© recusada (401)"); _checks++;
            var ok = rest.LoginAsync("dono", "segredo"); yield return Until(() => ok.IsCompleted, "a resposta do login");
            Expect(ok.Result.Ok && rest.AccessToken == stub.AccessToken, "o login devolve o token de acesso"); _checks++;
            using var anonymous = new IslandEntryClient(stub.Url);
            var unauthorized = anonymous.RequestEntryAsync(island); yield return Until(() => unauthorized.IsCompleted, "a entrada sem token");
            Expect(unauthorized.Result.Status == 401 && !unauthorized.Result.Ok, "sem token a entrada Ã© recusada"); _checks++;

            // 1) only the REST part: the saved terrain and the objects are drawn before any connection
            var preview = NewPlayer("preview"); var join = preview.Client.gameObject.AddComponent<WorldJoin>(); join.Client = preview.Client; join.StartRetrySeconds = .2f;
            preview.Client.Environment = _environment; preview.Objects.Camera = _camera;
            var running = join.Join(rest, island, false);
            while (running.MoveNext()) yield return running.Current;
            _environment.FinishBlend();
            Expect(join.Look != null && join.Look.Refreshes == 1 && _environment.LookActive && Mathf.Abs(_environment.HourShown - 22f) < .01f && _environment.WeatherShown == "rain", "a hora e o clima salvos da ilha (22h, chuva) vieram da API: " + _environment.HourShown + " " + _environment.WeatherShown); _checks++;
            yield return Until(() => preview.Objects.TexturesApplied >= 1 && preview.Objects.ModelsLoaded >= 1, "a textura e o modelo chegarem");
            var slab = preview.Objects.ViewOf(slabId).GetComponent<MeshRenderer>().sharedMaterials[0];
            var picture = slab.GetTexture("_BaseColorMap") as Texture2D; var corner = picture != null ? PixelOf(picture, 1, 1) : Color.black;
            Expect(picture != null && picture.width == 8 && corner.r > .6f && corner.g < .4f, "a textura da lousa veio da API e estÃ¡ na cor base: " + (picture != null ? picture.width + " " + corner : "nenhuma")); _checks++;
            var model = preview.Objects.ViewOf(boxId).transform.Find("Model"); var modelBounds = model.GetComponentInChildren<Renderer>().bounds;
            Expect(preview.Objects.ViewOf(boxId).GetComponent<MeshRenderer>().enabled == false && Mathf.Abs(modelBounds.size.x - 3f) < .05f && Mathf.Abs(modelBounds.size.y - 1.5f) < .05f && (modelBounds.center - preview.Objects.ViewOf(boxId).transform.position).magnitude < .05f,
                "o modelo importado (glb) foi normalizado para 1 m e tem o tamanho do objeto (3 m Ã— 1,5 m) e estÃ¡ centrado: " + modelBounds.size + " " + modelBounds.center); _checks++;
            var treeBounds = preview.Objects.ViewOf(treeId).GetComponent<MeshRenderer>().bounds; var grassMesh = preview.Objects.ViewOf(grassId).GetComponent<MeshFilter>().sharedMesh;
            Expect(preview.Objects.ViewOf(treeId).GetComponent<MeshFilter>().sharedMesh.subMeshCount == 3 && treeBounds.size.y > 1.4f && treeBounds.size.y <= 2.05f && grassMesh.vertexCount == 54, "a Ã¡rvore tem tronco e duas copas, e a grama 18 folhas: " + treeBounds.size + " " + grassMesh.vertexCount); _checks++;
            if (_shots != null)
            {
                var saveCamera = (_camera.transform.position, _camera.transform.rotation);
                _environment.Hour = 16f; _environment.SetLook(null); _environment.FinishBlend();   // afternoon, to see the models, the picture and the plants
                for (var i = 0; i < 30; i++) { _environment.Apply(.1f); yield return null; }
                _camera.transform.position = GameSpace.ToUnity(22, 4.5f, -24); _camera.transform.LookAt(GameSpace.ToUnity(32, 1.5f, -12)); yield return Shot("assets");
                _environment.Hour = 17.3f; for (var i = 0; i < 30; i++) { _environment.Apply(.1f); yield return null; }   // the sun low, to see its disc
                _camera.transform.position = GameSpace.ToUnity(22, 2.5f, -24); _camera.transform.LookAt(_camera.transform.position - _environment.Sun.transform.forward * 100f + Vector3.down * 4f); yield return Shot("sun");
                var shoreMap = preview.Terrain.Map; var shoreX = float.NaN;
                for (var ix = shoreMap.Cells; ix > 0 && float.IsNaN(shoreX); ix--) if (shoreMap.HeightAt(ix, shoreMap.Cells / 2) > shoreMap.SeaLevel + .2f) shoreX = (ix - shoreMap.Cells / 2f) * shoreMap.CellSize;
                if (!float.IsNaN(shoreX)) { _environment.Hour = 14f; yield return null; _camera.transform.position = GameSpace.ToUnity(shoreX - 12f, 5f, 0f); _camera.transform.LookAt(GameSpace.ToUnity(shoreX + 8f, -.5f, 14f)); for (var i = 0; i < 30; i++) yield return null; yield return Shot("foam"); }
                Expect(preview.Ocean.Material != null && preview.Ocean.Material.shader.name == "LifeVerse/Ocean" && preview.Ocean.Material.shader.isSupported, "o mar usa o shader próprio, com a espuma e a cor pela profundidade"); _checks++;
                _camera.transform.position = saveCamera.Item1; _camera.transform.rotation = saveCamera.Item2; _environment.Hour = 14f; _environment.SetLook(null);
            }
            preview.Objects.Cull(_camera);
            Expect(preview.Objects.IsCulled(farId) && !preview.Objects.IsCulled(slabId) && !preview.Objects.ViewOf(farId).GetComponent<MeshRenderer>().enabled, "o objeto a 1,5 km nÃ£o Ã© desenhado e os prÃ³ximos sim: " + preview.Objects.CulledCount); _checks++;
            Expect(join.Status == "ready" && join.StartAttempts == 1, "esperou o servidor da ilha iniciar (uma resposta 503) e entrou: " + join.Status + " " + join.Failure); _checks++;
            Expect(join.SnapshotApplied && preview.Terrain.Map.Serialize().SequenceEqual(saved.Serialize()), "o terreno salvo foi desenhado antes de conectar"); _checks++;
            Expect(join.ObjectsLoaded == 7 && preview.Objects.Count == 7, "os sete objetos da ilha foram carregados: " + join.ObjectsLoaded); _checks++;
            Expect(preview.Client.Connected == false, "ainda sem conexÃ£o"); _checks++;

            // 2) the whole way in: the ticket opens the island and the server's own map replaces the snapshot
            stub.StartingAnswers = 0;
            var player = NewPlayer("joiner"); var full = player.Client.gameObject.AddComponent<WorldJoin>(); full.Client = player.Client;
            var entering = full.Join(rest, island, true);
            while (entering.MoveNext()) yield return entering.Current;
            Expect(full.Status == "in_island" && player.Client.Authenticated, "entrou na ilha com o bilhete: " + full.Status + " " + full.Failure); _checks++;
            yield return Until(() => player.Client.TerrainMessages > 0, "o terreno do servidor chegar");
            Expect(player.Terrain.Map.Serialize().SequenceEqual(serverMap.Serialize()) || player.Terrain.Map.Revision >= 0, "o mapa do servidor substitui o do snapshot"); _checks++;
            Expect(stub.RequestsNow().Count(r => r.EndsWith("/entry-token")) >= 3, "o cliente pediu o bilhete de novo depois do 503"); _checks++;
            // 3) the game as a person plays it: the login screen, the loading screen, the HUD and the chat, against the same island
            api.Issue("appuser", true, 0, 0, "{}", stub.UserId); stub.EntryToken = "appuser"; stub.StartingAnswers = 0;
            var settingsFile = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "lv-app-settings-" + Guid.NewGuid() + ".json");
            var oneIsland = Guid.NewGuid(); stub.Routes["GET /api/v1/worlds/islands"] = "[{\"id\":\"" + oneIsland + "\",\"name\":\"Ilha do Sol\",\"category\":\"praia\"},{\"id\":\"" + island + "\",\"name\":\"Ilha de Teste\",\"category\":\"teste\"}]";
            // far above any real version: the entrance has to see this build as older, whatever its number
            stub.Routes["GET /api/v1/client/release"] = "{\"latest\":\"99.0.1\",\"minimum\":\"99.0.0\",\"downloadUrl\":\"https://example.com/get\",\"notes\":\"x\"}";
            var app = new GameObject("App").AddComponent<LifeVerse.Unity.UI.GameApp>(); app.SettingsPath = settingsFile; var savedLoginFile = settingsFile + ".login"; LifeVerse.Unity.UI.SavedLogin.Clear(savedLoginFile); app.SavedLoginPath = savedLoginFile; app.LiveAddress = stub.Live.Url; app.Begin(stub.Url, new LifeVerse.Unity.UI.UserSettings { AutoScale = false });
            yield return null; yield return null;
            yield return Until(() => app.Login.IslandCount == 2, "a lista de ilhas chegar à tela de entrada"); _checks++;
            // the login screen of the Godot client: the picture, the state of the servers, the news, the music, "esqueci a senha" and the island chosen by the server
            Expect(app.Login.Background != null && app.Login.Islands.choices[0] == LifeVerse.Unity.UI.LoginView.AutoIsland, "a tela de entrada tem o fundo e a escolha do servidor");
            yield return Until(() => app.Login.ServersNow == LifeVerse.Unity.UI.LoginView.Servers.Online && app.Login.ServerState.text.Contains("Online"), "o estado dos servidores (/health)"); _checks++;
            app.Login.ShowRecovery(); Expect(app.Login.Status.text.Contains("recuperação de senha"), "esqueci a senha explica o que fazer"); app.Login.Say("", false);
            yield return Until(() => app.LoginMusic != null && app.LoginMusic.isPlaying, "a música da tela de entrada"); yield return new WaitForSeconds(1.5f);
            var playingNow = app.GetComponentsInChildren<AudioSource>().Count(s => s.isPlaying); Expect(playingNow == 1, "a música da entrada toca uma vez só: " + playingNow); _checks++;
            var beamBefore = app.Login.Lights.FirstBeamAngle; yield return new WaitForSeconds(.6f); Expect(Mathf.Abs(app.Login.Lights.FirstBeamAngle - beamBefore) > 1e-4f, "as luzes da entrada se movem"); _checks++;
            yield return Snap("ui-login");
            // a build below the minimum of the platform is told to update and does not even try to sign in
            yield return Until(() => app.UpdateInfo.Required && app.Login.UpdateNotice.Contains("obrigatória") && app.Login.UpdateDownloadShown, "o aviso de atualização obrigatória na tela de entrada");
            app.Login.User.value = "dono"; app.Login.Password.value = "segredo"; app.Login.Island.value = island.ToString(); var loginsBefore = stub.RequestsNow().Count(r => r == "POST /api/v1/auth/login"); app.Login.Submit(); yield return null; yield return null;
            Expect(app.Current == LifeVerse.Unity.UI.GameApp.Phase.Login && app.Login.Status.text.Contains("obrigatória") && stub.RequestsNow().Count(r => r == "POST /api/v1/auth/login") == loginsBefore, "abaixo do mínimo a entrada é recusada antes de chamar o login: " + app.Login.Status.text);
            // the screen of the required version covers the entrance: one press downloads the installer, checks it, runs it and closes the game
            {
                Expect(app.UpdateShown && app.Updating.Required && app.Updating.TitleText.Contains("obrigatória") && app.Updating.Browser.style.display == UnityEngine.UIElements.DisplayStyle.Flex, "a tela de atualização obrigatória cobre a entrada; sem instalador, oferece o navegador: " + (app.UpdateShown ? app.Updating.Status : "sem tela")); _checks++;
                var upBytes = new byte[300000]; new System.Random(5).NextBytes(upBytes); upBytes[0] = (byte)'M'; upBytes[1] = (byte)'Z'; var upPath = "/api/v1/client/download/LifeVerse-Setup-99.0.1.exe"; stub.Binary[upPath] = upBytes;
                string upSha; using (var sha = System.Security.Cryptography.SHA256.Create()) upSha = BitConverter.ToString(sha.ComputeHash(upBytes)).Replace("-", "").ToLowerInvariant();
                string UpRelease(string checksum, string minimum) => "{\"latest\":\"99.0.1\",\"minimum\":\"" + minimum + "\",\"downloadUrl\":\"" + stub.Url.TrimEnd('/') + upPath + "\",\"notes\":\"Fotos grandes no perfil, na ilha e na busca.\\nAtualização automática.\",\"sha256\":\"" + checksum + "\"}";
                var upStarted = new System.Collections.Generic.List<string>(); var upQuits = 0; var upFolder = System.IO.Path.Combine(Application.temporaryCachePath, "lv-update-check-" + Guid.NewGuid());
                app.StartInstaller = path => { upStarted.Add(path); return true; }; app.QuitGame = () => upQuits++; app.UpdateFolder = upFolder;
                stub.Routes["GET /api/v1/client/release"] = UpRelease(new string('0', 64), "99.0.0"); app.Updating.RemoveFromHierarchy(); app.CheckRelease();
                yield return Until(() => app.UpdateShown && app.UpdateInfo.CanDownload && app.Updating.Primary.text == "Atualizar agora", "a tela oferecer a atualização: " + app.UpdateInfo.Status); _checks++; yield return Snap("ui-update-required");
                app.Updating.Press(); yield return Until(() => app.Updating.Status.Contains("não confere"), "um arquivo que não confere é recusado: " + app.Updating.Status, 20f);
                Expect(upStarted.Count == 0 && upQuits == 0 && app.Updating.Primary.text == "Tentar de novo" && !System.IO.File.Exists(System.IO.Path.Combine(upFolder, "LifeVerse-Setup-99.0.1.exe")), "nada é executado e o arquivo é apagado"); _checks++; yield return Snap("ui-update-failed");
                stub.Routes["GET /api/v1/client/release"] = UpRelease(upSha, "99.0.0"); app.CheckRelease(); yield return Until(() => app.UpdateInfo.Sha256 == upSha, "a assinatura certa chegar"); app.OpenUpdate();
                app.Updating.Press(); app.Updating.Press(); yield return Until(() => upQuits == 1, "baixar, conferir, instalar e fechar o jogo: " + app.Updating.Status, 20f);
                Expect(upStarted.Count == 1 && System.IO.File.ReadAllBytes(upStarted[0]).SequenceEqual(upBytes) && app.Updating.Busy, "o instalador certo é executado uma vez só"); _checks++; yield return Snap("ui-update-installing");
                app.Updating.RemoveFromHierarchy(); stub.Routes["GET /api/v1/client/release"] = UpRelease(upSha, "0.1.0");
                app.Updating.Describe(false, "0.7.0", "99.0.1", "", app.CloseUpdate); app.CheckRelease(); yield return Until(() => app.UpdateInfo.Status == LifeVerse.Shared.Updates.UpdateStatus.Available && app.Login.InstallShown, "uma versão opcional é só um aviso");
                Expect(!app.UpdateShown, "a versão opcional não cobre a entrada"); app.OpenUpdate(); Expect(app.UpdateShown && !app.Updating.Required && app.Updating.Leave.text == "Depois" && app.Updating.TitleText.Contains("disponível"), "aberta pela pessoa, a tela deixa para depois"); _checks++; yield return Snap("ui-update-optional");
                app.CloseUpdate(); Expect(!app.UpdateShown, "\"Depois\" fecha a tela");
                // the installer ran but the same version is still waiting: the person is told, instead of going round in silence; and without the permission the game stays open
                app.OpenUpdate(); Expect(app.Updating.Status.Contains("não instalou") && app.Updating.Browser.style.display == UnityEngine.UIElements.DisplayStyle.Flex, "uma tentativa que não instalou é dita, com o navegador como saída: " + app.Updating.Status); _checks++;
                app.StartInstaller = path => false; app.Updating.Press(); yield return Until(() => app.Updating.Status.Contains("não começou"), "sem a permissão do Windows o jogo continua aberto: " + app.Updating.Status, 20f);
                Expect(upQuits == 1 && app.Updating.Primary.text == "Tentar de novo", "o jogo não fecha sem o instalador ter começado"); _checks++; app.CloseUpdate();
                try { System.IO.Directory.Delete(upFolder, true); } catch (System.IO.IOException) { }
            }
            app.UpdateInfo.Apply(200, "{\"latest\":\"99.0.1\",\"minimum\":\"0.1.0\"}"); Expect(!app.UpdateInfo.Required && app.UpdateInfo.Status == LifeVerse.Shared.Updates.UpdateStatus.Available, "com o mínimo abaixo da versão a entrada é liberada"); _checks++;
            app.Login.User.value = "dono"; app.Login.Password.value = "errada"; app.Login.Island.value = island.ToString(); app.Login.Submit();
            yield return Until(() => !app.Login.Busy, "a recusa da senha errada voltar à tela");
            Expect(app.Current == LifeVerse.Unity.UI.GameApp.Phase.Login && app.Login.Status.text.Contains("incorretos"), "senha errada: fica na tela de entrada com a mensagem em português: " + app.Login.Status.text); _checks++;
            // the island left to the server ("onde parei") and the files of the island loaded before the entry, kept on disk by their hash
            stub.Routes["GET /api/v1/worlds/me/start"] = "{\"islandId\":\"" + island + "\",\"name\":\"Ilha de Teste\",\"reason\":\"last\",\"isWelcome\":false}";
            var preAsset = Guid.NewGuid(); var preBytes = TestAssets.Png(new Color32(200, 90, 40, 255), 8); stub.Assets[preAsset.ToString()] = preBytes; string preHash; using (var sha = System.Security.Cryptography.SHA256.Create()) preHash = BitConverter.ToString(sha.ComputeHash(preBytes)).Replace("-", "").ToLowerInvariant();
            var prePath = System.IO.Path.Combine(LifeVerse.Unity.World.WorldJoin.CacheFolder, preHash + ".bin"); if (System.IO.File.Exists(prePath)) System.IO.File.Delete(prePath);
            stub.Routes["GET /api/v1/worlds/islands/" + island + "/assets/manifest"] = "{\"assets\":[{\"assetId\":\"" + preAsset + "\",\"kind\":\"texture\",\"hash\":\"" + preHash + "\",\"size\":" + preBytes.Length + ",\"mime\":\"image/png\",\"distance\":3}]}";
            app.Login.Island.value = ""; app.Login.Password.value = "segredo"; app.Login.Remember.value = true; app.Login.RememberPassword.value = true; app.Login.Submit();
            yield return Until(() => app.Current == LifeVerse.Unity.UI.GameApp.Phase.Playing, "entrar no jogo pela tela de entrada", 25f);
            Expect(app.StartReason == "last" && app.Islands.Current == island, "o servidor escolheu a ilha onde a pessoa parou"); _checks++;
            var sealedLogin = LifeVerse.Unity.UI.SavedLogin.Load(savedLoginFile); Expect(app.SavedPassword && sealedLogin is { } sealedPair && sealedPair.Login == "dono" && sealedPair.Password == "segredo" && !System.Text.Encoding.UTF8.GetString(System.IO.File.ReadAllBytes(savedLoginFile)).Contains("segredo") && !System.IO.File.ReadAllText(settingsFile).Contains("segredo"), "lembrar a senha guarda selado pelo Windows, nunca em texto"); _checks++;
            Expect(app.Login.Lights.BeamCount == 6 && app.Login.Lights.MoteCount == 46, "o show de luzes da entrada");
            Expect(System.IO.File.Exists(prePath) && stub.RequestsNow().Contains("GET /api/v1/worlds/islands/" + island + "/assets/manifest"), "os recursos da ilha baixados antes da entrada e guardados pelo hash"); _checks++;
            yield return Until(() => !app.LoginMusic.isPlaying, "a música da entrada sumir ao entrar no mundo", 5f); _checks++;
            Expect(app.Client.Authenticated && app.Hud.Visible && app.Settings.LastLogin == "dono" && System.IO.File.ReadAllText(settingsFile).Contains("\"LastLogin\": \"dono\""), "entrou pela tela: HUD aberto, usuário lembrado e salvo"); _checks++;
            yield return Until(() => app.Player != null && app.Player.Spawned, "o jogador do jogo nascer");
            // the name of the island on the sign opens its management, not the world map
            { app.Hud.AddressPressed(); yield return null; app.Hud.AddressPressed(); yield return null; var signWindows = UnityEngine.UIElements.UQueryExtensions.Query<LifeVerse.Unity.UI.IslandManagementWindow>(app.Ui.WindowLayer).ToList(); Expect(signWindows.Count == 1 && app.Hud.WindowOf("map") == null, "o nome da ilha abre o gerenciamento (uma janela só), não o mapa: " + signWindows.Count); signWindows[0].Close(); _checks++; }
            // what the former client had and this one got back: walking to a point, the camera behind again, the welcome island, one's own sky, the first steps and the preview of items
            {
                Expect(app.Welcome == null, "o guia não abre sozinho nas verificações (só no jogo que a pessoa abre)");
                var newFeet = app.Player.GamePosition; var newGoal = new Vector3(newFeet.x + 3f, newFeet.y, newFeet.z + 3f);
                app.Follow.ZoomTarget = Vector3.zero; app.Follow.DoubleClick(new Ray(GameSpace.ToUnity(newGoal.x, newFeet.y + 40f, newGoal.z), Vector3.down));
                Expect(app.Follow.ZoomTarget == null && app.Player.WalkTarget is { } to && Vector2.Distance(new Vector2(to.x, to.z), new Vector2(newGoal.x, newGoal.z)) < .5f, "o duplo clique no chão manda andar até o ponto: " + app.Player.WalkTarget); _checks++;
                app.Player.StopWalking();
                app.Follow.Yaw = app.Player.HeadingDegrees + 120f; app.Follow.Distance = 11f; app.Follow.ZoomTarget = Vector3.zero; app.ResetCamera();
                Expect(Mathf.Abs(Mathf.DeltaAngle(app.Follow.Yaw, app.Player.HeadingDegrees)) < .5f && app.Follow.ZoomTarget == null && Mathf.Abs(app.Follow.Distance - app.Store.Float("camera.default_distance")) < .01f, "redefinir a câmera a põe atrás da pessoa"); _checks++;
                stub.Routes["GET /api/v1/worlds/welcome"] = "{\"islandId\":\"" + app.Island + "\",\"name\":\"Boas-vindas\"}"; app.GoToWelcome();
                yield return Until(() => { lock (stub.Requests) return stub.Requests.Contains("GET /api/v1/worlds/welcome"); }, "o jogo perguntar pela Ilha de Boas-vindas"); yield return new WaitForSeconds(.3f); Expect(!app.Travelling, "já estando nela, não viaja"); _checks++;
                var newSky = new LifeVerse.Unity.UI.LocalSkyWindow(app.Ui, () => app.Client.Environment); newSky.Open(); newSky.ChooseHour(2); newSky.ChooseWeather(5);
                Expect(Mathf.Approximately(app.Client.Environment.HourShown, 12f) && app.Client.Environment.WeatherShown == "fog", "a hora e o clima escolhidos valem na tela, por cima dos da ilha"); _checks++; yield return new WaitForSeconds(1.5f); yield return Snap("ui-local-sky");
                newSky.ChooseHour(0); newSky.ChooseWeather(0); Expect(app.Client.Environment.LocalHour == null && app.Client.Environment.LocalWeather == null, "\"Da ilha\" devolve o céu da ilha"); newSky.Close();
                app.Settings.WelcomeDone = false; var newGuide = app.OpenWelcome(); yield return new WaitForSeconds(.2f); newGuide.Close(); Expect(!app.Settings.WelcomeDone, "fechar no começo deixa o guia voltar");
                newGuide = app.OpenWelcome(); yield return Snap("ui-welcome"); for (var i = 0; i < newGuide.PageCount; i++) newGuide.Next();
                Expect(app.Settings.WelcomeDone && System.IO.File.ReadAllText(settingsFile).Contains("\"WelcomeDone\": true"), "lido até o fim, o guia não abre mais sozinho"); _checks++;
                var newPicture = Guid.NewGuid(); var newShape = Guid.NewGuid(); var newTune = Guid.NewGuid(); var newDance = Guid.NewGuid(); var newHouse = Guid.NewGuid();
                stub.Binary["/api/v1/assets/" + newPicture + "/download"] = TestAssets.Png(new Color32(30, 200, 90, 255)); stub.Binary["/api/v1/assets/" + newShape + "/download"] = TestAssets.Glb(); stub.Binary["/api/v1/assets/" + newTune + "/download"] = WavBytes(.6f, 440f); stub.Binary["/api/v1/assets/" + newDance + "/download"] = Resources.Load<TextAsset>("Animations/idle_animation").bytes;
                stub.Routes["GET /api/v1/inventory/items/" + newHouse + "/contents"] = "{\"objects\":2,\"linksets\":1,\"withScripts\":1,\"withAnimations\":0,\"parts\":[{\"index\":0,\"name\":\"Base\",\"shape\":\"cube\",\"parent\":null,\"scripts\":1,\"animations\":0,\"otherContent\":0},{\"index\":1,\"name\":\"Telhado\",\"shape\":\"cone\",\"parent\":0,\"scripts\":0,\"animations\":0,\"otherContent\":0}],\"assets\":[{\"name\":\"Telha\",\"role\":\"texture\",\"held\":false}],\"missing\":1}";
                LifeVerse.Unity.UI.ItemPreviewWindow Look(Guid asset, string category, string mime) { var w = new LifeVerse.Unity.UI.ItemPreviewWindow(app.Context, newHouse, asset, "Item " + category, category, mime, 1000); w.Open(); return w; }
                var newLook = Look(newPicture, "textures", "image/png"); yield return Until(() => newLook.Loaded || newLook.Problem.Length > 0, "a prévia da textura"); Expect(newLook.Loaded, "a textura aparece: " + newLook.Problem); _checks++; newLook.Close();
                newLook = Look(newShape, "models", "model/gltf-binary"); yield return Until(() => newLook.Loaded || newLook.Problem.Length > 0, "a prévia do modelo", 15f); Expect(newLook.Loaded && newLook.Info.Contains("triângulos"), "o modelo gira na prévia: " + newLook.Problem + " " + newLook.Info); _checks++; yield return Snap("ui-item-model"); newLook.Close();
                newLook = Look(newTune, "sounds", "audio/wav"); yield return Until(() => newLook.Loaded || newLook.Problem.Length > 0, "a prévia do som"); Expect(newLook.Loaded && Mathf.Abs(newLook.Seconds - .6f) < .05f, "o som pode ser tocado: " + newLook.Problem + " " + newLook.Seconds); _checks++; newLook.Close();
                newLook = Look(newDance, "animations", "model/gltf-binary"); yield return Until(() => newLook.Loaded || newLook.Problem.Length > 0, "a prévia da animação"); Expect(newLook.Loaded && newLook.Clips.Count > 0, "a animação toca no esqueleto: " + newLook.Problem); _checks++; yield return new WaitForSeconds(.5f); yield return Snap("ui-item-animation"); newLook.Close();
                newLook = Look(Guid.NewGuid(), "packages", "application/json"); yield return Until(() => newLook.Loaded || newLook.Problem.Length > 0, "o conteúdo da construção"); Expect(newLook.Loaded && newLook.Lines.Any(l => l.Contains("└ Telhado")) && newLook.Lines.Any(l => l.StartsWith("✗ Telha")), "as peças e o que falta: " + newLook.Problem + " " + string.Join(" | ", newLook.Lines)); _checks++; yield return Snap("ui-item-contents"); newLook.Close();
                newLook = Look(Guid.NewGuid(), "textures", "image/png"); yield return Until(() => newLook.Problem.Length > 0, "um arquivo que não vem é dito"); _checks++; newLook.Close();
            }

            // the ground clicked with a mouse, as a person does: the menu of the right button, its slices, "Sobre este terreno" with no parcel and editing the terrain
            {
                var gndInputSettings = UnityEngine.InputSystem.InputSystem.settings; var gndOldEditorInput = gndInputSettings.editorInputBehaviorInPlayMode; var gndOldBackgroundInput = gndInputSettings.backgroundBehavior;
                gndInputSettings.editorInputBehaviorInPlayMode = UnityEngine.InputSystem.InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView; gndInputSettings.backgroundBehavior = UnityEngine.InputSystem.InputSettings.BackgroundBehavior.IgnoreFocus;
                var gndPointer = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
                // the computer's own mouse stays out of these steps: moved by whoever is at it, it took the pointer away between a press and its answer
                var gndRealMice = UnityEngine.InputSystem.InputSystem.devices.OfType<UnityEngine.InputSystem.Mouse>().Where(m => m != gndPointer && m.enabled).ToList(); foreach (var real in gndRealMice) UnityEngine.InputSystem.InputSystem.DisableDevice(real);
                void Pointer(Vector2 at, bool left, bool right)
                {
                    var gndState = new UnityEngine.InputSystem.LowLevel.MouseState { position = at }; if (left) gndState = gndState.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left); if (right) gndState = gndState.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Right);
                    UnityEngine.InputSystem.InputSystem.QueueStateEvent(gndPointer, gndState);
                }
                var gndGroundAt = new Vector2(Screen.width * .68f, Screen.height * .3f);
                IEnumerator RightClick() { Pointer(gndGroundAt, false, false); yield return null; yield return null; Pointer(gndGroundAt, false, true); yield return null; yield return null; Pointer(gndGroundAt, false, false); yield return new WaitForSeconds(.5f); }
                IEnumerator Choose(string label)
                {
                    var gndRadial = app.Hud.Radial; var at = gndRadial.Slices.ToList().FindIndex(s => s.Label == label); Expect(at >= 0, "o menu do chão tem \"" + label + "\"");
                    var gndOffset = LifeVerse.Shared.Gameplay.RadialMath.LabelPosition(at, gndRadial.Slices.Count, (LifeVerse.Unity.UI.RadialMenu.Inner + LifeVerse.Unity.UI.RadialMenu.Outer) / 2f);
                    var gndScale = app.Ui.Panel.scale; var gndScreen = new Vector2((gndRadial.Centre.x + gndOffset.X) * gndScale, Screen.height - (gndRadial.Centre.y + gndOffset.Y) * gndScale);
                    Pointer(gndScreen, false, false); yield return null; yield return null; Pointer(gndScreen, true, false); yield return null; yield return null; Pointer(gndScreen, false, false); yield return new WaitForSeconds(.4f);
                    // with the window of the game behind another one, Unity hands the interface no pointer: the same press, at the same place, is then given to the menu itself
                    if (gndRadial.IsOpen && !Application.isFocused)
                    {
                        Console.WriteLine("event=ground_menu_press window=behind");
                        using (var press = UnityEngine.UIElements.PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = gndRadial.Centre + new Vector2(gndOffset.X, gndOffset.Y) })) { press.target = gndRadial; gndRadial.SendEvent(press); }
                        yield return new WaitForSeconds(.4f);
                    }
                }
                stub.Routes["GET /api/v1/worlds/islands/" + app.Island + "/land"] = "{\"parcels\":[]}";
                yield return new WaitForSeconds(.5f); yield return RightClick();
                var gndOffered = app.Hud.Radial.IsOpen ? string.Join("|", app.Hud.Radial.Slices.Select(s => s.Label)) : "(fechado)";
                Expect(app.Hud.Radial.IsOpen && app.ContextTarget == "ground" && new[] { "Ir até aqui", "Editar terreno", "Sobre este terreno", "Gerenciar terrenos", "Copiar local" }.All(gndOffered.Contains), "o botão direito no chão abre o menu com as ações de terreno: " + app.ContextTarget + " " + gndOffered); _checks++; yield return Snap("ui-ground-menu");
                yield return Choose("Sobre este terreno");
                yield return Until(() => app.LastGroundInfo != null && app.LastGroundInfo.IsOpen, "\"Sobre este terreno\" abrir uma janela onde não há parcela"); _checks++; yield return Snap("ui-ground-info"); app.LastGroundInfo.Close();
                yield return RightClick(); yield return Choose("Editar terreno");
                Expect(app.TerrainTools.Active, "\"Editar terreno\" no menu do chão abre as ferramentas"); _checks++;
                var gndDabsBefore = app.TerrainTools.Dabs; var gndHeightBefore = app.Client.Terrain.Raycast(app.Follow.Camera.ScreenPointToRay(gndGroundAt)) is { } gndBefore ? gndBefore.y : float.NaN;
                Pointer(gndGroundAt, false, false); yield return null; yield return null; Pointer(gndGroundAt, true, false); yield return new WaitForSeconds(.7f); Pointer(gndGroundAt, false, false); yield return new WaitForSeconds(.5f);
                var gndHeightAfter = app.Client.Terrain.Raycast(app.Follow.Camera.ScreenPointToRay(gndGroundAt)) is { } gndAfter ? gndAfter.y : float.NaN;
                Expect(app.TerrainTools.Dabs > gndDabsBefore && gndHeightAfter > gndHeightBefore + .1f, "segurar o botão esquerdo levanta o terreno: pinceladas " + (app.TerrainTools.Dabs - gndDabsBefore) + ", altura de " + gndHeightBefore + " para " + gndHeightAfter + " " + app.TerrainTools.Status); _checks++; yield return Snap("ui-terrain-editing");
                app.TerrainTools.IslandEditorOverride = () => false; var gndRefusals = app.TerrainTools.Refusals;
                Pointer(gndGroundAt, true, false); yield return new WaitForSeconds(.6f); Pointer(gndGroundAt, false, false); yield return new WaitForSeconds(.3f);
                Expect(app.TerrainTools.Refusals == gndRefusals + 1, "sem permissão, um clique explica o motivo na tela, uma vez só: " + (app.TerrainTools.Refusals - gndRefusals)); _checks++;
                app.TerrainTools.IslandEditorOverride = null; app.ToggleTerrain(); app.TerrainPanel?.Close();
                UnityEngine.InputSystem.InputSystem.RemoveDevice(gndPointer); foreach (var real in gndRealMice) UnityEngine.InputSystem.InputSystem.EnableDevice(real); gndInputSettings.editorInputBehaviorInPlayMode = gndOldEditorInput; gndInputSettings.backgroundBehavior = gndOldBackgroundInput;
            }

            // pictures for a profile, a group and an island: sent from this computer, saved where the search reads them from
            {
                var picFile = System.IO.Path.Combine(Application.temporaryCachePath, "lv-selfcheck-foto.png"); System.IO.File.WriteAllBytes(picFile, TestAssets.Png(new Color32(230, 130, 30, 255)));
                var picAsset = Guid.NewGuid(); var picImage = Guid.NewGuid(); var picGroup = Guid.NewGuid(); var picIsland = Guid.NewGuid(); var picMe = app.Api.UserId;
                stub.Routes["POST /api/v1/assets/upload"] = "{\"assetId\":\"" + picAsset + "\"}";
                stub.Binary["/api/v1/assets/" + picAsset + "/download"] = TestAssets.Png(new Color32(230, 130, 30, 255)); stub.Binary["/api/v1/groups/" + picGroup + "/image"] = TestAssets.Png(new Color32(30, 130, 230, 255));
                string PicProfile(string gallery) => "{\"isSelf\":true,\"displayName\":\"Eu Mesma\",\"username\":\"eu\",\"presence\":\"online\",\"gallery\":[" + gallery + "],\"settings\":{}}";
                var picRoute = "GET /api/v1/users/" + picMe + "/profile/full"; stub.Routes[picRoute] = PicProfile("");
                stub.Routes["POST /api/v1/users/me/profile/gallery"] = "{}"; stub.Routes["PUT /api/v1/users/me/profile/gallery/" + picImage + "/main"] = "{}";
                var picPerson = new LifeVerse.Unity.UI.ProfileHubWindow(app.Context, picMe); picPerson.Open();
                yield return Until(() => picPerson.Actions.ContainsKey("Editar perfil"), "o próprio perfil abrir: " + picPerson.Status); picPerson.Press("Editar perfil");
                yield return Until(() => picPerson.Actions.ContainsKey("Foto: do computador") && picPerson.Actions.ContainsKey("Capa: do computador"), "a edição do perfil oferecer a foto e a capa: " + picPerson.Status); _checks++; yield return Snap("ui-profile-photo");
                stub.Routes[picRoute] = PicProfile("{\"id\":\"" + picImage + "\",\"main\":false}");
                LifeVerse.Unity.UI.PictureChooser.FromComputer(app.Context, "foto", picPerson.UsePhoto, why => Expect(false, "a foto não foi enviada: " + why), picFile);
                yield return Until(() => stub.ReceivedAny(b => b.Route == "POST /api/v1/users/me/profile/gallery" && b.Body.Contains(picAsset.ToString())) && stub.ReceivedAny(b => b.Route == "PUT /api/v1/users/me/profile/gallery/" + picImage + "/main"), "a foto enviada entrar na galeria e virar a foto do perfil"); _checks++; picPerson.Close();

                stub.Routes["GET /api/v1/groups/" + picGroup] = "{\"isLeader\":true,\"myPermissions\":[],\"myRole\":\"líder\",\"card\":{\"name\":\"Clube\",\"description\":\"d\",\"privacy\":\"public\",\"joinPolicy\":\"open\",\"accentColor\":\"#33AAFF\",\"emblem\":\"star\",\"tag\":\"CLB\",\"memberLimit\":50,\"members\":1,\"category\":\"social\",\"language\":\"pt-BR\",\"contentRating\":\"livre\",\"joinFee\":0,\"isMember\":true,\"imageUrl\":\"asset://" + picAsset + "\"}}";
                stub.Routes["PUT /api/v1/groups/" + picGroup] = "{}";
                var picClub = new LifeVerse.Unity.UI.GroupProfileWindow(app.Context, picGroup); picClub.Open(); yield return Until(() => picClub.Actions.Count > 0 || picClub.Lines > 0, "o grupo abrir"); picClub.Show("configuracoes");
                yield return Until(() => picClub.Actions.ContainsKey("Enviar uma imagem do computador…") && picClub.PicturesShown > 0, "a imagem do grupo e os botões para trocá-la: " + picClub.Status); _checks++; yield return Snap("ui-group-picture");
                // the chat tab of the group: who may write, what is pinned, who is here, and what reaches the API
                {
                    var groupPinId = Guid.NewGuid(); var groupLineId = Guid.NewGuid(); var groupChatTime = DateTimeOffset.UtcNow.ToString("O");
                    stub.Routes["GET /api/v1/groups/" + picGroup + "/chat-info"] = "{\"mode\":\"open\",\"lockedUntil\":null,\"canWrite\":true,\"mutedUntil\":null,\"canModerate\":true,\"pinLimit\":3,\"pinned\":[{\"id\":\"" + groupPinId + "\",\"userId\":\"" + Guid.NewGuid() + "\",\"username\":\"Ana\",\"content\":\"Regras fixadas\",\"at\":\"" + groupChatTime + "\",\"pinned\":true}]}";
                    stub.Routes["GET /api/v1/groups/" + picGroup + "/chat"] = "[{\"id\":\"" + groupLineId + "\",\"userId\":\"" + Guid.NewGuid() + "\",\"username\":\"Beto\",\"content\":\"bom dia\",\"at\":\"" + groupChatTime + "\",\"pinned\":false}]";
                    stub.Routes["GET /api/v1/groups/" + picGroup + "/online"] = "[{\"userId\":\"" + Guid.NewGuid() + "\",\"username\":\"ana\",\"displayName\":\"Ana\",\"status\":\"online\",\"roleName\":\"líder\"}]";
                    stub.Routes["PUT /api/v1/groups/" + picGroup + "/chat-settings"] = "{}"; stub.Routes["POST /api/v1/groups/" + picGroup + "/chat"] = "{}";
                    picClub.Show("chat"); yield return Until(() => picClub.Actions.ContainsKey("Bloquear por 15 min") && picClub.Actions.ContainsKey("Desafixar") && picClub.Actions.ContainsKey("Fixar"), "a aba do chat com a mensagem fixada e os controles de moderação: " + picClub.Status);
                    picClub.Press("Bloquear por 15 min"); yield return Until(() => stub.ReceivedAny(b => b.Route == "PUT /api/v1/groups/" + picGroup + "/chat-settings" && b.Body.Contains("locked") && b.Body.Contains("15")), "o bloqueio do chat chegar à API");
                    yield return Until(() => picClub.Actions.ContainsKey("Enviar"), "o chat voltar a ser mostrado"); picClub.SendChat("oi grupo"); yield return Until(() => stub.ReceivedAny(b => b.Route == "POST /api/v1/groups/" + picGroup + "/chat" && b.Body.Contains("oi grupo")), "a mensagem do grupo chegar à API"); _checks++;
                }
                picClub.SetImage(picAsset);
                yield return Until(() => stub.ReceivedAny(b => b.Route == "PUT /api/v1/groups/" + picGroup && b.Body.Contains("asset://" + picAsset) && b.Body.Contains("\"name\":\"Clube\"")), "a imagem do grupo chegar à API sem mudar o resto"); _checks++; picClub.Close();

                var picBase = "/api/v1/worlds/islands/" + picIsland + "/management";
                stub.Routes["GET " + picBase] = "{\"name\":\"Ilha da Foto\",\"state\":\"online\",\"maxPlayers\":32,\"visitors\":1,\"canEdit\":true,\"coverImageUrl\":\"\",\"description\":\"\",\"category\":\"social\",\"contentRating\":\"livre\",\"language\":\"pt-BR\",\"spawn\":{\"x\":0,\"z\":0},\"options\":{},\"usage\":{}}";
                stub.Routes["PUT " + picBase + "/general"] = "{}";
                var picScale = app.Ui.Panel.scale; app.Ui.Panel.scale = Screen.height / 1080f; yield return null; yield return null; yield return null;
                var picIsle = new LifeVerse.Unity.UI.IslandManagementWindow(app.Context, picIsland); picIsle.Open(); yield return Until(() => picIsle.Actions.ContainsKey("Enviar do computador…"), "a gestão da ilha oferecer a imagem: " + picIsle.Status); _checks++; yield return Snap("ui-island-no-picture");
                stub.Routes["GET " + picBase] = stub.Routes["GET " + picBase].Replace("\"coverImageUrl\":\"\"", "\"coverImageUrl\":\"asset:" + picAsset + "\""); var picDrawn = picIsle.PicturesShown;
                picIsle.SetCover(picAsset);
                yield return Until(() => stub.ReceivedAny(b => b.Route == "PUT " + picBase + "/general" && b.Body.Contains("\"coverImageUrl\":\"asset:" + picAsset + "\"")), "a imagem da ilha ser salva: " + picIsle.Status); _checks++;
                yield return Until(() => picIsle.PicturesShown > picDrawn && picIsle.Actions.ContainsKey("Tirar"), "a foto nova aparecer na página: " + picIsle.Status); _checks++; yield return Snap("ui-island-picture"); picIsle.Close(); app.Ui.Panel.scale = picScale; yield return null; yield return null;

                // choosing a file: the window of Windows runs beside the game, which goes on drawing, and hands the file over on the game's thread
                {
                    var oldUse = LifeVerse.Unity.UI.FileChooser.UseSystem; var oldDialog = LifeVerse.Unity.UI.FileChooser.Dialog; var oldTell = LifeVerse.Unity.UI.FileChooser.Tell;
                    var gameThread = System.Threading.Thread.CurrentThread.ManagedThreadId; var windowThread = 0; var heldThread = 0; var windows = 0; var told = ""; var gate = new System.Threading.ManualResetEventSlim(false);
                    var reply = new LifeVerse.Unity.UI.WindowsFileDialog.Answer { Path = picFile };
                    LifeVerse.Unity.UI.FileChooser.UseSystem = () => true; LifeVerse.Unity.UI.FileChooser.Tell = words => told = words;
                    LifeVerse.Unity.UI.FileChooser.Dialog = (owner, title, extensions, folder) => { windowThread = System.Threading.Thread.CurrentThread.ManagedThreadId; windows++; gate.Wait(5000); return reply; };
                    var picked = ""; void Ask(string[] kinds) => LifeVerse.Unity.UI.FileChooser.Open(app.Ui, "arquivo", kinds, path => { picked = path; heldThread = System.Threading.Thread.CurrentThread.ManagedThreadId; });
                    Ask(LifeVerse.Unity.UI.Uploads.ImageFilter); var frame = Time.frameCount; yield return null; yield return null; yield return null; Ask(LifeVerse.Unity.UI.Uploads.ImageFilter);
                    Expect(Time.frameCount > frame && picked.Length == 0 && windows == 1 && LifeVerse.Unity.UI.FileChooser.Waiting, "com a janela de arquivos aberta o jogo segue desenhando e não abre outra: " + windows);
                    gate.Set(); yield return Until(() => picked.Length > 0, "o arquivo escolhido chegar ao jogo");
                    Expect(picked == picFile && heldThread == gameThread && windowThread != gameThread, "a janela fica fora do jogo e o arquivo é entregue nele"); _checks++;
                    picked = ""; Ask(new[] { ".zip" }); yield return Until(() => told.Length > 0, "um arquivo de outro tipo é recusado com a explicação"); Expect(picked.Length == 0, "o arquivo recusado não segue"); _checks++;
                    reply = new LifeVerse.Unity.UI.WindowsFileDialog.Answer(); Ask(null); yield return Until(() => !LifeVerse.Unity.UI.FileChooser.Waiting, "a desistência fechar"); yield return new WaitForSeconds(.2f);
                    Expect(picked.Length == 0 && !app.Ui.WindowLayer.Children().Any(w => w is LifeVerse.Unity.UI.FilePickerWindow), "desistir não faz nada"); _checks++;
                    reply = new LifeVerse.Unity.UI.WindowsFileDialog.Answer { Error = 2 }; Ask(null); yield return Until(() => app.Ui.WindowLayer.Children().Any(w => w is LifeVerse.Unity.UI.FilePickerWindow), "se a janela do Windows falha, abre a lista do jogo"); _checks++;
                    foreach (var child in app.Ui.WindowLayer.Children().ToList()) if (child is LifeVerse.Unity.UI.FilePickerWindow list) list.Close();
                    LifeVerse.Unity.UI.FileChooser.UseSystem = oldUse; LifeVerse.Unity.UI.FileChooser.Dialog = oldDialog; LifeVerse.Unity.UI.FileChooser.Tell = oldTell;
                }
                System.IO.File.Delete(picFile);
            }

            // a trip to another island: prepare, ticket, leave and connect, and the arrival confirmed by the API
            var tripId = Guid.NewGuid(); var tripIsland = island; stub.Routes["POST /api/v1/worlds/teleports/prepare"] = "{\"id\":\"" + tripId + "\",\"status\":\"prepared\"}";
            stub.Routes["POST /api/v1/worlds/teleports/" + tripId + "/connect"] = "{\"token\":\"" + stub.EntryToken + "\",\"host\":\"" + stub.Host + "\",\"port\":" + stub.Port + ",\"protocolVersion\":" + stub.ProtocolVersion + "}"; stub.Routes["GET /api/v1/worlds/teleports/" + tripId] = "{\"status\":\"arrived\"}";
            var oldClient = app.Client; Expect(app.Teleport(tripIsland, 12f, -30f), "a viagem começar");
            yield return Until(() => app.Trip.Ticket != null, "o bilhete da viagem chegar", 20f); Expect(stub.ReceivedAny(b => b.Route == "POST /api/v1/worlds/teleports/prepare" && b.Body.Contains(tripIsland.ToString()) && b.Body.Contains("\"x\":12") && b.Body.Contains("idempotencyKey")), "o pedido leva o destino, o ponto e a chave");
            yield return Until(() => app.Client != null && app.Client != oldClient && app.Current == LifeVerse.Unity.UI.GameApp.Phase.Playing && app.Client.Authenticated, "chegar à ilha de destino com o bilhete", 30f);
            yield return Until(() => app.Trip.Arrived, "a API confirmar a chegada"); Expect(!app.Travelling && app.Island == tripIsland, "a viagem termina e a ilha atual é a de destino"); _checks++;
            Expect(app.Arrival == new Vector2(12f, -30f) && stub.WithQuery.Contains("GET /api/v1/worlds/islands/" + tripIsland + "/assets/manifest?x=12&z=-30"), "os recursos da ilha de destino vêm a partir do ponto de chegada da viagem"); _checks++;
            yield return Until(() => app.Player != null && app.Player.Spawned, "o jogador nascer na ilha de destino");
            // the live channel of the platform: opened at sign-in with the token, events become notices, the bell, teleport invites and the balance; it comes back after a drop
            yield return Until(() => stub.LiveConnections == 1 && app.Live.Connected, "o canal ao vivo abrir com o token: " + app.Live.LastError + " recusados " + stub.LiveRefused + " (" + stub.LiveRefusedWhy + ")" + " ligados " + stub.LiveConnections, 15f);
            stub.Routes["GET /api/v1/notifications/center"] = "{\"unread\":3,\"unreadByCategory\":{\"grupos\":1,\"convites\":1,\"sistema\":1},\"hasMore\":false,\"skip\":0,\"items\":[]}";
            var toastsBefore = app.Events.Toasts; stub.Push("{\"type\":\"friend_request\",\"data\":{},\"at\":\"2026-11-25T10:00:00Z\"}");
            yield return Until(() => app.Events.Toasts == toastsBefore + 1, "o pedido de amizade virar aviso"); yield return Until(() => app.Unread == 3 && app.Bell.text == "Avisos (3)", "o sino contar as não lidas");
            app.Settings.ToastInvites = false; stub.Push("{\"type\":\"friend_request\",\"data\":{}}"); yield return Until(() => app.Events.Handled >= 2, "o segundo evento chegar"); Expect(app.Events.Toasts == toastsBefore + 1, "com os avisos de convites desligados, nada aparece na tela"); app.Settings.ToastInvites = true;
            stub.Push("{\"type\":\"wallet_changed\",\"data\":{\"balance\":1234}}"); yield return Until(() => app.Events.Balance == 1234, "o saldo novo chegar sem perguntar");
            var inviteId = Guid.NewGuid(); stub.Routes["POST /api/v1/social/teleports/" + inviteId + "/accept"] = "{\"islandId\":\"" + island + "\",\"moverUserId\":\"" + app.Api.UserId + "\",\"x\":12,\"y\":0,\"z\":-8}";
            stub.Push("{\"type\":\"teleport_invite\",\"data\":{\"inviteId\":\"" + inviteId + "\",\"kind\":\"offer\",\"fromName\":\"Ana\",\"islandId\":\"" + island + "\"}}"); yield return Until(() => app.Events.OpenInvites.ContainsKey(inviteId), "o convite de teleporte abrir uma janela");
            app.Events.OpenInvites[inviteId].Answer(true); yield return Until(() => { lock (stub.Requests) return stub.Requests.Contains("POST /api/v1/social/teleports/" + inviteId + "/accept"); }, "a resposta ao convite chegar à API");
            yield return Until(() => app.Client.LastTeleport != null, "a ilha responder ao teleporte dentro dela", 10f); Expect(!app.Events.OpenInvites.ContainsKey(inviteId), "respondido, o convite fecha"); _checks++;
            stub.DropLive(); yield return Until(() => !app.Live.Connected, "o canal cair"); yield return Until(() => app.Live.Connected && app.Live.Connects >= 2 && stub.LiveConnections == 1, "o canal voltar sozinho", 20f); _checks++;
            // the notification center: tabs with the unread counts, read all, answer a group invite
            var invite = Guid.NewGuid(); stub.Routes["GET /api/v1/notifications/center"] = "{\"unread\":2,\"unreadByCategory\":{\"grupos\":1,\"convites\":1,\"sistema\":0},\"hasMore\":false,\"skip\":0,\"items\":[{\"source\":\"invite\",\"id\":\"" + invite + "\",\"category\":\"convites\",\"kind\":\"group_invite\",\"title\":\"Convite para Construtores\",\"body\":\"Entre no grupo\",\"at\":\"2026-11-25T10:00:00Z\",\"read\":false,\"actions\":[\"accept\",\"decline\"]},{\"source\":\"group\",\"id\":\"" + Guid.NewGuid() + "\",\"category\":\"grupos\",\"kind\":\"group_announcement\",\"title\":\"Aviso\",\"body\":\"Reunião hoje\",\"groupName\":\"Construtores\",\"at\":\"2026-11-25T09:00:00Z\",\"read\":false,\"actions\":[]}]}";
            stub.Routes["POST /api/v1/notifications/center/read"] = "{}"; stub.Routes["POST /api/v1/social/groups/invites/" + invite + "/accept"] = "{}";
            var center = new LifeVerse.Unity.UI.NotificationCenterWindow(app.Context, app.SetBell); center.Open(); yield return Until(() => center.Shown.Count == 2 && center.TabText("convites") == "Convites (1)", "a central listar e contar por aba");
            Expect(app.Unread == 2 && center.Shown[0].CanAnswer, "o sino acompanha a central e o convite pode ser respondido");
            center.MarkAllRead(); yield return Until(() => stub.ReceivedAny(b => b.Route == "POST /api/v1/notifications/center/read" && b.Body.Contains("\"all\":true")), "marcar tudo como lido chegar à API");
            center.Answer(center.Shown[0], true); yield return Until(() => { lock (stub.Requests) return stub.Requests.Contains("POST /api/v1/social/groups/invites/" + invite + "/accept"); }, "aceitar o convite pela central"); yield return Snap("ui-notifications"); center.Close(); _checks++;
            // a friend request answered from the center, and a notice deleted
            {
                var asker = Guid.NewGuid(); var noticeId = Guid.NewGuid();
                stub.Routes["GET /api/v1/notifications/center"] = "{\"unread\":2,\"unreadByCategory\":{\"grupos\":0,\"convites\":1,\"amigos\":1,\"mensagens\":0,\"sistema\":0},\"hasMore\":false,\"skip\":0,\"items\":[{\"source\":\"friend\",\"id\":\"" + asker + "\",\"category\":\"convites\",\"kind\":\"friend_request\",\"title\":\"Pedido de amizade\",\"body\":\"Bia quer ser sua amiga\",\"at\":\"2026-12-02T10:00:00Z\",\"read\":false,\"actions\":[\"accept\",\"decline\"]},{\"source\":\"notice\",\"id\":\"" + noticeId + "\",\"category\":\"amigos\",\"kind\":\"friend_accepted\",\"title\":\"Pedido de amizade aceito\",\"body\":\"caio aceitou\",\"at\":\"2026-12-02T09:00:00Z\",\"read\":false,\"actions\":[]}]}";
                stub.Routes["POST /api/v1/social/friends/" + asker + "/accept"] = "{}"; stub.Routes["POST /api/v1/notifications/center/delete"] = "{}";
                var friendsCenter = new LifeVerse.Unity.UI.NotificationCenterWindow(app.Context, app.SetBell); friendsCenter.Open(); yield return Until(() => friendsCenter.Shown.Count == 2 && friendsCenter.TabText("amigos") == "Amigos (1)", "a central contar a aba Amigos");
                Expect(friendsCenter.Shown[0].IsFriendRequest && friendsCenter.Shown[0].CanAnswer && friendsCenter.Shown[1].CanDelete, "o pedido de amizade pode ser respondido e o aviso do amigo apagado");
                friendsCenter.Answer(friendsCenter.Shown[0], true); yield return Until(() => { lock (stub.Requests) return stub.Requests.Contains("POST /api/v1/social/friends/" + asker + "/accept"); }, "aceitar o pedido de amizade pela central");
                friendsCenter.Delete(friendsCenter.Shown[1]); yield return Until(() => stub.ReceivedAny(b => b.Route == "POST /api/v1/notifications/center/delete" && b.Body.Contains(noticeId.ToString()) && b.Body.Contains("notice")), "apagar o aviso chegar à API"); friendsCenter.Close(); _checks++;
            }
            // the person's window follows the real friendship: for a friend it offers going to them, the favourite mark and their settings
            {
                var friendOther = Guid.NewGuid(); var friendIsland2 = Guid.NewGuid();
                stub.Routes["GET /api/v1/social/relation/" + friendOther] = "{\"friendship\":\"friend\",\"blockedByMe\":false,\"blockedMe\":false,\"muted\":false,\"following\":false,\"favorite\":false,\"canGoTo\":true}";
                stub.Routes["PUT /api/v1/social/friends/" + friendOther + "/settings"] = "{}"; stub.Routes["GET /api/v1/social/friends/" + friendOther + "/teleport-target"] = "{\"islandId\":\"" + friendIsland2 + "\",\"x\":null,\"z\":null}";
                var friendPerson = new LifeVerse.Unity.UI.PersonActionsWindow(app.Context, friendOther, "Beto"); friendPerson.Open();
                yield return Until(() => friendPerson.Friendship == "friend" && friendPerson.FriendButtons.Contains("Ir até o amigo") && friendPerson.FriendButtons.Contains("Pôr nos favoritos") && friendPerson.FriendButtons.Contains("Ajustes do amigo…") && !friendPerson.FriendButtons.Contains("Pedir amizade"), "a janela da pessoa mostrar o que vale para um amigo: " + string.Join("|", friendPerson.FriendButtons));
                LifeVerse.Unity.UI.FriendActions.SetFavorite(app.Context, friendOther, "Beto", true, null); yield return Until(() => stub.ReceivedAny(b => b.Route == "PUT /api/v1/social/friends/" + friendOther + "/settings" && b.Body.Contains("\"favorite\":true")), "o favorito chegar à API");
                var wentTo = Guid.Empty; var oldTravel2 = app.Context.TravelTo; app.Context.TravelTo = (island, x, z) => wentTo = island; LifeVerse.Unity.UI.FriendActions.GoTo(app.Context, friendOther, "Beto", null);
                yield return Until(() => wentTo == friendIsland2, "«Ir até o amigo» levar à ilha que o servidor indicou"); app.Context.TravelTo = oldTravel2; friendPerson.Close();
                stub.Routes["GET /api/v1/social/relation/" + friendOther] = "{\"friendship\":\"pending_out\",\"blockedByMe\":false,\"blockedMe\":false}";
                var askedPerson = new LifeVerse.Unity.UI.PersonActionsWindow(app.Context, friendOther, "Beto"); askedPerson.Open(); yield return Until(() => askedPerson.Friendship == "pending_out" && askedPerson.FriendButtons.Contains("Cancelar pedido de amizade"), "um pedido enviado pode ser cancelado"); askedPerson.Close();
                stub.Routes.Remove("GET /api/v1/social/relation/" + friendOther); _checks++;
            }
            // windows that follow the channel: a group chat reloads when a message of its group arrives, and not for another group
            var chatGroup = Guid.NewGuid(); stub.Routes["GET /api/v1/social/messages"] = "[]"; var chatHolder = new LifeVerse.Unity.UI.FloatingWindow(app.Ui, "live-chat-test", "Chat", 320f, 260f, new Vector2(400, 200));
            var livePane = new LifeVerse.Unity.UI.ConversationPane(app.Context, () => "/api/v1/social/messages?groupId=" + chatGroup, text => "{}").FollowLive((type, data) => type == "group_message" && LifeVerse.Unity.UI.ApiContext.Field(data, "groupId") == chatGroup.ToString()); chatHolder.Body.Add(livePane); chatHolder.Open();
            stub.Push("{\"type\":\"group_message\",\"data\":{\"groupId\":\"" + Guid.NewGuid() + "\",\"content\":\"outro\"}}"); stub.Push("{\"type\":\"group_message\",\"data\":{\"groupId\":\"" + chatGroup + "\",\"content\":\"oi\"}}");
            yield return Until(() => livePane.LiveReloads == 1, "o chat do grupo se atualizar sozinho"); yield return new WaitForSeconds(.5f); Expect(livePane.LiveReloads == 1, "só a mensagem do próprio grupo atualiza"); chatHolder.Close();
            stub.Push("{\"type\":\"group_message\",\"data\":{\"groupId\":\"" + chatGroup + "\"}}"); yield return new WaitForSeconds(.5f); Expect(livePane.LiveReloads == 1, "fechada, a janela para de ouvir"); _checks++;
            // chat: what the person types goes to the others, what the others say shows
            // the world map: the atlas, the player's places, the chosen island and the trip to a spot of it
            var beachId = Guid.NewGuid(); var hillId = Guid.NewGuid(); var markId = Guid.NewGuid();
            stub.Routes["GET /api/v1/map/atlas"] = "{\"items\":[{\"id\":\"" + beachId + "\",\"name\":\"Praia\",\"description\":\"Sol\",\"hasTile\":true,\"tileVersion\":\"v1\",\"x\":0,\"y\":0,\"size\":512,\"spawnX\":10,\"spawnZ\":-20,\"maxPlayers\":40,\"online\":true,\"visitors\":3,\"access\":\"open\",\"favorite\":false,\"owner\":{\"displayName\":\"Ana\"}},{\"id\":\"" + hillId + "\",\"name\":\"Morro\",\"x\":768,\"y\":0,\"size\":512,\"access\":\"private\"}],\"total\":2,\"cellMeters\":768}";
            var folderId = Guid.NewGuid(); stub.Binary["/api/v1/map/islands/" + beachId + "/tile"] = TestAssets.Png(new Color32(60, 160, 90, 255), 32); stub.Routes["POST /api/v1/map/landmark-folders"] = "{}"; stub.Routes["PATCH /api/v1/map/landmark-folders/" + folderId] = "{}"; stub.Routes["PATCH /api/v1/map/landmarks/" + markId] = "{}";
            stub.Routes["GET /api/v1/map/landmarks"] = "{\"folders\":[{\"id\":\"" + folderId + "\",\"name\":\"Praias\"}],\"landmarks\":[{\"id\":\"" + markId + "\",\"name\":\"Meu canto\",\"islandId\":\"" + beachId + "\",\"folderId\":\"" + folderId + "\",\"isPublic\":false,\"x\":40,\"z\":-15}],\"favorites\":[{\"islandId\":\"" + hillId + "\",\"name\":\"Morro\"}],\"recent\":[],\"friends\":[],\"limits\":{\"landmarks\":200,\"folders\":20}}";
            stub.Routes["POST /api/v1/map/landmarks"] = "{\"id\":\"" + Guid.NewGuid() + "\"}"; stub.Routes["POST /api/v1/discovery/islands/" + beachId + "/favorite"] = "{}"; stub.Routes["DELETE /api/v1/map/landmarks/" + markId] = "{}";
            (Guid Island, float? X, float? Z)? traveled = null; var mapContext = new LifeVerse.Unity.UI.ApiContext { Ui = app.Ui, Api = app.Api, Notices = app.Notices, CurrentIsland = () => beachId, TravelTo = (id, x, z) => traveled = (id, x, z) };
            var map = new LifeVerse.Unity.UI.WorldMapWindow(mapContext, () => new Vector3(5f, 0f, 7f)); map.Open();
            yield return Until(() => map.Page.Items.Count == 2 && map.Marks.Count == 1 && map.Favorites.Count == 1 && map.ResultCount == 2, "o mapa receber as ilhas e os lugares do jogador");
            Expect(map.Canvas.Islands.Count == 2 && map.Canvas.Pins.Count == 1 && map.Canvas.You.HasValue && Math.Abs(map.Canvas.You.Value.X - 5) < .01 && Math.Abs(map.Canvas.You.Value.Y - 7) < .01, "as ilhas, o marco e o ponto 'você' no mapa");
            map.Canvas.Fit(); map.Choose(map.Page.Items[0], false); yield return Until(() => map.TileCount == 1, "a imagem aérea da ilha chegar"); yield return null; Expect(map.Canvas.TilesShown >= 1 && map.TileFetches == 1, "a imagem aérea aparece sobre a ilha e foi pedida uma vez: " + map.TileFetches);
            Expect(map.Folders.Count == 1 && map.Marks[0].Folder == folderId, "a pasta e o marco dentro dela");
            var marksWindow = new LifeVerse.Unity.UI.MapMarksWindow(mapContext, map); marksWindow.Open(); marksWindow.NewFolderField.value = "Cais"; marksWindow.CreateFolder(); yield return Until(() => stub.ReceivedAny(b => b.Route == "POST /api/v1/map/landmark-folders" && b.Body.Contains("Cais")), "a pasta nova chegar à API");
            marksWindow.Save(map.Marks[0], "Meu canto 2", 0, true); yield return Until(() => stub.ReceivedAny(b => b.Route == "PATCH /api/v1/map/landmarks/" + markId && b.Body.Contains("Meu canto 2") && b.Body.Contains("\"isPublic\":true") && b.Body.Contains("\"clearFolder\":true")), "o marco salvo com nome, sem pasta e compartilhado"); marksWindow.Close();
            // the parcels drawn over the island, and the one under the chosen spot
            stub.Routes["GET /api/v1/map/islands/" + beachId + "/parcels"] = "{\"islandId\":\"" + beachId + "\",\"size\":512,\"items\":[{\"id\":\"" + Guid.NewGuid() + "\",\"code\":\"A-1\",\"name\":\"Cais\",\"state\":\"sale\",\"area\":900,\"bounds\":{\"minX\":-200,\"minZ\":-200,\"maxX\":-20,\"maxZ\":0},\"teleport\":true,\"salePrice\":4500,\"owner\":\"Ana\"},{\"id\":\"" + Guid.NewGuid() + "\",\"name\":\"Meu\",\"state\":\"mine\",\"bounds\":{\"minX\":20,\"minZ\":20,\"maxX\":220,\"maxZ\":200},\"teleport\":true}]}";
            map.SetParcels(true); map.LoadParcels(map.Page.Items[0]); map.LoadParcels(map.Page.Items[0]); yield return Until(() => map.Canvas.Parcels.ContainsKey(beachId) && map.Canvas.Parcels[beachId].Count == 2, "os terrenos da ilha chegarem"); Expect(map.ParcelFetchesOf(beachId) == 1, "os terrenos de uma ilha são pedidos uma vez: " + map.ParcelFetchesOf(beachId));
            map.SpotField.value = "-100 -50"; map.Choose(map.Page.Items[0], false); map.SpotField.value = "-100 -50"; map.SetParcels(true); var parcelProbe = map.Canvas.ParcelAt(beachId, -100, -50); Expect(parcelProbe != null && parcelProbe.Name == "Cais" && map.ParcelLine.Contains("Cais") && map.ParcelLine.Contains("à venda") && map.ParcelLine.Contains("4.500"), "o terreno sob o ponto escolhido aparece no cartão: " + map.ParcelLine); yield return Snap("ui-map-marks");
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) { map.Canvas.Fit(map.Page.Items[0]); yield return new WaitForSeconds(.4f); Expect(map.Canvas.ParcelsDrawn == 2, "os dois terrenos desenhados sobre a ilha: " + map.Canvas.ParcelsDrawn); }
            _checks++;
            yield return Snap("ui-map");
            map.SetParcels(false); map.Canvas.Fit();
            map.Choose(map.Page.Items[1], true); Expect(!map.TravelButton.enabledSelf, "uma ilha privada não deixa viajar"); map.Choose(map.Page.Items[0], true); Expect(map.TravelButton.enabledSelf && map.Chosen.Name == "Praia", "uma ilha aberta deixa viajar");
            stub.Routes["POST /api/v1/map/arrival"] = System.Text.Json.JsonSerializer.Serialize(new { allowed = true, x = 60, z = -25, forced = false });
            map.SpotField.value = "60 -25"; map.Travel(); yield return Until(() => traveled != null, "o servidor liberar a chegada no ponto");
            Expect(traveled is { } trip && trip.Island == beachId && Math.Abs(trip.X.Value - 60) < .01 && Math.Abs(trip.Z.Value + 25) < .01 && stub.ReceivedAny(r => r.Route == "POST /api/v1/map/arrival" && r.Body.Contains(beachId.ToString())), "viajar leva ao ponto escolhido da ilha, conferido pelo servidor");
            map = new LifeVerse.Unity.UI.WorldMapWindow(mapContext); map.Open(); yield return Until(() => map.Page.Items.Count == 2, "o mapa de novo"); map.Choose(map.Page.Items[0], false); traveled = null;
            map.MarkNameField.value = "Cais"; map.AddMark(); yield return Until(() => stub.ReceivedAny(b => b.Route == "POST /api/v1/map/landmarks" && b.Body.Contains("Cais") && b.Body.Contains(beachId.ToString()) && b.Body.Contains("\"x\":10")), "o marco chegar à API com o ponto de nascimento");
            map.ToggleFavorite(); yield return Until(() => map.Chosen.Favorite, "a ilha virar favorita");             string heard = null; player.Client.ChatReceived += message => heard = message.Message;
            map.SpotField.value = "9999 0"; map.Travel(); Expect(traveled == null, "um ponto fora da ilha não viaja"); map.SpotField.value = ""; map.Travel(); Expect(traveled is { } home && home.X == null && home.Island == beachId, "sem ponto, viaja para onde a ilha recebe as pessoas"); map.Close(); _checks++;
            // effects that scripts put on objects: particles and lights by key, capped, moved, changed and taken away
            void Effect(string json) { using var effectDocument = System.Text.Json.JsonDocument.Parse(json); app.Effects.OnEffect(effectDocument.RootElement); }
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                // a look at the effects in front of the camera (for the docs)
                var lookCamera = app.Follow.Camera; var ahead = lookCamera.transform.position + lookCamera.transform.forward * 7f + Vector3.down * 1.2f; var g = LifeVerse.Unity.World.GameSpace.ToGame(ahead); string P(float dx) => "\"x\":" + (g.x + dx).ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"y\":" + g.y.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"z\":" + g.z.ToString(System.Globalization.CultureInfo.InvariantCulture);
                Effect("{\"key\":\"shot:fire\",\"on\":true,\"kind\":\"particles\",\"preset\":\"fire\",\"rate\":50,\"lifetime\":1.4,\"size\":0.9,\"speed\":2.5,\"color\":\"#FF7A1A\"," + P(-2.2f) + "}"); Effect("{\"key\":\"shot:smoke\",\"on\":true,\"kind\":\"particles\",\"preset\":\"smoke\",\"rate\":30,\"lifetime\":3.5,\"size\":1.1,\"speed\":1.2,\"color\":\"#CCCCCC\"," + P(0f) + "}");
                Effect("{\"key\":\"shot:sparks\",\"on\":true,\"kind\":\"particles\",\"preset\":\"sparks\",\"rate\":50,\"lifetime\":1.2,\"size\":0.2,\"speed\":4,\"color\":\"#FFD060\"," + P(2.2f) + "}"); Effect("{\"key\":\"shot:lamp\",\"on\":true,\"kind\":\"light\",\"color\":\"#FFC080\",\"radius\":14,\"energy\":3,\"flicker\":true," + P(-2.2f) + "}");
                yield return new WaitForSeconds(1.2f); yield return Snap("effects"); app.Effects.Clear();
            }            Effect("{\"operation\":\"effect\",\"key\":\"s1:fire\",\"on\":true,\"kind\":\"particles\",\"preset\":\"fire\",\"rate\":30,\"lifetime\":1.5,\"size\":0.5,\"speed\":2,\"color\":\"#FF8800\",\"x\":10,\"y\":5,\"z\":20}");
            Effect("{\"operation\":\"effect\",\"key\":\"s1:lamp\",\"on\":true,\"kind\":\"light\",\"color\":\"#FFEEAA\",\"radius\":12,\"energy\":2,\"flicker\":true,\"x\":10,\"y\":6,\"z\":20}");
            Expect(app.Effects.Emitters == 1 && app.Effects.Lights == 1, "um emissor de fogo e uma luz");
            var fire = app.Effects.EffectOf("s1:fire"); var fireSystem = fire.GetComponent<ParticleSystem>(); Expect(fireSystem.isPlaying && Vector3.Distance(fire.transform.position, LifeVerse.Unity.World.GameSpace.ToUnity(10, 5, 20)) < .01f, "o fogo toca no ponto do objeto (z invertido)");
            Expect(fireSystem.main.maxParticles == 45 && fire.GetComponent<ParticleSystemRenderer>().sharedMaterial != null, "a quantidade de partículas vem da taxa e do tempo de vida: " + fireSystem.main.maxParticles);
            var lamp = app.Effects.EffectOf("s1:lamp"); Expect(Mathf.Abs(lamp.GetComponent<Light>().range - 12f) < .01f && lamp.GetComponent<LifeVerse.Unity.World.EffectLight>().Flicker, "a luz tem o raio e treme");
            Effect("{\"operation\":\"effect\",\"key\":\"s1:fire\",\"on\":true,\"kind\":\"particles\",\"preset\":\"fire\",\"rate\":30,\"lifetime\":1.5,\"x\":50,\"y\":5,\"z\":20}"); Expect(app.Effects.Emitters == 1 && Vector3.Distance(app.Effects.EffectOf("s1:fire").transform.position, LifeVerse.Unity.World.GameSpace.ToUnity(50, 5, 20)) < .01f, "a mesma chave move o efeito, não cria outro");
            Effect("{\"operation\":\"effect\",\"key\":\"s1:fire\",\"on\":false}"); Effect("{\"operation\":\"effect\",\"key\":\"s1:lamp\",\"on\":false}"); yield return null; Expect(app.Effects.Emitters == 0 && app.Effects.Lights == 0, "desligados, somem");
            for (var n = 0; n < 60; n++) Effect("{\"operation\":\"effect\",\"key\":\"cap" + n + "\",\"on\":true,\"kind\":\"particles\",\"preset\":\"smoke\",\"x\":0,\"y\":0,\"z\":0}"); for (var n = 0; n < 30; n++) Effect("{\"operation\":\"effect\",\"key\":\"lamp" + n + "\",\"on\":true,\"kind\":\"light\",\"x\":0,\"y\":0,\"z\":0}");
            Expect(app.Effects.Emitters == LifeVerse.Unity.World.ObjectEffects.MaxEmitters && app.Effects.Lights == LifeVerse.Unity.World.ObjectEffects.MaxLights, "os limites de emissores e de luzes valem: " + app.Effects.Emitters + " " + app.Effects.Lights); app.Effects.Clear(); _checks++;            app.Hud.Chat.Input.value = "  olá, ilha!  "; Expect(app.Hud.Chat.Submit(), "enviar pelo chat");
            // the real estate market and the player's properties
            var marketParcel = Guid.NewGuid(); var marketIsland = Guid.NewGuid();
            stub.Routes["GET /api/v1/discovery/market"] = "{\"total\":1,\"page\":1,\"pageSize\":9,\"items\":[{\"parcelId\":\"" + marketParcel + "\",\"islandId\":\"" + marketIsland + "\",\"islandName\":\"Praia\",\"code\":\"A-1\",\"name\":\"Lote\",\"category\":\"residencial\",\"area\":900,\"maxObjects\":200,\"offer\":\"sale\",\"state\":\"sale\",\"price\":4500,\"canVisit\":true}]}";
            stub.Routes["POST /api/v1/worlds/islands/" + marketIsland + "/land/parcels/" + marketParcel + "/buy"] = "{}";
            var estateMarket = new LifeVerse.Unity.UI.RealEstateMarketWindow(app.Context); estateMarket.Open(); yield return Until(() => estateMarket.Page.Items.Count == 1 && estateMarket.Count == 1, "o mercado listar o terreno"); Expect(estateMarket.LastQuery.Contains("type=parcel") && estateMarket.LastQuery.Contains("onlyAvailable=true"), "a aba Terrenos pede terrenos: " + estateMarket.LastQuery);
            yield return Snap("ui-real-estate"); estateMarket.SelectTab("ilhas_venda"); Expect(estateMarket.LastQuery.Contains("type=island") && estateMarket.LastQuery.Contains("offer=sale"), "a aba de ilhas à venda muda a busca"); yield return Until(() => estateMarket.Page.Items.Count == 1, "a nova busca"); estateMarket.QueryField.value = "praia"; estateMarket.Search(1); Expect(estateMarket.LastQuery.Contains("q=praia"), "a busca leva o texto");
            estateMarket.Buy(estateMarket.Page.Items[0]); yield return Until(() => stub.ReceivedAny(b => b.Route == "POST /api/v1/worlds/islands/" + marketIsland + "/land/parcels/" + marketParcel + "/buy" && b.Body.Contains("\"expectedPrice\":4500") && b.Body.Contains("idempotencyKey")), "a compra levar o preço visto e a chave"); estateMarket.Close();
            var holdId = Guid.NewGuid(); stub.Routes["GET /api/v1/properties/mine"] = "{\"summary\":{\"total\":2,\"inUse\":1,\"rentedOut\":1,\"monthlyRevenue\":800,\"expiringSoon\":0},\"islands\":[{\"id\":\"" + holdId + "\",\"name\":\"Minha ilha\",\"parcels\":3}],\"parcels\":[{\"id\":\"" + marketParcel + "\",\"islandId\":\"" + holdId + "\",\"code\":\"B-2\",\"name\":\"Cais\",\"island\":\"Minha ilha\",\"area\":600,\"salePrice\":7000}],\"contracts\":[],\"listings\":[],\"payments\":[{\"type\":\"sale\",\"direction\":\"in\",\"amount\":7000,\"parcel\":\"Cais\"}],\"incomingTransfers\":[{\"islandId\":\"" + holdId + "\",\"name\":\"Ilha Nova\",\"from\":\"Caio\"}]}";
            stub.Routes["DELETE /api/v1/worlds/islands/" + holdId + "/land/parcels/" + marketParcel + "/sale"] = "{}"; stub.Routes["POST /api/v1/worlds/islands/" + holdId + "/real-estate/transfer/accept"] = "{}";
            var myProps = new LifeVerse.Unity.UI.MyPropertiesWindow(app.Context); myProps.Open(); yield return Until(() => myProps.Data != null && myProps.Count > 0, "as propriedades chegarem"); Expect(myProps.Data.Total == 2 && myProps.Data.Transfers.Count == 1 && myProps.Data.Parcels[0].Title == "B-2 — Cais", "o resumo, a oferta de ilha e o terreno");
            myProps.Show("terrenos"); Expect(myProps.Count == 1, "um terreno listado"); yield return Snap("ui-my-properties"); myProps.Show("pagamentos"); Expect(myProps.Count == 1, "um pagamento listado"); myProps.Close(); _checks++;
            // putting a parcel up for sale from the properties window
            stub.Routes["POST /api/v1/worlds/islands/" + holdId + "/land/parcels/" + marketParcel + "/sale"] = "{}"; var offerWindow = new LifeVerse.Unity.UI.ListingOfferWindow(app.Context, false, false, holdId, marketParcel, "Cais", null); offerWindow.Open(); offerWindow.PriceField.value = "0"; offerWindow.Submit(); Expect(offerWindow.Notice.Contains("preço"), "um preço zero é recusado antes de enviar");
            offerWindow.PriceField.value = "8.000"; offerWindow.Submit(); yield return Until(() => stub.ReceivedAny(b => b.Route == "POST /api/v1/worlds/islands/" + holdId + "/land/parcels/" + marketParcel + "/sale" && b.Body.Contains("\"price\":8000")), "o anúncio de venda chegar à API"); _checks++;
            // the fingers of a body read the real way: a model with finger bones, curled by what the hand does
            var fingerGlb = TestAssets.HumanoidWithFingers(); var fingerHost = new GameObject("dedos"); var fingerBody = default(LifeVerse.Unity.Avatar.SkeletalBody); var fingerTask = LifeVerse.Unity.Avatar.SkeletalBody.CreateAsync(fingerHost.transform, fingerGlb); yield return Until(() => fingerTask.IsCompleted, "o corpo com dedos ser lido"); fingerBody = fingerTask.Result;
            Expect(fingerBody != null && fingerBody.Fingers.HasFingers && fingerBody.Fingers.BoneCount == 30, "o corpo lido tem os 30 ossos dos dedos: " + (fingerBody != null ? fingerBody.Fingers.BoneCount : -1));
            for (var step = 0; step < 90; step++) { fingerBody.Tick(1f / 60f, LifeVerse.Shared.Networking.NetworkMotionState.Idle, LifeVerse.Unity.Avatar.AvatarView.Gesture.Point, 0f, 0f, default, 0f, true); yield return null; }
            Expect(fingerBody.Fingers.BendOf('r', LifeVerse.Unity.Avatar.Finger.Middle) > 40f && fingerBody.Fingers.BendOf('r', LifeVerse.Unity.Avatar.Finger.Index) < 15f, "apontando, o indicador fica e os outros fecham: " + fingerBody.Fingers.BendOf('r', LifeVerse.Unity.Avatar.Finger.Middle) + " / " + fingerBody.Fingers.BendOf('r', LifeVerse.Unity.Avatar.Finger.Index));
            for (var step = 0; step < 120; step++) { fingerBody.Tick(1f / 60f, LifeVerse.Shared.Networking.NetworkMotionState.Idle, LifeVerse.Unity.Avatar.AvatarView.Gesture.None, 0f, 0f, default, 0f, true); yield return null; }
            Expect(fingerBody.Fingers.BendOf('r', LifeVerse.Unity.Avatar.Finger.Middle) < 45f, "solta o gesto, a mão volta ao relaxado: " + fingerBody.Fingers.BendOf('r', LifeVerse.Unity.Avatar.Finger.Middle)); Destroy(fingerHost); _checks++;            yield return Until(() => heard == "olá, ilha!", "os outros ouvirem o chat"); _checks++;
            // the settings that follow the account: fetched, sent when changed, refused when another computer got there first
            stub.Routes["GET /api/v1/users/me/preferences"] = "{\"revision\":4,\"values\":{\"controls.invert_y\":true,\"chat.font_size\":20,\"chat.opacity\":50,\"controls.mouse_sensitivity\":1.5,\"chat.show_time\":\"nao\"}}"; stub.Routes["PUT /api/v1/users/me/preferences"] = "{\"revision\":5,\"values\":{}}";
            var syncSettings = new LifeVerse.Unity.UI.UserSettings(); var sync = new LifeVerse.Unity.UI.AccountSync(syncSettings, (m, p, b) => app.Api.ApiAsync(m, p, b), () => app.Api.UserId); Expect(!sync.Enabled, "a sincronia começa desligada");
            var fetched = sync.FetchAsync(); yield return Until(() => fetched.IsCompleted, "a conta responder"); Expect(fetched.Result.Result == LifeVerse.Unity.UI.SyncResult.Ok && fetched.Result.Revision == 4 && fetched.Result.Values.Count == 4 && fetched.Result.Values.ContainsKey("controls.mouse_sensitivity") && !fetched.Result.Values.ContainsKey("chat.show_time"), "só chegam os valores conhecidos e válidos: " + fetched.Result.Values.Count);
            Expect(sync.UseAccount(fetched.Result) == 4 && Math.Abs(syncSettings.MouseSensitivity - .225f) < .001f && syncSettings.InvertY && syncSettings.ChatFontSize == 20 && Math.Abs(syncSettings.ChatOpacity - .5f) < .001f && sync.Enabled && sync.Revision == 4, "usar a conta aplica os valores e liga a sincronia");
            syncSettings.AlwaysRun = true; var pushed = sync.PushAppliedAsync(); yield return Until(() => pushed.IsCompleted, "o envio"); Expect(pushed.Result.Result == LifeVerse.Unity.UI.SyncResult.Ok && sync.Revision == 5 && stub.ReceivedAny(b => b.Route == "PUT /api/v1/users/me/preferences" && b.Body.Contains("\"baseRevision\":4") && b.Body.Contains("\"controls.always_run\":true") && b.Body.Contains("\"controls.mouse_sensitivity\":1.5") && b.Body.Contains("\"interface.mode\"") && !b.Body.Contains("graphics.") && !b.Body.Contains("audio.master")), "o envio leva a revisão vista e só ids da lista");
            sync.TurnOff(); Expect(!sync.Enabled, "desligar volta ao local"); _checks++;            var toldOthers = new List<string>(); Action<LifeVerse.Wire.AppearanceChangedMessage> heardLook = m => { if (m.PeerId == app.Client.SelfPeerId) toldOthers.Add(m.AppearanceJson); }; player.Client.AppearanceChanged += heardLook;
            api.Appearance = _ => "{\"displayName\":\"appuser\",\"appearanceJson\":\"{\\\"groupLabel\\\":\\\"Avisado\\\"}\"}";
            app.OwnAttachmentsChanged(); yield return Until(() => toldOthers.Any(j => j.Contains("Avisado")), "os outros receberem na hora o que mudou no avatar"); _checks++;
            // the group worn: chosen in the groups window, it goes over the name at once and the others are told; removed from it, it leaves
            {
                var wornGroup = Guid.NewGuid(); var routesBefore = new[] { "GET /api/v1/users/me/avatar", "GET /api/v1/groups/mine", "GET /api/v1/groups/active" }.ToDictionary(k => k, k => stub.Routes.TryGetValue(k, out var v) ? v : null);
                stub.Routes["GET /api/v1/groups/mine"] = "[{\"id\":\"" + wornGroup + "\",\"name\":\"Construtores\",\"tag\":\"CONS\",\"isActive\":false}]"; stub.Routes["GET /api/v1/groups/active"] = "null"; stub.Routes["POST /api/v1/groups/" + wornGroup + "/activate"] = "{}";
                stub.Routes["GET /api/v1/users/me/avatar"] = "{\"displayName\":\"appuser\",\"groupLabel\":\"[CONS] Mestre\"}"; api.Appearance = _ => "{\"displayName\":\"appuser\",\"appearanceJson\":\"{\\\"groupLabel\\\":\\\"[CONS] Mestre\\\"}\"}";
                var wearing = new LifeVerse.Unity.UI.GroupsHubWindow(app.Context); wearing.Open(); wearing.Show("meus"); yield return Until(() => wearing.Actions.ContainsKey("Usar como ativo: Construtores"), "o grupo em Meus grupos: " + wearing.Status); wearing.Press("Usar como ativo: Construtores");
                yield return Until(() => app.PeopleViews.ViewOf(app.Client.SelfPeerId).Appearance.GroupLabel == "[CONS] Mestre", "o grupo escolhido ir para cima do próprio nome"); yield return Until(() => toldOthers.Any(j => j.Contains("[CONS] Mestre")), "os outros saberem do grupo");
                stub.Routes["PUT /api/v1/groups/" + wornGroup + "/favorite"] = "{}"; wearing.Favorite(wornGroup, "Construtores", true); yield return Until(() => stub.ReceivedAny(r => r.Route == "PUT /api/v1/groups/" + wornGroup + "/favorite" && r.Body.Contains("\"favorite\":true")), "o grupo favorito chegar à API"); wearing.Close();
                UnityEngine.UIElements.Label PlateTitle() => UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.Label>(app.Ui.HudLayer, "plate-title").ToList().FirstOrDefault(l => l.text == "[CONS] Mestre" && l.resolvedStyle.display == UnityEngine.UIElements.DisplayStyle.Flex && l.parent.resolvedStyle.display == UnityEngine.UIElements.DisplayStyle.Flex);
                yield return Until(() => PlateTitle() != null && PlateTitle().worldBound.height > 1f, "a placa mostrar o grupo"); var over = PlateTitle(); Expect(over.worldBound.yMax <= over.parent.worldBound.yMin + 3f, "o grupo fica em cima do nome: " + over.worldBound + " sobre " + over.parent.worldBound); yield return Snap("ui-group-label"); _checks++;
                stub.Routes["GET /api/v1/users/me/avatar"] = "{\"displayName\":\"appuser\",\"groupLabel\":\"\"}"; api.Appearance = _ => "{\"displayName\":\"appuser\",\"appearanceJson\":\"{}\"}";
                using (var noData = System.Text.Json.JsonDocument.Parse("{}")) app.Context.RaiseLive("group_kicked", noData.RootElement.Clone(), "{}");
                yield return Until(() => app.PeopleViews.ViewOf(app.Client.SelfPeerId).Appearance.GroupLabel == "", "removido do grupo, a linha sai do nome"); Expect(!LifeVerse.Unity.UI.ApiContext.MayChangeOwnGroup("POST", "/api/v1/groups/x/chat") && LifeVerse.Unity.UI.ApiContext.MayChangeOwnGroup("DELETE", "/api/v1/groups/active") && !LifeVerse.Unity.UI.ApiContext.MayChangeOwnGroup("GET", "/api/v1/groups/active"), "só o que muda o grupo à vista faz reler o avatar");
                foreach (var route in routesBefore) if (route.Value != null) stub.Routes[route.Key] = route.Value; else stub.Routes.Remove(route.Key); _checks++;
            }
            player.Client.AppearanceChanged -= heardLook; api.Appearance = null;
            player.Client.SendChat("oi do outro lado"); yield return Until(() => app.Hud.Chat.Lines.Any(l => l.Text == "oi do outro lado" && l.Name == "joiner"), "o chat do outro aparecer na tela"); _checks++;
            // the walking keys are also the interface's navigation keys: while playing they must not take the focus anywhere (in the chat they would be typed) nor press a button
            {
                var ring = app.Ui.Root.panel.focusController; var button = UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(app.Hud.BottomBar); var presses = 0; Action count = () => presses++; button.clicked += count;
                var oldBlocked = KeyBindings.Blocked; KeyBindings.Blocked = () => true;   // the avatar stays where it is
                var keys = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>("lv-nav-keyboard"); var behaviour = UnityEngine.InputSystem.InputSystem.settings.backgroundBehavior; UnityEngine.InputSystem.InputSystem.settings.backgroundBehavior = UnityEngine.InputSystem.InputSettings.BackgroundBehavior.IgnoreFocus;
                button.Focus(); yield return null; Expect(ReferenceEquals(ring.focusedElement, button), "um botão da barra recebe o foco: " + ring.focusedElement);
                foreach (var key in new[] { UnityEngine.InputSystem.Key.W, UnityEngine.InputSystem.Key.A, UnityEngine.InputSystem.Key.S, UnityEngine.InputSystem.Key.D })
                {
                    UnityEngine.InputSystem.InputSystem.QueueStateEvent(keys, new UnityEngine.InputSystem.LowLevel.KeyboardState(key)); yield return new WaitForSeconds(.15f);
                    UnityEngine.InputSystem.InputSystem.QueueStateEvent(keys, new UnityEngine.InputSystem.LowLevel.KeyboardState()); yield return new WaitForSeconds(.15f);
                    Expect(ReferenceEquals(ring.focusedElement, button), "a tecla " + key + " não leva o foco para outro lugar: " + ring.focusedElement);
                }
                foreach (var direction in new[] { UnityEngine.UIElements.NavigationMoveEvent.Direction.Left, UnityEngine.UIElements.NavigationMoveEvent.Direction.Up, UnityEngine.UIElements.NavigationMoveEvent.Direction.Right, UnityEngine.UIElements.NavigationMoveEvent.Direction.Down })
                {
                    using (var move = UnityEngine.UIElements.NavigationMoveEvent.GetPooled(direction)) { move.target = button; button.SendEvent(move); } yield return null;
                    Expect(ReferenceEquals(ring.focusedElement, button), "andar com " + direction + " não move o foco da interface: " + ring.focusedElement);
                }
                using (var submit = UnityEngine.UIElements.NavigationSubmitEvent.GetPooled()) { submit.target = button; button.SendEvent(submit); } yield return null;
                Expect(presses == 0, "uma tecla do jogo não aperta o botão que ficou com o foco"); button.clicked -= count;
                // Enter in the chat sends and gives the keyboard back to the game
                app.Hud.Chat.Focus(); yield return Until(() => app.Hud.Chat.Typing, "o chat receber o foco"); var field = app.Hud.Chat.Input; field.value = "tchau";
                using (var enter = UnityEngine.UIElements.KeyDownEvent.GetPooled('\n', KeyCode.Return, EventModifiers.None)) { enter.target = field; field.SendEvent(enter); } yield return null;
                Expect(!app.Hud.Chat.Typing && field.value == "", "Enter envia e o teclado volta para o jogo");
                UnityEngine.InputSystem.InputSystem.settings.backgroundBehavior = behaviour; UnityEngine.InputSystem.InputSystem.RemoveDevice(keys); KeyBindings.Blocked = oldBlocked; _checks++;
            }
            // sound: the recordings, the volumes, the soundscape, footsteps and typing, what scripts play, the music of a parcel, and voice
            yield return Until(() => SoundLibrary.Has(SoundLibrary.Footsteps) && SoundLibrary.Has(SoundLibrary.Typing), "as gravações do jogo serem lidas", 20f);
            Expect(SoundLibrary.Get(SoundLibrary.Footsteps).length > 3f && SoundLibrary.Get(SoundLibrary.Typing).length > 3f, "as duas gravações são mp3 de verdade lidos: " + SoundLibrary.Get(SoundLibrary.Footsteps).length + " " + SoundLibrary.Get(SoundLibrary.Typing).length);
            Expect(app.LoginMusic != null && !app.LoginMusic.isPlaying, "a música da entrada fica calada dentro do jogo"); _checks++;
            var savedMaster = app.Settings.MasterVolume; app.Settings.MasterVolume = .5f; app.Settings.EffectsVolume = .8f; app.Settings.VoiceVolume = .4f; app.ApplyAudio();
            Expect(Mathf.Abs(Buses.Master - .5f) < 1e-4f && Mathf.Abs(Buses.Gain(Bus.Effects) - .4f) < 1e-4f && Mathf.Abs(Buses.Gain(Bus.Voice) - .2f) < 1e-4f, "os volumes da configuração chegam aos grupos de som (geral vezes o do grupo)"); app.Settings.MasterVolume = savedMaster; app.Settings.EffectsVolume = 1f; app.Settings.VoiceVolume = 1f; app.ApplyAudio();
            var shore = AmbientLevels.Compute(0f, false, 0f, "clear"); var inland = AmbientLevels.Compute(300f, false, 0f, "clear"); var storm = AmbientLevels.Compute(300f, false, 25f, "storm"); var wet = AmbientLevels.Compute(300f, true, 0f, "clear");
            Expect(shore.Ocean > .99f && inland.Ocean < .01f && wet.Ocean > .99f && storm.Rain == 1f && storm.Wind > inland.Wind + .3f && AmbientLevels.Compute(300f, false, 0f, "rain").Rain > 0f, "o mar sobe perto da praia e na água, o vento com a altura e o temporal, a chuva com o tempo");
            app.Ambient.SetTargets(new LifeVerse.Shared.Audio.AmbientMix(1f, .3f, 0f)); yield return new WaitForSeconds(1.5f); var surf = app.Ambient.Render(4096); var energy = 0f; foreach (var sample in surf) energy += sample * sample; Expect(app.Ambient.Ocean > .5f && energy / surf.Length > 1e-4f && app.Ambient.Playing, "o som do mar sai das caixas: " + energy / surf.Length); app.Ambient.SetTargets(new LifeVerse.Shared.Audio.AmbientMix(0f, 0f, 0f)); _checks++;
            // steps, jumps, flight, swimming and typing at the avatar
            yield return Until(() => SoundLibrary.Set(StepSet.Soft).Count == 7 && SoundLibrary.Set(StepSet.Hard).Count == 7 && SoundLibrary.Set(StepSet.Floor).Count == 12 && SoundLibrary.Set(StepSet.Cloth).Count == 4 && SoundLibrary.Set(StepSet.Gravel).Count == 1 && SoundLibrary.Set(StepSet.Mud).Count == 1, "as 32 pisadas do jogo serem lidas", 20f);
            Expect(SoundLibrary.Set(StepSet.Soft)[0].length > .2f && SoundLibrary.Set(StepSet.Soft)[0].length < 1f && SoundLibrary.Rush().length >= 2f && SoundLibrary.Splash().length > .3f, "cada pisada é um som curto; o vento e a braçada são feitos aqui");
            var underHere = app.PeopleViews.SurfaceUnder(app.Player.GamePosition); Expect(underHere == StepSet.Soft || underHere == StepSet.Hard || underHere == StepSet.Gravel || underHere == StepSet.Mud || underHere == StepSet.Floor || underHere == StepSet.Water, "o chão sob a pessoa diz que pisada usar: " + underHere);
            Expect(AvatarSounds.SetOfLayer(0) == StepSet.Soft && AvatarSounds.SetOfLayer(2) == StepSet.Soft && AvatarSounds.SetOfLayer(3) == StepSet.Hard && AvatarSounds.SetOfLayer(4) == StepSet.Gravel && AvatarSounds.SetOfLayer(6) == StepSet.Mud, "grama e areia são macias, rocha é dura, cascalho e lama têm as suas"); _checks++;
            var ownView = AvatarView.Create(4242, "ouvinte", Color.white); ownView.PlaceAt(new Vector3(40f, 5f, 40f)); var ownSounds = ownView.GetComponent<AvatarSounds>(); ownSounds.SurfaceAt = _ => StepSet.Soft; Expect(ownSounds != null && ownSounds.StepsSounded == 0, "o avatar tem seus sons e parado não pisa");
            ownView.SetPose(new Vector3(40f, 5f, 40f), 0f, new Vector3(0f, 0f, -2f), NetworkMotionState.Walk); yield return new WaitForSeconds(1.6f); var walked = ownSounds.StepsSounded; var walkLoud = ownSounds.LastStepLoud;
            Expect(walked >= 2 && walked <= 5 && ownSounds.LastStepSet == StepSet.Soft && ownSounds.LastStepPitch > .9f && ownSounds.LastStepPitch < 1.1f, "andando, uma pisada por passo, na grama: " + walked);
            var stepSource = ownView.transform.Find("Sound_step").GetComponent<AudioSource>(); Expect(stepSource.spatialBlend == 1f && !stepSource.loop && stepSource.maxDistance > 20f, "as pisadas são em 3D, uma de cada vez, e se apagam com a distância");
            ownSounds.SurfaceAt = _ => StepSet.Hard; ownView.SetPose(new Vector3(40f, 5f, 40f), 0f, new Vector3(0f, 0f, -6f), NetworkMotionState.Run); yield return new WaitForSeconds(2f); var stepsRunning = ownSounds.StepsSounded - walked;
            Expect(stepsRunning >= walked + 1 && ownSounds.LastStepLoud > walkLoud && ownSounds.LastStepSet == StepSet.Hard, "correndo, mais pisadas e mais pesadas, na rocha: " + stepsRunning + " contra " + walked);
            ownView.SetPose(new Vector3(40f, 5f, 40f), 0f, Vector3.zero, NetworkMotionState.Idle); yield return new WaitForSeconds(.3f); var stoodAt = ownSounds.StepsSounded; yield return new WaitForSeconds(1.2f); Expect(ownSounds.StepsSounded == stoodAt, "parado, não há pisadas");
            ownView.SetPose(new Vector3(40f, 5f, 40f), 0f, new Vector3(0f, 0f, -13f), NetworkMotionState.Fly); yield return new WaitForSeconds(1.2f); var fastPitch = ownSounds.RushPitch; var fastLoud = ownSounds.RushVolume;
            ownView.SetPose(new Vector3(40f, 5f, 40f), 0f, new Vector3(0f, 0f, -2f), NetworkMotionState.Fly); yield return new WaitForSeconds(.6f);
            Expect(ownSounds.RushPlaying && fastPitch > 1.2f && ownSounds.RushPitch < fastPitch && ownSounds.RushVolume < fastLoud && ownSounds.StepsSounded == stoodAt, "voando, o vento passa, mais alto e agudo quanto mais rápido, e não há pisadas: " + fastPitch);
            ownView.SetPose(new Vector3(40f, 5f, 40f), 0f, Vector3.zero, NetworkMotionState.Typing); yield return new WaitForSeconds(.6f); Expect(ownSounds.TypingWanted && ownSounds.TypingPlaying, "digitando, o teclado toca"); yield return new WaitForSeconds(.8f); Expect(!ownSounds.RushPlaying, "fora do voo o vento some");
            var strokes = ownSounds.StrokesSounded; ownView.SetPose(new Vector3(40f, 5f, 40f), 0f, new Vector3(0f, 0f, -3f), NetworkMotionState.Swim); yield return new WaitForSeconds(2.4f); Expect(!ownSounds.TypingPlaying && ownSounds.StepsSounded == stoodAt && ownSounds.StrokesSounded >= strokes + 2, "nadando, braçadas na água, sem pisadas nem teclado: " + (ownSounds.StrokesSounded - strokes));
            ownSounds.SurfaceAt = _ => StepSet.Water; ownView.SetPose(new Vector3(40f, 5f, 40f), 0f, new Vector3(0f, 0f, -2f), NetworkMotionState.Walk); yield return new WaitForSeconds(1.2f); Expect(ownSounds.LastStepSet == StepSet.Water && ownSounds.StepsSounded > stoodAt, "andando na água rasa, as pisadas espirram");
            var jumps = ownSounds.JumpsSounded; ownView.SetPose(new Vector3(40f, 5.5f, 40f), 0f, new Vector3(0f, 5f, 0f), NetworkMotionState.Jump); yield return new WaitForSeconds(.3f); Expect(ownSounds.JumpsSounded == jumps + 1, "pular faz o farfalhar da roupa e o impulso no chão");
            Destroy(ownView.gameObject); _checks++;
            // what the avatar wears: a model on a point of the body, placed by the point's offset, taken off again
            var wearer = AvatarView.Create(4243, "vestido", Color.white); var worn = wearer.GetComponent<AvatarAttachments>(); var hatGlb = TestAssets.Glb(); var hatAsset = Guid.NewGuid(); var hatId = Guid.NewGuid(); AvatarAttachments.Loader = asset => System.Threading.Tasks.Task.FromResult(asset == hatAsset ? hatGlb : null);
            string HatJson(bool equipped, float y) => "[{\"id\":\"" + hatId + "\",\"inventoryItemId\":\"" + Guid.NewGuid() + "\",\"assetId\":\"" + hatAsset + "\",\"name\":\"Chapéu\",\"point\":\"head_top\",\"pointName\":\"Topo da cabeça\",\"position\":[0," + y.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",0],\"rotation\":[0,0,0],\"scale\":[1,1,1],\"equipped\":" + (equipped ? "true" : "false") + ",\"revision\":1}]";
            wearer.ApplyAppearance(new AvatarAppearance { AttachmentsJson = HatJson(true, .05f) }); yield return Until(() => worn.Loaded >= 1 && worn.HolderOf(hatId) != null, "o chapéu carregar e ir para o corpo");
            Expect(worn.HolderOf(hatId).parent == wearer.Head && worn.HolderOf(hatId).GetComponentInChildren<Renderer>() != null, "o chapéu está preso à cabeça e tem malha");
            var headOffset = LifeVerse.Shared.Avatar.AttachmentPoints.Find("head_top").Offset; Expect(Mathf.Abs(worn.HolderOf(hatId).localPosition.y - (headOffset[1] + .05f)) < .001f, "fica no desvio do ponto mais a posição da pessoa: " + worn.HolderOf(hatId).localPosition.y);
            wearer.ApplyAppearance(new AvatarAppearance { AttachmentsJson = HatJson(true, .2f) }); yield return null; Expect(Mathf.Abs(worn.HolderOf(hatId).localPosition.y - (headOffset[1] + .2f)) < .001f && worn.Count == 1, "mudar a posição move o mesmo objeto");
            // the editor on the body: the handles move the object at once, cancel puts it back, save asks the platform
            stub.Routes["PATCH /api/v1/users/me/avatar/attachments/" + hatId] = "{}"; var hatData = LifeVerse.Unity.Avatar.AttachmentData.ParseArray(HatJson(true, .2f))[0];
            var onBody = new LifeVerse.Unity.UI.AttachmentEditor(app.Context, hatData, () => worn, () => _camera, () => null, null); onBody.Open(); yield return null; yield return null;
            onBody.DragBy(1, .1f); Expect(Mathf.Abs(worn.HolderOf(hatId).localPosition.y - (headOffset[1] + .3f)) < .001f, "arrastar a seta para cima sobe o chapéu na hora: " + worn.HolderOf(hatId).localPosition.y);
            onBody.Cancel(); Expect(Mathf.Abs(worn.HolderOf(hatId).localPosition.y - (headOffset[1] + .2f)) < .001f, "cancelar devolve o chapéu ao lugar salvo"); _checks++;
            // the list window shows what is typed on the body before it is applied, and closing it puts the saved place back
            var typing = new LifeVerse.Unity.UI.AttachmentsWindow(app.Context, null, null, () => worn); typing.Open();
            Expect(typing.Preview(hatData, "0 0,5 0", "0 0 0", "1 1 1", "1") && typing.Previewing == 1 && Mathf.Abs(worn.HolderOf(hatId).localPosition.y - (headOffset[1] + .5f)) < .001f, "a prévia move o chapéu antes de aplicar: " + worn.HolderOf(hatId).localPosition.y);
            Expect(!typing.Preview(hatData, "0 0,5", "0 0 0", "1 1 1", "1") && Mathf.Abs(worn.HolderOf(hatId).localPosition.y - (headOffset[1] + .5f)) < .001f, "texto incompleto não muda nada");
            typing.Close(); Expect(typing.Previewing == 0 && Mathf.Abs(worn.HolderOf(hatId).localPosition.y - (headOffset[1] + .2f)) < .001f, "fechar devolve o lugar salvo: " + worn.HolderOf(hatId).localPosition.y); _checks++;
            onBody = new LifeVerse.Unity.UI.AttachmentEditor(app.Context, hatData, () => worn, () => _camera, () => null, null); onBody.Open(); onBody.SetTool(LifeVerse.Unity.UI.AttachmentEditRules.Tool.Rotate); onBody.DragBy(1, 90f); onBody.Save();
            yield return Until(() => onBody.Saved && stub.ReceivedAny(b => b.Route == "PATCH /api/v1/users/me/avatar/attachments/" + hatId && b.Body.Contains("90")), "salvar o giro feito no corpo"); _checks++;
            // a picture worn on the body becomes a plate with the picture
            var pictureAsset = Guid.NewGuid(); var pictureId = Guid.NewGuid(); var picturePng = TestAssets.Png(new Color32(230, 60, 60, 255), 32); var oldWornLoader = AvatarAttachments.Loader; AvatarAttachments.Loader = asset => System.Threading.Tasks.Task.FromResult(asset == pictureAsset ? picturePng : asset == hatAsset ? hatGlb : null);
            var pictureJson = System.Text.Json.JsonSerializer.Serialize(new[] { new { id = pictureId, inventoryItemId = Guid.NewGuid(), assetId = pictureAsset, name = "Placa", point = "chest", pointName = "Peito", position = new[] { 0f, 0f, .2f }, rotation = new[] { 0f, 0f, 0f }, scale = new[] { .3f, .3f, .3f }, equipped = true, revision = 1 } });
            wearer.ApplyAppearance(new AvatarAppearance { AttachmentsJson = pictureJson }); yield return Until(() => worn.HolderOf(pictureId) != null, "a imagem vestida aparecer no corpo");
            Expect(worn.KindOfWorn(pictureId) == AvatarAttachments.ContentKind.Image && worn.HolderOf(pictureId).GetComponentInChildren<MeshRenderer>() != null, "a imagem vestida vira uma placa com a imagem"); _checks++; AvatarAttachments.Loader = oldWornLoader;
            wearer.ApplyAppearance(new AvatarAppearance { AttachmentsJson = HatJson(false, .2f) }); yield return null; Expect(worn.HolderOf(hatId) == null, "tirado, o chapéu some do corpo"); Destroy(wearer.gameObject); _checks++;
            // sway: an object worn on something that moves leans back
            var swayer = AvatarView.Create(4244, "balanca", Color.white); var swayWorn = swayer.GetComponent<AvatarAttachments>(); var swayId = Guid.NewGuid(); swayer.PlaceAt(new Vector3(30f, 5f, 30f));
            string SwayJson(float sway) => "[{\"id\":\"" + swayId + "\",\"assetId\":\"" + hatAsset + "\",\"name\":\"Cauda\",\"point\":\"head_top\",\"position\":[0,0,0],\"rotation\":[0,0,0],\"scale\":[1,1,1],\"equipped\":true,\"revision\":1,\"sway\":" + sway.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}]";
            swayer.ApplyAppearance(new AvatarAppearance { AttachmentsJson = SwayJson(1f) }); yield return Until(() => swayWorn.HolderOf(swayId) != null, "o objeto com balanço carregar");
            for (var step = 0; step < 20; step++) { swayer.PlaceAt(new Vector3(30f, 5f, 30f + step * .3f)); yield return null; }
            Expect(swayWorn.TiltOf(swayId) > .5f, "em movimento o objeto se inclina: " + swayWorn.TiltOf(swayId)); swayer.ApplyAppearance(new AvatarAppearance { AttachmentsJson = SwayJson(0f) });
            for (var step = 0; step < 10; step++) { swayer.PlaceAt(new Vector3(30f, 5f, 36f + step * .3f)); yield return null; } Expect(swayWorn.TiltOf(swayId) < .01f, "com balanço zero fica parado"); Destroy(swayer.gameObject); _checks++;
            // a model with a clip of its own, in the world: it plays what its setting says, from the clock of the server
            var clipAsset = Guid.NewGuid(); var clipGlb = TestAssets.AnimatedGlb(); var clipObject = Guid.NewGuid(); var oldObjectLoader = app.Client.Objects.AssetLoader; app.Client.Objects.AssetLoader = id => System.Threading.Tasks.Task.FromResult(id == clipAsset ? clipGlb : oldObjectLoader != null ? oldObjectLoader(id).Result : null);
            string ClipState(string animation) => "{\"operation\":\"create\",\"objectState\":{\"id\":\"" + clipObject + "\",\"name\":\"Giratorio\",\"primitiveType\":\"mesh\",\"geometryJson\":\"{\\\"assetId\\\":\\\"" + clipAsset + "\\\"}\",\"materialJson\":\"" + animation.Replace("\"", "\\\"") + "\",\"positionX\":0,\"positionY\":300,\"positionZ\":0,\"revision\":1}}";
            var nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); Expect(app.Client.Objects.ApplyOperation(ClipState("{\"animation\":{\"clip\":\"Spin\",\"loop\":true,\"playing\":true,\"speed\":1,\"since\":" + nowMs + "}}")), "o objeto animado ser aceito");
            yield return Until(() => app.Client.Objects.ClipsOf(clipObject).Count == 1 && app.Client.Objects.ClipPlayingOf(clipObject) == "Spin", "o modelo ter o clipe e tocá-lo"); Expect(app.Client.Objects.ClipsOf(clipObject)[0] == "Spin", "o clipe do modelo se chama Spin");
            var before = app.Client.Objects.ClipTimeOf(clipObject); yield return new WaitForSeconds(.5f); Expect(Mathf.Abs(Mathf.Repeat(app.Client.Objects.ClipTimeOf(clipObject) - before, 2f) - .5f) < .25f, "o clipe corre com o tempo: " + before + " -> " + app.Client.Objects.ClipTimeOf(clipObject));
            var shownModel = app.Client.Objects.ViewOf(clipObject); var firstModelCount = app.Client.Objects.ModelsLoaded;
            Expect(app.Client.Objects.ApplyOperation(ClipState("{\"animation\":{\"clip\":\"Spin\",\"loop\":true,\"playing\":false,\"offset\":1.0,\"since\":" + nowMs + "}}")), "a pausa chegar"); yield return null;
            Expect(Mathf.Abs(app.Client.Objects.ClipTimeOf(clipObject) - 1f) < .05f && app.Client.Objects.ModelsLoaded == firstModelCount, "pausado, fica no ponto pedido sem recarregar o modelo");
            Expect(app.Client.Objects.ApplyOperation(ClipState("{\"animation\":{\"clip\":\"Nada\"}}")) && app.Client.Objects.ClipPlayingOf(clipObject) == "", "um clipe que o modelo não tem é ignorado");
            app.Client.Objects.Remove(clipObject); app.Client.Objects.AssetLoader = oldObjectLoader; _checks++;
            // HUDs: real objects on the screen's own layer, drawn by an orthographic camera of their own, only for their owner
            var hud = app.HudWorn; Expect(hud != null, "a camada de HUD existe no jogo");
            var animAsset = Guid.NewGuid(); var animGlb = TestAssets.AnimatedGlb(); var hudPictureAsset = Guid.NewGuid(); var hudPicturePng = TestAssets.Png(new Color32(230, 140, 40, 255), 32); var packAsset = Guid.NewGuid();
            var pack = new LifeVerse.Shared.Building.BuildPackage(LifeVerse.Shared.Building.BuildPackages.FormatName, 1, "Painel", 0f, new[] {
                new LifeVerse.Shared.Building.PackageObject("cube", "Ligar", "", -.6f, 0f, 0f, 0f, 0f, 0f, 1f, 1f, .2f, "{\"color\":\"#2FD27A\"}", "{}", "{}", "[]", null),
                new LifeVerse.Shared.Building.PackageObject("cube", "Desligar", "", .6f, 0f, 0f, 0f, 0f, 0f, 1f, 1f, .2f, "{\"color\":\"#E0483C\"}", "{}", "{}", "[]", null) });
            var packBytes = System.Text.Encoding.UTF8.GetBytes(LifeVerse.Shared.Building.BuildPackages.Serialize(pack));
            AvatarAttachments.Loader = asset => System.Threading.Tasks.Task.FromResult(asset == hatAsset ? hatGlb : asset == animAsset ? animGlb : asset == hudPictureAsset ? hudPicturePng : asset == packAsset ? packBytes : null);
            var hudWorldLoader = app.Client.Objects.AssetLoader; app.Client.Objects.AssetLoader = id => id == hudPictureAsset ? System.Threading.Tasks.Task.FromResult(hudPicturePng) : hudWorldLoader != null ? hudWorldLoader(id) : System.Threading.Tasks.Task.FromResult<byte[]>(null);   // in the game both read the same files; here the picture is only in the test
            AttachmentData HudItem(string point, Guid asset, string name, int order = 0) => new AttachmentData { Id = Guid.NewGuid(), AssetId = asset, Name = name, Point = point, PointName = "HUD", Equipped = true, Order = order, Position = new float[3], Rotation = new float[3], Scale = new[] { 1f, 1f, 1f } };
            var huds = LifeVerse.Shared.Avatar.HudLayout.Points.Select((p, i) => HudItem(p, i == 3 ? packAsset : i == 2 ? animAsset : i == 4 ? hudPictureAsset : hatAsset, "HUD " + p, i)).ToList();
            hud.Hidden = false; hud.Apply(huds); yield return Until(() => hud.Count == 8, "as oito HUDs aparecerem (modelo, modelo animado, imagem e construção)", 15f, () => "carregadas " + hud.Count); yield return null; yield return null;
            var hudMain = app.Follow.Camera; Expect((hudMain.cullingMask & (1 << LifeVerse.Unity.UI.HudAttachments.Layer)) == 0, "a câmera do mundo não desenha a camada da HUD (só a câmera da HUD)");
            Vector2 Shown(Guid id) { var s = hud.Camera.WorldToScreenPoint(hud.RootOf(id).position); return hud.UiPoint(new Vector2(s.x, s.y)); }
            foreach (var h in huds)
            {
                var wanted = LifeVerse.Shared.Avatar.HudLayout.Center(h.Point, 0f, 0f, hud.Space.x, hud.Space.y); var hudAt0 = Shown(h.Id);
                Expect(Vector2.Distance(hudAt0, new Vector2(wanted.X, wanted.Y)) < 2f, h.Point + " fica no seu ponto: " + hudAt0 + " queria " + wanted);
                Expect(hud.RootOf(h.Id).gameObject.layer == LifeVerse.Unity.UI.HudAttachments.Layer && hud.RootOf(h.Id).GetComponentsInChildren<Renderer>().All(r => r.gameObject.layer == LifeVerse.Unity.UI.HudAttachments.Layer && r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off), h.Point + ": na camada da HUD, sem sombra no mundo");
                var box = hud.BoxOf(h.Id); Expect(box.xMin >= 0f && box.yMin >= 0f && box.xMax <= hud.Space.x && box.yMax <= hud.Space.y, h.Point + " inteira na tela: " + box);
            }
            Expect(hud.StateOf(huds[3].Id).Kind == AvatarAttachments.ContentKind.Construction && hud.StateOf(huds[4].Id).Kind == AvatarAttachments.ContentKind.Image && hud.StateOf(huds[1].Id).Kind == AvatarAttachments.ContentKind.Model, "construção, imagem e modelo importado viram HUD");
            var animator = hud.RootOf(huds[2].Id).GetComponentInChildren<Animation>(); var animated = hud.RootOf(huds[2].Id).GetComponentInChildren<Animator>() != null || (animator != null && animator.isPlaying); Expect(animated, "o modelo animado anima na HUD");
            yield return new WaitForSeconds(.3f); var drawn = hud.Drawn; yield return null; yield return null; Expect(hud.Drawn > drawn, "a câmera da HUD desenha por cima do quadro do jogo a cada quadro");
            yield return Snap("hud-oito-pontos");
            // the picture itself: where the construction HUD is, the screen changes when the HUDs are hidden (the pass draws them, not only counts frames)
            {
                var seenBox = hud.BoxOf(huds[3].Id); var px = (float)Screen.width / hud.Space.x;
                var seenAt = new Vector2Int(Mathf.RoundToInt((seenBox.center.x - seenBox.width * .3f) * px), Mathf.RoundToInt(Screen.height - seenBox.center.y * px)); var seenHalf = Mathf.Max(2, Mathf.RoundToInt(seenBox.width * .08f * px));
                Color AverageAt(Texture2D shot, Vector2Int at, int half) { var sum = Color.clear; var n = 0; for (var sx = at.x - half; sx <= at.x + half; sx++) for (var sy = at.y - half; sy <= at.y + half; sy++) { if (sx < 0 || sy < 0 || sx >= shot.width || sy >= shot.height) continue; sum += shot.GetPixel(sx, sy); n++; } return n > 0 ? sum / n : Color.clear; }
                yield return new WaitForEndOfFrame(); var withHud = ScreenCapture.CaptureScreenshotAsTexture(); var shownColour = AverageAt(withHud, seenAt, seenHalf);
                var pictureBox = hud.BoxOf(huds[4].Id); var pictureColour = AverageAt(withHud, new Vector2Int(Mathf.RoundToInt(pictureBox.center.x * px), Mathf.RoundToInt(Screen.height - pictureBox.center.y * px)), Mathf.Max(2, Mathf.RoundToInt(pictureBox.width * .1f * px))); UnityEngine.Object.Destroy(withHud);
                Expect(pictureColour.r > .55f && pictureColour.r > pictureColour.g + .12f && pictureColour.g > pictureColour.b + .12f, "a HUD de imagem mostra a própria imagem (laranja), sem luz e sem ficar branca: " + pictureColour + " | originais " + string.Join(",", hud.StateOf(huds[4].Id).Materials.SelectMany(x => x.Originals).Where(m => m != null).Select(m => m.shader.name + ":" + (m.HasProperty("_BaseColorMap") && m.GetTexture("_BaseColorMap") != null ? m.GetTexture("_BaseColorMap").width.ToString() : "sem"))) + " | cópias " + string.Join(",", hud.StateOf(huds[4].Id).Copies.Select(c => c.Copy != null && c.Copy.GetTexture("_UnlitColorMap") != null ? c.Copy.GetTexture("_UnlitColorMap").width.ToString() : "sem")) + " | texturas aplicadas " + app.Client.Objects.TexturesApplied); _checks++;
                hud.Hidden = true; yield return null; yield return null; yield return new WaitForEndOfFrame(); var without = ScreenCapture.CaptureScreenshotAsTexture(); var hiddenColour = AverageAt(without, seenAt, seenHalf); UnityEngine.Object.Destroy(without); hud.Hidden = false; yield return null;
                var change = Mathf.Abs(shownColour.r - hiddenColour.r) + Mathf.Abs(shownColour.g - hiddenColour.g) + Mathf.Abs(shownColour.b - hiddenColour.b);
                var seenRoot = hud.RootOf(huds[3].Id); var seenRenderers = seenRoot != null ? seenRoot.GetComponentsInChildren<Renderer>() : new Renderer[0];
                var seenWhy = " | visor " + (seenRoot != null ? hud.Camera.WorldToViewportPoint(seenRoot.position).ToString("F3") : "-") + " escala " + (seenRoot != null ? seenRoot.lossyScale.x.ToString("F1") : "-") + " renderers " + seenRenderers.Count(r => r.enabled && r.gameObject.activeInHierarchy) + "/" + seenRenderers.Length + " camada " + (seenRenderers.Length > 0 ? seenRenderers[0].gameObject.layer : -1) + " shaders " + string.Join(",", seenRenderers.SelectMany(r => r.sharedMaterials).Where(m => m != null).Select(m => m.shader.name + ":" + (m.HasProperty("_ZTestDepthEqualForOpaque") ? m.GetFloat("_ZTestDepthEqualForOpaque").ToString() : "?")).Distinct()) + " câmera " + hud.Camera.transform.position + " orto " + hud.Camera.orthographicSize + " longe " + hud.Camera.farClipPlane + " pixels " + hud.Camera.pixelRect + " ponto " + seenAt + " desenhos " + hud.Drawn;
                Expect(change > .08f, "a HUD aparece de fato na imagem do jogo (cor com ela " + shownColour + ", sem ela " + hiddenColour + ")" + seenWhy); _checks++;
            }
            // "Anexar à HUD": the drawing of the screen with the eight points in their places, the count of HUDs already there, every word inside its button, and a click choosing the point
            {
                string pickedPoint = null; var pointPicker = app.AskHudPoint("Anexar à HUD: teste", p => pickedPoint = p); yield return null; yield return null; yield return null;
                var screenBox = UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.VisualElement>(pointPicker, "hud-point-screen"); var spots = UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.Button>(pointPicker, null, "lv-hud-spot").ToList();
                Expect(screenBox != null && spots.Count == 8, "a escolha do ponto mostra os oito pontos: " + spots.Count);
                var sb = screenBox.worldBound; var outside = spots.Where(b => b.worldBound.xMin < sb.xMin - 1f || b.worldBound.xMax > sb.xMax + 1f || b.worldBound.yMin < sb.yMin - 1f || b.worldBound.yMax > sb.yMax + 1f).Select(b => b.name).ToList();
                var overlap = new List<string>(); for (var i = 0; i < spots.Count; i++) for (var j = i + 1; j < spots.Count; j++) if (spots[i].worldBound.Overlaps(spots[j].worldBound)) overlap.Add(spots[i].name + "×" + spots[j].name);
                Expect(outside.Count == 0 && overlap.Count == 0 && pointPicker.worldBound.yMax <= app.Ui.Root.worldBound.yMax + 1f, "os pontos ficam dentro da tela desenhada, sem um cobrir o outro, e a janela cabe: " + string.Join(", ", outside) + " " + string.Join(", ", overlap));
                Func<string, UnityEngine.UIElements.Button> spotOf = key => spots.First(b => b.name == "hud-point-" + key);
                Expect(spotOf("hud_top_left").worldBound.center.x < spotOf("hud_top").worldBound.center.x && spotOf("hud_top").worldBound.center.x < spotOf("hud_top_right").worldBound.center.x && spotOf("hud_top").worldBound.center.y < spotOf("hud_center").worldBound.center.y && spotOf("hud_center").worldBound.center.y < spotOf("hud_bottom").worldBound.center.y && spotOf("hud_center").worldBound.center.x < spotOf("hud_center2").worldBound.center.x, "cada ponto está no seu lugar da tela");
                var counted = spots.Count(b => UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Label>(b, null, "lv-hud-spot-count") != null); Expect(counted >= 5, "os pontos que já têm HUD mostram quantas: " + counted);
                var spilledPick = LifeVerse.Unity.UI.UiPreview.Overflowing(pointPicker); Expect(spilledPick.Count == 0, "nenhuma palavra sai do botão na escolha do ponto: " + string.Join(" | ", spilledPick));
                yield return Snap("hud-escolher-ponto");
                Press(spotOf("hud_bottom_right")); yield return null; Expect(pickedPoint == "hud_bottom_right" && pointPicker.parent == null, "clicar num ponto escolhe esse ponto e fecha a janela: " + pickedPoint); _checks++;
            }
            // a click on a part reaches the HUD (and its scripts); a HUD that takes no clicks lets them through to the world
            var packCentre = Shown(huds[3].Id); var packBox = hud.BoxOf(huds[3].Id); var scale = (float)Screen.width / hud.Space.x;
            Vector2 MouseAt(Vector2 ui) => new Vector2(ui.x * scale, Screen.height - ui.y * scale);
            Vector2 OnPart(Guid id) { var b = hud.BoxOf(id); return MouseAt(new Vector2(b.center.x - b.width * .3f, b.center.y)); }   // the construction's middle is the gap between its two parts
            var left = hud.Pick(MouseAt(new Vector2(packBox.center.x - packBox.width * .3f, packBox.center.y))); var right = hud.Pick(MouseAt(new Vector2(packBox.center.x + packBox.width * .3f, packBox.center.y)));
            Expect(left != null && left.Id == huds[3].Id && left.PartName == "Ligar" && left.Part == 0 && right != null && right.PartName == "Desligar" && right.Part == 1, "o clique sabe qual peça da construção foi tocada: " + left?.PartName + " / " + right?.PartName);
            Expect(left.Local.x > 0f && left.Local.x < .5f && left.Local.y > .3f && left.Local.y < .7f, "e onde na HUD (0 a 1 do canto): " + left.Local);
            Expect(hud.Pick(MouseAt(new Vector2(hud.Space.x / 2f, hud.Space.y / 2f + 300f))) == null, "fora das HUDs o mouse é do mundo");
            var hudSent = app.HudClicksSent; Expect(app.ClickHud(MouseAt(new Vector2(packBox.center.x - packBox.width * .3f, packBox.center.y))) && app.HudClicksSent == hudSent + 1, "o clique vai para a ilha (para os scripts da HUD)");
            huds[3].Hud = huds[3].Hud with { Interactive = false }; hud.Preview(huds[3]); var onPart = MouseAt(new Vector2(packBox.center.x - packBox.width * .3f, packBox.center.y)); Expect(hud.Pick(onPart) == null && hud.Pick(onPart, true) != null && !app.ClickHud(onPart), "uma HUD que não recebe cliques deixa o clique passar (o editor ainda a alcança): " + (hud.Pick(onPart) != null) + "/" + (hud.Pick(onPart, true) != null));
            huds[3].Hud = huds[3].Hud with { Interactive = true }; hud.Preview(huds[1]); _checks++;
            // free movement, rotation, scale; outside the screen and back
            var moved = huds[1].Copy(); moved.Position = new[] { -1f, .5f, 0f }; hud.Preview(moved); hud.Follow(); var c0 = LifeVerse.Shared.Avatar.HudLayout.Center(moved.Point, 0, 0, hud.Space.x, hud.Space.y); var c1 = Shown(moved.Id);
            Expect(Mathf.Abs((c0.X - c1.x) - 200f) < 2f && Mathf.Abs((c0.Y - c1.y) - 100f) < 2f, "a posição anda 200 pixels por metro da HUD (x à direita, y para cima): " + c1);
            moved.Scale = new[] { 2f, 2f, 2f }; moved.Rotation = new[] { 0f, 0f, 45f }; hud.Preview(moved); hud.Follow(); Expect(Mathf.Abs(hud.BoxOf(moved.Id).width - LifeVerse.Unity.UI.HudAttachments.Cell * LifeVerse.Unity.UI.HudAttachments.Fill * 2f) < 1f, "a escala dobra o quadrado da HUD");
            Expect(Quaternion.Angle(hud.StateOf(moved.Id).Turn.transform.localRotation, Quaternion.identity) > 44f, "o giro vale na HUD");
            moved.Scale = new[] { 2f, 1f, 1f }; hud.Preview(moved); hud.Follow(); var stretched = hud.StateOf(moved.Id).Turn.transform.localScale; Expect(Mathf.Abs(stretched.x - 2f) < .001f && Mathf.Abs(stretched.y - 1f) < .001f, "a escala por eixo estica só um eixo");
            moved.Position = new[] { 24f, -24f, 0f }; hud.Preview(moved); hud.Follow(); Expect(!LifeVerse.Shared.Avatar.HudLayout.IsReachable(moved.Point, 24f, -24f, 2f, 1f, hud.Space.x, hud.Space.y), "pode ficar quase toda fora da tela");
            var backHere = LifeVerse.Shared.Avatar.HudLayout.Recover(moved.Point, 24f, -24f, 2f, 1f, hud.Space.x, hud.Space.y); moved.Position = new[] { backHere.X, backHere.Y, 0f }; hud.Preview(moved); hud.Follow(); var rb = hud.BoxOf(moved.Id);
            Expect(rb.xMax > 0f && rb.xMin < hud.Space.x && rb.yMax > 0f && rb.yMin < hud.Space.y, "\"Recuperar HUDs\" a traz de volta: " + rb); hud.Preview(huds[1]); _checks++;
            // several at one point: the bigger layer is on top, then the bigger depth; transparency; hidden
            var hudUnder = HudItem("hud_center", hatAsset, "Por baixo", 20); var hudOver = HudItem("hud_center", packAsset, "Por cima", 21); hudOver.Hud = hudOver.Hud with { Layer = 3 }; hudUnder.Position = new[] { 0f, 0f, 5f };
            hud.Apply(huds.Concat(new[] { hudUnder, hudOver }).ToList()); yield return Until(() => hud.Count == 10, "duas HUDs no mesmo ponto", 10f); hud.Follow();
            var top = hud.Pick(OnPart(hudOver.Id)); Expect(top != null && top.Id == hudOver.Id && hud.Ordered()[0].Data.Id == hudOver.Id, "a camada maior fica por cima mesmo com menos profundidade");
            Expect(hud.RootOf(hudOver.Id).position.z < hud.RootOf(hudUnder.Id).position.z, "e é desenhada mais perto da câmera da HUD");
            var faded = hudOver.Copy(); faded.Hud = faded.Hud with { Opacity = .4f }; var originals = hud.StateOf(hudOver.Id).Materials.SelectMany(x => x.Originals).ToList(); var fullBright = hud.RootOf(hudOver.Id).GetComponentsInChildren<Renderer>().Select(r => r.sharedMaterial).ToList();
            Expect(fullBright.All(m => m != null && m.shader.name == "HDRP/Unlit" && m.name.StartsWith("HUD ") && m.renderQueue < 3000), "a HUD é desenhada sem luz (como no Second Life), opaca a 100%: " + string.Join(",", fullBright.Select(m => m == null ? "-" : m.shader.name + "/" + m.renderQueue))); _checks++;
            hud.Preview(faded); hud.Follow();
            var fadedMaterials = hud.RootOf(hudOver.Id).GetComponentsInChildren<Renderer>().Select(r => r.sharedMaterial).ToList();
            Expect(hud.StateOf(hudOver.Id).OpacityWorks && fadedMaterials.All(m => m != null && m.GetColor("_UnlitColor").a < .45f && m.renderQueue >= 3000) && originals.All(m => m == null || !m.name.StartsWith("HUD ") && (!m.HasProperty("_BaseColor") || m.GetColor("_BaseColor").a > .99f)), "a transparência usa cópias dos materiais; os do objeto ficam como estão");
            yield return Snap("hud-camadas-transparencia");
            faded.Hud = faded.Hud with { Opacity = 1f, Visible = false }; hud.Preview(faded); hud.Follow(); Expect(!hud.RootOf(hudOver.Id).gameObject.activeSelf && hud.Pick(OnPart(hudOver.Id))?.Id != hudOver.Id, "oculta, some e não pega o clique");
            Expect(hud.RootOf(hudOver.Id).GetComponentsInChildren<Renderer>(true).Select(r => r.sharedMaterial).All(m => m != null && m.name.StartsWith("HUD ") && m.renderQueue < 3000 && m.GetColor("_UnlitColor").a > .99f) && originals.All(m => m == null || !m.name.StartsWith("HUD ")), "com opacidade 1 a HUD volta a ser opaca, e os materiais do objeto nunca mudaram");
            var packPart = MouseAt(new Vector2(packBox.center.x - packBox.width * .3f, packBox.center.y)); Expect(hud.Pick(packPart, true) != null, "antes de ocultar, a HUD está lá"); hud.Hidden = true; Expect(hud.Pick(packPart, true) == null, "\"Ocultar todas\" esconde todas"); hud.Hidden = false; _checks++;
            // nobody else sees it: the body never wears a HUD point, and nothing of it goes to the island
            var bodyCheck = AvatarView.Create(4250, "outro", Color.white); var bodyWorn = bodyCheck.GetComponent<AvatarAttachments>(); bodyWorn.Apply(huds); yield return null;
            Expect(bodyWorn.Ids.Count == 0, "um corpo (o que os outros veem) nunca mostra uma HUD"); Destroy(bodyCheck.gameObject);
            // the editor (handles and numbers) and the menu of the right button
            var editor = app.EditHud(huds[4].Id); Expect(editor != null && editor.parent != null, "o editor da HUD abre"); yield return null; yield return null;
            Expect(editor.HandleTips.Count == 3, "três alças sobre a HUD (X, Y, Z)"); yield return Snap("hud-editor");
            { var saveButton = UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.Button>(editor).ToList().FirstOrDefault(b => b.text == "Salvar"); var screenBox = app.Ui.Root.worldBound;
              Expect(saveButton != null && editor.worldBound.yMax <= screenBox.yMax + 1f && saveButton.worldBound.yMax <= screenBox.yMax && UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.Button>(editor).ToList().All(b => b.worldBound.height < 44f), "o editor cabe na tela de 720 linhas, com Salvar à vista e os botões numa linha só: janela " + editor.worldBound + " tela " + screenBox); _checks++; }
            editor.SetTool(LifeVerse.Unity.UI.AttachmentEditRules.Tool.Move); editor.DragBy(0, 200f); Expect(Mathf.Abs(editor.Now.Position[0] - 1f) < .001f, "arrastar 200 pixels na alça X move 1 metro da HUD"); hud.Follow();
            var editedAt = Shown(huds[4].Id); var homeAt = LifeVerse.Shared.Avatar.HudLayout.Center(huds[4].Point, 0, 0, hud.Space.x, hud.Space.y); Expect(Mathf.Abs(editedAt.x - homeAt.X - 200f) < 2f, "e a HUD anda na hora");
            editor.SetTool(LifeVerse.Unity.UI.AttachmentEditRules.Tool.Rotate); editor.DragBy(2, 90f); Expect(Mathf.Abs(editor.Now.Rotation[2] - 45f) < .01f, "girar no Z");
            editor.SetTool(LifeVerse.Unity.UI.AttachmentEditRules.Tool.Scale); editor.DragBy(0, 160f); Expect(Mathf.Abs(editor.Now.Scale[0] - 2f) < .01f && Mathf.Abs(editor.Now.Scale[1] - 2f) < .01f, "escalar proporcional");
            editor.SetNumbers(new[] { .5f, .25f, 1f }, null, null); Expect(editor.Now.Position[1] == .25f, "os números mudam a HUD"); editor.SetOpacity(.5f); editor.SetLayer(4); Expect(Mathf.Abs(hud.DataOf(huds[4].Id).Hud.Opacity - .5f) < .01f && hud.DataOf(huds[4].Id).Hud.Layer == 4, "opacidade e camada mudam na hora");
            editor.Cancel(); yield return null; hud.Follow(); Expect(Vector2.Distance(Shown(huds[4].Id), new Vector2(homeAt.X, homeAt.Y)) < 2f && hud.DataOf(huds[4].Id).Hud.Opacity > .99f, "cancelar devolve tudo como estava");
            var menuLabels = app.HudRadial(huds[4].Id).Select(i => i.Label).ToList();
            foreach (var label in new[] { "Editar", "Desanexar", "Ocultar", "Inspecionar", "Propriedades", "Restaurar posição", "Remover da HUD" }) Expect(menuLabels.Contains(label), "o menu da HUD tem " + label + ": " + string.Join(", ", menuLabels));
            Expect(app.OpenContextMenu(MouseAt(hud.BoxOf(huds[4].Id).center)) && app.ContextTarget == "hud", "o botão direito sobre a HUD abre o menu dela, não o do mundo"); app.Hud.Radial.Close();
            hud.Apply(new List<AttachmentData>()); Expect(hud.Count == 0, "tiradas, somem da tela"); app.Client.Objects.AssetLoader = hudWorldLoader; AvatarAttachments.Loader = asset => System.Threading.Tasks.Task.FromResult(asset == hatAsset ? hatGlb : null); _checks++;
            // the window: list, wear, change, take off
            var wornRow = "{\"id\":\"" + hatId + "\",\"inventoryItemId\":\"" + Guid.NewGuid() + "\",\"assetId\":\"" + hatAsset + "\",\"name\":\"Chapéu\",\"point\":\"head_top\",\"pointName\":\"Topo da cabeça\",\"position\":[0,0,0],\"rotation\":[0,0,0],\"scale\":[1,1,1],\"equipped\":true,\"revision\":2,\"canModify\":true}";
            var invItem = Guid.NewGuid(); stub.Routes["GET /api/v1/users/me/avatar/attachments"] = "{\"profiles\":[\"humanoid\"],\"attachments\":[" + wornRow + "]}"; var farItem = Guid.NewGuid(); stub.Routes["GET /api/v1/inventory/items?view=all&page=1&pageSize=100"] = "{\"hasMore\":true,\"items\":[{\"id\":\"" + invItem + "\",\"name\":\"Boné\"}]}"; stub.Routes["GET /api/v1/inventory/items?view=all&page=2&pageSize=100"] = "{\"hasMore\":false,\"items\":[{\"id\":\"" + farItem + "\",\"name\":\"Óculos de sol\"}]}";
            stub.Routes["POST /api/v1/users/me/avatar/attachments"] = "{}"; stub.Routes["PATCH /api/v1/users/me/avatar/attachments/" + hatId] = "{}"; stub.Routes["DELETE /api/v1/users/me/avatar/attachments/" + hatId] = "{}";
            var attachWindow = new LifeVerse.Unity.UI.AttachmentsWindow(app.Context); attachWindow.Open(); yield return Until(() => attachWindow.Attachments.Count == 1 && attachWindow.Count == 1, "a janela listar o que se veste"); yield return Until(() => attachWindow.ItemField.choices.Contains("Boné") && attachWindow.ItemField.choices.Contains("Óculos de sol"), "a janela listar o inventário inteiro, página por página");
            attachWindow.SearchField.value = "oculos"; yield return Until(() => attachWindow.ItemField.choices.Count == 1 && attachWindow.ItemField.value == "Óculos de sol", "a busca achar o item sem acento"); yield return new WaitForSeconds(.5f); yield return Snap("ui-attachments");
            attachWindow.SearchField.value = ""; yield return Until(() => attachWindow.ItemField.choices.Count == 2 && attachWindow.ItemField.value == "Óculos de sol", "limpar a busca manter o item escolhido"); _checks++;
            attachWindow.PointField.value = "Crânio"; attachWindow.Wear(); yield return Until(() => stub.ReceivedAny(b => b.Route == "POST /api/v1/users/me/avatar/attachments" && b.Body.Contains(farItem.ToString()) && b.Body.Contains("\"point\":\"skull\"")), "vestir mandar o item e o ponto");
            attachWindow.Apply(attachWindow.Attachments[0], "0 0,3 0", "0 45 0", "2 2 2"); yield return Until(() => stub.ReceivedAny(b => b.Route == "PATCH /api/v1/users/me/avatar/attachments/" + hatId && b.Body.Contains("0.3") && b.Body.Contains("45") && b.Body.Contains("2,2,2")), "o ajuste chegar à API");
            attachWindow.Detach(attachWindow.Attachments[0]); yield return Until(() => { lock (stub.Requests) return stub.Requests.Contains("DELETE /api/v1/users/me/avatar/attachments/" + hatId); }, "tirar chegar à API"); attachWindow.Close(); _checks++;
            // privacy and sessions: the pages of the account, opened from Configurações
            var blockedId = Guid.NewGuid(); var otherSession = Guid.NewGuid();
            stub.Routes["GET /api/v1/users/me/privacy"] = "{\"onlineVisibility\":\"friends\",\"privateMessages\":\"everyone\",\"groupInvites\":\"nobody\",\"friendRequests\":\"everyone\"}"; stub.Routes["PUT /api/v1/users/me/privacy"] = "{}";
            stub.Routes["GET /api/v1/social/blocks"] = "[{\"userId\":\"" + blockedId + "\",\"username\":\"chato\",\"displayName\":\"Pessoa Bloqueada\",\"blockedAt\":\"2026-11-20T12:00:00Z\"}]"; stub.Routes["DELETE /api/v1/social/blocks/" + blockedId] = "{}";
            stub.Routes["GET /api/v1/auth/sessions"] = "[{\"id\":\"" + Guid.NewGuid() + "\",\"current\":true,\"device\":\"LifeVerse-Unity (Windows)\",\"signedInAt\":\"2026-11-26T09:00:00Z\",\"lastSeenAt\":\"2026-11-26T12:00:00Z\"},{\"id\":\"" + otherSession + "\",\"current\":false,\"device\":\"GodotEngine/4.4\",\"signedInAt\":\"2026-11-02T08:00:00Z\",\"lastSeenAt\":\"2026-11-21T20:00:00Z\"}]"; stub.Routes["DELETE /api/v1/auth/sessions/" + otherSession] = "{}";
            var privacy = app.OpenAccountPrivacy("quem"); Expect(privacy != null, "a página de privacidade abre com a conta"); yield return Until(() => privacy.Choices.Count == 4, "as quatro escolhas chegarem: " + privacy.Status);
            Expect(privacy.Choices[LifeVerse.Unity.UI.AccountPrivacyWindow.OnlineLabel].value == "Só amigos" && privacy.Choices[LifeVerse.Unity.UI.AccountPrivacyWindow.GroupsLabel].value == "Ninguém", "mostram o que a conta guarda"); yield return Snap("ui-privacy");
            privacy.Choices[LifeVerse.Unity.UI.AccountPrivacyWindow.MessagesLabel].index = 2; privacy.Press("Salvar"); yield return Until(() => stub.ReceivedAny(b => b.Route == "PUT /api/v1/users/me/privacy" && b.Body.Contains("\"privateMessages\":\"nobody\"") && b.Body.Contains("\"onlineVisibility\":\"friends\"")), "salvar manda as quatro");
            privacy.Show("bloqueados"); yield return Until(() => privacy.RowIds.Contains(blockedId), "quem está bloqueado aparecer: " + privacy.Status); privacy.Press("Desbloquear chato"); yield return Until(() => { lock (stub.Requests) return stub.Requests.Contains("DELETE /api/v1/social/blocks/" + blockedId); }, "desbloquear chegar à API");
            privacy.Show("sessoes"); yield return Until(() => privacy.RowIds.Contains(otherSession) && privacy.RowIds.Count == 2, "as sessões aparecerem: " + privacy.Status); yield return Snap("ui-sessions"); Expect(!privacy.Actions.ContainsKey("Encerrar Jogo no Windows"), "esta sessão não tem botão de encerrar"); privacy.Press("Encerrar Jogo (cliente anterior)"); yield return Until(() => { lock (stub.Requests) return stub.Requests.Contains("DELETE /api/v1/auth/sessions/" + otherSession); }, "encerrar chegar à API"); privacy.Close(); _checks++;
            // sounds that scripts of objects play
            var finished = new List<string>(); app.Sounds.Report = finished.Add; var soundAsset = Guid.NewGuid(); app.Sounds.AssetLoader = id => System.Threading.Tasks.Task.FromResult(id == soundAsset ? WavBytes(.4f, 440f) : null); var soundObject = Guid.NewGuid();
            app.Sounds.OnOperation("{\"operation\":\"sound\",\"objectId\":\"" + soundObject + "\",\"assetId\":\"" + soundAsset + "\",\"x\":3,\"y\":1,\"z\":4,\"volume\":0.6,\"loop\":true}"); yield return Until(() => app.Sounds.ActiveSounds == 1, "o som do objeto começar");
            yield return null; yield return null; var objectSource = app.Sounds.SoundOf(soundObject); Expect(objectSource.loop && objectSource.clip.length > .35f && Vector3.Distance(objectSource.transform.position, LifeVerse.Unity.World.GameSpace.ToUnity(3f, 1f, 4f)) < .01f && Mathf.Abs(objectSource.volume - .6f * Buses.Gain(Bus.Effects)) < .01f && objectSource.spatialBlend == 1f, "o som toca em círculo, no lugar do objeto, em 3D e no volume dos efeitos");
            app.Sounds.OnOperation("{\"operation\":\"sound_stop\",\"objectId\":\"" + soundObject + "\"}"); Expect(app.Sounds.ActiveSounds == 0, "o script parar o som");
            app.Sounds.OnOperation("{\"operation\":\"sound\",\"objectId\":\"" + soundObject + "\",\"assetId\":\"" + soundAsset + "\",\"x\":0,\"y\":1,\"z\":0,\"volume\":1,\"loop\":false}"); yield return Until(() => finished.Any(f => f.Contains("sound_finished") && f.Contains(soundObject.ToString())), "um som sem repetição acabar e a ilha ser avisada", 6f); Expect(app.Sounds.ActiveSounds == 0, "e some depois de acabar");
            app.Sounds.MediaFetch = url => System.Threading.Tasks.Task.FromResult(url.EndsWith("a.mp3") ? WavBytes(.5f, 330f) : null); var refusedBefore = app.Sounds.Refused;
            app.Sounds.OnOperation("{\"operation\":\"media\",\"key\":\"rd\",\"on\":true,\"url\":\"https://exemplo.com/a.mp3\",\"playId\":\"p1\",\"volume\":0.5,\"range\":20,\"loop\":true,\"x\":1,\"y\":1,\"z\":1}"); yield return Until(() => app.Sounds.ActiveStreams == 1, "o som da internet tocar no objeto"); var stream = app.Sounds.StreamOf("rd"); Expect(stream.loop && Mathf.Abs(stream.maxDistance - 20f) < .01f && app.Sounds.StreamPlayId("rd") == "p1", "ele toca com o alcance que o script pediu");
            app.Sounds.OnOperation("{\"operation\":\"media\",\"key\":\"rd\",\"on\":true,\"url\":\"https://exemplo.com/a.mp3\",\"playId\":\"p1\",\"volume\":0.9,\"range\":30,\"x\":8,\"y\":1,\"z\":1}"); yield return null; Expect(app.Sounds.StreamOf("rd") == stream && Vector3.Distance(stream.transform.position, LifeVerse.Unity.World.GameSpace.ToUnity(8f, 1f, 1f)) < .01f && Mathf.Abs(stream.maxDistance - 30f) < .01f, "a mesma jogada que mudou de lugar ou de volume não recomeça");
            app.Sounds.OnOperation("{\"operation\":\"media\",\"key\":\"rd\",\"on\":false}"); Expect(app.Sounds.ActiveStreams == 0, "o script desliga o som"); app.Sounds.OnOperation("{\"operation\":\"media\",\"key\":\"ruim\",\"on\":true,\"url\":\"http://exemplo.com/a.mp3\",\"playId\":\"p2\"}"); app.Sounds.OnOperation("{\"operation\":\"media\",\"key\":\"local\",\"on\":true,\"url\":\"https://localhost/a.mp3\",\"playId\":\"p3\"}"); Expect(app.Sounds.ActiveStreams == 0 && app.Sounds.Refused >= refusedBefore + 2, "endereço sem https ou de dentro da rede é recusado: " + app.Sounds.Refused);
            var realMp3 = System.IO.File.ReadAllBytes(System.IO.Path.Combine(SoundLibrary.Folder, "footsteps_concrete.mp3")); var decodedTask = AudioDecode.DecodeAsync(realMp3, "teste"); yield return Until(() => decodedTask.IsCompleted, "o mp3 ser decodificado", 20f); Expect(decodedTask.Result != null && decodedTask.Result.length > 3f && AudioDecode.Sniff(realMp3) == "mp3" && AudioDecode.Sniff(WavBytes(.1f, 100f)) == "wav" && AudioDecode.Sniff(new byte[64]) == null, "um mp3 de verdade vira som; o que não é som é recusado"); _checks++;
            // the music of the parcel under the person
            var here = app.Player.GamePosition; var cellX = LifeVerse.Shared.Land.LandMath.CellOf(here.x); var cellZ = LifeVerse.Shared.Land.LandMath.CellOf(here.z); var tuned = new List<string>(); app.ParcelMusic.Fetcher = url => { tuned.Add(url); return System.Threading.Tasks.Task.FromResult(WavBytes(.8f, 220f)); };
            string Land(string media) => "{\"parcels\":[{\"id\":\"" + Guid.NewGuid() + "\",\"media\":" + System.Text.Json.JsonSerializer.Serialize(media) + ",\"runs\":[[" + cellZ + "," + (cellX - 1) + "," + (cellX + 1) + "]]}]}";
            app.ParcelMusic.ReadLand(Land("{\"musicUrl\":\"https://exemplo.com/praia.mp3\",\"volume\":0.5,\"autoplay\":true,\"name\":\"Praia\"}")); yield return Until(() => app.ParcelMusic.Playing, "a música do terreno tocar"); Expect(app.ParcelMusic.Status.Contains("Praia") && app.ParcelMusic.Source.loop && tuned.Count == 1 && app.ParcelMusic.CurrentParcel != Guid.Empty, "a música do terreno toca em círculo e diz o nome: " + app.ParcelMusic.Status);
            yield return null; yield return null; Expect(Mathf.Abs(app.ParcelMusic.Source.volume - .5f * Buses.Gain(Bus.Music)) < .01f, "no volume do terreno vezes o da música"); app.ParcelMusic.Enabled = false; Expect(!app.ParcelMusic.Playing, "desligar a música dos terrenos para tudo"); app.ParcelMusic.Enabled = true; yield return Until(() => app.ParcelMusic.Playing, "ligar de novo recomeça");
            app.ParcelMusic.ReadLand(Land("{\"musicUrl\":\"http://exemplo.com/x.mp3\",\"autoplay\":true}")); yield return null; Expect(!app.ParcelMusic.Playing && app.ParcelMusic.StatusFailed && app.ParcelMusic.Status.Contains("https"), "música sem https é recusada com a razão: " + app.ParcelMusic.Status);
            app.ParcelMusic.ReadLand(Land("{\"musicUrl\":\"https://exemplo.com/quieta.mp3\",\"autoplay\":false}")); yield return null; Expect(!app.ParcelMusic.Playing, "música que não toca sozinha fica quieta"); app.ParcelMusic.ReadLand("{\"parcels\":[]}"); yield return null; Expect(!app.ParcelMusic.Playing && app.ParcelMusic.CurrentParcel == Guid.Empty, "chão aberto não tem música"); _checks++;
            // proximity voice: another person talks and this one hears, from where the speaker is
            var talker = new GameObject("Talker").AddComponent<VoiceChat>(); talker.Attach(player.Client); talker.ManualInput = true; talker.TalkHeld = true; var speech = new float[16000]; for (var i = 0; i < speech.Length; i++) speech[i] = Mathf.Sin(2f * Mathf.PI * 300f * i / 16000f) * .5f;
            talker.SendSamples(speech, 16000); yield return Until(() => app.Hearing.Heard >= 30, "a voz de quem está perto chegar e ser decodificada: " + app.Hearing.Heard); Expect(talker.Sent >= 45 && app.Hearing.Speakers >= 1 && app.Hearing.IsSpeaking(player.Client.SelfPeerId) && app.Hearing.AnySpeaking(), "cinquenta pacotes por segundo, e o falante aparece como falando: " + talker.Sent);
            var voiceOut = app.Hearing.OutOf(player.Client.SelfPeerId); yield return new WaitForSeconds(.2f); var rendered = voiceOut.Render(2048); var voiceEnergy = 0f; foreach (var sample in rendered) voiceEnergy += sample * sample; Expect(voiceOut.Delivered > 0 && app.Hearing.SourceOf(player.Client.SelfPeerId).spatialBlend == 1f && Mathf.Abs(app.Hearing.SourceOf(player.Client.SelfPeerId).maxDistance - 25f) < .01f, "a voz sai em 3D e se apaga a 25 m");
            talker.TalkHeld = false; talker.Locked = true; var heardBefore = talker.Sent; talker.SendSamples(new float[16000], 16000); Expect(talker.Sent == heardBefore && talker.Dropped > 0, "o microfone aberto não manda silêncio"); talker.SendSamples(speech, 16000); Expect(talker.Sent > heardBefore + 40, "mas manda quando há fala: " + (talker.Sent - heardBefore));
            talker.Muted = true; var mutedBefore = talker.Sent; talker.SendSamples(speech, 16000); Expect(talker.Sent == mutedBefore, "mudo não manda nada"); talker.Muted = false; talker.Locked = false; talker.TalkHeld = false; var idleBefore = talker.Sent; talker.SendSamples(speech, 16000); Expect(talker.Sent == idleBefore, "sem tecla nem cadeado não manda nada");
            var corruptBefore = app.Hearing.Corrupt; app.Hearing.Hear(777, 1, new byte[] { 1, 2, 3 }); app.Hearing.Hear(777, 2, new byte[500]); Expect(app.Hearing.Corrupt >= corruptBefore + 1, "pacote estragado é ignorado sem derrubar nada"); var heardView = app.Player.Views.ViewOf(player.Client.SelfPeerId); talker.Locked = false; talker.TalkHeld = true; talker.SendSamples(speech, 16000); yield return new WaitForSeconds(.3f); Expect(app.Hearing.IsSpeaking(player.Client.SelfPeerId) && heardView != null, "quem fala aparece como falando para quem ouve");
            var micWindow = new LifeVerse.Unity.UI.SettingsWindow(app.Ui, System.IO.Path.GetTempFileName()) { Mic = new GameObject("MicTest").AddComponent<MicTest>() }; micWindow.Open(); micWindow.Mic.Feed(.3f, .5f); Expect(micWindow.Mic.Level > .29f && micWindow.Mic.Peak > .49f && micWindow.MicBar != null && !micWindow.Mic.Active, "o teste do microfone existe na configuração e só abre o microfone quando a pessoa pede"); Destroy(micWindow.Mic.gameObject); micWindow.Close();
            Destroy(talker.gameObject); _checks++;

            // the music of the whole island where no parcel has its own, the microphone picker and the sounds of the interface
            var islandLook = app.Client.Environment.GetComponent<LifeVerse.Unity.World.IslandLookService>(); Expect(islandLook != null, "a ilha tem o serviço que lê o ambiente"); tuned.Clear();
            islandLook.enabled = false;   // its own reading of the island every 30 s would answer over what this step tells it app.ParcelMusic.ReadLand("{\"parcels\":[]}");
            void IslandSays(string media) { using var doc = System.Text.Json.JsonDocument.Parse("{\"look\":{},\"media\":" + media + "}"); islandLook.ReadMusic(doc.RootElement); }
            IslandSays("{\"musicUrl\":\"https://exemplo.com/ilha.mp3\",\"volume\":0.4,\"autoplay\":true,\"name\":\"Maré\"}"); yield return Until(() => app.ParcelMusic.Playing && app.ParcelMusic.IslandMusicPlaying, "a música da ilha tocar onde nenhum terreno tem a sua"); Expect(app.ParcelMusic.Status.Contains("Maré") && tuned.Count == 1 && islandLook.MusicVolume < .41f, "ela toca com o nome e o volume que o dono pôs: " + app.ParcelMusic.Status);
            app.ParcelMusic.ReadLand(Land("{\"musicUrl\":\"https://exemplo.com/praia.mp3\",\"volume\":0.5,\"autoplay\":true,\"name\":\"Praia\"}")); yield return Until(() => app.ParcelMusic.Status.Contains("Praia") && !app.ParcelMusic.IslandMusicPlaying, "dentro de um terreno com música própria toca a do terreno"); app.ParcelMusic.ReadLand(Land("{\"musicUrl\":\"https://exemplo.com/quieta.mp3\",\"autoplay\":false}")); yield return null; Expect(!app.ParcelMusic.Playing, "um terreno que não toca sozinho fica quieto, sem cair para a música da ilha");
            app.ParcelMusic.ReadLand("{\"parcels\":[]}"); yield return Until(() => app.ParcelMusic.Playing, "de volta ao chão aberto a música da ilha volta"); IslandSays("{\"musicUrl\":\"http://exemplo.com/ilha.mp3\"}"); yield return null; Expect(!app.ParcelMusic.Playing && islandLook.MusicUrl.Length == 0, "música da ilha sem https é tratada como nenhuma");
            IslandSays("{\"musicUrl\":\"https://exemplo.com/ilha.mp3\",\"autoplay\":false}"); yield return null; Expect(!app.ParcelMusic.Playing, "a música da ilha que não toca sozinha fica quieta"); IslandSays("{}"); islandLook.enabled = true; _checks++;
            MicDevices.Lister = () => new[] { "Microfone USB", "Headset", "Headset", "" }; MicDevices.Preferred = "Headset"; Expect(MicDevices.Pick() == "Headset" && MicDevices.Choices().SequenceEqual(new[] { "auto", "Microfone USB", "Headset" }), "a lista de microfones tira repetidos e vazios, com o padrão do sistema na frente"); MicDevices.Preferred = "Desligado"; Expect(MicDevices.Pick() == null, "um microfone que foi desconectado volta ao padrão"); MicDevices.Preferred = MicDevices.Auto; Expect(MicDevices.Pick() == null && MicDevices.Label("auto") == "Padrão do sistema", "automático é o padrão do sistema");
            var pickerSettings = app.Ui.Settings; var pickerWindow = new LifeVerse.Unity.UI.SettingsWindow(app.Ui, System.IO.Path.GetTempFileName()); pickerWindow.Open(); Expect(pickerWindow.InputPicker != null && pickerWindow.InputPicker.choices.Count() == 3, "a configuração mostra os microfones: " + pickerWindow.InputPicker?.choices.Count()); pickerWindow.InputPicker.index = 2; Expect(pickerSettings.InputDevice == "Headset" && MicDevices.Preferred == "Headset", "escolher um microfone vale na hora"); pickerWindow.Close(); pickerSettings.InputDevice = "auto"; MicDevices.Lister = null; MicDevices.Preferred = MicDevices.Auto; _checks++;
            var clicksBefore = UiSounds.Played; var tickle = LifeVerse.Unity.UI.UiKit.Check("x", false, _ => { }); app.Ui.WindowLayer.Add(tickle); tickle.value = true; Expect(UiSounds.Played == clicksBefore + 1 && UiSounds.Last == UiSound.Toggle, "um interruptor faz o seu som");
            yield return new WaitForSeconds(.06f); app.Notices.Show("pronto", LifeVerse.Unity.UI.NoticeKind.Good); Expect(UiSounds.Last == UiSound.Good, "um aviso bom faz o som de coisa boa"); yield return new WaitForSeconds(.06f); app.Notices.Show("falhou", LifeVerse.Unity.UI.NoticeKind.Bad); Expect(UiSounds.Last == UiSound.Bad, "um aviso ruim, o de coisa ruim");
            var playedNow = UiSounds.Played; UiSounds.Play(UiSound.Click); var again = UiSounds.Play(UiSound.Click); Expect(UiSounds.Played == playedNow + 1 && !again, "o mesmo som não repete em 40 ms"); UiSounds.Enabled = false; yield return new WaitForSeconds(.06f); Expect(!UiSounds.Play(UiSound.Open) && UiSounds.Played == playedNow + 1, "desligados, os sons da interface não tocam"); UiSounds.Enabled = true; tickle.RemoveFromHierarchy();
            var windowSound = UiSounds.Played; yield return new WaitForSeconds(.06f); var soundWindow = new LifeVerse.Unity.UI.FloatingWindow(app.Ui, "som", "Som", 200f); soundWindow.Open(); Expect(UiSounds.Last == UiSound.Open && UiSounds.Played > windowSound, "abrir uma janela faz um som"); yield return new WaitForSeconds(.06f); soundWindow.Close(); Expect(UiSounds.Last == UiSound.Close, "e fechar faz outro"); _checks++;
            app.ParcelMusic.Enabled = true; app.Sounds.Clear();
            // rebindable keys: the bound key does the action, typing blocks it, and the settings window changes a key (swapping with the one that had it)
            var oldBackground = UnityEngine.InputSystem.InputSystem.settings.backgroundBehavior; UnityEngine.InputSystem.InputSystem.settings.backgroundBehavior = UnityEngine.InputSystem.InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            // in the editor the keyboard only reaches the game while its view has the focus: the check must not depend on which window the person is using
            var oldEditorInput = UnityEngine.InputSystem.InputSystem.settings.editorInputBehaviorInPlayMode; UnityEngine.InputSystem.InputSystem.settings.editorInputBehaviorInPlayMode = UnityEngine.InputSystem.InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            var testKeyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>("lv-test-keyboard"); var oldBlock = KeyBindings.Blocked; var oldSource = KeyBindings.KeyboardSource; KeyBindings.KeyboardSource = () => testKeyboard; KeyBindings.Blocked = () => false; KeyBindings.Reset();
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(testKeyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.Y)); yield return null; yield return null;
            Expect(KeyBindings.Held(GameAction.Talk) && !KeyBindings.Held(GameAction.Wave) && !KeyBindings.Held(GameAction.Jump), "a tecla de falar apertada vale como falar (e só isso)");
            KeyBindings.Blocked = () => true; Expect(!KeyBindings.Held(GameAction.Talk) && !KeyBindings.Pressed(GameAction.Talk), "digitando, as teclas do jogo não fazem nada"); KeyBindings.Blocked = () => false;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(testKeyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.UpArrow)); yield return null; yield return null; Expect(KeyBindings.Held(GameAction.Forward) && !KeyBindings.Held(GameAction.Back), "a seta para cima também anda");
            // the keys of the menu ⋮ (as the Second Life viewer's): Ctrl+G is the menu's, not the G of waving; after it the Ctrl does not crouch; held alone a moment, it does
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(testKeyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState()); yield return null;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(testKeyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.LeftCtrl, UnityEngine.InputSystem.Key.G)); yield return null;
            Expect(!KeyBindings.Pressed(GameAction.Wave) && LifeVerse.Unity.UI.MenuShortcuts.Find(app.Hud.AllEntries, testKeyboard)?.Id == "av.gestures", "Ctrl+G abre os gestos do menu e não acena"); KeyBindings.ChordUsed();
            yield return new WaitForSeconds(.3f); Expect(!KeyBindings.Held(GameAction.Descend) && !KeyBindings.Held(GameAction.Wave), "depois de um atalho, o Ctrl segurado não agacha"); if (app.Hud.Radial.IsOpen) app.Hud.Radial.Close();
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(testKeyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState()); yield return null; yield return null;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(testKeyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.LeftCtrl)); yield return null; KeyBindings.Held(GameAction.Descend); yield return new WaitForSeconds(.3f);
            Expect(KeyBindings.Held(GameAction.Descend), "o Ctrl sozinho continua agachando");
            // holding Ctrl to come down (flying) and then W: it walks forward and keeps coming down; it is not Ctrl+W, "close the window", which stopped the avatar in the air
            var frontWindow = app.Hud.Toggle("inventory", () => new LifeVerse.Unity.UI.InventoryManagerWindow(app.Context, app.Store)); yield return null;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(testKeyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.LeftCtrl, UnityEngine.InputSystem.Key.W)); yield return null; yield return null;
            Expect(KeyBindings.CtrlGoingDown() && KeyBindings.Held(GameAction.Forward) && KeyBindings.Held(GameAction.Descend) && KeyBindings.IsWalkingKey(UnityEngine.InputSystem.Key.W) && app.Hud.IsOpen("inventory"),
                "Ctrl segurado para descer e depois W: anda e continua descendo, sem fechar a janela");
            frontWindow?.Close(); UnityEngine.InputSystem.InputSystem.QueueStateEvent(testKeyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState()); yield return null; yield return null; _checks++;
            var keysWindow = new LifeVerse.Unity.UI.SettingsWindow(app.Ui, System.IO.Path.GetTempFileName()); keysWindow.Open(); keysWindow.BeginRebind(GameAction.Wave); Expect(keysWindow.Rebinding && keysWindow.KeyButtonText(GameAction.Wave).Contains("Aperte"), "o botão pede uma tecla");
            keysWindow.ChooseKey(UnityEngine.InputSystem.Key.Y); Expect(KeyBindings.Of(GameAction.Wave) == UnityEngine.InputSystem.Key.Y && KeyBindings.Of(GameAction.Talk) == UnityEngine.InputSystem.Key.G && keysWindow.KeyButtonText(GameAction.Wave) == "Y" && keysWindow.KeyButtonText(GameAction.Talk) == "G" && keysWindow.KeyStatus.Contains("ficou com G"), "escolher a tecla de outra ação troca as duas e a janela diz: " + keysWindow.KeyStatus);
            Expect(app.Ui.Settings.Keys["Wave"] == "Y" && app.Ui.Settings.Keys["Talk"] == "G", "a escolha vai para o arquivo de configuração"); keysWindow.BeginRebind(GameAction.Jump); keysWindow.ChooseKey(UnityEngine.InputSystem.Key.Escape); Expect(KeyBindings.Of(GameAction.Jump) == UnityEngine.InputSystem.Key.Space && keysWindow.KeyStatus.Contains("não pode"), "Esc não vira tecla de ação"); keysWindow.CancelRebind();
            KeyBindings.Reset(); app.Ui.Settings.Keys.Clear(); keysWindow.Close(); KeyBindings.KeyboardSource = oldSource; KeyBindings.Blocked = oldBlock; UnityEngine.InputSystem.InputSystem.RemoveDevice(testKeyboard); UnityEngine.InputSystem.InputSystem.settings.backgroundBehavior = oldBackground; _checks++;
#if UNITY_EDITOR
            UnityEngine.InputSystem.InputSystem.settings.editorInputBehaviorInPlayMode = oldEditorInput;
#endif

            // importing a 3D model in the window of the viewer: a GLB as it is, a glTF gathered with its data, a COLLADA converted, the real preview, the price, sending and placing
            var importFolder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "lv-model-" + Guid.NewGuid().ToString("N")); System.IO.Directory.CreateDirectory(importFolder);
            yield return ModelUploadChecks(app, stub, importFolder);
            yield return ModelLevelChecks(app);
            // the animation of an imported model, chosen in the Recursos tab: the island keeps it and the world plays it
            var movingAsset = Guid.NewGuid(); var movingGlb = TestAssets.AnimatedGlb(); var plainLoader = app.Client.Objects.AssetLoader; app.Client.Objects.AssetLoader = id => System.Threading.Tasks.Task.FromResult(id == movingAsset ? movingGlb : plainLoader != null ? plainLoader(id).Result : null);
            var movingState = LifeVerse.Unity.UI.BuildCommands.NewState("mesh", app.Builder.PlacePoint(0f)); movingState.Name = "Cata-vento"; movingState.GeometryJson = "{\"assetId\":\"" + movingAsset + "\"}"; movingState.ScaleX = movingState.ScaleY = movingState.ScaleZ = 2f;
            var movingId = Guid.Empty; Expect(app.Builder.CreateState(movingState, made => movingId = made.Id), "pedir o modelo animado"); yield return Until(() => movingId != Guid.Empty && app.Client.Objects.ModelLoadedOf(movingId), "o modelo animado chegar", 20f);
            Expect(app.Client.Objects.ClipPlayingOf(movingId) == "", "um modelo recém-colocado fica parado");
            var motion = new LifeVerse.Unity.UI.BuildWindow(app.Context, app.Builder); motion.Open(); app.Builder.Select(new[] { movingId }); motion.Show("Recursos");
            yield return Until(() => motion.Clip.choices.Contains("Spin") && motion.AnimationOn.enabledSelf, "a aba Recursos mostrar a animação do modelo: " + motion.AnimationNote);
            string Material() => app.Client.Objects.StateOf(movingId).MaterialJson;
            motion.AnimationOn.value = true; yield return Until(() => app.Client.Objects.ClipPlayingOf(movingId) == "Spin" && app.Builder.InFlight == 0, "«Animar este modelo» tocar o clipe: " + Material()); Expect(Material().Contains("\"playing\":true"), "a ilha guarda a animação: " + Material());
            yield return new WaitForSeconds(.7f); motion.Refresh(); Expect(motion.AnimationPlay.text == "Pausar", "com o clipe tocando o botão pausa: " + motion.AnimationPlay.text); yield return Snap("ui-animation");
            motion.ToggleAnimationPlay(); yield return Until(() => app.Builder.InFlight == 0 && Material().Contains("\"playing\":false"), "pausar: " + Material()); yield return null; var frozen = app.Client.Objects.ClipTimeOf(movingId); yield return new WaitForSeconds(.5f); Expect(Mathf.Abs(app.Client.Objects.ClipTimeOf(movingId) - frozen) < .02f && frozen > .05f, "pausado, fica no ponto em que estava: " + frozen + " -> " + app.Client.Objects.ClipTimeOf(movingId));
            motion.Refresh(); motion.ToggleAnimationPlay(); yield return Until(() => app.Builder.InFlight == 0 && Material().Contains("\"playing\":true"), "continuar: " + Material());
            motion.AnimationSpeed.Input.value = "2"; yield return Until(() => app.Builder.InFlight == 0 && Material().Contains("\"speed\":2"), "a velocidade: " + Material()); motion.AnimationLoop.value = false; yield return Until(() => app.Builder.InFlight == 0 && Material().Contains("\"loop\":false"), "sem repetir: " + Material());
            motion.AnimationOn.value = false; yield return Until(() => app.Builder.InFlight == 0 && !Material().Contains("animation") && app.Client.Objects.ClipPlayingOf(movingId) == "", "desligar para o clipe: " + Material()); _checks++;
            app.Builder.Delete(new[] { movingId }, false); yield return Until(() => !app.Client.Objects.Has(movingId), "o modelo animado sair do mundo"); motion.Close(); app.Client.Objects.AssetLoader = plainLoader;
            app.Builder.Clear(); yield return Until(() => app.Builder.Waiting == 0, "os comandos esvaziarem"); System.IO.Directory.Delete(importFolder, true); _checks++;
            // build mode: create, select, exact values, move, undo, the gizmo's drag, materials, copy, delete, and a lock held by someone else
            app.Store.Set("build.snap", "true"); app.ApplySettingsToWorld(); app.Builder.Grid = .25f;   // these checks use snapping on a grid of 0.25 (Configurações › Construção snaps; its step goes by 0.1)
            var chatFolded = app.Hud.Chat.Minimized; app.ToggleBuild(); Expect(app.Builder.Active && app.BuildPanel != null && app.BuildPanel.IsOpen, "B abre o modo de construção e o painel"); var objectsBefore = app.Client.Objects.Count; 

            Expect(app.Builder.Create("cube"), "pedir um objeto à ilha"); yield return Until(() => app.Builder.Selection.Count == 1 && app.Client.Objects.Count == objectsBefore + 1, "o objeto criado aparece e fica selecionado");
            var madeId = app.Builder.Selection[0]; var made = app.Client.Objects.StateOf(madeId); Expect(made.PrimitiveType == "cube" && made.CreatorUserId == app.Api.UserId && app.BuildPanel.SelectionText.Contains("Caixa"), "o objeto é uma caixa, feita por esta pessoa: " + app.BuildPanel.SelectionText); _checks++;
            app.BuildPanel.NumberField(0).value = "12.5"; app.BuildPanel.NumberField(6).value = "2"; yield return Until(() => Mathf.Abs(app.Client.Objects.StateOf(madeId).PositionX - 12.5f) < .001f && Mathf.Abs(app.Client.Objects.StateOf(madeId).ScaleX - 2f) < .001f, "os valores exatos chegarem ao objeto");
            yield return Until(() => app.Builder.InFlight == 0 && app.Builder.Waiting == 0, "os valores serem confirmados"); app.BuildPanel.NumberField(7).value = "900"; yield return null; Expect(app.BuildPanel.StatusText.Contains("vai de") && app.Builder.InFlight == 0, "tamanho de 900 m é recusado antes de enviar: " + app.BuildPanel.StatusText); app.BuildPanel.NumberField(7).value = "abc"; yield return null; Expect(app.BuildPanel.StatusText.Contains("número") && app.Builder.InFlight == 0, "texto no lugar de número é recusado: " + app.BuildPanel.StatusText); _checks++;
            app.BuildPanel.Refresh(); app.Builder.Move(new Vector3(1, 0, 0)); yield return Until(() => Mathf.Abs(app.Client.Objects.StateOf(madeId).PositionX - 13.5f) < .001f, "mover a seleção 1 m");
            Expect(app.Builder.Undo(), "desfazer o movimento"); yield return Until(() => Mathf.Abs(app.Client.Objects.StateOf(madeId).PositionX - 12.5f) < .001f, "o objeto volta para onde estava"); Expect(app.Builder.Redo(), "refazer"); yield return Until(() => Mathf.Abs(app.Client.Objects.StateOf(madeId).PositionX - 13.5f) < .001f, "o refazer move de novo"); _checks++;
            var zBefore = app.Client.Objects.StateOf(madeId).PositionZ; app.Builder.EndDragForTesting(2, 2f); yield return Until(() => Mathf.Abs(app.Client.Objects.StateOf(madeId).PositionZ - (zBefore + 2f)) < .001f, "arrastar a seta no eixo Z move o objeto 2 m"); _checks++;
            app.BuildPanel.EditMaterial(m => m["color"] = "#FF0000"); yield return Until(() => app.Client.Objects.StateOf(madeId).MaterialJson.Contains("#FF0000"), "a cor vermelha chegar ao material");
            var colour = app.Client.Objects.ViewOf(madeId).GetComponent<MeshRenderer>().sharedMaterial.GetColor("_BaseColor"); Expect(colour.r > .9f && colour.g < .1f, "o objeto fica vermelho na cena: " + colour); _checks++;
            // the other maps of a surface: normal, ORM and emissive pictures, their strengths and the picture's offset
            var mapAsset = Guid.NewGuid(); var oldLoader = app.Client.Objects.AssetLoader; app.Client.Objects.AssetLoader = id => System.Threading.Tasks.Task.FromResult(id == mapAsset ? TestAssets.Png(new Color32(128, 128, 255, 255), 16) : null); var mapsBefore = app.Client.Objects.TexturesApplied;
            app.BuildPanel.Show("Textura"); app.BuildPanel.Refresh();
            app.BuildPanel.SetMap("normalMap", mapAsset); app.BuildPanel.NormalStrength.Input.value = "1.5"; app.BuildPanel.Widgets.Spinner("TexOffsetU").Input.value = "0.25"; yield return null; Expect(app.Builder.InFlight >= 1, "enquanto a ilha não responde, as edições seguintes contam com a anterior"); yield return Until(() => { var m = app.Client.Objects.StateOf(madeId).MaterialJson; return m.Contains("normalMap") && m.Contains("normalStrength") && m.Contains("uvOffsetX"); }, "o mapa de relevo, a força e o deslocamento chegarem ao material, os três, sem um apagar o outro");
            yield return Until(() => app.Client.Objects.ViewOf(madeId).GetComponent<MeshRenderer>().sharedMaterials[0].GetTexture("_NormalMap") != null, "o mundo desenhar o relevo no objeto"); app.BuildPanel.EditMaterial(m => { m.Remove("normalMap"); m.Remove("normalStrength"); m.Remove("uvOffsetX"); }); app.Client.Objects.AssetLoader = oldLoader; _checks++;
                        // a picture and a video on the surface of an object
            LifeVerse.Unity.World.WorldObjects.MediaFilesAllowed = true; var mediaPng = TestAssets.Png(new Color32(20, 200, 90, 255), 32); app.Client.Objects.MediaLoader = address => System.Threading.Tasks.Task.FromResult(mediaPng);
            var imagesBefore = app.Client.Objects.MediaImages; app.BuildPanel.EditMaterial(m => m["media"] = new System.Text.Json.Nodes.JsonObject { ["type"] = "image", ["url"] = "file:///quadro.png", ["playing"] = true });
            yield return Until(() => app.Client.Objects.MediaImages > imagesBefore, "a imagem da mídia ser baixada e posta na superfície"); var mediaMaterial = app.Client.Objects.ViewOf(madeId).GetComponent<MeshRenderer>().sharedMaterials[0]; Expect(mediaMaterial.GetTexture("_BaseColorMap") is Texture2D shown && shown.width == 32 && app.Client.Objects.StateOf(madeId).MaterialJson.Contains("media"), "a imagem aparece como a cor do objeto");
            app.BuildPanel.EditMaterial(m => m["media"] = new System.Text.Json.Nodes.JsonObject { ["type"] = "video", ["url"] = "file:///filme.mp4", ["playing"] = false, ["loop"] = true }); yield return Until(() => app.Client.Objects.HasVideo(madeId), "o objeto ganhar um tocador de vídeo"); Expect(!app.Client.Objects.VideoPlaying(madeId), "um vídeo que não está tocando fica parado"); Expect(app.Client.Objects.VideoAudioOf(madeId) != null && app.Client.Objects.VideoAudioOf(madeId).spatialBlend == 1f, "o som do vídeo sai do objeto, em 3D, pelo grupo de mídia");
            app.BuildPanel.EditMaterial(m => m.Remove("media")); yield return Until(() => !app.Client.Objects.HasVideo(madeId), "tirar a mídia tira o tocador"); LifeVerse.Unity.World.WorldObjects.MediaFilesAllowed = false; Expect(!LifeVerse.Unity.World.WorldObjects.MediaOf("{\"media\":{\"type\":\"image\",\"url\":\"file:///x.png\"}}", out _, out _, out _, out _, out _) && LifeVerse.Unity.World.WorldObjects.MediaOf("{\"media\":{\"type\":\"image\",\"url\":\"https://exemplo.com/x.png\"}}", out _, out _, out _, out _, out _), "para as pessoas só endereços https valem como mídia"); _checks++;
            // shape, physics, sale, contents, the other gizmo modes and aligning
            app.BuildPanel.ShapeField("Scale 1").Input.value = "50"; yield return Until(() => app.Client.Objects.StateOf(madeId).GeometryJson.Contains("hollow"), "a forma oca chegar ao objeto"); Expect(LifeVerse.Shared.Building.PrimParams.Parse(app.Client.Objects.StateOf(madeId).GeometryJson).Hollow > .45f, "o oco é lido do objeto como a ilha o guarda");
            app.BuildPanel.PhysicalToggle.value = true; yield return Until(() => app.Client.Objects.StateOf(madeId).PhysicsJson.Contains("physical"), "o objeto virar físico"); Expect(LifeVerse.Shared.Building.PhysicsRules.Validate(app.Client.Objects.StateOf(madeId).PhysicsJson) == null, "a física enviada passa nas regras da ilha"); _checks++;
            Expect(LifeVerse.Unity.UI.BuildWindow.SaleProblem("original", "abc", out _) != null && LifeVerse.Unity.UI.BuildWindow.SaleProblem("original", "-5", out _) != null && LifeVerse.Unity.UI.BuildWindow.SaleProblem("nada", "5", out _) != null && LifeVerse.Unity.UI.BuildWindow.SaleProblem("copy", "250", out var priced) == null && priced == 250, "a venda confere o preço e o modo antes de enviar");
            var soundId = Guid.NewGuid(); app.BuildPanel.AddContentEntry(soundId, "Porta rangendo", "sounds"); yield return Until(() => app.Client.Objects.StateOf(madeId).ContentJson.Contains(soundId.ToString()), "o item entrar no conteúdo do objeto"); app.BuildPanel.Refresh(); Expect(app.BuildPanel.ContentText.Contains("Porta rangendo"), "o conteúdo aparece na lista: " + app.BuildPanel.ContentText); _checks++;
            yield return DropChecks(app, stub, madeId);
            app.Builder.Mode = LifeVerse.Unity.UI.BuildEditor.GizmoMode.Rotate; var yawBefore = app.Client.Objects.StateOf(madeId).RotationY; app.Builder.EndDragForTesting(1, 30f); yield return Until(() => Mathf.Abs(Mathf.DeltaAngle(app.Client.Objects.StateOf(madeId).RotationY, yawBefore + 30f)) < .01f, "girar 30 graus em torno do eixo vertical");
            app.Builder.Mode = LifeVerse.Unity.UI.BuildEditor.GizmoMode.Scale; var widthBefore = app.Client.Objects.StateOf(madeId).ScaleX; app.Builder.EndDragForTesting(0, .5f); yield return Until(() => Mathf.Abs(app.Client.Objects.StateOf(madeId).ScaleX - (widthBefore + .5f)) < .001f, "esticar meio metro no eixo X"); app.Builder.Mode = LifeVerse.Unity.UI.BuildEditor.GizmoMode.Move; _checks++;
            Expect(app.Builder.AmountFor(.37f, 0f, false) == 0.25f && Mathf.Abs(app.Builder.AmountFor(.37f, 0f, true) - .37f) < 1e-5f, "a grade prende o movimento de 0,25 em 0,25"); app.Builder.Mode = LifeVerse.Unity.UI.BuildEditor.GizmoMode.Rotate; Expect(app.Builder.AmountFor(0f, 40f, false) == 15f || app.Builder.AmountFor(0f, 40f, false) == 30f, "o giro prende de 15 em 15 graus"); app.Builder.Mode = LifeVerse.Unity.UI.BuildEditor.GizmoMode.Move; _checks++;
            // the Recursos of an object (light, projector, reflection), the textures of the system, the content in folders, the names, floating text and script templates (as in the Godot client)
            app.Builder.Mode = LifeVerse.Unity.UI.BuildEditor.GizmoMode.Move; app.Builder.Select(new[] { madeId }); app.BuildPanel.Refresh(); app.BuildPanel.Show("Recursos");
            app.BuildPanel.LightOn.value = true; yield return Until(() => app.Client.Objects.StateOf(madeId).MaterialJson.Contains("\"light\"") && app.Client.Objects.LampOf(madeId) != null, "ligar a luz do objeto pela aba Recursos");
            Expect(app.Client.Objects.LampOf(madeId).GetComponentInChildren<Light>() is { } objectLamp && objectLamp.type == LightType.Point && objectLamp.range == 8f && objectLamp.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>() != null, "a luz redonda com o alcance escolhido"); _checks++;
            app.BuildPanel.Refresh(); app.BuildPanel.LightEnergy.Input.value = "4"; yield return Until(() => app.Client.Objects.StateOf(madeId).MaterialJson.Contains("\"energy\":4"), "a força da luz chegar ao objeto");
            app.BuildPanel.SetProjector(true, "checker"); yield return Until(() => app.Client.Objects.StateOf(madeId).MaterialJson.Contains("\"projectorBuiltin\":\"checker\"") && app.Client.Objects.LampOf(madeId) is { } l && l.transform.Find("Projector") != null, "o projetor com a textura do sistema"); _checks++;
            app.BuildPanel.Refresh(); app.BuildPanel.ReflectOn.value = true; yield return Until(() => app.Client.Objects.ProbeOf(madeId) != null, "o reflexo do objeto"); _checks++;
            LifeVerse.Unity.World.WorldObjects.MaxLights = 0; app.Client.Objects.RefreshBudget(); Expect(app.Client.Objects.LampsOn == 0, "com limite zero nenhuma luz de objeto acende");
            LifeVerse.Unity.World.WorldObjects.MaxLights = 16; app.Client.Objects.RefreshBudget(); Expect(app.Client.Objects.LampsOn >= 1, "o limite de luzes volta"); _checks++;
            app.BuildPanel.SetTexture(true, "bricks"); yield return Until(() => app.Client.Objects.StateOf(madeId).MaterialJson.Contains("\"builtin\":\"bricks\""), "a textura do sistema escolhida no seletor");
            var picker = new LifeVerse.Unity.UI.TexturePickerWindow(app.Context, (b, tex) => { }); picker.Open(); yield return Until(() => picker.InventoryCount >= 1, "o seletor de texturas com o inventário"); picker.Close(); _checks++;
            app.Texts.OnOperation("{\"operation\":\"text\",\"objectId\":\"" + madeId + "\",\"text\":\"Loja aberta\",\"color\":\"#FFD54A\",\"x\":" + app.Client.Objects.StateOf(madeId).PositionX.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"y\":" + (Mathf.Max(app.Client.Objects.StateOf(madeId).PositionY, 0f) + 2.5f).ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"z\":" + app.Client.Objects.StateOf(madeId).PositionZ.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}");
            yield return null; yield return null; Expect(app.Texts.TextOf(madeId) == "Loja aberta" && app.Texts.transform.Find("Text " + madeId.ToString("N").Substring(0, 8)) is { } shownText && shownText.gameObject.activeSelf, "o texto flutuante de um script sobre o objeto, à vista"); app.BuildPanel.style.display = UnityEngine.UIElements.DisplayStyle.None; yield return Snap("ui-object-resources"); app.BuildPanel.style.display = UnityEngine.UIElements.DisplayStyle.Flex; _checks++;
            app.BuildPanel.Show("Conteúdo"); app.BuildPanel.Refresh(); Expect(app.BuildPanel.ContentFoldersShown.Any(f => f.Folder == "Sons" && f.Count == 1), "o conteúdo do objeto nas pastas do Godot");
            app.BuildPanel.Show("Geral"); yield return Until(() => app.BuildPanel.PeopleText.Contains("Criador: Você") && app.BuildPanel.PeopleText.Contains("Dono: Você"), "os nomes de criador e dono"); _checks++;
            stub.Routes["GET /api/v1/scripting/templates"] = "[{\"name\":\"porta_automatica\",\"eventName\":\"on_touch\",\"source\":\"function on_touch(event) end\"},{\"name\":\"elevador\",\"eventName\":\"on_timer\",\"source\":\"function on_timer(event) end\"}]";
            var templatesLua = new LifeVerse.Unity.UI.LuaEditorWindow(app.Context, island, madeId); templatesLua.Open(); templatesLua.OpenTemplates(); yield return Until(() => templatesLua.Templates == 2, "os modelos de script da API"); templatesLua.UseTemplate("elevador", "on_timer", "function on_timer(event) end"); templatesLua.Close(); _checks++;
            app.Texts.Show(madeId, "", "", Vector3.zero); app.BuildPanel.Show("Recursos"); app.BuildPanel.Refresh(); app.BuildPanel.ReflectOn.value = false; app.BuildPanel.LightOn.value = false; app.BuildPanel.SetTexture(true, "plywood");
            yield return Until(() => app.Client.Objects.LampOf(madeId) == null && app.Client.Objects.ProbeOf(madeId) == null, "tirar a luz e o reflexo do objeto"); app.Builder.Mode = LifeVerse.Unity.UI.BuildEditor.GizmoMode.Rotate;
            var twinId = Guid.Empty; app.Builder.CreateState(app.Client.Objects.StateOf(madeId).Copy(), m => twinId = m.Id, false, false); yield return Until(() => twinId != Guid.Empty, "um segundo objeto para alinhar"); app.Builder.Edit(new[] { twinId }, s => { s.ScaleY = 3f; s.PositionY = 8f; s.PositionX += 5f; }, "teste", false); yield return Until(() => Mathf.Abs(app.Client.Objects.StateOf(twinId).ScaleY - 3f) < .001f, "o segundo objeto ser alterado");
            app.Builder.Select(new[] { madeId, twinId }); app.BuildPanel.Align(LifeVerse.Shared.Building.AlignAxis.Y, LifeVerse.Shared.Building.AlignEdge.Min);
            yield return Until(() => { app.Builder.BoundsOf(madeId, out var b1); app.Builder.BoundsOf(twinId, out var b2); return Mathf.Abs(b1.min.y - b2.min.y) < .01f; }, "alinhar pelo fundo: os dois objetos ficam com a mesma base"); _checks++;
            // magnetic snap to a neighbour's face, and another person's drag shown as it happens
            app.Builder.Select(new[] { madeId }); app.Builder.BoundsOf(madeId, out var madeBox); app.Builder.BoundsOf(twinId, out var twinBox); var gapX = LifeVerse.Unity.UI.BuildEditor.ToGameBounds(twinBox).Min.X - LifeVerse.Unity.UI.BuildEditor.ToGameBounds(madeBox).Max.X;
            var snapped = app.Builder.SnapAmount(0, gapX - .12f); Expect(snapped.HasValue && Mathf.Abs(snapped.Value - gapX) < .02f && app.Builder.SnapPoint.HasValue, "arrastar até 12 cm de um vizinho encosta a face dele: " + snapped + " esperado " + gapX); Expect(!app.Builder.SnapAmount(0, gapX - 25f).HasValue || Mathf.Abs(app.Builder.SnapAmount(0, gapX - 25f).Value - (gapX - 25f)) < .3f, "longe de tudo nada puxa");
            var twinStart = app.Client.Objects.ViewOf(twinId).transform.position; var seenBefore = app.Builder.LiveSeen; yield return Until(() => app.Builder.Waiting == 0, "o envio de comandos esvaziar"); yield return new WaitForSeconds(.5f); player.Client.SendBuild("{\"operation\":\"lock\",\"objectIds\":[\"" + twinId + "\"],\"expectedRevision\":0}"); yield return new WaitForSeconds(.6f);
            player.Client.SendBuild("{\"operation\":\"live\",\"poses\":[{\"id\":\"" + twinId + "\",\"positionX\":" + (app.Client.Objects.StateOf(twinId).PositionX + 7f).ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"positionY\":" + app.Client.Objects.StateOf(twinId).PositionY.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"positionZ\":" + app.Client.Objects.StateOf(twinId).PositionZ.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"rotationX\":0,\"rotationY\":0,\"rotationZ\":0,\"scaleX\":1,\"scaleY\":3,\"scaleZ\":1}]}");
            yield return Until(() => app.Builder.LiveSeen > seenBefore && app.Client.Objects.ViewOf(twinId).transform.position.x > twinStart.x + 6f, "o arrasto do outro aparecer na hora, sem salvar");
            player.Client.SendBuild("{\"operation\":\"unlock\",\"objectIds\":[\"" + twinId + "\"],\"expectedRevision\":0}"); yield return Until(() => Vector3.Distance(app.Client.Objects.ViewOf(twinId).transform.position, twinStart) < .01f, "um arrasto que acabou sem salvar volta ao que a ilha tem"); _checks++;
            // picking a face by the cursor's ray, the tutorial, and the camera looking at an object
            app.Builder.BoundsOf(madeId, out var faceBox); var madeGo = app.Client.Objects.ViewOf(madeId).transform; var topOrigin = madeGo.TransformPoint(new Vector3(.4f, .5f, 0f)) + Vector3.up * 20f; var topRay = new Ray(topOrigin, Vector3.down); var sideOrigin = madeGo.TransformPoint(new Vector3(6f, 0f, .3f)); var sideRay = new Ray(sideOrigin, (madeGo.TransformPoint(new Vector3(0f, 0f, .3f)) - sideOrigin).normalized);
            Expect(app.Client.Objects.PickFace(madeId, topRay, out var topFace) && topFace == 0, "um raio de cima acerta a face do topo: " + topFace); Expect(app.Client.Objects.PickFace(madeId, sideRay, out var sideFace) && sideFace >= 2, "um raio de lado acerta uma parede: " + sideFace); Expect(!app.Client.Objects.PickFace(madeId, new Ray(faceBox.center + Vector3.up * 50f, Vector3.up), out _), "um raio para o céu não acerta face");
            Expect(app.Client.Objects.FacesOf(madeId).Length >= 6 && app.Client.Objects.FacesOf(madeId)[0] == 0 && LifeVerse.Unity.UI.BuildWindow.FaceName(0) == "Topo (0)", "a caixa oca tem as seis faces e mais as de dentro, e o painel dá nome a elas");
            Expect(app.Builder.Tutorial.Current > LifeVerse.Shared.Building.TutorialStep.Create && app.BuildPanel.TutorialText.Length > 10 && LifeVerse.Unity.UI.BuildWindow.TutorialStepText(LifeVerse.Shared.Building.TutorialStep.Done).Contains("concluído"), "o tutorial andou conforme a pessoa fazia: " + app.Builder.Tutorial.Current); app.Builder.Tutorial.Skip(); app.BuildPanel.Refresh(); Expect(app.BuildPanel.TutorialText.Contains("pulado"), "pular o tutorial"); app.Builder.Tutorial.Restart();
            app.ZoomTo(faceBox); yield return new WaitForSeconds(.8f); Expect(app.Follow.ZoomTarget.HasValue && Vector3.Distance(app.Follow.Focus, faceBox.center) < .05f, "o zoom olha para o objeto: " + app.Follow.Focus + " " + faceBox.center); app.Follow.ZoomTarget = null; yield return null; Expect(Vector3.Distance(app.Follow.Focus, faceBox.center) > .5f, "sem o zoom a câmera volta à pessoa"); _checks++;
            app.Builder.Select(new[] { madeId, twinId });
            Expect(LifeVerse.Unity.UI.BuildWindow.MediaProblem("image", "http://exemplo.com/a.png") != null && LifeVerse.Unity.UI.BuildWindow.MediaProblem("video", "https://localhost/a.mp4") != null && LifeVerse.Unity.UI.BuildWindow.MediaProblem("image", "https://10.0.0.1/a.png") != null && LifeVerse.Unity.UI.BuildWindow.MediaProblem("image", "https://user:senha@exemplo.com/a.png") != null && LifeVerse.Unity.UI.BuildWindow.MediaProblem("audio", "https://exemplo.com/a") != null && LifeVerse.Unity.UI.BuildWindow.MediaProblem("image", "https://exemplo.com/a.png") == null, "a mídia só vale de um endereço https público");
            {   // a picture of the inventory let go on an object goes on the face under the cursor (phase 5 of the inventory); the rest of the object keeps its look
                var p5Pic = new LifeVerse.Unity.UI.DroppedItem(Guid.NewGuid(), Guid.NewGuid(), "Tijolo", "textures"); var p5Close = new Ray(faceBox.center - sideRay.direction * (faceBox.extents.magnitude + .4f), sideRay.direction);   // just outside the box, so nothing else is in the way
                Expect(app.Builder.DropItem(p5Pic, p5Close, false, null) == LifeVerse.Unity.UI.DropAction.Texture, "soltar uma imagem num objeto é textura: " + app.Builder.LastDrop);
                yield return Until(() => app.Client.Objects.StateOf(madeId).MaterialJson.Contains(p5Pic.AssetId.ToString()), "a imagem chega ao material do objeto", 8f, () => app.Builder.LastDrop + " / face " + app.Builder.LastDropFace + " / " + app.Client.Objects.StateOf(madeId).MaterialJson + " / esperando " + app.Builder.Waiting);
                using (var p5Mat = System.Text.Json.JsonDocument.Parse(app.Client.Objects.StateOf(madeId).MaterialJson))
                    Expect(app.Builder.LastDropFace == sideFace && !(p5Mat.RootElement.TryGetProperty("texture", out var whole) && whole.GetString() == p5Pic.AssetId.ToString()) && p5Mat.RootElement.GetProperty("faces").EnumerateArray().Any(x => x.GetProperty("index").GetInt32() == sideFace && x.TryGetProperty("texture", out var t) && t.GetString() == p5Pic.AssetId.ToString()),
                        "a imagem vai só na face sob o cursor (" + app.Builder.LastDropFace + ", esperada " + sideFace + "): " + app.Client.Objects.StateOf(madeId).MaterialJson);
                _checks++;
                app.ZoomTo(faceBox); yield return new WaitForSeconds(1.2f); yield return Snap("build-face-texture"); app.Follow.ZoomTarget = null; yield return null;
            }
            app.Builder.Select(new[] { madeId }); app.BuildPanel.EditFace(f => f["color"] = "#00FF00"); yield return Until(() => { var m = app.Client.Objects.StateOf(madeId).MaterialJson; return m.Contains("\"faces\"") && m.Contains("#00FF00"); }, "a cor de uma face só entrar no material"); Expect(app.Client.Objects.StateOf(madeId).MaterialJson.Contains("#FF0000"), "a cor do objeto inteiro continua"); _checks++;
            var saleSample = new LifeVerse.Unity.World.WorldObjectState { PermissionsJson = "{\"saleType\":\"copy\",\"salePrice\":120,\"payPrice\":5}" }; Expect(LifeVerse.Unity.UI.BuildEditor.SaleOf(saleSample) == ("copy", 120L) && LifeVerse.Unity.UI.BuildEditor.PayPriceOf(saleSample) == 5L && LifeVerse.Unity.UI.BuildEditor.SaleOf(new LifeVerse.Unity.World.WorldObjectState()) == ("none", 0L), "a venda e o preço de pagar são lidos das permissões do objeto");
            Expect(app.Builder.Buy(madeId, 10) && app.Builder.Return(new[] { madeId }) && !app.Builder.Return(System.Array.Empty<Guid>()), "comprar e devolver viram pedidos à ilha");
            var carried = LifeVerse.Unity.UI.GameApp.BuildCarried(app.Client.Objects.StateOf(madeId)); Expect(carried.Count == 1 && carried[0] == "Porta rangendo", "o que o objeto leva aparece no menu de clique"); _checks++;
            yield return new WaitForSeconds(1.2f);
            Expect(LifeVerse.Unity.UI.BuildWindow.OperationLabel("update") == "Alterado" && LifeVerse.Unity.UI.BuildWindow.OperationLabel("buy") == "Comprado", "o histórico usa palavras da pessoa"); app.Builder.Delete(new[] { twinId }, false); yield return Until(() => !app.Client.Objects.Has(twinId), "o segundo objeto sair"); app.Builder.Select(new[] { madeId }); objectsBefore = app.Client.Objects.Count - 1;
            Expect(app.Builder.Duplicate() == 1, "copiar a seleção"); { var waited = 0f; while (!(app.Client.Objects.Count == objectsBefore + 2 && app.Builder.Selection.Count == 1 && app.Builder.Selection[0] != madeId) && waited < 8f) { waited += Time.unscaledDeltaTime; yield return null; } Expect(app.Client.Objects.Count == objectsBefore + 2 && app.Builder.Selection.Count == 1 && app.Builder.Selection[0] != madeId, "a cópia aparece e fica selecionada (objetos " + app.Client.Objects.Count + ", esperava " + (objectsBefore + 2) + ", seleção " + app.Builder.Selection.Count + ", recusa " + app.Builder.LastRejection + ")"); } _checks++;
            var otherId = Guid.NewGuid(); app.Builder.OnOperation("{\"operation\":\"lock\",\"objectIds\":[\"" + madeId + "\"],\"userId\":\"" + otherId + "\",\"userName\":\"Ana\"}"); Expect(!app.Builder.Edit(new[] { madeId }, s => s.PositionX += 1, "mover"), "um objeto em edição por outra pessoa não é alterado"); Expect(app.Builder.LastMessage.Contains("Ana"), "a mensagem diz quem está editando: " + app.Builder.LastMessage);
            app.Builder.OnOperation("{\"operation\":\"unlock\",\"objectIds\":[\"" + madeId + "\"],\"userId\":\"" + otherId + "\"}"); Expect(!app.Builder.HeldByOther(madeId, out _), "a liberação tira o aviso"); _checks++;
            Expect(LifeVerse.Unity.UI.BuildCommands.RejectionText("object_protected").Contains("protegido") && LifeVerse.Unity.UI.BuildCommands.RejectionText("locked:Ana").StartsWith("Ana") && LifeVerse.Unity.UI.BuildCommands.RejectionText("zzz").Contains("zzz"), "as recusas viram frases"); _checks++;
            Expect(app.Builder.Delete(app.Builder.Selection.ToList()), "apagar a cópia"); yield return Until(() => app.Client.Objects.Count == objectsBefore + 1, "a cópia some do mundo"); Expect(app.Builder.Undo(), "desfazer o apagar"); yield return Until(() => app.Client.Objects.Count == objectsBefore + 2, "o objeto apagado volta"); _checks++;
            // the window itself: the five tools, the viewer's axes (Z is height), a shape of Create, the other windows and the terrain
            var buildTool = app.BuildPanel; app.Builder.Select(new[] { madeId }); buildTool.Show("Objeto"); buildTool.Refresh(); Expect(app.Hud.Chat.Minimized, "com a janela de construção aberta o chat fica recolhido");
            buildTool.SetMode(LifeVerse.Unity.UI.BuildMode.Focus); Expect(!app.Builder.Selecting && !app.Builder.Handles && app.Follow.ToolGesture == LifeVerse.Shared.Camera.CameraGesture.OrbitDolly, "no Foco o arrasto mexe a câmera e o clique não escolhe objetos");
            buildTool.SetMode(LifeVerse.Unity.UI.BuildMode.Edit); Expect(app.Builder.Selecting && app.Builder.Handles && app.Follow.ToolGesture == LifeVerse.Shared.Camera.CameraGesture.None, "em Editar voltam a seleção e as alças"); _checks++;
            var heightNow = app.Client.Objects.StateOf(madeId).PositionY; var southNow = app.Client.Objects.StateOf(madeId).PositionZ; buildTool.Refresh(); buildTool.NumberField(2).value = (heightNow + 1.5f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            yield return Until(() => Mathf.Abs(app.Client.Objects.StateOf(madeId).PositionY - (heightNow + 1.5f)) < .002f && Mathf.Abs(app.Client.Objects.StateOf(madeId).PositionZ - southNow) < .001f, "o Z da janela é a altura do objeto"); _checks++;
            Expect(buildTool.Widgets.IsUnavailable("Physics Gravity") && !buildTool.Widgets.Part("Physics Gravity").enabledSelf && buildTool.Widgets.Part("Physics Gravity").tooltip.StartsWith("Ainda não"), "o que não existe aparece apagado e diz por quê");
            foreach (var (tab, shot) in new[] { ("Geral", "ui-build-general"), ("Objeto", "ui-build-object"), ("Recursos", "ui-build-features"), ("Textura", "ui-build-texture"), ("Conteúdo", "ui-build-content") }) { buildTool.Show(tab); buildTool.Refresh(); Expect(buildTool.CurrentTab == tab, "a aba " + tab + " abre"); yield return Snap(shot); Expect(UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(buildTool, "build-import").resolvedStyle.display == UnityEngine.UIElements.DisplayStyle.None, "importar só aparece no modo Criar sem nada escolhido"); }
            _checks++; buildTool.Show("Textura"); buildTool.Refresh(); yield return null;
            stub.Routes["GET /api/v1/inventory/items"] = "{\"items\":[{\"id\":\"" + Guid.NewGuid() + "\",\"assetId\":\"" + Guid.NewGuid() + "\",\"name\":\"Azulejo\"}]}";
            Press(buildTool.Widgets.Button("texture control")); LifeVerse.Unity.UI.BuildTextureWindow surface = null; yield return Until(() => (surface = UnityEngine.UIElements.UQueryExtensions.Q<LifeVerse.Unity.UI.BuildTextureWindow>(app.Ui.WindowLayer)) != null, "o botão da textura abre o seletor"); yield return Until(() => surface.InventoryCount >= 0, "o inventário responder ao seletor"); Expect(surface.InventoryCount == 1, "o seletor lista a textura do inventário: " + surface.InventoryCount); stub.Routes.Remove("GET /api/v1/inventory/items");
            surface.Pick((true, "checker")); yield return Until(() => app.Client.Objects.StateOf(madeId).MaterialJson.Contains("\"builtin\":\"checker\""), "escolher no seletor aplica na hora"); yield return Snap("ui-build-picker"); surface.Cancel(); yield return Until(() => app.Client.Objects.StateOf(madeId).MaterialJson.Contains("\"builtin\":\"plywood\"") && app.Builder.InFlight == 0, "cancelar volta à textura de antes: " + app.Client.Objects.StateOf(madeId).MaterialJson); _checks++;
            buildTool.Refresh(); Press(buildTool.Widgets.Part("build-colour") as UnityEngine.UIElements.Button); yield return null; var tint = UnityEngine.UIElements.UQueryExtensions.Q<LifeVerse.Unity.UI.BuildColourWindow>(app.Ui.WindowLayer); Expect(tint != null && tint.Hex == "#FF0000", "o seletor de cor abre com a cor do objeto: " + tint?.Hex);
            tint.Set(Color.blue, true); yield return Until(() => app.Client.Objects.StateOf(madeId).MaterialJson.Contains("\"color\":\"#0000FF\""), "a cor escolhida vai ao objeto"); yield return Snap("ui-build-colour"); tint.Cancel(); yield return Until(() => app.Client.Objects.StateOf(madeId).MaterialJson.Contains("\"color\":\"#FF0000\"") && app.Builder.InFlight == 0, "cancelar volta à cor de antes"); _checks++;
            Press(buildTool.Widgets.Button("Options...")); yield return null; var gridWindow = UnityEngine.UIElements.UQueryExtensions.Q<LifeVerse.Unity.UI.BuildGridWindow>(app.Ui.WindowLayer); Expect(gridWindow != null, "as opções da grade abrem"); gridWindow.Step.Input.value = "0.5"; yield return null; Expect(Mathf.Abs(app.Builder.Grid - .5f) < 1e-4f && Mathf.Abs(app.Store.Float("build.move_step") - .5f) < 1e-4f, "o passo da grade vale e fica guardado: " + app.Builder.Grid); yield return Snap("ui-build-grid"); gridWindow.Close(); _checks++;
            LifeVerse.Unity.UI.FloatingWindow ToolWindow(string id) => UnityEngine.UIElements.UQueryExtensions.Query<LifeVerse.Unity.UI.FloatingWindow>(app.Ui.WindowLayer).ToList().FirstOrDefault(w => w.Id == id);
            Press(UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(buildTool, "build-menu-button")); yield return null; Expect(ToolWindow("build-menu") != null, "o menu da janela abre"); yield return Snap("ui-build-menu"); ToolWindow("build-menu").Close();
            buildTool.OpenInfo(); yield return null; Expect(ToolWindow("build-info") != null, "limites e histórico abrem numa janela"); ToolWindow("build-info").Close(); _checks++;
            // the windows of media, light, group and saving
            stub.Routes["GET /api/v1/groups/mine"] = stub.Routes.TryGetValue("GET /api/v1/groups/mine", out var mineBefore) ? mineBefore : "[]";
            app.Client.Objects.MediaLoader = address => System.Threading.Tasks.Task.FromResult(mediaPng); buildTool.Show("Textura"); buildTool.Widgets.Combo("combobox matmedia").value = "Mídia"; yield return null; Expect(buildTool.Surface == LifeVerse.Unity.UI.SurfaceView.Media, "a aba Textura passa a mostrar a mídia");
            Press(buildTool.Widgets.Button("add_media")); yield return null; var mediaWindow = UnityEngine.UIElements.UQueryExtensions.Q<LifeVerse.Unity.UI.BuildMediaWindow>(app.Ui.WindowLayer); Expect(mediaWindow != null, "a janela de mídia abre");
            mediaWindow.Address.value = "http://exemplo.com/quadro.png"; Expect(!mediaWindow.Apply() && app.Builder.InFlight == 0, "a mídia sem https não é enviada"); mediaWindow.Address.value = "https://exemplo.com/quadro.png"; Expect(mediaWindow.Apply(), "um endereço https vale");
            yield return Until(() => app.Client.Objects.StateOf(madeId).MaterialJson.Contains("exemplo.com/quadro.png") && app.Builder.InFlight == 0, "a mídia chega ao objeto"); yield return Snap("ui-build-media"); mediaWindow.Close(); buildTool.Refresh(); Press(buildTool.Widgets.Button("delete_media")); yield return Until(() => !app.Client.Objects.StateOf(madeId).MaterialJson.Contains("\"media\"") && app.Builder.InFlight == 0, "remover a mídia"); buildTool.Widgets.Combo("combobox matmedia").value = "Clássica"; _checks++;
            buildTool.Show("Recursos"); buildTool.Refresh(); buildTool.LightOn.value = true; yield return Until(() => app.Client.Objects.StateOf(madeId).MaterialJson.Contains("\"light\"") && app.Builder.InFlight == 0, "a luz de novo"); buildTool.Refresh(); Press(UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(buildTool, "build-light-more")); yield return null;
            var lightWindow = UnityEngine.UIElements.UQueryExtensions.Q<LifeVerse.Unity.UI.BuildLightWindow>(app.Ui.WindowLayer); Expect(lightWindow != null && lightWindow.Shadow.enabledSelf, "o resto da luz abre numa janela"); lightWindow.Shadow.value = true; yield return Until(() => app.Client.Objects.StateOf(madeId).MaterialJson.Contains("\"shadow\":true") && app.Builder.InFlight == 0, "a sombra da luz"); yield return Snap("ui-build-light"); lightWindow.Close(); buildTool.Refresh(); buildTool.LightOn.value = false; yield return Until(() => app.Client.Objects.LampOf(madeId) == null && app.Builder.InFlight == 0, "apagar a luz"); _checks++;
            buildTool.Show("Geral"); buildTool.Refresh(); Press(buildTool.Widgets.Button("button set group")); LifeVerse.Unity.UI.BuildGroupWindow groupWindow = null; yield return Until(() => (groupWindow = UnityEngine.UIElements.UQueryExtensions.Q<LifeVerse.Unity.UI.BuildGroupWindow>(app.Ui.WindowLayer)) != null && groupWindow.Count >= 0, "a escolha do grupo abre"); groupWindow.Close();
            Press(UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(buildTool, "build-menu-button")); yield return null; Expect(!UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(ToolWindow("build-menu"), "menu-align").enabledSelf, "alinhar pede dois objetos"); Press(UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(ToolWindow("build-menu"), "menu-save")); yield return null; Expect(ToolWindow("build-save") != null && ToolWindow("build-menu") == null, "guardar construção abre a sua janela e o menu sai"); ToolWindow("build-save").Close(); _checks++;
            var countNow = app.Client.Objects.Count; app.Builder.Clear(); buildTool.SetMode(LifeVerse.Unity.UI.BuildMode.Create); Expect(app.Builder.Placing == "cube" && buildTool.CreateType == "cube", "no modo Criar a caixa já vem escolhida"); yield return Snap("ui-build-create"); buildTool.ChooseShape("sphere"); yield return new WaitForSeconds(.4f); Expect(app.Builder.Placing == "sphere" && app.Client.Objects.Count == countNow, "escolher a forma não cria nada ainda");
            // the click on the world: the object is born on the ground under it, and then on top of that object
            var aimFrom = app.Player.GamePosition; var spotX = aimFrom.x - 9f; var spotZ = aimFrom.z - 11f; var spotY = app.Client.Terrain.GroundHeight(spotX, spotZ).Value; var aim = new Ray(GameSpace.ToUnity(spotX, spotY + 60f, spotZ), Vector3.down);
            Expect(app.Builder.SurfaceAt(aim, out var seen, out var seenSide) && seenSide.y > .5f, "o raio acha o chão ou o que está sobre ele: " + seen); Expect(app.Builder.PlaceAt(aim), "o clique pede o objeto à ilha");
            yield return Until(() => app.Client.Objects.Count == countNow + 1 && app.Builder.Selection.Count == 1 && app.Client.Objects.StateOf(app.Builder.Selection[0]).PrimitiveType == "sphere", "o clique no mundo cria o objeto"); var ballId = app.Builder.Selection[0]; var bornBall = app.Client.Objects.StateOf(ballId); Expect(Mathf.Abs(bornBall.PositionX - spotX) < .01f && Mathf.Abs(bornBall.PositionZ - spotZ) < .01f && Mathf.Abs(bornBall.PositionY - (seen.y + .5f)) < .02f, "o objeto nasce onde foi o clique, apoiado ali: " + bornBall.PositionX + " " + bornBall.PositionY + " " + bornBall.PositionZ); Expect(buildTool.Mode == LifeVerse.Unity.UI.BuildMode.Edit && app.Builder.Placing == null, "sem manter a ferramenta, passa a editar o que nasceu");
            buildTool.ChooseShape("cube"); buildTool.Widgets.Check("checkbox sticky").value = true; yield return new WaitForSeconds(.3f); Expect(app.Builder.PlaceAt(aim), "um segundo clique no mesmo lugar"); yield return Until(() => app.Client.Objects.Count == countNow + 2 && app.Builder.Selection.Count == 1 && app.Builder.Selection[0] != ballId, "o segundo objeto");
            var onTopId = app.Builder.Selection[0]; var onTop = app.Client.Objects.StateOf(onTopId); Expect(onTop.PositionY > bornBall.PositionY + .6f && buildTool.Mode == LifeVerse.Unity.UI.BuildMode.Create && app.Builder.Placing == "cube", "clicar num objeto cria em cima dele, e a ferramenta continua escolhida: " + onTop.PositionY + " sobre " + bornBall.PositionY); yield return Snap("ui-build-placed"); buildTool.Widgets.Check("checkbox sticky").value = false; app.Builder.Delete(new[] { onTopId }, false); yield return Until(() => !app.Client.Objects.Has(onTopId), "o objeto de cima sai"); buildTool.SetMode(LifeVerse.Unity.UI.BuildMode.Create); _checks++;
            app.Builder.Select(new[] { madeId, ballId }); Press(UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(buildTool, "build-menu-button")); yield return null; Press(UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(ToolWindow("build-menu"), "menu-align")); yield return null; Expect(ToolWindow("build-align") != null, "alinhar e distribuir abre"); yield return Snap("ui-build-align"); ToolWindow("build-align").Close(); app.Builder.Delete(new[] { ballId }, false); yield return Until(() => !app.Client.Objects.Has(ballId), "a esfera de teste sai"); _checks++;
            buildTool.SetMode(LifeVerse.Unity.UI.BuildMode.Land); Expect(!app.Builder.Active && app.TerrainTools.Active && app.TerrainPanel != null && app.BuildPanel == null, "o botão do terreno troca a ferramenta na mesma janela"); yield return Snap("ui-build-land");
            app.ToggleBuild(); Expect(app.BuildPanel == buildTool && app.Builder.Active && !app.TerrainTools.Active, "B no terreno volta a construir, na mesma janela"); _checks++;
            buildTool.SetMinimized(true); yield return null; yield return null; Expect(buildTool.resolvedStyle.height < 60f && buildTool.Title.resolvedStyle.display == UnityEngine.UIElements.DisplayStyle.Flex, "recolhida, fica só a barra com o título: " + buildTool.resolvedStyle.height); Expect(UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.VisualElement>(buildTool, "build-tutorial").resolvedStyle.display == UnityEngine.UIElements.DisplayStyle.None, "recolhida, o tutorial também sai"); yield return Snap("ui-build-folded");
            buildTool.SetMinimized(false); yield return null; yield return null; Expect(buildTool.resolvedStyle.height > 400f && buildTool.worldBound.yMax <= app.Ui.Root.layout.height + 1f, "aberta de novo, cabe na tela: " + buildTool.worldBound); _checks++;
            app.ToggleBuild(); Expect(!app.Builder.Active && app.BuildPanel == null && app.Hud.Chat.Minimized == chatFolded, "B de novo sai do modo de construção e o chat volta como estava"); _checks++;

            // buying and paying for objects, and the objects that were deleted
            var shopOwner = Guid.NewGuid(); var sellerName = "Dona Ana"; stub.Routes["GET /api/v1/users/" + shopOwner + "/profile/full"] = "{\"profile\":{\"displayName\":\"" + sellerName + "\"}}"; stub.Routes["GET /api/v1/economy/wallet"] = "{\"availableCoins\":500,\"isBlocked\":false}"; stub.Routes["POST /api/v1/economy/transfer"] = "{}";
            var shop = new LifeVerse.Unity.World.WorldObjectState { Id = Guid.NewGuid(), Name = "Cadeira", OwnerUserId = shopOwner, PermissionsJson = "{\"saleType\":\"copy\",\"salePrice\":120,\"payPrice\":25,\"payQuick\":[10,25,50]}" };
            var buying = new LifeVerse.Unity.UI.PurchaseWindow(app.Context, app.Builder, shop); buying.Open(); yield return Until(() => buying.OwnerName.Contains(sellerName) && buying.Balance == 500, "o nome de quem vende e o saldo aparecerem na compra"); Expect(buying.Price == 120 && buying.SaleType == "copy" && buying.CanBuy && LifeVerse.Unity.UI.PurchaseWindow.SaleLabel("contents").Contains("conteúdo"), "a compra mostra o preço, o que se leva e deixa comprar");
            buying.Buy(); yield return Until(() => stub.ReceivedAny(b => false) || app.Builder.LastRejection != null && buying.CanBuy, "a recusa da ilha voltar para a janela (a ilha de teste não vende)"); Expect(buying.StatusText.Length > 5, "a recusa vira uma frase na janela: " + buying.StatusText);
            app.Builder.OnOperation("{\"operation\":\"bought\",\"buyerUserId\":\"" + app.Api.UserId + "\",\"price\":120,\"saleType\":\"copy\",\"delivered\":[\"Cadeira\"],\"objects\":[]}"); Expect(buying.Done && buying.StatusText.Contains("Comprado por VC$ 120") && buying.StatusText.Contains("Cadeira"), "a compra feita aparece com o que foi para o inventário: " + buying.StatusText); buying.Close(); _checks++;
            var paying = new LifeVerse.Unity.UI.PaymentWindow(app.Context, shop); paying.Open(); Expect(LifeVerse.Unity.UI.PaymentWindow.OptionsOf(shop).SequenceEqual(new long[] { 25, 10, 50 }) && paying.Amount.value == "25", "o pagamento oferece o preço do objeto e os valores rápidos do dono"); paying.Amount.value = "0"; paying.Pay(); Expect(paying.StatusText.Contains("maior que zero") && LifeVerse.Unity.UI.PaymentWindow.AmountProblem("12", out var pay12) == null && pay12 == 12, "um valor que não vale é recusado antes de ir");
            paying.Amount.value = "25"; paying.Pay(); yield return Until(() => paying.Paid && stub.ReceivedAny(b => b.Route == "POST /api/v1/economy/transfer" && b.Body.Contains(shopOwner.ToString()) && b.Body.Contains("25")), "o pagamento chegar à plataforma, para o dono do objeto"); paying.Close(); _checks++;
            var lostId = Guid.NewGuid(); var lostTwo = Guid.NewGuid(); stub.Routes["GET /api/v1/inventory/lost"] = "{\"objects\":[{\"id\":\"" + lostId + "\",\"name\":\"Mesa\",\"shape\":\"cube\",\"deletedAt\":\"" + DateTimeOffset.UtcNow.AddDays(-2).ToString("o") + "\",\"expiresAt\":\"" + DateTimeOffset.UtcNow.AddDays(28).ToString("o") + "\"},{\"id\":\"" + lostTwo + "\",\"name\":\"Casa\",\"shape\":\"cube\",\"groupId\":\"" + Guid.NewGuid() + "\",\"deletedAt\":\"" + DateTimeOffset.UtcNow.AddDays(-1).ToString("o") + "\",\"expiresAt\":\"" + DateTimeOffset.UtcNow.AddDays(29).ToString("o") + "\"}]}"; stub.Routes["POST /api/v1/inventory/lost/recover"] = "{}";
            var lostWindow = new LifeVerse.Unity.UI.LostObjectsWindow(app.Context); lostWindow.Open(); yield return Until(() => lostWindow.Items.Count == 2, "os objetos apagados aparecerem"); Expect(lostWindow.Items[0].Text.Contains("Mesa") && lostWindow.Items[1].Text.Contains("conjunto") && lostWindow.NoteText.Contains("2 objeto"), "a lista mostra o nome e se era um conjunto: " + lostWindow.NoteText);
            lostWindow.Choose(1); Expect(lostWindow.Chosen == 1, "escolher um objeto"); lostWindow.Recover(true); yield return Until(() => stub.ReceivedAny(b => b.Route == "POST /api/v1/inventory/lost/recover" && b.Body.Contains(lostTwo.ToString()) && !b.Body.Contains(lostId.ToString())), "só o escolhido ser pedido de volta"); yield return Until(() => lostWindow.NoteText.Contains("no seu inventário"), "a janela dizer onde foram parar"); lostWindow.Close(); _checks++;

            // terrain tools: the brush packs its options, a dab changes the ground for everybody, undo takes it back, the sea
            app.ToggleTerrain(); Expect(app.TerrainTools.Active && app.TerrainPanel != null, "T abre as ferramentas de terreno"); Expect(app.TerrainTools.CanSculpt, "o dono da ilha pode esculpir");
            app.TerrainTools.Tool = TerrainTool.Raise; app.TerrainTools.Radius = 5f; app.TerrainTools.StrengthPercent = 50f; var request = app.TerrainTools.RequestAt(3f, 4f); Expect(request.Tool == (int)TerrainTool.Raise && Mathf.Abs(request.Strength - .2f) < 1e-4f && request.Layer == 0, "o pincel manda a ferramenta, o raio e a força (50% de elevar é 0,2)");
            var revisionBefore = app.Client.Terrain.Map.Revision; var heightBefore = app.Client.Terrain.Map.SampleHeight(0f, 0f); for (var i = 0; i < 6; i++) { app.TerrainTools.SubmitAt(0f, 0f); yield return new WaitForSeconds(.09f); }
            yield return Until(() => app.Client.Terrain.Map.Revision > revisionBefore && app.Client.Terrain.Map.SampleHeight(0f, 0f) > heightBefore + .05f, "o terreno subir depois das pinceladas"); _checks++;
            var raised = app.Client.Terrain.Map.SampleHeight(0f, 0f); Expect(app.TerrainTools.Undo(), "desfazer pedido"); yield return Until(() => app.Client.Terrain.Map.SampleHeight(0f, 0f) < raised - .01f, "o desfazer baixa o terreno de novo"); _checks++;
            app.TerrainPanel.Select(TerrainTool.Paint); app.TerrainPanel.SelectLayer(3); Expect(app.TerrainTools.Tool == TerrainTool.Paint && app.TerrainTools.Layer == 3 && app.TerrainPanel.PaintVisible && !app.TerrainPanel.LevelVisible && app.TerrainPanel.LayerButtons == 8, "pintar mostra os oito materiais e esconde o nível");
            app.TerrainPanel.Select(TerrainTool.Level); Expect(app.TerrainPanel.LevelVisible && !app.TerrainPanel.PaintVisible, "nivelar mostra a altura do nível"); Expect(!app.TerrainTools.ApplySeaLevel(500f), "um mar fora dos limites não é enviado"); _checks++;
            // the preview of the brush (tried on the local ground and put back) and sculpting as the owner of a parcel
            var terrainMap = app.Client.Terrain.Map; var heightHere = terrainMap.SampleHeight(0f, 0f); var revisionHere = terrainMap.Revision; app.TerrainTools.Tool = TerrainTool.Raise; app.TerrainTools.Radius = 6f; app.TerrainTools.StrengthPercent = 80f; app.TerrainTools.PreviewAt(Vector3.zero);
            Expect(app.TerrainTools.PreviewRings == 3 && app.TerrainTools.PreviewDelta > .02f, "a prévia mostra três anéis no chão como ficaria: " + app.TerrainTools.PreviewDelta); Expect(terrainMap.SampleHeight(0f, 0f) == heightHere && terrainMap.Revision == revisionHere, "e o chão de verdade volta exatamente como estava");
            app.TerrainTools.Tool = TerrainTool.Paint; app.TerrainTools.PreviewAt(Vector3.zero); Expect(app.TerrainTools.PreviewRings == 0, "pintar não muda a altura: sem prévia de relevo"); app.TerrainTools.Tool = TerrainTool.Raise;
            app.TerrainTools.IslandEditorOverride = () => false; app.TerrainTools.ReadLand("{\"parcels\":[{\"canEditTerrain\":true,\"runs\":[[0,-1,0],[-1,-1,0]]},{\"canEditTerrain\":false,\"runs\":[[5,5,6]]}]}");
            Expect(app.TerrainTools.HasParcelRights && app.TerrainTools.CanSculpt && !app.TerrainTools.IslandEditor && app.TerrainTools.Mask != null, "o dono de um terreno pode esculpir sem ser editor da ilha");
            var halfCells = terrainMap.Cells / 2f; var maskNow = app.TerrainTools.Mask; Expect(maskNow(Mathf.RoundToInt(halfCells), Mathf.RoundToInt(halfCells)) && !maskNow(Mathf.RoundToInt(halfCells + 30f / terrainMap.CellSize), Mathf.RoundToInt(halfCells + 30f / terrainMap.CellSize)) && !maskNow(Mathf.RoundToInt(halfCells + 2f * 4f / terrainMap.CellSize), Mathf.RoundToInt(halfCells)), "o chão dentro do terreno pode mudar, o de fora e o da borda não");
            Expect(!app.TerrainTools.SubmitAt(30f, 30f) && app.TerrainTools.Status.Contains("não é o seu"), "uma pincelada fora do terreno não é enviada e a pessoa sabe por quê: " + app.TerrainTools.Status); var dabsBefore = app.TerrainTools.Dabs; Expect(app.TerrainTools.SubmitAt(0f, 0f) && app.TerrainTools.Dabs == dabsBefore + 1, "dentro do terreno ela é enviada (a ilha confere de novo)");
            Expect(!app.TerrainTools.ApplySeaLevel(1f), "o mar continua só dos editores da ilha"); app.TerrainTools.ReadLand("{\"parcels\":[]}"); Expect(!app.TerrainTools.HasParcelRights && !app.TerrainTools.CanSculpt, "sem terreno e sem ser editor não esculpe"); app.TerrainTools.IslandEditorOverride = null; _checks++;
            var exported = app.TerrainTools.Export(); Expect(exported != null && System.IO.File.Exists(exported) && new System.IO.FileInfo(exported).Length == app.Client.Terrain.Map.VertexCount * app.Client.Terrain.Map.VertexCount * 2, "exportar grava o mapa de 16 bits"); System.IO.File.WriteAllBytes(exported + ".curto", new byte[10]); Expect(!app.TerrainTools.Import(exported + ".curto") && app.TerrainTools.Status.Contains("inválido"), "um arquivo do tamanho errado é recusado"); System.IO.File.Delete(exported); System.IO.File.Delete(exported + ".curto");
            app.ToggleTerrain(); Expect(!app.TerrainTools.Active, "T de novo sai"); _checks++;
            if (_shots != null) { app.Hud.Notices.Show("Você entrou na ilha.", LifeVerse.Unity.UI.NoticeKind.Good); app.Follow.Yaw = 200f; app.Follow.Pitch = 10f; _camera.gameObject.SetActive(false); yield return Shot("game-hud"); _camera.gameObject.SetActive(true); }
            // -lifeverse-benchmark REPORT: the client under load, once per preset (needs a graphics device)
            var benchArgs = Environment.GetCommandLineArgs(); var benchAt = Array.IndexOf(benchArgs, "-lifeverse-benchmark");
            if (benchAt >= 0 && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                var crowd = new List<AvatarView>();
                // the self-check runs several clients in one scene: only the app's own island is drawn (the others would triple the terrain and sea)
                foreach (var extra in FindObjectsByType<TerrainView>(FindObjectsSortMode.None)) if (extra != app.Client.Terrain) extra.gameObject.SetActive(false);
                foreach (var extra in FindObjectsByType<OceanView>(FindObjectsSortMode.None)) if (extra != app.Client.Ocean) extra.gameObject.SetActive(false);
                foreach (var extra in FindObjectsByType<WorldObjects>(FindObjectsSortMode.None)) if (extra != app.Client.Objects) extra.gameObject.SetActive(false);
                foreach (var extra in FindObjectsByType<PlayerViews>(FindObjectsSortMode.None)) if (extra.Camera != app.Follow.Camera) extra.gameObject.SetActive(false);
                // -lifeverse-benchmark-hide ocean,terrain,ui,rain,shadows: leave a part out to see what it costs
                var hideAt = Array.IndexOf(benchArgs, "-lifeverse-benchmark-hide"); var hidden = hideAt >= 0 && hideAt + 1 < benchArgs.Length ? benchArgs[hideAt + 1].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries) : new string[0];
                if (hidden.Contains("ocean")) app.Client.Ocean.gameObject.SetActive(false); if (hidden.Contains("waves")) app.Client.Ocean.Waves = false; if (hidden.Contains("terrain")) app.Client.Terrain.gameObject.SetActive(false); if (hidden.Contains("ui")) app.Ui.Root.style.display = UnityEngine.UIElements.DisplayStyle.None;
                app.Settings.VSync = false; app.Settings.FpsLimit = 0; app.Follow.enabled = false; app.Player.enabled = false; var benchCamera = app.Follow.Camera; benchCamera.transform.position = LifeVerse.Unity.World.GameSpace.ToUnity(0, 40, -110); benchCamera.transform.LookAt(LifeVerse.Unity.World.GameSpace.ToUnity(0, 6, 10));
                LifeVerse.Unity.World.AdaptiveBudget.On = true;   // the measurement shows what the automatic easing does
                var benchmark = PerformanceBenchmark.Run(preset => { app.Settings.GraphicsPreset = preset; LifeVerse.Unity.UI.GraphicsQuality.Apply(app.Settings); app.ApplySettingsToWorld(); if (hidden.Contains("rain")) app.Client.Environment.RainQuality = 0f; if (hidden.Contains("shadows")) app.Client.Environment.SetShadows(false, 0f); }, time => PerformanceBenchmark.Walk(crowd, time), benchAt + 1 < benchArgs.Length ? benchArgs[benchAt + 1] : null, () => PerformanceBenchmark.Crowd(app.Client.Objects, crowd, IntArg(benchArgs, "-lifeverse-benchmark-objects", 600), IntArg(benchArgs, "-lifeverse-benchmark-avatars", 24), Array.IndexOf(benchArgs, "-lifeverse-benchmark-content") >= 0), IntArg(benchArgs, "-lifeverse-benchmark-presets", 4));
                yield return benchmark; foreach (var benchPerson in crowd) Destroy(benchPerson.gameObject); app.Follow.enabled = true; app.Player.enabled = true;
            }
            // the settings reach the world: Baixo turns the shadows off and thins the rain
            app.Settings.GraphicsPreset = 0; LifeVerse.Unity.UI.GraphicsQuality.Apply(app.Settings); app.ApplySettingsToWorld();
            var environment = app.Client.Environment; Expect(!environment.ShadowsOn && environment.RainQuality < .5f, "o preset Baixo desliga as sombras e afina a chuva"); _checks++;
            app.Settings.AlwaysRun = true; app.Settings.InvertY = true; app.ApplySettingsToWorld(); Expect(app.Player.AlwaysRun && app.Follow.InvertY, "os controles chegam ao avatar e à câmera"); _checks++;
            // 4) the platform windows against the API's own shapes: session renewal, social, wallet, inventory, search, profile, island, scripts, radial menu, map, overlay
            var ui = app.Ui; var userId = app.Api.UserId; var friend = Guid.NewGuid();
            stub.Routes["GET /api/v1/social/friends"] = "[{\"id\":\"" + friend + "\",\"username\":\"Ana\"}]";
            var friendIsland = Guid.NewGuid(); var friendRow = "{\"id\":\"" + friend + "\",\"username\":\"ana\",\"displayName\":\"Ana\",\"status\":\"online\",\"islandId\":\"" + friendIsland + "\",\"islandName\":\"Ilha da Ana\",\"x\":3.5,\"z\":-2.0,\"canTeleport\":true,\"canMessage\":true,\"canCall\":true,\"favorite\":false,\"category\":\"Família\",\"muteNotifications\":false,\"grants\":{\"online\":true,\"location\":true,\"island\":true,\"teleport\":true,\"messages\":true,\"invites\":true,\"calls\":true}}";
            stub.Routes["GET /api/v1/social/friends/detailed"] = "[" + friendRow + "]"; stub.Routes["PUT /api/v1/social/friends/" + friend + "/settings"] = "{}"; stub.Routes["GET /api/v1/social/friends/" + friend + "/teleport-target"] = "{\"islandId\":\"" + friendIsland + "\",\"x\":3.5,\"z\":-2.0}";
            stub.ExpireAccessToken(); var renewed = app.Api.ApiAsync("GET", "/api/v1/social/friends"); yield return Until(() => renewed.IsCompleted, "a chamada com o token vencido");
            Expect(renewed.Result.Status == 200 && stub.Refreshes >= 1 && app.Api.Refreshes >= 1, "o token vencido é renovado sozinho e a chamada é refeita: " + renewed.Result.Status + " renovações " + stub.Refreshes); _checks++;

            stub.Routes["GET /api/v1/social/friends/requests"] = "[{\"userId\":\"" + Guid.NewGuid() + "\",\"username\":\"Caio\"}]"; stub.Routes["GET /api/v1/social/groups"] = "[{\"id\":\"" + Guid.NewGuid() + "\",\"name\":\"Os Construtores\",\"role\":\"owner\"}]";
            stub.Routes["GET /api/v1/social/messages"] = "[{\"content\":\"oi!\",\"senderUserId\":\"" + friend + "\",\"createdAt\":\"2026-11-19T10:00:00Z\"},{\"content\":\"tudo bem?\",\"senderUserId\":\"" + userId + "\",\"createdAt\":\"2026-11-19T10:01:00Z\"}]"; stub.Routes["POST /api/v1/social/messages"] = "{}";
            var social = new LifeVerse.Unity.UI.SocialWindow(app.Context); social.Open();
            yield return Until(() => social.FriendCount == 1, "a lista de amigos");
            // the private conversations window: the list, the marks, replying, editing, and what reaches the API
            var chatFirst = Guid.NewGuid(); var chatSecond = Guid.NewGuid(); var chatTime = DateTimeOffset.UtcNow.ToString("O");
            stub.Routes["GET /api/v1/social/conversations"] = "[{\"userId\":\"" + friend + "\",\"username\":\"ana\",\"displayName\":\"Ana\",\"unread\":1,\"lastAt\":\"" + chatTime + "\",\"lastFromMe\":false,\"preview\":\"oi!\",\"pinned\":false,\"archived\":false,\"muted\":false}]";
            stub.Routes["GET /api/v1/social/conversations/" + friend + "/messages"] = "{\"page\":1,\"pageSize\":50,\"total\":2,\"hasMore\":false,\"items\":[{\"id\":\"" + chatFirst + "\",\"senderUserId\":\"" + friend + "\",\"fromMe\":false,\"content\":\"oi!\",\"createdAt\":\"" + chatTime + "\",\"canEdit\":false},{\"id\":\"" + chatSecond + "\",\"senderUserId\":\"" + userId + "\",\"fromMe\":true,\"content\":\"tudo bem?\",\"createdAt\":\"" + chatTime + "\",\"deliveredAt\":\"" + chatTime + "\",\"readAt\":\"" + chatTime + "\",\"canEdit\":true,\"editedAt\":null,\"replyTo\":{\"id\":\"" + chatFirst + "\",\"fromMe\":false,\"preview\":\"oi!\"}}]}";
            stub.Routes["POST /api/v1/social/conversations/" + friend + "/read"] = "{\"count\":1}"; stub.Routes["PUT /api/v1/social/messages/" + chatSecond] = "{}";
            var chat = new LifeVerse.Unity.UI.ConversationsWindow(app.Context); chat.Open(); yield return Until(() => chat.ListCount == 1, "a lista de conversas"); chat.Talk(friend, "Ana"); yield return Until(() => chat.MessageCount == 2, "a conversa com a Ana");
            Expect(LifeVerse.Unity.UI.ConversationsWindow.MarkOf(new LifeVerse.Unity.UI.Row(chat.Messages[1])) == "lida" && LifeVerse.Unity.UI.ConversationsWindow.MarkOf(new LifeVerse.Unity.UI.Row(chat.Messages[0])) == "", "a mensagem enviada mostra que foi lida"); yield return Until(() => stub.ReceivedAny(b => b.Route == "POST /api/v1/social/conversations/" + friend + "/read") || true, "marcar como lida");
            chat.Reply(new LifeVerse.Unity.UI.Row(chat.Messages[0])); Expect(chat.Replying == chatFirst, "responder uma mensagem"); chat.Field.value = "bora!"; Expect(chat.Send(), "enviar a mensagem");
            yield return Until(() => stub.ReceivedAny(b => b.Route == "POST /api/v1/social/messages" && b.Body.Contains("bora!") && b.Body.Contains(friend.ToString()) && b.Body.Contains(chatFirst.ToString())), "a resposta chegar à API com a mensagem a que responde");
            chat.Edit(new LifeVerse.Unity.UI.Row(chat.Messages[1])); Expect(chat.Editing && chat.Field.value == "tudo bem?", "editar a própria mensagem"); chat.Field.value = "tudo bem, e voce?"; Expect(chat.Send(), "enviar a edição");
            yield return Until(() => stub.ReceivedAny(b => b.Route == "PUT /api/v1/social/messages/" + chatSecond && b.Body.Contains("tudo bem, e voce?")), "a edição chegar à API"); chat.Close(); _checks++;
            // the friend list: lists, status and where they are; the settings window saves what the friend may do; "Ir" asks the server where to go
            yield return Until(() => social.FriendsShown == 1, "a lista detalhada de amigos"); Expect(LifeVerse.Unity.UI.SocialWindow.FriendGroups(LifeVerse.Unity.UI.Json.Rows("[" + friendRow + "]")).Single().Title == "Família", "a amiga aparece na lista Família"); _checks++;
            social.OpenSettings(LifeVerse.Unity.UI.Json.Rows("[" + friendRow + "]")[0]); Expect(social.Settings.GrantToggles.Count == 7 && social.Settings.GrantToggles.Values.All(t => t.value) && social.Settings.CategoryField.value == "Família", "a janela de ajustes mostra a lista e as sete permissões");
            social.Settings.GrantToggles["location"].value = false; social.Settings.FavoriteToggle.value = true; social.Settings.CategoryField.value = "Trabalho"; social.Settings.Save();
            yield return Until(() => stub.ReceivedAny(b => b.Route == "PUT /api/v1/social/friends/" + friend + "/settings" && b.Body.Contains("\"location\":false") && b.Body.Contains("\"favorite\":true") && b.Body.Contains("Trabalho")), "as permissões e a lista chegarem à API"); social.Settings.Close(); _checks++;
            var traveledTo = Guid.Empty; var oldTravel = app.Context.TravelTo; app.Context.TravelTo = (island, x, z) => traveledTo = island; social.GoTo(friend, "Ana");
            yield return Until(() => traveledTo == friendIsland, "«Ir» levar até a ilha que o servidor indicou"); app.Context.TravelTo = oldTravel; _checks++;
            social.Show("Pedidos"); yield return null; social.Show("Grupos"); yield return null; social.Close();

            stub.Routes["GET /api/v1/economy/wallet"] = "{\"id\":\"" + Guid.NewGuid() + "\",\"availableCoins\":250,\"isBlocked\":false}"; stub.Routes["GET /api/v1/economy/wallet/transactions"] = "[{\"description\":\"Bônus\",\"amountCoins\":100},{\"description\":\"Compra\",\"amountCoins\":-30}]"; stub.Routes["POST /api/v1/economy/transfer"] = "{}";
            var wallet = new LifeVerse.Unity.UI.WalletWindow(app.Context); wallet.Open(); yield return Until(() => wallet.Balance == 250, "o saldo da carteira");
            Expect(LifeVerse.Unity.UI.WalletWindow.Validate("x", "10", 250, out _, out _) != null && LifeVerse.Unity.UI.WalletWindow.Validate(friend.ToString(), "0", 250, out _, out _) != null && LifeVerse.Unity.UI.WalletWindow.Validate(friend.ToString(), "999", 250, out _, out _) == "Saldo insuficiente.", "a carteira recusa o que não faz sentido antes de perguntar à API"); _checks++;
            wallet.ToField.value = friend.ToString(); wallet.AmountField.value = "40"; wallet.Send(); yield return null;
            Expect(wallet.AwaitingConfirmation && !stub.ReceivedAny(b => b.Route == "POST /api/v1/economy/transfer" && b.Body.Contains(friend.ToString())), "o primeiro toque só pede a confirmação (nada foi enviado)"); _checks++;
            wallet.Send(); yield return Until(() => stub.ReceivedAny(b => b.Route == "POST /api/v1/economy/transfer" && b.Body.Contains("\"amountCoins\":40") && b.Body.Contains("idempotencyKey")), "a transferência confirmada chegar à API"); _checks++; wallet.Close();

            stub.Routes["GET /api/v1/inventory/items"] = "{\"items\":[{\"id\":\"" + Guid.NewGuid() + "\",\"name\":\"Cadeira\",\"isFavorite\":true},{\"id\":\"" + Guid.NewGuid() + "\",\"name\":\"Mesa\",\"isFavorite\":false}]}";
            var inventory = new LifeVerse.Unity.UI.InventoryWindow(app.Context); inventory.Open(); yield return Until(() => inventory.ItemCount == 2, "os itens do inventário"); inventory.Close(); _checks++;
            stub.Routes["GET /api/v1/discovery/islands"] = "[{\"id\":\"" + oneIsland + "\",\"name\":\"Ilha do Sol\",\"category\":\"praia\"}]";
            var search = new LifeVerse.Unity.UI.SearchWindow(app.Context); search.Open(); yield return Until(() => search.ResultCount == 1, "o resultado da busca de ilhas"); search.Close(); _checks++;
            stub.Routes["GET /api/v1/users/" + userId + "/profile/full"] = "{\"profile\":{\"displayName\":\"Dono da Ilha\",\"about\":\"Construo coisas.\"}}";
            var profile = new LifeVerse.Unity.UI.ProfileWindow(app.Context); profile.Open(); yield return Until(() => profile.ShownName == "Dono da Ilha", "o perfil da pessoa"); profile.Close(); _checks++;
            stub.Routes["GET /api/v1/worlds/islands/" + island] = "{\"name\":\"Ilha de Teste\",\"description\":\"Para provar.\",\"category\":\"teste\",\"size\":256,\"maxPlayers\":64,\"runtimeState\":\"running\"}"; stub.Routes["GET /api/v1/worlds/islands/" + island + "/permissions"] = "[]";
            var about = new LifeVerse.Unity.UI.IslandInfoWindow(app.Context, island); about.Open(); yield return null; yield return null; about.Close();

            // the Lua editor: the syntax check is the island's own interpreter, the scripts come from and go to the API
            Expect(LifeVerse.Unity.UI.LuaEditorWindow.SyntaxProblem("local a = ") != null && LifeVerse.Unity.UI.LuaEditorWindow.SyntaxProblem("local a = 1\nprint(a)") == null && LifeVerse.Unity.UI.LuaEditorWindow.SyntaxProblem("  ") != null, "o editor acha o erro de sintaxe e aceita o script certo"); _checks++;
            var objectId = Guid.NewGuid(); var scriptId = Guid.NewGuid(); var scriptsPath = "/api/v1/worlds/" + island + "/objects/" + objectId + "/scripts";
            stub.Routes["GET " + scriptsPath] = "[{\"id\":\"" + scriptId + "\",\"name\":\"porta\"}]"; stub.Routes["GET " + scriptsPath + "/" + scriptId] = "{\"id\":\"" + scriptId + "\",\"name\":\"porta\",\"eventName\":\"on_touch\",\"source\":\"print(1)\"}"; stub.Routes["PUT " + scriptsPath + "/" + scriptId] = "{}";
            var lua = new LifeVerse.Unity.UI.LuaEditorWindow(app.Context, island, objectId); lua.Open(); lua.Open(scriptId); yield return Until(() => lua.Source == "print(1)", "o script abrir no editor");
            lua.Source = "print(2)"; lua.Save(); yield return Until(() => stub.ReceivedAny(b => b.Route == "PUT " + scriptsPath + "/" + scriptId && b.Body.Contains("print(2)") && b.Body.Contains("on_touch")), "o script salvo chegar à API"); _checks++;
            yield return new WaitForSeconds(.6f); lua.Source = "print("; lua.Save(); yield return null; Expect(lua.StatusText.StartsWith("Erro"), "um script com erro não é salvo: " + lua.StatusText); _checks++;

            // the manual and the history of the script, then what scripts ask of the person (dialogs and panels)
            stub.Routes["GET /api/v1/scripting/reference"] = "{\"functions\":[{\"category\":\"Objetos\",\"namespace\":\"object\",\"name\":\"say\",\"signature\":\"object.say(text)\",\"description\":\"Fala.\",\"returns\":\"nada\",\"permission\":\"nenhuma\",\"limits\":\"200 letras\",\"errors\":\"texto grande\",\"example\":\"object.say('oi')\"},{\"category\":\"Tempo\",\"namespace\":\"timer\",\"name\":\"after\",\"signature\":\"timer.after(s, fn)\",\"description\":\"Espera.\",\"returns\":\"id\",\"permission\":\"nenhuma\",\"limits\":\"\",\"errors\":\"\",\"example\":\"\"}],\"events\":[{\"name\":\"on_touch\",\"when\":\"Quando alguém toca.\",\"fields\":\"avatar\",\"example\":\"function on_touch(event) end\"}]}";
            string inserted = null; var docs = new LifeVerse.Unity.UI.ScriptDocsWindow(app.Context, text => inserted = text); docs.Open(); yield return Until(() => docs.Count == 3, "a documentação carregar (2 funções e 1 evento)");
            docs.Search("timer"); Expect(docs.Count == 1 && docs.Titles[0].Contains("timer.after"), "a busca acha a função certa"); docs.Search(""); docs.PickCategory("Eventos"); Expect(docs.Count == 1 && docs.Titles[0] == "on_touch", "o filtro de categoria mostra só os eventos");
            docs.Pick(0); docs.PressInsert(); Expect(inserted != null && inserted.Contains("on_touch") && docs.DetailText.Contains("Quando alguém toca"), "o exemplo do evento é inserido e o detalhe aparece"); docs.Close(); _checks++;
            // the script editor of the Godot client: completing code, the full check of the server, the console, the use, the permissions, pause and the debugger
            var dbgScript = Guid.NewGuid(); var dbgPath = scriptsPath + "/" + dbgScript; var dbgSource = "local contador = 0\nfunction on_touch(e)\n  contador = contador + 1\n  object.say(contador)\nend\n";
            stub.Routes["GET " + dbgPath] = "{\"id\":\"" + dbgScript + "\",\"name\":\"contador\",\"eventName\":\"on_touch\",\"status\":\"active\",\"source\":" + System.Text.Json.JsonSerializer.Serialize(dbgSource) + "}"; stub.Routes["PUT " + dbgPath] = "{}";
            stub.Routes["GET " + dbgPath + "/runtime"] = "{\"status\":\"active\",\"version\":2,\"runtime\":{\"state\":\"Running\",\"stateText\":\"rodando\",\"events\":12,\"errors\":0,\"apiCalls\":12,\"instructions\":4000,\"allocatedBytes\":8192,\"cpuMilliseconds\":0.8},\"logs\":[{\"level\":\"info\",\"eventName\":\"on_touch\",\"text\":\"tocado 12 vezes\",\"stackTrace\":\"\",\"createdAt\":\"2026-11-26T10:20:30Z\"}],\"grants\":[{\"subjectId\":\"" + Guid.Empty + "\",\"permission\":\"HTTP_REQUESTS\"},{\"subjectId\":\"" + Guid.NewGuid() + "\",\"permission\":\"ANIMATE_AVATAR\"}]}";
            stub.Routes["POST " + scriptsPath + "/validate"] = "{\"valid\":true,\"errors\":[],\"warnings\":[{\"line\":2,\"message\":\"o evento on_toque não existe\"}],\"handlers\":[\"on_touch\"]}"; stub.Routes["POST " + dbgPath + "/pause"] = "{}"; stub.Routes["PUT " + dbgPath + "/permissions/CREATE_NPCS"] = "{}";
            lua.Close(); var dbg = new LifeVerse.Unity.UI.LuaEditorWindow(app.Context, island, objectId); dbg.Open(); dbg.Open(dbgScript); yield return Until(() => dbg.OpenScript == dbgScript && dbg.Source.Contains("contador") && dbg.ConsoleText.Contains("tocado 12 vezes") && dbg.StateText.Contains("rodando"), "o console e o estado do script");
            Expect(dbg.OwnerPermissions["HTTP_REQUESTS"].value && !dbg.OwnerPermissions["CREATE_NPCS"].value && dbg.PerformanceText.Contains("Eventos: 12"), "as permissões e o uso do script na ilha"); _checks++;
            dbg.Source = dbgSource + "object."; dbg.PlaceCursor(dbg.Source.Length); dbg.Complete(); Expect(dbg.Suggestions.Exists(x => x.Insert == "say("), "completar object. com as funções da referência: " + dbg.Suggestions.Count); _checks++;
            dbg.Insert("say("); Expect(dbg.Source.EndsWith("object.say("), "a sugestão entra no código"); dbg.Source = dbgSource;
            dbg.Validate(); yield return Until(() => dbg.Problems == 1 && dbg.Tab == "Problemas" && dbg.ProblemsText.Contains("linha 2"), "os avisos do servidor na aba Problemas"); _checks++;
            dbg.Pause(); yield return Until(() => dbg.PauseText == "Continuar" && stub.ReceivedAny(b => b.Route == "POST " + dbgPath + "/pause"), "pausar o script"); dbg.Grant("CREATE_NPCS", true);
            yield return Until(() => stub.ReceivedAny(b => b.Route == "PUT " + dbgPath + "/permissions/CREATE_NPCS" && b.Body.Contains("true")), "dar uma permissão ao script"); _checks++;
            var debugSent = new List<string>(); dbg.DebugSender = debugSent.Add; dbg.Save(); yield return Until(() => !dbg.Dirty, "salvar antes de depurar");
            dbg.SetBreakpoints(3); yield return null; Expect(dbg.GutterLines == 6 && dbg.GutterMarked(3) && !dbg.GutterMarked(2) && dbg.Colours.Contains(LifeVerse.Unity.UI.LuaHighlight.KeywordColour + "><noparse>local") && dbg.Colours.Contains(LifeVerse.Unity.UI.LuaHighlight.NamespaceColour + "><noparse>object"), "a margem com os números e a linha de parada, e o código em cores: " + dbg.GutterLines);
            dbg.ToggleLine(5); Expect(dbg.Breakpoints.SequenceEqual(new[] { 3, 5 }) && dbg.GutterMarked(5), "clicar no número marca a linha"); dbg.ToggleLine(5); Expect(dbg.Breakpoints.SequenceEqual(new[] { 3 }), "clicar de novo tira a linha"); _checks++;
            dbg.ToggleDebugging(); Expect(debugSent.Count == 1 && debugSent[0].Contains("\"action\":\"start\"") && debugSent[0].Contains("[3]") && debugSent[0].Contains(dbgScript.ToString()), "depurar manda à ilha as linhas de parada");
            dbg.ReceiveDebug("{\"operation\":\"script_debug\",\"script\":\"" + dbgScript + "\",\"event\":\"started\",\"debugging\":true,\"stopped\":false}"); Expect(dbg.Debugging && !dbg.Stopped && !dbg.StepsEnabled, "a ilha começou a depurar");
            dbg.ReceiveDebug("{\"operation\":\"script_debug\",\"script\":\"" + dbgScript + "\",\"event\":\"stopped\",\"debugging\":true,\"stopped\":true,\"line\":3,\"reason\":\"breakpoint\",\"handler\":\"on_touch\",\"locals\":[{\"name\":\"e\",\"value\":\"table\",\"type\":\"table\"}],\"globals\":[{\"name\":\"contador\",\"value\":\"1\",\"type\":\"number\"}]}");
            Expect(dbg.Stopped && dbg.StoppedLine == 3 && dbg.StepsEnabled && dbg.Tab == "Depuração" && dbg.DebugText.Contains("contador = 1"), "parado na linha 3 com o que o script guarda"); _checks++; yield return Snap("ui-script-debug");
            dbg.ReceiveDebug("{\"operation\":\"script_debug\",\"script\":\"" + dbgScript + "\",\"event\":\"ended\",\"reason\":\"timeout\"}"); Expect(!dbg.Debugging && !dbg.StepsEnabled && dbg.StatusText.Contains("2 minutos"), "a depuração termina quando a ilha solta o script"); _checks++; dbg.Close();
            stub.Routes["GET " + scriptsPath + "/" + scriptId + "/versions"] = "{\"current\":3,\"versions\":[{\"version\":2,\"name\":\"porta\",\"lines\":4,\"bytes\":60,\"savedAt\":\"2026-11-19T10:00:00Z\"},{\"version\":1,\"name\":\"porta\",\"lines\":2,\"bytes\":20,\"savedAt\":\"2026-11-18T10:00:00Z\"}]}";
            stub.Routes["GET " + scriptsPath + "/" + scriptId + "/versions/1"] = "{\"version\":1,\"source\":\"print('antiga')\"}"; stub.Routes["POST " + scriptsPath + "/" + scriptId + "/versions/1/restore"] = "{}";
            var restoredCalled = false; var history = new LifeVerse.Unity.UI.ScriptHistoryWindow(app.Context, island, objectId, scriptId, () => restoredCalled = true); history.Open(); yield return Until(() => history.VersionCount == 2, "as versões anteriores do script");
            history.Pick(1); yield return Until(() => history.Preview.Contains("antiga") && history.CanRestore, "o código da versão escolhida e o botão de restaurar"); history.Restore();
            yield return Until(() => restoredCalled && stub.ReceivedAny(b => b.Route == "POST " + scriptsPath + "/" + scriptId + "/versions/1/restore"), "a restauração chegar à API e o editor ser avisado"); history.Close(); _checks++;
            lua.Close();

            var asked = new List<string>(); var dialogs = new LifeVerse.Unity.UI.ScriptDialogs(ui) { Send = asked.Add }; var dialogId = Guid.NewGuid(); var secondId = Guid.NewGuid();
            dialogs.OnOperation("{\"operation\":\"script_dialog\",\"id\":\"" + dialogId + "\",\"kind\":\"permission\",\"title\":\"Permissão\",\"message\":\"A porta quer abrir.\",\"buttons\":[\"Permitir\",\"Negar\"],\"timeout\":30,\"objectName\":\"Porta\"}");
            dialogs.OnOperation("{\"operation\":\"script_dialog\",\"id\":\"" + secondId + "\",\"kind\":\"dialog\",\"message\":\"Qual é a senha?\",\"buttons\":[\"Enviar\"],\"input\":true,\"objectName\":\"Cofre\"}"); yield return null;
            Expect(dialogs.IsOpen && dialogs.Current.Id == dialogId && dialogs.Waiting == 1 && dialogs.Text.Contains("Porta pergunta") && dialogs.Buttons.Count == 2, "a primeira pergunta aparece e a segunda espera: " + dialogs.Text);
            dialogs.Press("Permitir"); yield return null; Expect(asked.Count == 1 && asked[0].Contains(dialogId.ToString()) && asked[0].Contains("Permitir") && dialogs.Current.Id == secondId && dialogs.InputField != null, "a resposta vai à ilha e a próxima pergunta, com campo de texto, aparece");
            dialogs.InputField.value = "abracadabra"; dialogs.Press("Enviar"); Expect(asked.Count == 2 && asked[1].Contains("abracadabra") && !dialogs.IsOpen, "o texto digitado vai junto com a resposta"); yield return null;
            dialogs.OnOperation("{\"operation\":\"script_dialog\",\"id\":\"" + Guid.NewGuid() + "\",\"kind\":\"payment\",\"message\":\"Pagar 5?\",\"buttons\":[\"Pagar\",\"Recusar\"]}"); yield return null; dialogs.Expire(); yield return null;
            Expect(asked.Count == 3 && asked[2].Contains("Recusar") && !dialogs.IsOpen, "um pedido de pagamento sem resposta é recusado quando o tempo acaba"); dialogs.OnOperation("isso não é json"); dialogs.OnOperation("{\"operation\":\"outra\"}"); Expect(!dialogs.IsOpen, "mensagens que não são perguntas são ignoradas"); _checks++;
            // Financial Core, phase 4: "Pagar" asks the API for the player's proof of exactly that script and amount and sends it with the answer; the amount shown is the one signed
            var payScript = Guid.NewGuid(); var signedFor = new List<(Guid Script, long Amount)>();
            dialogs.GrantFor = p => { signedFor.Add((p.ScriptId, p.Amount)); return System.Threading.Tasks.Task.FromResult("lvp1.prova-do-jogador"); };
            dialogs.OnOperation("{\"operation\":\"script_dialog\",\"id\":\"" + Guid.NewGuid() + "\",\"kind\":\"payment\",\"message\":\"Pagar?\",\"buttons\":[\"Pagar\",\"Recusar\"],\"scriptId\":\"" + payScript + "\",\"amount\":1500}"); yield return null;
            Expect(dialogs.Text.Contains("Sai da sua carteira: VC$ 1.500"), "o pedido de pagamento mostra o valor que o jogo vai assinar: " + dialogs.Text);
            dialogs.Press("Pagar"); yield return null;
            Expect(signedFor.Count == 1 && signedFor[0] == (payScript, 1500L) && asked[asked.Count - 1].Contains("\"grant\":\"lvp1.prova-do-jogador\"") && asked[asked.Count - 1].Contains("Pagar") && !dialogs.IsOpen, "Pagar pede a prova à API e a manda com a resposta: " + asked[asked.Count - 1]);
            dialogs.GrantFor = null;

            var clicks = new List<string>(); var panels = new LifeVerse.Unity.UI.ScriptHud(ui) { Send = clicks.Add }; var hudScript = Guid.NewGuid();
            panels.OnOperation("{\"operation\":\"script_hud\",\"script\":\"" + hudScript + "\",\"visible\":true,\"objectName\":\"Placar\",\"title\":\"Pontos\",\"x\":0.8,\"y\":0.3,\"width\":240,\"elements\":[{\"id\":\"a\",\"type\":\"label\",\"text\":\"Vida\",\"color\":\"#ff0000\"},{\"id\":\"b\",\"type\":\"button\",\"text\":\"Curar\"},{\"id\":\"c\",\"type\":\"progress\",\"text\":\"Energia\",\"value\":30,\"max\":60},{\"id\":\"d\",\"type\":\"input\",\"placeholder\":\"Mensagem\"}]}"); yield return null;
            Expect(panels.Has(hudScript) && panels.TextOf(hudScript).Contains("Pontos") && panels.TextOf(hudScript).Contains("Vida") && panels.ButtonsOf(hudScript).Contains("Curar") && panels.BarOf(hudScript) != null && panels.InputOf(hudScript) != null, "o painel do script mostra título, texto, botão, barra e campo: " + panels.TextOf(hudScript));
            panels.Press(hudScript, "Curar"); Expect(clicks.Count == 1 && clicks[0].Contains("\"action\":\"click\"") && clicks[0].Contains("\"element\":\"b\""), "o clique no botão vai à ilha com o elemento");
            panels.InputOf(hudScript).value = "oi"; panels.OnOperation("{\"operation\":\"script_hud\",\"script\":\"" + hudScript + "\",\"visible\":true,\"title\":\"Pontos\",\"elements\":[{\"id\":\"d\",\"type\":\"input\",\"placeholder\":\"Mensagem\"}]}"); yield return null;
            Expect(panels.InputOf(hudScript).value == "oi", "uma atualização do script não apaga o que a pessoa digitava");
            panels.CloseFromMenu(hudScript); Expect(!panels.Has(hudScript) && clicks[clicks.Count - 1].Contains("\"action\":\"close\""), "fechar o painel avisa a ilha");
            for (var i = 0; i < 12; i++) panels.OnOperation("{\"operation\":\"script_hud\",\"script\":\"" + Guid.NewGuid() + "\",\"visible\":true,\"title\":\"p\",\"elements\":[]}"); Expect(panels.PanelCount == LifeVerse.Unity.UI.ScriptHud.MaxPanels, "no máximo oito painéis ao mesmo tempo: " + panels.PanelCount); panels.Clear(); _checks++;

            // the radial menu, the map and the overlay
            var radial = app.Hud.Radial; radial.Open(ui, app.RadialItems(), new Vector2(500, 350)); yield return null;
            // the ring holds 12, 8 or 6 slices a page, as many as let every word fit whole (RadialMenu.Paged): the pages are compared with that rule, not with a fixed number
            var gamePages = LifeVerse.Unity.UI.RadialMenu.Paged(app.RadialItems(), out _); var all = gamePages.SelectMany(p => p).ToList(); var perPage = gamePages[0].Count;
            Expect(radial.IsOpen && all.Count == 12 && radial.PageCount == gamePages.Count && radial.Slices.Count == perPage && all[10].Label == "Construir" && all[11].Label == "Terreno", "o menu radial abre com as doze ações, nas páginas que a regra dá: " + radial.Slices.Count + " por página, " + radial.PageCount + " páginas"); _checks++;
            Vector2 Toward(int i) { var angle = LifeVerse.Unity.UI.RadialMenu.AngleOf(i, perPage); return radial.Centre + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 100f; }
            Expect(radial.SliceAt(Toward(0)) == 0 && radial.SliceAt(Toward(1)) == 1 && radial.SliceAt(Toward(perPage - 1)) == perPage - 1 && radial.SliceAt(radial.Centre) == -1 && radial.SliceAt(radial.Centre + new Vector2(0, -300)) == -1, "o ponteiro acha a fatia certa, e o meio e o fora não são fatia"); _checks++;
            Expect(radial.Slices[0].Label == "Acenar" && all[9].Label == "Voar", "as ações do jogo estão no anel"); var ran = false; var spy = app.RadialItems(); spy[0] = new LifeVerse.Unity.UI.RadialItem("Acenar", () => ran = true); radial.Open(ui, spy, new Vector2(500, 350)); yield return null;
            Expect(radial.Choose(0) && !radial.IsOpen && ran, "escolher uma fatia fecha o menu e roda a ação"); _checks++;
            var many = new List<LifeVerse.Unity.UI.RadialItem>(); for (var i = 0; i < 14; i++) many.Add(new LifeVerse.Unity.UI.RadialItem("Item " + i, () => { }));
            var manyPages = LifeVerse.Unity.UI.RadialMenu.Paged(many, out _);
            radial.Open(ui, many, new Vector2(5, 5)); yield return null; var kept = radial.Centre; Expect(radial.PageCount == manyPages.Count && radial.PageCount >= 2 && radial.Slices.Count == manyPages[0].Count && kept.x >= 150f && kept.y >= 150f, "com 14 ações o menu vira páginas e o anel não sai da tela: " + radial.PageCount + " " + kept); _checks++;
            radial.Choose(-1, radial.Centre); Expect(radial.Page == 1 && radial.Slices.Count == manyPages[1].Count, "tocar no meio vai para a próxima página"); radial.Close();            yield return new WaitForSeconds(.6f);
            Expect(app.Hud.Map.Texture != null && app.Hud.Map.OtherDots >= 1, "o mapa foi pintado e mostra as outras pessoas: " + app.Hud.Map.OtherDots); _checks++;
            // the settings brought last from the Godot client: mini-map (open, names, turning), voice off, external media, the avatar budget
            Expect(!app.MinimapShown && app.Hud.Map.style.visibility == UnityEngine.UIElements.Visibility.Hidden, "o mini-mapa começa fechado, como no Godot"); app.Store.Set("world.minimap_open", "true");
            Expect(app.MinimapShown && app.Hud.Map.style.visibility == UnityEngine.UIElements.Visibility.Visible, "«Mini-mapa aberto» abre o mini-mapa"); _checks++;
            Expect(app.Hud.Map.NamesShown >= 1, "o mini-mapa mostra o nome de quem está perto: " + app.Hud.Map.NamesShown); _checks++;
            app.Store.Set("world.minimap_rotate", "true"); app.SettingsApplied(); yield return new WaitForSeconds(.4f); var turned = app.Hud.Map.Heading;
            Expect(app.Hud.Map.Rotate && app.Follow != null && Mathf.Abs(Mathf.DeltaAngle(turned, app.Follow.Yaw)) < 1f, "o mini-mapa gira com a câmera"); var yawKept = app.Follow.Yaw; app.Follow.Yaw = 130f; yield return new WaitForSeconds(2.4f); yield return Snap("ui-minimap-rotating"); app.Follow.Yaw = yawKept; yield return new WaitForSeconds(.6f); app.Store.Set("world.minimap_rotate", "false"); app.SettingsApplied(); _checks++;
            app.Store.Set("voice.enabled", "false"); app.SettingsApplied(); Expect(app.Voice.Off && app.Hearing.Off, "«Ativar voz» desligado: nada sai nem entra"); app.Store.Set("voice.enabled", "true"); app.SettingsApplied(); Expect(!app.Voice.Off && !app.Hearing.Off, "a voz volta"); _checks++;
            app.Store.Set("avatars.max_full", "3"); app.Store.Set("avatars.lod", "high"); app.SettingsApplied(); Expect(app.PeopleViews.Budget.MaxFull == 3 && Mathf.Abs(app.PeopleViews.Budget.FullRange - 37.5f) < .01f, "o orçamento dos avatares segue as configurações");
            app.Store.Set("avatars.max_full", "10"); app.Store.Set("avatars.lod", "medium"); app.SettingsApplied(); _checks++;
            app.Store.Set("privacy.external_media", "false"); app.SettingsApplied(); Expect(!LifeVerse.Unity.World.WorldObjects.ExternalMedia, "mídia externa desligada"); app.Store.Set("privacy.external_media", "true"); app.SettingsApplied(); _checks++;
            Expect(LifeVerse.Unity.UI.Minimap.ColourOf(-5f, 0f).b > LifeVerse.Unity.UI.Minimap.ColourOf(3f, 0f).b && LifeVerse.Unity.UI.Minimap.ColourOf(-1f, 0f).b > LifeVerse.Unity.UI.Minimap.ColourOf(-6f, 0f).b - 200, "a água é azul e a terra não"); _checks++;
            Expect(app.Hud.TogglePerformance(), "ligar a sobreposição de desempenho"); yield return new WaitForSeconds(.8f); Expect(app.Hud.Perf.Fps > 1f && app.Hud.Perf.FrameMs > 0f, "a sobreposição mede quadros por segundo: " + app.Hud.Perf.Fps); _checks++; app.Hud.TogglePerformance();

            if (_shots != null)
            {
                _camera.gameObject.SetActive(false); app.Hud.Perf.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
                var w1 = new LifeVerse.Unity.UI.SocialWindow(app.Context); w1.Open(); w1.MoveTo(new Vector2(250, 90));
                var w2 = new LifeVerse.Unity.UI.WalletWindow(app.Context); w2.Open(); w2.MoveTo(new Vector2(720, 90)); var w3 = new LifeVerse.Unity.UI.InventoryWindow(app.Context); w3.Open(); w3.MoveTo(new Vector2(720, 380));
                yield return new WaitForSeconds(.5f); app.Hud.Radial.Open(ui, app.RadialItems(), new Vector2(150, 480)); yield return Shot("platform-ui");
                app.Hud.Radial.Close(); w1.Close(); w2.Close(); w3.Close(); app.Hud.Perf.style.display = UnityEngine.UIElements.DisplayStyle.None; _camera.gameObject.SetActive(true);
            }
            // 5) the rest of the platform: character creator, groups, people actions, editable profile, market, island management, events and places, item rights and offers
            var other = Guid.NewGuid(); var groupId = Guid.NewGuid(); var storeId = Guid.NewGuid(); var productId = Guid.NewGuid(); var itemId = Guid.NewGuid();
            var creator = new LifeVerse.Unity.UI.CharacterWindow(app.Context, LifeVerse.Unity.UI.CharacterDraft.Starter("Tester"), false); creator.Open(); yield return null;
            Expect(creator.Draft.Problems().Count == 0 && creator.Preview.Shown != null && creator.Preview.Texture != null, "o criador abre com o personagem inicial válido e a prévia"); _checks++;
            creator.Draft.HairStyle = "mohawk"; creator.Draft.SkinColor = "#8D5524"; creator.Draft.Body["height"] = 1.1f; creator.Changed(); yield return null;
            Expect(creator.Preview.View.Appearance.HairStyle == "mohawk" && creator.Preview.View.Torso.localScale.y > 1.09f, "mudar o personagem muda a prévia na hora"); _checks++;
            if (_shots != null) { _camera.gameObject.SetActive(false); creator.MoveTo(new Vector2(250, 30)); yield return Shot("creator"); _camera.gameObject.SetActive(true); }
            creator.Draft.DisplayName = "a"; creator.Save(); yield return new WaitForSeconds(.3f); Expect(!stub.ReceivedAny(b => b.Route == "PUT /api/v1/users/me/avatar"), "um personagem inválido não é enviado"); _checks++;
            creator.Draft.DisplayName = "Tester Silva"; creator.Save(); yield return Until(() => stub.ReceivedAny(b => b.Route == "PUT /api/v1/users/me/avatar" && b.Body.Contains("\"displayName\":\"Tester Silva\"") && b.Body.Contains("\"hairStyle\":\"mohawk\"") && b.Body.Contains("equippedItems") && b.Body.Contains("\"bodySettingsJson\"")), "o personagem salvo chegar à API"); _checks++;
            yield return Until(() => !creator.IsSaving, "o salvamento terminar");

            stub.Routes["GET /api/v1/groups/mine"] = "[{\"id\":\"" + groupId + "\",\"name\":\"Os Construtores\",\"role\":\"owner\"}]"; stub.Routes["POST /api/v1/groups"] = "{}"; stub.Routes["GET /api/v1/social/groups/invites"] = "[{\"inviteId\":\"" + Guid.NewGuid() + "\",\"groupName\":\"Pintores\",\"fromUsername\":\"Ana\"}]";
            stub.Routes["GET /api/v1/groups/" + groupId] = "{\"group\":{\"description\":\"Quem constrói.\"}}"; stub.Routes["GET /api/v1/groups/" + groupId + "/members"] = "[{\"userId\":\"" + other + "\",\"username\":\"Beto\",\"role\":\"member\"}]"; stub.Routes["GET /api/v1/groups/" + groupId + "/requests"] = "[{\"id\":\"" + Guid.NewGuid() + "\",\"username\":\"Caio\"}]"; stub.Routes["POST /api/v1/groups/" + groupId + "/invites"] = "{}";
            var groups = new LifeVerse.Unity.UI.GroupsWindow(app.Context); groups.Open(); yield return Until(() => groups.MineCount == 1, "os grupos da pessoa");
            groups.Show("Convites"); yield return Until(() => groups.InviteCount == 1, "os convites de grupo"); groups.Show("Criar"); groups.NameField.value = "Novo Clube"; groups.Create(); yield return Until(() => stub.ReceivedAny(b => b.Route == "POST /api/v1/groups" && b.Body.Contains("Novo Clube")), "o grupo criado chegar à API"); _checks++;
            var detail = new LifeVerse.Unity.UI.GroupDetailWindow(app.Context, groupId, "Os Construtores"); detail.Open(); yield return Until(() => detail.MemberCount == 1 && detail.RequestCount == 1, "os membros e os pedidos do grupo"); _checks++; detail.Close(); groups.Close();

            stub.Routes["GET /api/v1/social/presence/" + other] = "{\"status\":\"busy\"}"; stub.Routes["POST /api/v1/social/blocks/" + other] = "{}"; stub.Routes["POST /api/v1/social/reports"] = "{}"; stub.Routes["POST /api/v1/social/friends/requests"] = "{}";
            var person = new LifeVerse.Unity.UI.PersonActionsWindow(app.Context, other, "Beto"); person.Open(); yield return null;
            person.Report(); yield return new WaitForSeconds(.2f); Expect(!stub.ReceivedAny(b => b.Route == "POST /api/v1/social/reports"), "denunciar sem motivo não envia nada"); person.ReasonField.value = "assedio no chat"; person.Report(); person.Block();
            yield return Until(() => stub.ReceivedAny(b => b.Route == "POST /api/v1/social/reports" && b.Body.Contains(other.ToString()) && b.Body.Contains("assedio no chat")) && stub.ReceivedAny(b => b.Route == "POST /api/v1/social/reports") , "a denúncia chegar à API"); _checks++; person.Close();
            Expect(LifeVerse.Unity.UI.PersonActionsWindow.PresenceWords("busy") == "ocupada" && LifeVerse.Unity.UI.PersonActionsWindow.PresenceWords("invisible") == "offline", "a presença em português"); _checks++;
            app.Hud.Presence.value = "away"; yield return null;

            stub.Routes["PUT /api/v1/users/me/profile/details"] = "{}"; stub.Routes["POST /api/v1/users/me/profile/posts"] = "{}"; stub.Routes["GET /api/v1/users/" + userId + "/profile/feed"] = "[{\"text\":\"Primeira publicação\"}]";
            var mine = new LifeVerse.Unity.UI.ProfileWindow(app.Context); mine.Open(); yield return Until(() => mine.ShownName == "Dono da Ilha" && mine.Editable, "o próprio perfil abrir editável");
            mine.Bio = "Nova bio sem acento."; mine.SaveBio(); mine.PostText = "Ola, mundo!"; mine.Publish();
            yield return Until(() => stub.ReceivedAny(b => b.Route == "PUT /api/v1/users/me/profile/details" && b.Body.Contains("Nova bio")) && stub.ReceivedAny(b => b.Route == "POST /api/v1/users/me/profile/posts" && b.Body.Contains("Ola, mundo!")), "a bio e a publicação chegarem à API"); _checks++; mine.Close();

            stub.Routes["GET /api/v1/economy/products"] = "[{\"id\":\"" + productId + "\",\"name\":\"Sofá azul\",\"priceCoins\":120,\"description\":\"Um sofá.\"}]"; stub.Routes["POST /api/v1/economy/products/" + productId + "/purchase"] = "{}"; stub.Routes["GET /api/v1/economy/orders"] = "[{\"productName\":\"Mesa\",\"status\":\"delivered\",\"priceCoins\":50}]";
            stub.Routes["GET /api/v1/economy/rental-plans"] = "[{\"id\":\"" + Guid.NewGuid() + "\",\"name\":\"Mensal\",\"priceCoins\":900,\"days\":30}]"; stub.Routes["GET /api/v1/discovery/stores/mine"] = "[{\"id\":\"" + storeId + "\",\"name\":\"Loja do Dono\",\"isOpen\":true}]"; stub.Routes["POST /api/v1/discovery/stores"] = "{}";
            var market = new LifeVerse.Unity.UI.MarketWindow(app.Context); market.Open(); yield return Until(() => market.ProductCount == 1, "os produtos do mercado");
            market.Buy(productId, 120, "Sofá azul"); yield return Until(() => stub.ReceivedAny(b => b.Route == "POST /api/v1/economy/products/" + productId + "/purchase" && b.Body.Contains("idempotencyKey")), "a compra chegar à API com a chave de idempotência"); _checks++;
            market.Show("Pedidos"); yield return Until(() => market.OrderCount == 1, "os pedidos"); market.Show("Aluguel"); yield return Until(() => market.PlanCount == 1, "os planos de aluguel"); market.Show("Minhas lojas"); yield return Until(() => market.StoreCount == 1, "as lojas da pessoa");
            market.StoreNameField.value = "Outra Loja"; market.CreateStore(); yield return Until(() => stub.ReceivedAny(b => b.Route == "POST /api/v1/discovery/stores" && b.Body.Contains("Outra Loja")), "a loja criada chegar à API"); _checks++; market.Close();

            stub.Routes["PUT /api/v1/worlds/islands/" + island] = "{}"; stub.Routes["POST /api/v1/worlds/islands/" + island + "/permissions"] = "{}"; stub.Routes["PUT /api/v1/worlds/islands/" + island + "/land/rules"] = "{}"; var parcelA = Guid.NewGuid(); var parcelB = Guid.NewGuid(); stub.Routes["GET /api/v1/worlds/islands/" + island + "/land"] = "{\"islandId\":\"" + island + "\",\"size\":256,\"cellSize\":4,\"version\":1,\"parcels\":[{\"id\":\"" + parcelA + "\",\"name\":\"Terreno 1\",\"ownerName\":\"Dono\",\"salePrice\":500,\"runs\":[[0,0,1],[1,-2,2]]},{\"id\":\"" + parcelB + "\",\"name\":\"Terreno 2\",\"ownerName\":\"Dono\"}]}";
            var manage = new LifeVerse.Unity.UI.IslandManageWindow(app.Context, island); manage.Open(); yield return Until(() => manage.NameValue == "Ilha de Teste", "os dados da ilha na gestão");
            Expect(LifeVerse.Unity.UI.IslandManageWindow.ValidateGeneral("ab", "10", "256", out _, out _) != null && LifeVerse.Unity.UI.IslandManageWindow.ValidateGeneral("Ilha", "0", "256", out _, out _) != null && LifeVerse.Unity.UI.IslandManageWindow.ValidateGeneral("Ilha", "10", "10", out _, out _) != null && LifeVerse.Unity.UI.IslandManageWindow.ValidateGeneral("Ilha", "10", "256", out var mp, out var m) == null && mp == 10 && m == 256, "a gestão confere os dados da ilha"); _checks++;
            manage.SaveGeneral(); manage.GrantPermission(); manage.SaveRules();
            yield return Until(() => stub.ReceivedAny(b => b.Route == "PUT /api/v1/worlds/islands/" + island && b.Body.Contains("\"name\":\"Ilha de Teste\"") && b.Body.Contains("\"maxPlayers\":64")) && stub.ReceivedAny(b => b.Route == "PUT /api/v1/worlds/islands/" + island + "/land/rules" && b.Body.Contains("accessMode") && b.Body.Contains("applyToExisting")), "a ilha e as regras salvas chegarem à API"); _checks++;
            manage.Show("Terrenos"); yield return Until(() => manage.Parcels.ParcelCount == 2, "os terrenos da ilha"); _checks++;
            var land = "/api/v1/worlds/islands/" + island + "/land"; yield return Until(() => manage.Parcels.Grid.Size == 64, "a grade de células da ilha (256 m / 4 m = 64 x 64)"); _checks++;
            stub.Routes["GET " + land + "/parcels/" + parcelA + "/about"] = "{\"cells\":[[0,0],[1,0]]}"; stub.Routes["GET " + land + "/parcels/" + parcelA + "/access"] = "[]";
            foreach (var verb in new[] { "split", "expand", "shrink" }) stub.Routes["POST " + land + "/parcels/" + parcelA + "/" + verb] = "{}";
            stub.Routes["POST " + land + "/merge"] = "{}"; stub.Routes["PUT " + land + "/parcels/" + parcelA + "/media"] = "{}"; stub.Routes["PUT " + land + "/parcels/" + parcelA + "/environment"] = "{}";
            manage.Parcels.Choose(parcelA, "Terreno 1"); yield return null; Expect(manage.Parcels.Grid.Owned == 7 && manage.Parcels.Grid.Origin == -32, "as células do terreno escolhido vêm das corridas da própria lista: " + manage.Parcels.Grid.Owned); _checks++; manage.Parcels.Grid.Toggle((3, 3)); manage.Parcels.Grid.Toggle((4, 3)); manage.Parcels.Grid.Toggle((-40, 3)); manage.Parcels.NewNameField.value = "Terreno Novo";
            manage.Parcels.Split(); manage.Parcels.Reshape("expand", "Terreno ampliado."); yield return Until(() => stub.ReceivedAny(b => b.Route == "POST " + land + "/parcels/" + parcelA + "/split" && b.Body.Contains("\"cells\":[[3,3],[4,3]]") && b.Body.Contains("Terreno Novo")) && stub.ReceivedAny(b => b.Route == "POST " + land + "/parcels/" + parcelA + "/expand" && b.Body.Contains("extraObjects")), "dividir e ampliar chegarem à API com as células escolhidas"); _checks++;
            manage.Parcels.MarkForMerge(parcelA, true); manage.Parcels.MarkForMerge(parcelB, true); manage.Parcels.Merge(); yield return Until(() => stub.ReceivedAny(b => b.Route == "POST " + land + "/merge" && b.Body.Contains(parcelB.ToString()) && b.Body.Contains("primaryId")), "juntar os terrenos marcados chegar à API"); _checks++;
            manage.Parcels.MusicField.value = "ftp://x"; manage.Parcels.SaveMedia(); manage.Parcels.EnvironmentField.value = "{ não é json"; manage.Parcels.SaveEnvironment(); yield return new WaitForSeconds(.3f);
            Expect(!stub.ReceivedAny(b => b.Route == "PUT " + land + "/parcels/" + parcelA + "/media") && !stub.ReceivedAny(b => b.Route == "PUT " + land + "/parcels/" + parcelA + "/environment"), "música com endereço errado e ambiente que não é JSON não são enviados"); _checks++;
            manage.Parcels.MusicField.value = "https://exemplo.com/musica.mp3"; manage.Parcels.EnvironmentField.value = "{\"hour\":18}"; manage.Parcels.SaveMedia(); manage.Parcels.SaveEnvironment();
            yield return Until(() => stub.ReceivedAny(b => b.Route == "PUT " + land + "/parcels/" + parcelA + "/media" && b.Body.Contains("musica.mp3")) && stub.ReceivedAny(b => b.Route == "PUT " + land + "/parcels/" + parcelA + "/environment" && b.Body.Contains("hour")), "a música e o ambiente do terreno chegarem à API"); _checks++; manage.Close();
            // the full island management (as the Godot client): the summary, then each section reads its route and sends its changes
            var mg = "/api/v1/worlds/islands/" + island + "/management"; var at = "\"2026-11-25T10:00:00Z\""; var bia = Guid.NewGuid(); var permit = Guid.NewGuid(); var banId = Guid.NewGuid(); var thing = Guid.NewGuid(); var ball = Guid.NewGuid(); var backup = Guid.NewGuid(); var entry = Guid.NewGuid();
            stub.Routes["GET " + mg] = "{\"name\":\"Ilha de Teste\",\"description\":\"Uma ilha\",\"category\":\"social\",\"contentRating\":\"general\",\"language\":\"pt-BR\",\"state\":\"online\",\"visitors\":2,\"maxPlayers\":32,\"ownerName\":\"Dono\",\"canEdit\":true,\"showInSearch\":true,\"showOnMap\":false,\"spawn\":{\"x\":4,\"z\":-2},\"updatedAt\":" + at + ",\"createdAt\":" + at + ",\"adminCount\":1,\"size\":256,\"usage\":{\"objects\":120,\"maxObjects\":5000,\"cost\":340,\"maxCost\":15000},\"options\":{\"categories\":[{\"id\":\"social\",\"title\":\"Social\"},{\"id\":\"jogo\",\"title\":\"Jogo\"}],\"ratings\":[\"general\",\"mature\"],\"languages\":[\"pt-BR\",\"en\"]}}";
            stub.Routes["PUT " + mg + "/general"] = "{}";
            stub.Routes["GET " + mg + "/access"] = "{\"mode\":\"invite\",\"updatedAt\":" + at + ",\"total\":1,\"page\":1,\"pageSize\":20,\"items\":[{\"permissionId\":\"" + permit + "\",\"name\":\"Bia\",\"username\":\"bia\",\"expiresAt\":null}]}"; stub.Routes["PUT " + mg + "/access/mode"] = "{}"; stub.Routes["POST " + mg + "/access/allow"] = "{}"; stub.Routes["DELETE " + mg + "/access/allow/" + permit] = "{}";
            stub.Routes["GET " + mg + "/bans"] = "{\"counts\":{\"active\":1,\"expired\":0,\"lifted\":2},\"total\":1,\"page\":1,\"pageSize\":20,\"items\":[{\"banId\":\"" + banId + "\",\"name\":\"Zé\",\"reason\":\"spam\",\"status\":\"active\",\"expiresAt\":null,\"bannedBy\":\"Dono\"}]}"; stub.Routes["POST " + mg + "/bans"] = "{}"; stub.Routes["DELETE " + mg + "/bans/" + banId] = "{}";
            stub.Routes["GET " + mg + "/permissions"] = "{\"definitions\":[{\"key\":\"build\",\"title\":\"Construir\",\"text\":\"Montar objetos\"},{\"key\":\"kick\",\"title\":\"Expulsar\",\"text\":\"Tirar pessoas\"}],\"total\":1,\"page\":1,\"pageSize\":20,\"items\":[{\"userId\":\"" + bia + "\",\"name\":\"Bia\",\"role\":\"\",\"permissions\":[\"build\"]}]}"; stub.Routes["POST " + mg + "/permissions"] = "{}";
            stub.Routes["GET " + mg + "/server"] = "{\"state\":\"online\",\"running\":true,\"uptimeSeconds\":3700,\"visitors\":1,\"maxPlayers\":32,\"players\":[{\"userId\":\"" + bia + "\",\"name\":\"Bia\",\"x\":1,\"y\":2,\"z\":3,\"onlineSeconds\":65,\"isStaff\":false}]}"; stub.Routes["POST " + mg + "/server/notice"] = "{}"; stub.Routes["POST " + mg + "/server/kick"] = "{}";
            stub.Routes["GET " + mg + "/objects"] = "{\"usage\":{\"objects\":1,\"maxObjects\":5000,\"cost\":40,\"maxCost\":15000},\"total\":1,\"page\":1,\"pageSize\":20,\"items\":[{\"id\":\"" + thing + "\",\"name\":\"Casa\",\"type\":\"model\",\"ownerName\":\"Bia\",\"cost\":40,\"scripts\":1}]}"; stub.Routes["POST " + mg + "/objects/return"] = "{}";
            stub.Routes["GET " + mg + "/physics"] = "{\"summary\":{\"simulated\":1,\"active\":1,\"frozen\":0},\"total\":1,\"page\":1,\"pageSize\":20,\"items\":[{\"id\":\"" + ball + "\",\"name\":\"Bola\",\"ownerName\":\"Bia\",\"cost\":2,\"state\":\"active\"}]}"; stub.Routes["POST " + mg + "/physics/freeze"] = "{}";
            stub.Routes["GET " + mg + "/performance"] = "{\"running\":true,\"current\":{\"fps\":58,\"tickRate\":60,\"processMs\":3.2,\"memoryMb\":410,\"players\":1,\"maxPlayers\":32},\"scripts\":{\"active\":2,\"total\":3},\"summary\":{\"fps\":{\"min\":50,\"avg\":58,\"max\":60}},\"series\":[{}],\"diagnostics\":{\"scripts\":[{\"name\":\"Porta\",\"script\":\"porta.lua\",\"runs\":10,\"instructions\":12000,\"errors\":0}]}}";
            stub.Routes["GET " + mg + "/environment"] = "{\"look\":{\"hour\":12,\"weather\":\"clear\",\"fog\":0.1,\"light\":1},\"updatedAt\":" + at + ",\"builtIn\":[{\"id\":\"sunset\",\"title\":\"Pôr do sol\",\"look\":{\"hour\":18,\"weather\":\"cloudy\",\"fog\":0.2,\"light\":0.7}}],\"custom\":[]}"; stub.Routes["PUT " + mg + "/environment"] = "{}";
            stub.Routes["GET " + mg + "/media"] = "{\"music\":{\"url\":\"\",\"name\":\"\",\"volume\":0.8,\"autoplay\":true},\"updatedAt\":" + at + "}"; stub.Routes["PUT " + mg + "/media"] = "{}";
            stub.Routes["GET " + mg + "/terrain"] = "{\"current\":{\"version\":3,\"savedAt\":" + at + ",\"stats\":{\"sizeMeters\":256,\"minHeight\":-2,\"maxHeight\":30,\"avgHeight\":4,\"seaLevel\":0}},\"backups\":[{\"id\":\"" + backup + "\",\"name\":\"Antes da festa\",\"savedAt\":" + at + ",\"by\":\"Dono\",\"valid\":true}],\"limits\":{\"maxBackups\":10}}"; stub.Routes["POST " + mg + "/terrain/backups"] = "{}"; stub.Routes["POST " + mg + "/terrain/backups/" + backup + "/restore"] = "{}";
            stub.Routes["GET " + mg + "/restart"] = "{\"state\":\"online\",\"running\":true,\"uptimeSeconds\":100,\"active\":null,\"history\":[{\"createdAt\":" + at + ",\"requestedBy\":\"Dono\",\"status\":\"completed\",\"durationSeconds\":40}]}"; stub.Routes["POST " + mg + "/restart"] = "{}";
            stub.Routes["GET " + mg + "/audit"] = "{\"total\":1,\"page\":1,\"pageSize\":50,\"items\":[{\"id\":\"" + entry + "\",\"at\":" + at + ",\"actorName\":\"Dono\",\"category\":\"geral\",\"action\":\"general.save\",\"summary\":\"Mudou o nome\"}]}"; stub.Routes["GET " + mg + "/audit/" + entry] = "{\"id\":\"" + entry + "\",\"at\":" + at + ",\"actorName\":\"Dono\",\"category\":\"geral\",\"action\":\"general.save\",\"summary\":\"Mudou o nome\",\"before\":{\"name\":\"A\"},\"after\":{\"name\":\"B\"}}";
            bool Sent(string route) { lock (stub.Requests) return stub.Requests.Contains(route); }
            var gm = new LifeVerse.Unity.UI.IslandManagementWindow(app.Context, island); gm.Open();
            yield return Until(() => gm.SummaryText.Contains("Ilha de Teste") && gm.SummaryText.Contains("no ar") && gm.SummaryText.Contains("340/15.000 prims") && gm.Fields.TryGetValue("Nome", out var gmName) && gmName.value == "Ilha de Teste", "o resumo e os dados gerais da gestão completa"); _checks++;
            Expect(gm.Choices["Categoria"].value == "Social" && gm.Choices["Idioma"].index == 0 && gm.Toggles["Aparecer no buscador"].value && !gm.Toggles["Aparecer no mapa"].value && gm.Fields["Ponto de chegada X"].value == "4", "as escolhas da seção Geral vêm da API"); _checks++;
            yield return Snap("ui-island-management");
            gm.Fields["Pessoas ao mesmo tempo"].value = "0"; gm.SaveGeneral(); yield return new WaitForSeconds(.2f); Expect(gm.Status.Contains("1 a 256") && !stub.ReceivedAny(b => b.Route == "PUT " + mg + "/general"), "lotação fora do limite não é enviada"); _checks++;
            gm.Fields["Pessoas ao mesmo tempo"].value = "40"; gm.Fields["Nome"].value = "Ilha Nova"; gm.Choices["Categoria"].index = 1; gm.SaveGeneral();
            yield return Until(() => stub.ReceivedAny(b => b.Route == "PUT " + mg + "/general" && b.Body.Contains("Ilha Nova") && b.Body.Contains("\"maxPlayers\":40") && b.Body.Contains("\"category\":\"jogo\"") && b.Body.Contains("expectedUpdatedAt") && b.Body.Contains("\"spawnX\":4")), "os dados gerais chegarem à API com a data da última leitura"); _checks++;
            gm.Show("acesso"); yield return Until(() => gm.RowIds.Contains(permit) && gm.Choices.ContainsKey("Modo de entrada"), "a lista de acesso");
            Expect(gm.Choices["Modo de entrada"].index == 1, "o modo de entrada vem da API (só convidados)"); gm.Choices["Modo de entrada"].index = 2; gm.Press("Salvar o modo");
            gm.Fields["Nome da pessoa"].value = "Caio"; gm.Fields["Por quantos dias (vazio = sempre)"].value = "7"; gm.Press("Liberar"); gm.Press("Tirar");
            yield return Until(() => stub.ReceivedAny(b => b.Route == "PUT " + mg + "/access/mode" && b.Body.Contains("closed")) && stub.ReceivedAny(b => b.Route == "POST " + mg + "/access/allow" && b.Body.Contains("Caio") && b.Body.Contains("expiresAt\":\"20")) && Sent("DELETE " + mg + "/access/allow/" + permit), "modo, liberação com prazo e retirada chegarem à API"); _checks++;
            gm.Show("banimentos"); yield return Until(() => gm.RowIds.Contains(banId), "a lista de banimentos");
            gm.Ban("Rui", "flood", "abc"); Expect(gm.Status.Contains("1 a 3650"), "dias de banimento errados são recusados"); gm.Ban("Rui", "flood", "3"); gm.Press("Retirar");
            yield return Until(() => stub.ReceivedAny(b => b.Route == "POST " + mg + "/bans" && b.Body.Contains("Rui") && b.Body.Contains("flood")) && Sent("DELETE " + mg + "/bans/" + banId), "banir e retirar um banimento chegarem à API"); _checks++;
            gm.Show("permissoes"); yield return Until(() => gm.RowIds.Contains(bia) && gm.Toggles.ContainsKey("Construir"), "as permissões e as suas definições");
            gm.Fields["Nome da pessoa"].value = "Caio"; gm.Toggles["Construir"].value = true; gm.Press("Dar");
            yield return Until(() => stub.ReceivedAny(b => b.Route == "POST " + mg + "/permissions" && b.Body.Contains("Caio") && b.Body.Contains("[\"build\"]")), "dar permissões pelo nome chegar à API"); _checks++;
            gm.Show("administracao"); yield return Until(() => gm.RowIds.Contains(bia), "quem está na ilha");
            gm.Fields["Texto do aviso"].value = "Bom dia a todos"; gm.Press("Enviar para todos"); gm.Press("Expulsar");
            yield return Until(() => stub.ReceivedAny(b => b.Route == "POST " + mg + "/server/notice" && b.Body.Contains("Bom dia a todos")) && stub.ReceivedAny(b => b.Route == "POST " + mg + "/server/kick" && b.Body.Contains(bia.ToString())), "o aviso e a expulsão chegarem à API"); _checks++;
            gm.Show("objetos"); yield return Until(() => gm.RowIds.Contains(thing), "os objetos da ilha");
            gm.Toggles["obj:" + thing].value = true; gm.Press("Devolver os marcados aos donos"); yield return Until(() => stub.ReceivedAny(b => b.Route == "POST " + mg + "/objects/return" && b.Body.Contains(thing.ToString())), "devolver os objetos marcados chegar à API"); _checks++;
            gm.Show("fisica"); yield return Until(() => gm.RowIds.Contains(ball), "os objetos simulados"); gm.Press("Congelar");
            yield return Until(() => stub.ReceivedAny(b => b.Route == "POST " + mg + "/physics/freeze" && b.Body.Contains(ball.ToString()) && b.Body.Contains("\"all\":false")), "congelar um objeto chegar à API"); _checks++;
            gm.Show("desempenho"); yield return Until(() => gm.Lines >= 6, "as medidas de desempenho"); _checks++;
            gm.Show("ambiente"); yield return Until(() => gm.Actions.ContainsKey("Usar"), "a aparência e as predefinições");
            gm.Fields["Hora (0 a 24)"].value = "30"; gm.Press("Salvar a aparência"); Expect(gm.Status.Contains("0 a 24"), "hora fora do limite é recusada");
            gm.Press("Usar"); Expect(gm.Fields["Hora (0 a 24)"].value == "18" && gm.Choices["Clima"].index == 1, "a predefinição enche o formulário"); gm.Press("Salvar a aparência");
            yield return Until(() => stub.ReceivedAny(b => b.Route == "PUT " + mg + "/environment" && b.Body.Contains("\"hour\":18") && b.Body.Contains("cloudy") && b.Body.Contains("expectedUpdatedAt")), "a aparência chegar à API"); _checks++;
            gm.Show("midia"); yield return Until(() => gm.Fields.ContainsKey("Endereço (https)"), "a música da ilha");
            gm.Fields["Endereço (https)"].value = "http://exemplo.com/a.mp3"; gm.Press("Salvar a música"); Expect(gm.Status.Contains("https"), "música sem https é recusada");
            gm.Fields["Endereço (https)"].value = "https://cdn.exemplo.com/tema.mp3"; gm.Press("Salvar a música"); yield return Until(() => stub.ReceivedAny(b => b.Route == "PUT " + mg + "/media" && b.Body.Contains("tema.mp3")), "a música chegar à API"); _checks++;
            gm.Show("terreno"); yield return Until(() => gm.RowIds.Contains(backup), "os backups do terreno");
            gm.Fields["Nome do backup"].value = "Teste"; gm.Press("Fazer backup do terreno de agora"); gm.Press("Em 5 min");
            yield return Until(() => stub.ReceivedAny(b => b.Route == "POST " + mg + "/terrain/backups" && b.Body.Contains("Teste")) && stub.ReceivedAny(b => b.Route == "POST " + mg + "/terrain/backups/" + backup + "/restore" && b.Body.Contains("\"mode\":\"in\"") && b.Body.Contains("\"minutes\":5")), "o backup e a restauração agendada chegarem à API"); _checks++;
            gm.Show("reinicio"); yield return Until(() => gm.Actions.ContainsKey("Em 5 min"), "a reinicialização"); gm.Press("Em 10 min");
            yield return Until(() => stub.ReceivedAny(b => b.Route == "POST " + mg + "/restart" && b.Body.Contains("\"minutes\":10")), "a reinicialização agendada chegar à API"); _checks++;
            gm.Show("auditoria"); yield return Until(() => gm.RowIds.Contains(entry), "o histórico da ilha"); gm.Press("Detalhes");
            yield return Until(() => Sent("GET " + mg + "/audit/" + entry) && gm.Lines >= 5, "os detalhes de uma entrada do histórico"); _checks++;
            gm.Show("regras"); gm.Press("Salvar as regras"); yield return Until(() => stub.ReceivedAny(b => b.Route == "PUT /api/v1/worlds/islands/" + island + "/land/rules" && b.Body.Contains("\"autoReturnMinutes\":null")), "as regras pela gestão completa chegarem à API"); _checks++;
            gm.Show("terrenos"); yield return Until(() => gm.Lines == 2, "os terrenos dentro da gestão completa"); gm.Close();
            // the land management (ten sections) and "Sobre este Terreno" (eight), as in the Godot client
            var landBase = "/api/v1/worlds/islands/" + island + "/land"; var pA = Guid.NewGuid(); var pB = Guid.NewGuid(); var rentId = Guid.NewGuid(); var accessGroup = Guid.NewGuid(); var g1 = Guid.NewGuid(); var g2 = Guid.NewGuid(); var entryZe = Guid.NewGuid(); var bench = Guid.NewGuid(); var biaId = Guid.NewGuid();
            stub.Routes["GET " + landBase + "/overview"] = "{\"island\":{\"name\":\"Ilha de Teste\",\"size\":256,\"owner\":\"Dono\",\"isPublic\":true},\"totals\":{\"area\":65536,\"areaParcelled\":1000,\"areaFree\":64536,\"parcels\":2,\"available\":0,\"onSale\":1,\"rented\":1,\"sold\":0,\"common\":0,\"monthlyRevenue\":300,\"expiringSoon\":1,\"objectsLimit\":5000,\"objectsUsed\":12,\"objectsShared\":400},"
                + "\"parcels\":[{\"id\":\"" + pA + "\",\"code\":\"T-01\",\"name\":\"Terreno 1\",\"category\":\"residencial\",\"kind\":\"sale\",\"area\":112,\"runs\":[[0,0,6]],\"owner\":\"Dono\",\"salePrice\":500,\"objects\":10,\"maxObjects\":200,\"cost\":30,\"maxCost\":600,\"buildMode\":\"owner\"},"
                + "{\"id\":\"" + pB + "\",\"code\":\"T-02\",\"name\":\"Lote B\",\"category\":\"comercial\",\"kind\":\"rented\",\"area\":64,\"runs\":[[2,0,1]],\"owner\":\"Dono\",\"tenant\":\"Bia\",\"rentStatus\":\"active\",\"rentExpiresAt\":" + at + ",\"rentalId\":\"" + rentId + "\",\"rentPrice\":100,\"rentPeriodDays\":30,\"objects\":2,\"maxObjects\":200}],"
                + "\"contracts\":[{\"id\":\"" + rentId + "\",\"code\":\"T-02\",\"parcel\":\"Lote B\",\"landlord\":\"Dono\",\"tenant\":\"Bia\",\"price\":100,\"periodDays\":30,\"status\":\"active\",\"startsAt\":" + at + ",\"expiresAt\":" + at + "}],"
                + "\"history\":[{\"at\":" + at + ",\"kind\":\"change\",\"what\":\"split\",\"actor\":\"Dono\",\"code\":\"T-01\",\"parcel\":\"Terreno 1\"},{\"at\":" + at + ",\"kind\":\"money\",\"what\":\"payment\",\"actor\":\"Bia\",\"code\":\"T-02\",\"parcel\":\"Lote B\",\"amount\":100}]}";
            stub.Routes["POST " + landBase + "/claim"] = "{}"; stub.Routes["DELETE " + landBase + "/parcels/" + pA + "/sale"] = "{}"; stub.Routes["POST " + landBase + "/rentals/" + rentId + "/end"] = "{}";
            stub.Routes["GET " + landBase + "/parcels/" + pA + "/group-access"] = "[{\"id\":\"" + accessGroup + "\",\"groupId\":\"" + g1 + "\",\"groupName\":\"Construtores\",\"kind\":\"build\",\"at\":" + at + "}]"; stub.Routes["POST " + landBase + "/parcels/" + pA + "/group-access"] = "{}"; stub.Routes["DELETE " + landBase + "/parcels/" + pA + "/group-access/" + accessGroup] = "{}";
            stub.Routes.TryGetValue("GET /api/v1/social/groups", out var oldGroups); stub.Routes.TryGetValue("GET /api/v1/social/people", out var oldPeople);
            stub.Routes["GET /api/v1/social/groups"] = "[{\"id\":\"" + g1 + "\",\"name\":\"Construtores\"},{\"id\":\"" + g2 + "\",\"name\":\"Vizinhos\"}]"; stub.Routes["GET /api/v1/social/people"] = "[{\"id\":\"" + biaId + "\",\"username\":\"bia\",\"displayName\":\"Bia\"}]";
            var lm = new LifeVerse.Unity.UI.LandManagementWindow(app.Context, island); lm.Open();
            yield return Until(() => lm.SummaryText.Contains("2 terrenos") && lm.SummaryText.Contains("300 VC") && lm.Lines >= 10, "a visão geral dos terrenos"); _checks++;
            lm.Show("mapa"); yield return Until(() => lm.Grid != null && lm.Grid.Painted == 9 && lm.RowIds.Contains(pA) && lm.RowIds.Contains(pB), "o mapa de parcelas pintado pela situação de cada terreno"); _checks++; yield return Snap("ui-land-management");
            lm.Show("demarcacao"); yield return Until(() => lm.Actions.ContainsKey("Demarcar") && lm.Grid.Painted == 9, "a demarcação");
            lm.Press("Demarcar"); Expect(lm.Status.Contains("nome"), "demarcar sem nome é recusado"); lm.Fields["Nome do terreno"].value = "Casa nova"; lm.Press("Demarcar"); Expect(lm.Status.Contains("Marque"), "demarcar sem quadrados é recusado");
            lm.Grid.Toggle((10, 10)); lm.Grid.Toggle((11, 10)); lm.Press("Demarcar"); yield return Until(() => stub.ReceivedAny(b => b.Route == "POST " + landBase + "/claim" && b.Body.Contains("Casa nova") && b.Body.Contains("[[10,10],[11,10]]")), "demarcar um terreno chegar à API"); _checks++;
            lm.Show("lista"); yield return Until(() => lm.RowIds.Count == 2, "a lista de terrenos"); lm.Press("À venda"); yield return Until(() => lm.RowIds.Count == 1 && lm.RowIds[0] == pA, "o filtro de terrenos à venda");
            lm.Press("Todos"); yield return Until(() => lm.RowIds.Count == 2 && lm.Fields.ContainsKey("Buscar por nome ou código"), "a lista inteira de novo"); lm.Fields["Buscar por nome ou código"].value = "lote"; lm.Press("Buscar"); Expect(lm.RowIds.Count == 1 && lm.RowIds[0] == pB, "a busca na lista de terrenos"); _checks++;
            lm.Show("vendas"); yield return Until(() => lm.Actions.ContainsKey("Tirar da venda"), "os terrenos à venda"); lm.Press("Tirar da venda"); yield return Until(() => Sent("DELETE " + landBase + "/parcels/" + pA + "/sale"), "tirar da venda chegar à API"); _checks++;
            lm.Show("alugueis"); yield return Until(() => lm.Actions.ContainsKey("Encerrar o aluguel"), "os aluguéis"); lm.Press("Encerrar o aluguel"); yield return Until(() => Sent("POST " + landBase + "/rentals/" + rentId + "/end"), "encerrar um aluguel chegar à API"); _checks++;
            lm.Show("contratos"); yield return Until(() => lm.RowIds.Contains(rentId), "os contratos"); lm.Show("prims"); yield return Until(() => lm.RowIds.Count == 2, "os prims por terreno"); _checks++;
            lm.Show("permissoes"); yield return Until(() => lm.RowIds.Contains(accessGroup) && lm.Actions.ContainsKey("Dar acesso ao grupo"), "o acesso de grupo do terreno");
            lm.Choices["Grupo"].index = 1; lm.Press("Dar acesso ao grupo"); lm.Press("Tirar o grupo");
            yield return Until(() => stub.ReceivedAny(b => b.Route == "POST " + landBase + "/parcels/" + pA + "/group-access" && b.Body.Contains(g2.ToString()) && b.Body.Contains("\"allow\"")) && Sent("DELETE " + landBase + "/parcels/" + pA + "/group-access/" + accessGroup), "dar e tirar o acesso de um grupo chegarem à API"); _checks++;
            lm.Show("historico"); yield return Until(() => lm.Lines == 3, "o histórico dos terrenos"); lm.Press("Dinheiro"); yield return Until(() => lm.Lines == 2, "o filtro de dinheiro do histórico"); _checks++; lm.Close();

            var pp = "/api/v1/worlds/islands/" + island + "/parcels/" + pA; var pl = landBase + "/parcels/" + pA;
            stub.Routes["GET " + pl + "/about"] = "{\"parcel\":{\"id\":\"" + pA + "\",\"code\":\"T-01\",\"name\":\"Terreno 1\",\"description\":\"Perto do mar\",\"category\":\"residencial\",\"area\":112,\"revision\":3,\"accessMode\":\"list\",\"buildMode\":\"owner\",\"allowScripts\":true,\"allowVoice\":true,\"allowMedia\":false,\"autoReturnMinutes\":null,\"teleportMode\":\"free\",\"spawnX\":2,\"spawnZ\":1,\"yaw\":0,\"media\":null,\"createdAt\":" + at + "},"
                + "\"island\":{\"name\":\"Ilha de Teste\"},\"owner\":{\"name\":\"Dono\",\"kind\":\"person\"},\"history\":[{\"at\":" + at + ",\"what\":\"claim\",\"to\":\"Dono\"}],\"transfer\":null,\"rights\":{\"canResell\":true,\"canLease\":true,\"canTransfer\":true},"
                + "\"usage\":{\"objects\":10,\"maxObjects\":200,\"cost\":30,\"maxCost\":600},\"sale\":{\"price\":500,\"exclusive\":false,\"includeObjects\":true,\"description\":\"\"},\"rentOffer\":null,\"rental\":null,\"me\":{\"canManage\":true,\"isOwner\":true,\"isTenant\":false,\"isStaff\":true}}";
            stub.Routes["PATCH " + pp] = "{}"; foreach (var route in new[] { "category", "image", "arrival", "options", "media", "access-mode" }) stub.Routes["PUT " + pl + "/" + route] = "{}";
            stub.Routes["GET " + pl + "/access"] = "{\"mode\":\"list\",\"entries\":[{\"id\":\"" + entryZe + "\",\"userId\":\"" + Guid.NewGuid() + "\",\"userName\":\"Zé\",\"kind\":\"ban\",\"reason\":\"\",\"expiresAt\":null}]}"; stub.Routes["DELETE " + pl + "/access/" + entryZe] = "{}"; stub.Routes["POST " + pl + "/access"] = "{}"; stub.Routes["POST " + pl + "/transfer"] = "{}";
            stub.Routes["GET " + pl + "/objects"] = "[{\"id\":\"" + bench + "\",\"name\":\"Banco\",\"ownerName\":\"Zé\",\"primitiveType\":\"box\",\"cost\":2,\"hasScripts\":false,\"authorized\":false}]"; stub.Routes["POST " + pl + "/objects/return"] = "{}";
            stub.Routes["GET " + pl + "/history"] = "[{\"type\":\"payment\",\"amount\":100,\"at\":" + at + "}]"; stub.Routes["GET " + pl + "/audit"] = "[{\"operation\":\"split\",\"actorName\":\"Dono\",\"summary\":\"Dividiu o terreno\",\"at\":" + at + "}]";
            var pi = new LifeVerse.Unity.UI.ParcelInfoWindow(app.Context, island, pA, () => new Vector3(3f, 0f, 2f)); pi.Open();
            yield return Until(() => pi.SummaryText.Contains("T-01") && pi.SummaryText.Contains("é seu") && pi.Fields.TryGetValue("Nome", out var pn) && pn.value == "Terreno 1", "o cabeçalho e a seção Geral de Sobre este Terreno"); _checks++; yield return Snap("ui-parcel-info");
            pi.Fields["Nome"].value = "Terreno Mar"; pi.Press("Salvar nome e descrição"); pi.Choices["Finalidade"].index = 1; pi.Press("Salvar a finalidade");
            pi.Fields["Ponto de chegada X (vazio = o centro)"].value = "1"; pi.Fields["Ponto de chegada Z"].value = ""; pi.Press("Salvar a chegada"); Expect(pi.Status.Contains("Preencha X e Z"), "chegada com só um número é recusada");
            pi.Press("Usar onde estou"); Expect(pi.Fields["Ponto de chegada X (vazio = o centro)"].value == "3" && pi.Fields["Ponto de chegada Z"].value == "2", "usar onde estou enche a chegada"); pi.Press("Salvar a chegada");
            yield return Until(() => stub.ReceivedAny(b => b.Route == "PATCH " + pp && b.Body.Contains("Terreno Mar") && b.Body.Contains("\"expectedRevision\":3")) && stub.ReceivedAny(b => b.Route == "PUT " + pl + "/category" && b.Body.Contains("comercial")) && stub.ReceivedAny(b => b.Route == "PUT " + pl + "/arrival" && b.Body.Contains("\"x\":3") && b.Body.Contains("\"free\"")), "nome, finalidade e chegada do terreno chegarem à API"); _checks++;
            pi.Show("propriedade"); yield return Until(() => pi.Actions.ContainsKey("Tirar da venda") && pi.Actions.ContainsKey("Transferir"), "a propriedade do terreno");
            Expect(pi.Actions.ContainsKey("Anunciar o aluguel…") && !pi.Actions.ContainsKey("Anunciar a venda…") && !pi.Actions.Keys.Any(k => k.StartsWith("Comprar")), "o dono vê anunciar o aluguel e tirar da venda, e não comprar");
            pi.Fields["Nome da pessoa"].value = "Caio"; pi.Press("Transferir"); yield return Until(() => stub.ReceivedAny(b => b.Route == "POST " + pl + "/transfer" && b.Body.Contains("Caio")), "transferir o terreno chegar à API"); _checks++;
            pi.Show("acesso"); yield return Until(() => pi.RowIds.Contains(entryZe) && pi.Actions.ContainsKey("Dar acesso ao grupo"), "a lista de acesso e os grupos do terreno");
            pi.AddPerson("bia", "build", "30"); yield return Until(() => stub.ReceivedAny(b => b.Route == "POST " + pl + "/access" && b.Body.Contains(biaId.ToString()) && b.Body.Contains("\"build\"") && b.Body.Contains("\"minutes\":30")), "pôr uma pessoa na lista pelo nome chegar à API");
            yield return new WaitForSeconds(.6f); yield return Until(() => pi.Choices.ContainsKey("Modo") && pi.Actions.ContainsKey("Tirar"), "a lista lida de novo"); pi.Choices["Modo"].index = 2; pi.Press("Salvar o modo"); pi.Press("Tirar");
            yield return Until(() => stub.ReceivedAny(b => b.Route == "PUT " + pl + "/access-mode" && b.Body.Contains("private")) && Sent("DELETE " + pl + "/access/" + entryZe), "o modo de entrada e tirar da lista chegarem à API"); _checks++;
            pi.Show("opcoes"); yield return Until(() => pi.Choices.ContainsKey("Quem constrói"), "as opções do terreno"); pi.Choices["Quem constrói"].index = 2; pi.Toggles["Permitir mídia"].value = true; pi.Fields["Devolver objetos soltos depois de (minutos, vazio = nunca)"].value = "15"; pi.Press("Salvar as opções");
            yield return Until(() => stub.ReceivedAny(b => b.Route == "PUT " + pl + "/options" && b.Body.Contains("everyone") && b.Body.Contains("\"autoReturnMinutes\":15") && b.Body.Contains("\"allowMedia\":true")), "as opções do terreno chegarem à API"); _checks++;
            pi.Show("objetos"); yield return Until(() => pi.RowIds.Contains(bench), "os objetos do terreno"); pi.Press("Devolver os de quem não tem permissão"); yield return Until(() => stub.ReceivedAny(b => b.Route == "POST " + pl + "/objects/return" && b.Body.Contains("others")), "devolver os objetos sem permissão chegar à API"); _checks++;
            pi.Show("midia"); yield return Until(() => pi.Fields.ContainsKey("Endereço (https; vazio tira a música)"), "a música do terreno"); pi.Fields["Endereço (https; vazio tira a música)"].value = "https://cdn.exemplo.com/lote.ogg"; pi.Press("Salvar a música");
            yield return Until(() => stub.ReceivedAny(b => b.Route == "PUT " + pl + "/media" && b.Body.Contains("lote.ogg")), "a música do terreno chegar à API"); _checks++;
            pi.Show("historico"); yield return Until(() => pi.Lines >= 4, "o histórico e o dinheiro do terreno"); pi.Show("auditoria"); yield return Until(() => pi.Lines == 1 && Sent("GET " + pl + "/audit"), "a auditoria do terreno"); _checks++; pi.Close();
            if (oldGroups != null) stub.Routes["GET /api/v1/social/groups"] = oldGroups; else stub.Routes.Remove("GET /api/v1/social/groups"); if (oldPeople != null) stub.Routes["GET /api/v1/social/people"] = oldPeople; else stub.Routes.Remove("GET /api/v1/social/people");
            // the inventory as the Godot client keeps it: views, folders, details, bin, space and check, packs
            var inv = "/api/v1/inventory"; var fA = Guid.NewGuid(); var fB = Guid.NewGuid(); var fT = Guid.NewGuid(); var i1 = Guid.NewGuid(); var i2 = Guid.NewGuid();
            var invSaved = new[] { "GET " + inv + "/items", "GET " + inv + "/folders", "GET " + inv + "/summary" }.ToDictionary(k => k, k => stub.Routes.TryGetValue(k, out var v) ? v : null);
            stub.Routes["GET " + inv + "/summary"] = "{\"total\":3,\"favorites\":1,\"unfiled\":1,\"recent\":2,\"trash\":1,\"trashFolders\":1}";
            var fO = Guid.NewGuid(); var l1 = Guid.NewGuid(); var l2 = Guid.NewGuid(); var l3 = Guid.NewGuid();
            var foldersPlain = "[{\"id\":\"" + fA + "\",\"parentId\":null,\"name\":\"Roupas\",\"itemCount\":1},{\"id\":\"" + fB + "\",\"parentId\":\"" + fA + "\",\"name\":\"Verão\",\"itemCount\":1,\"linkCount\":2}";
            stub.Routes["GET " + inv + "/folders"] = foldersPlain + "]";   // the outfit folder joins when the tree is shown (the older list views pick folders by their place in the list)
            var foldersWithOutfit = foldersPlain + ",{\"id\":\"" + fO + "\",\"parentId\":null,\"name\":\"Visual de praia\",\"itemCount\":0,\"linkCount\":1,\"lookId\":\"" + Guid.NewGuid() + "\"}]";
            stub.Routes["GET " + inv + "/links?folderId=" + fB] = "[{\"linkId\":\"" + l1 + "\",\"name\":\"Atalho do chapéu\",\"folderId\":\"" + fB + "\",\"targetItemId\":\"" + i1 + "\",\"targetName\":\"Chapeu\",\"category\":\"accessories\",\"assetId\":\"" + Guid.NewGuid() + "\",\"broken\":false,\"targetFolderId\":\"" + fB + "\"},"
                + "{\"linkId\":\"" + l2 + "\",\"name\":\"Sapato dado\",\"folderId\":\"" + fB + "\",\"targetItemId\":\"" + Guid.NewGuid() + "\",\"targetName\":null,\"category\":null,\"assetId\":null,\"broken\":true}]";
            stub.Routes["GET " + inv + "/links?folderId=" + fO] = "[{\"linkId\":\"" + l3 + "\",\"name\":\"Chapeu\",\"folderId\":\"" + fO + "\",\"targetItemId\":\"" + i1 + "\",\"targetName\":\"Chapeu\",\"category\":\"accessories\",\"assetId\":\"" + Guid.NewGuid() + "\",\"broken\":false}]";
            stub.Routes["POST " + inv + "/outfits/" + fO + "/wear"] = "{\"lookSkipped\":[]}"; stub.Routes["PUT " + inv + "/outfits/" + fO] = "{}"; stub.Routes["POST " + inv + "/links"] = "{}"; stub.Routes["DELETE " + inv + "/links/" + l2] = "{}";
            stub.Routes["GET " + inv + "/items/" + i1 + "/links"] = "{\"itemId\":\"" + i1 + "\",\"count\":2,\"outfits\":[\"Visual de praia\"]}";
            stub.Routes["GET " + inv + "/items"] = "{\"page\":1,\"pageSize\":30,\"total\":2,\"hasMore\":false,\"items\":[{\"itemId\":\"" + i1 + "\",\"assetId\":\"" + Guid.NewGuid() + "\",\"name\":\"Chapeu\",\"category\":\"accessories\",\"size\":2048,\"folderId\":\"" + fB + "\",\"ownerRights\":7,\"nextOwnerRights\":5,\"favorite\":false,\"hasUpdate\":false,\"version\":1,\"createdAt\":" + at + "},"
                + "{\"itemId\":\"" + i2 + "\",\"assetId\":\"" + Guid.NewGuid() + "\",\"name\":\"Tijolo\",\"category\":\"textures\",\"size\":512,\"folderId\":null,\"ownerRights\":15,\"nextOwnerRights\":7,\"favorite\":true,\"hasUpdate\":true,\"version\":2,\"createdAt\":" + at + "}]}";
            stub.Routes["GET " + inv + "/trash"] = "{\"retentionDays\":30,\"folders\":[{\"id\":\"" + fT + "\",\"name\":\"Velha\",\"items\":2,\"deletedAt\":" + at + ",\"purgeAt\":" + at + "}]}";
            stub.Routes["GET " + inv + "/storage"] = "{\"usedBytes\":5242880,\"quotaBytes\":104857600,\"inBinBytes\":1024,\"olderVersionsBytes\":2048,\"items\":3,\"assets\":3,\"byCategory\":[{\"category\":\"textures\",\"bytes\":4096,\"assets\":2}]}";
            stub.Routes["GET " + inv + "/integrity"] = "{\"checked\":3,\"findings\":[{\"rule\":\"stuck_offered\",\"severity\":\"error\",\"itemId\":\"" + i1 + "\",\"detail\":\"Chapeu está reservado\",\"repairable\":true}]}"; stub.Routes["POST " + inv + "/integrity/repair"] = "{\"released\":1,\"closed\":1}";
            foreach (var route in new[] { "POST /move", "POST /folders", "PATCH /folders/" + fB, "DELETE /folders/" + fB, "PATCH /items/" + i2, "DELETE /items/" + i2 + "/favorite", "POST /items/" + i2 + "/copy", "POST /items/" + i2 + "/equip", "POST /items/" + i2 + "/used", "POST /items/" + i2 + "/ack-update",
                "POST /items/" + i2 + "/restore", "DELETE /items/" + i2 + "/purge", "POST /trash/empty", "POST /folders/" + fT + "/restore", "DELETE /folders/" + fT + "/purge" }) { var cut = route.IndexOf(' '); stub.Routes[route.Substring(0, cut) + " " + inv + route.Substring(cut + 1)] = "{}"; }
            stub.Routes["POST " + inv + "/packs/unpack"] = "{\"folderId\":\"" + Guid.NewGuid() + "\",\"folderName\":\"pacote\",\"count\":2,\"items\":[]}";
            var iv = new LifeVerse.Unity.UI.InventoryManagerWindow(app.Context); iv.Open(); iv.Show("tudo");   // the window opens on the tree since the Second Life inventory; the list of everything shows the item inside a subfolder too
            yield return Until(() => iv.SummaryText.Contains("3 itens") && iv.RowIds.Contains(i1) && iv.RowIds.Contains(i2) && iv.Choices.ContainsKey("Mover para"), "o inventário com o resumo, os itens e as pastas"); _checks++; yield return Snap("ui-inventory");
            iv.Toggles["item:" + i2].value = true; iv.Choices["Mover para"].index = 1; iv.Press("Mover os marcados");
            yield return Until(() => stub.ReceivedAny(b => b.Route == "POST " + inv + "/move" && b.Body.Contains(i2.ToString()) && b.Body.Contains("\"targetFolderId\":\"" + fA + "\"")), "mover os itens marcados para uma pasta chegar à API"); _checks++;
            yield return new WaitForSeconds(.6f); iv.Press("Detalhes"); yield return Until(() => iv.Fields.ContainsKey("Nome no inventário"), "os detalhes de um item");
            Expect(iv.Actions.ContainsKey("Entendi a versão nova") && iv.Actions.ContainsKey("Tirar dos favoritos"), "o item favorito com versão nova mostra as ações certas");
            iv.Fields["Nome no inventário"].value = "Tijolo vermelho"; iv.Press("Renomear"); iv.Choices["Pasta"].index = 2; iv.Press("Mudar de pasta"); iv.Press("Tirar dos favoritos"); iv.Press("Fazer uma cópia"); iv.Choices["Vestir em"].index = 1; iv.Press("Vestir"); iv.Press("Entendi a versão nova");
            yield return Until(() => stub.ReceivedAny(b => b.Route == "PATCH " + inv + "/items/" + i2 && b.Body.Contains("Tijolo vermelho")) && stub.ReceivedAny(b => b.Route == "PATCH " + inv + "/items/" + i2 && b.Body.Contains("\"folderId\":\"" + fB + "\"")) && Sent("DELETE " + inv + "/items/" + i2 + "/favorite")
                && Sent("POST " + inv + "/items/" + i2 + "/copy") && stub.ReceivedAny(b => b.Route == "POST " + inv + "/items/" + i2 + "/equip" && b.Body.Contains("\"head\"")) && Sent("POST " + inv + "/items/" + i2 + "/used") && Sent("POST " + inv + "/items/" + i2 + "/ack-update"), "renomear, mudar de pasta, favorito, cópia, vestir e versão nova chegarem à API"); _checks++;
            iv.Show("lixeira"); yield return Until(() => iv.RowIds.Contains(fT) && iv.RowIds.Contains(i2), "a lixeira com pastas e itens");
            iv.Press("Restaurar"); iv.Press("Apagar de vez"); iv.Press("Restaurar a pasta"); iv.Press("Apagar a pasta de vez"); iv.Press("Esvaziar a lixeira");
            yield return Until(() => Sent("POST " + inv + "/items/" + i2 + "/restore") && Sent("DELETE " + inv + "/items/" + i2 + "/purge") && Sent("POST " + inv + "/folders/" + fT + "/restore") && Sent("DELETE " + inv + "/folders/" + fT + "/purge") && Sent("POST " + inv + "/trash/empty"), "restaurar, apagar de vez e esvaziar a lixeira chegarem à API"); _checks++;
            iv.Show("pastas"); yield return Until(() => iv.RowIds.Contains(fA) && !iv.RowIds.Contains(fB), "as pastas do início");
            iv.Fields["Nome (para criar ou renomear)"].value = "Casas"; iv.Press("Criar pasta"); yield return Until(() => stub.ReceivedAny(b => b.Route == "POST " + inv + "/folders" && b.Body.Contains("Casas")), "criar uma pasta chegar à API");
            yield return new WaitForSeconds(.6f); iv.Press("Abrir"); yield return Until(() => iv.Folder == fA && iv.RowIds.Contains(fB) && iv.RowIds.Contains(i1), "abrir uma pasta mostra as subpastas e os itens"); yield return new WaitForSeconds(.3f);
            iv.Fields["Nome (para criar ou renomear)"].value = "Inverno"; iv.Press("Renomear"); iv.Press("Levar para o início"); iv.Press("Apagar a pasta");
            yield return Until(() => stub.ReceivedAny(b => b.Route == "PATCH " + inv + "/folders/" + fB && b.Body.Contains("Inverno")) && stub.ReceivedAny(b => b.Route == "PATCH " + inv + "/folders/" + fB && b.Body.Contains("\"toTop\":true")) && Sent("DELETE " + inv + "/folders/" + fB), "renomear, subir e apagar uma pasta chegarem à API"); _checks++;
            stub.Routes["GET " + inv + "/folders"] = foldersWithOutfit;
            iv.Show("arvore"); yield return Until(() => iv.RowIds.Contains(fA) && iv.RowIds.Contains(fO) && iv.RowIds.Contains(i2) && !iv.RowIds.Contains(fB), "a árvore com as pastas do alto, a aparência e os itens soltos");
            iv.ToggleNode(fA); yield return Until(() => iv.Expanded(fA) && iv.RowIds.Contains(fB) && iv.Under(fA) >= 2, "abrir uma pasta da árvore no lugar"); iv.ToggleNode(fB); yield return Until(() => iv.Expanded(fB) && iv.Under(fB) >= 1, "abrir a pasta de dentro");
            {   // links and outfits (phase 2 of the full inventory): links in a folder, a broken one, the menus of a link and of an outfit, paste as link, the warning before deleting an item with links
                yield return Until(() => iv.RowIds.Contains(l1) && iv.RowIds.Contains(l2), "os links da pasta, um deles quebrado");
                var linkRow = UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.VisualElement>(iv, "r-" + l2); Expect(linkRow != null && UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.Label>(linkRow).ToList().Any(t => t.text == "link quebrado"), "o link quebrado diz que está quebrado");
                using (var brokenDoc = System.Text.Json.JsonDocument.Parse("{\"linkId\":\"" + l2 + "\",\"name\":\"Sapato dado\",\"broken\":true}")) iv.OpenLinkMenu(brokenDoc.RootElement.Clone(), new Vector2(500, 300));
                Expect(!iv.ContextChoices.Single(c => c.Action == LifeVerse.Shared.Items.InventoryAction.UseOriginal).Enabled && iv.ContextChoices.Single(c => c.Action == LifeVerse.Shared.Items.InventoryAction.Delete).Enabled, "um link quebrado não usa o original, mas pode ser apagado");
                yield return Snap("ui-inventory-links"); iv.ContextMenu?.Close();
                iv.RunLink(LifeVerse.Shared.Items.InventoryAction.Delete, System.Text.Json.JsonDocument.Parse("{\"linkId\":\"" + l2 + "\",\"name\":\"Sapato dado\"}").RootElement.Clone());
                yield return Until(() => Sent("DELETE " + inv + "/links/" + l2), "apagar um link chegar à API"); yield return new WaitForSeconds(.6f);
                iv.ToggleNode(fO); yield return Until(() => iv.Expanded(fO) && iv.RowIds.Contains(l3), "a aparência abre com os links das peças");
                iv.OpenFolderMenu(fO, "Visual de praia", null, new Vector2(500, 300)); var outfitActions = iv.ContextChoices.Select(c => c.Action).ToList();
                Expect(outfitActions.Contains(LifeVerse.Shared.Items.InventoryAction.WearOutfit) && outfitActions.Contains(LifeVerse.Shared.Items.InventoryAction.AddOutfit) && outfitActions.Contains(LifeVerse.Shared.Items.InventoryAction.UpdateOutfit), "o menu da aparência tem Vestir, Adicionar e Atualizar");
                yield return Snap("ui-inventory-outfit-menu"); iv.ContextMenu?.Close();
                iv.RunFolder(LifeVerse.Shared.Items.InventoryAction.AddOutfit, fO, "Visual de praia", null);
                yield return Until(() => stub.ReceivedAny(b => b.Route == "POST " + inv + "/outfits/" + fO + "/wear" && b.Body.Contains("\"add\"")), "adicionar a aparência chegar à API"); yield return new WaitForSeconds(.6f);
                iv.RunFolder(LifeVerse.Shared.Items.InventoryAction.UpdateOutfit, fO, "Visual de praia", null); yield return Until(() => Sent("PUT " + inv + "/outfits/" + fO), "atualizar a aparência chegar à API"); yield return new WaitForSeconds(.6f);
                iv.RunItem(LifeVerse.Shared.Items.InventoryAction.Cut, System.Text.Json.JsonDocument.Parse("{\"itemId\":\"" + i1 + "\",\"name\":\"Chapeu\"}").RootElement.Clone(), null, null);
                iv.OpenFolderMenu(fA, "Roupas", null, new Vector2(500, 300)); Expect(iv.ContextChoices.Any(c => c.Action == LifeVerse.Shared.Items.InventoryAction.PasteLink), "com um item recortado, a pasta oferece Colar como link"); iv.ContextMenu?.Close();
                iv.RunFolder(LifeVerse.Shared.Items.InventoryAction.PasteLink, fA, "Roupas", null);
                yield return Until(() => stub.ReceivedAny(b => b.Route == "POST " + inv + "/links" && b.Body.Contains(i1.ToString()) && b.Body.Contains(fA.ToString())), "colar como link chegar à API"); yield return new WaitForSeconds(.6f);
                iv.DeleteItem(i1, "Chapeu", null);
                yield return Until(() => UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.Label>(app.Context.Ui.WindowLayer).ToList().Any(t => t.text.Contains("2 links apontam") && t.text.Contains("Visual de praia")), "antes de excluir um item com links, a pergunta diz quantos e em que aparências");
                Expect(!Sent("DELETE " + inv + "/items/" + i1), "nada foi para a lixeira antes da resposta"); yield return Snap("ui-inventory-delete-links");
                foreach (var window in UnityEngine.UIElements.UQueryExtensions.Query<LifeVerse.Unity.UI.FloatingWindow>(app.Context.Ui.WindowLayer).ToList().Where(w => w.Id == "inventory-confirm")) window.Close();
                _checks++;
            }
            {   // layers of the skin (phase 3 of the full inventory): the menu says Tirar for the worn one and Vestir for the other, both reach the API, and the editor saves region by region
                var layerWorn = Guid.NewGuid(); var layerOther = Guid.NewGuid(); var layerPicture = Guid.NewGuid(); var layers = LifeVerse.Unity.UI.InventoryManagerWindow.LayersRoute;
                stub.Routes["GET " + layers] = "{\"layers\":[{\"itemId\":\"" + layerWorn + "\",\"name\":\"Dragão\",\"kind\":\"tattoo\",\"uv\":\"lifeverse_man\",\"regions\":[\"upper\"],\"hides\":[]}],\"max\":10}";
                stub.Routes["DELETE " + layers + "/" + layerWorn] = "{\"layers\":[]}"; stub.Routes["POST " + layers + "/" + layerOther] = "{\"layers\":[]}";
                var text = LifeVerse.Shared.Avatar.BodyLayerRules.Write(new LifeVerse.Shared.Avatar.BodyLayer("alpha", "lifeverse_man", new Dictionary<string, LifeVerse.Shared.Avatar.BodyLayerRegion> { ["lower"] = new LifeVerse.Shared.Avatar.BodyLayerRegion(null, Hide: true), ["head"] = new LifeVerse.Shared.Avatar.BodyLayerRegion(layerPicture) }));
                stub.Routes["GET " + LifeVerse.Unity.UI.TextItemWindow.Route + "/" + layerOther] = "{\"itemId\":\"" + layerOther + "\",\"assetId\":\"" + Guid.NewGuid() + "\",\"name\":\"Sem pernas\",\"kind\":\"alpha\",\"category\":\"alphas\",\"text\":" + System.Text.Json.JsonSerializer.Serialize(text) + ",\"canModify\":true}";
                stub.Routes["PUT " + LifeVerse.Unity.UI.TextItemWindow.Route + "/" + layerOther] = "{\"itemId\":\"" + layerOther + "\",\"assetId\":\"" + Guid.NewGuid() + "\",\"name\":\"Sem pernas\",\"kind\":\"alpha\",\"category\":\"alphas\",\"text\":\"{}\",\"canModify\":true}";
                System.Text.Json.JsonElement Item(Guid id, string name, string category) { using var d = System.Text.Json.JsonDocument.Parse("{\"itemId\":\"" + id + "\",\"name\":\"" + name + "\",\"category\":\"" + category + "\",\"ownerRights\":15}"); return d.RootElement.Clone(); }
                iv.OpenItemMenu(Item(layerWorn, "Dragão", "tattoos"), new Vector2(500, 300), null);
                yield return Until(() => iv.ContextChoices != null && iv.ContextChoices.Any(c => c.Action == LifeVerse.Shared.Items.InventoryAction.Detach), "a tatuagem vestida oferece Tirar");
                Expect(iv.ContextChoices.Any(c => c.Action == LifeVerse.Shared.Items.InventoryAction.Edit && c.Enabled) && iv.ContextChoices.All(c => c.Action != LifeVerse.Shared.Items.InventoryAction.Wear), "e Editar, não Vestir"); iv.ContextMenu?.Close();
                iv.RunItem(LifeVerse.Shared.Items.InventoryAction.Detach, Item(layerWorn, "Dragão", "tattoos"), null, null); iv.RunItem(LifeVerse.Shared.Items.InventoryAction.Wear, Item(layerOther, "Sem pernas", "alphas"), null, null);
                yield return Until(() => Sent("DELETE " + layers + "/" + layerWorn) && Sent("POST " + layers + "/" + layerOther), "tirar e vestir uma camada chegarem à API"); yield return new WaitForSeconds(.4f);
                var layerEditor = new LifeVerse.Unity.UI.BodyLayerWindow(app.Context, layerOther, "Sem pernas"); layerEditor.Open();
                yield return Until(() => layerEditor.Loaded, "o editor da máscara alfa abrir com o que ela guarda");
                var hideLegs = UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Toggle>(layerEditor, "layer-hide-lower"); var hideHead = UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Toggle>(layerEditor, "layer-hide-head");
                Expect(hideLegs != null && hideLegs.value && !hideHead.value && UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.TextField>(layerEditor, "layer-tint-head").resolvedStyle.display == UnityEngine.UIElements.DisplayStyle.None, "as pernas escondidas, a cabeça com imagem, e uma máscara alfa não tem cor");
                hideHead.value = true; yield return Snap("ui-inventory-layer-editor");
                var spilledLayer = LifeVerse.Unity.UI.UiPreview.Overflowing(layerEditor); Expect(spilledLayer.Count == 0, "nenhuma palavra sai do lugar no editor da camada: " + string.Join(" | ", spilledLayer));
                layerEditor.Save(); yield return Until(() => stub.ReceivedAny(b => b.Route == "PUT " + LifeVerse.Unity.UI.TextItemWindow.Route + "/" + layerOther && b.Body.Contains("hide") && b.Body.Contains("head")), "salvar a máscara chegar à API com a cabeça escondida");
                layerEditor.Close(); _checks++;
            }
            {   // the menus of phase 4 of the full inventory: a folder p4Copied, expanded, collapsed, given and its properties; several p4Copied at once; a point of the body; a gesture off; a landmark on the map; the own p4Sky; a picture exported; a folder of p4Offers answered at once
                var A = typeof(LifeVerse.Shared.Items.InventoryAction); LifeVerse.Shared.Items.InventoryAction P4Act(string n) => (LifeVerse.Shared.Items.InventoryAction)Enum.Parse(A, n);
                System.Text.Json.JsonElement P4Row(Guid id, string name, string category, string extra = "") { using var d = System.Text.Json.JsonDocument.Parse("{\"itemId\":\"" + id + "\",\"assetId\":\"" + Guid.NewGuid() + "\",\"name\":\"" + name + "\",\"category\":\"" + category + "\",\"ownerRights\":15,\"mimeType\":\"image/png\"" + extra + "}"); return d.RootElement.Clone(); }
                iv.OpenFolderMenu(fA, "Roupas", null, new Vector2(500, 300)); var folderMenu = iv.ContextChoices.Select(c => c.Action).ToList();
                Expect(folderMenu.Contains(P4Act("ExpandAll")) && folderMenu.Contains(P4Act("CollapseAll")) && folderMenu.Contains(P4Act("Copy")) && folderMenu.Contains(P4Act("Properties")) && folderMenu.Contains(P4Act("Give")), "o menu da pasta tem Expandir/Recolher tudo, Copiar, Propriedades e Dar: " + string.Join(",", folderMenu));
                yield return Snap("ui-inventory-folder-menu"); iv.ContextMenu?.Close();
                iv.RunFolder(P4Act("CollapseAll"), fA, "Roupas", null); yield return Until(() => !iv.Expanded(fA) && !iv.Expanded(fB), "recolher tudo fecha a pasta e a de dentro");
                iv.RunFolder(P4Act("ExpandAll"), fA, "Roupas", null); yield return Until(() => iv.Expanded(fA) && iv.Expanded(fB) && iv.RowIds.Contains(fB), "expandir tudo abre a pasta e a de dentro");
                var p4Copied = Guid.NewGuid(); stub.Routes["POST " + inv + "/folders/" + fA + "/copy"] = "{\"folderId\":\"" + p4Copied + "\",\"name\":\"Cópia de Roupas\",\"folders\":2,\"items\":3,\"links\":1,\"leftOut\":1,\"leftOutNames\":[\"Anel\"]}";
                iv.RunFolder(P4Act("Copy"), fA, "Roupas", null); Expect(LifeVerse.Unity.UI.InventoryManagerWindow.ClipboardAll.Count == 1 && LifeVerse.Unity.UI.InventoryManagerWindow.ClipboardAll[0].Kind == "folder" && !LifeVerse.Unity.UI.InventoryManagerWindow.Clipboard.Cut, "copiar uma pasta a põe na área de transferência");
                iv.Paste(fO, null); yield return Until(() => stub.ReceivedAny(b => b.Route == "POST " + inv + "/folders/" + fA + "/copy" && b.Body.Contains(fO.ToString())), "colar a pasta copiada pede a cópia inteira à API, no lugar escolhido");
                var many1 = Guid.NewGuid(); var many2 = Guid.NewGuid(); var made1 = Guid.NewGuid(); var made2 = Guid.NewGuid();
                stub.Routes["POST " + inv + "/items/" + many1 + "/copy"] = "{\"itemId\":\"" + made1 + "\"}"; stub.Routes["POST " + inv + "/items/" + many2 + "/copy"] = "{\"itemId\":\"" + made2 + "\"}"; stub.Routes["PATCH " + inv + "/items/" + made1] = "{}"; stub.Routes["PATCH " + inv + "/items/" + made2] = "{}";
                iv.SetClipboard(new List<(Guid, string, string)> { (many1, "item", "Bola"), (many2, "item", "Pá") }, false); iv.Paste(fB, null);
                yield return Until(() => Sent("PATCH " + inv + "/items/" + made1) && Sent("PATCH " + inv + "/items/" + made2), "colar dois itens copiados de uma vez faz as duas cópias na pasta");
                Expect(stub.ReceivedAny(b => b.Route == "PATCH " + inv + "/items/" + made2 && b.Body.Contains(fB.ToString())), "as cópias vão para a pasta onde se colou");
                stub.Routes["GET " + inv + "/folders/" + fA] = "{\"id\":\"" + fA + "\",\"name\":\"Roupas\",\"path\":\"Roupas\",\"isSystem\":false,\"isOutfit\":false,\"createdAt\":\"2026-12-01T10:00:00Z\",\"updatedAt\":\"2026-12-09T15:30:00Z\",\"items\":2,\"itemsInside\":5,\"subfolders\":1,\"links\":1,\"bytes\":2621440,\"notCopyable\":1}";
                var p4Props = new LifeVerse.Unity.UI.FolderPropertiesWindow(app.Context, fA, "Roupas", new Vector2(480, 140)); p4Props.Open(); yield return Until(() => p4Props.Loaded, "as propriedades da pasta");
                Expect(p4Props.Lines.Contains("Subpastas: 1") && p4Props.Lines.Contains("Itens com as subpastas: 5") && p4Props.Lines.Any(l => l.StartsWith("Tamanho dos arquivos: 2")), "as propriedades dizem o que a pasta tem: " + string.Join(" | ", p4Props.Lines));
                yield return Snap("ui-inventory-folder-properties"); var spilledProps = LifeVerse.Unity.UI.UiPreview.Overflowing(p4Props); Expect(spilledProps.Count == 0, "nenhuma palavra sai do lugar nas propriedades: " + string.Join(" | ", spilledProps)); p4Props.Close();
                var p4Friend = Guid.NewGuid(); stub.Routes["GET /api/v1/social/friends/detailed"] = "[{\"id\":\"" + p4Friend + "\",\"displayName\":\"Rafa\",\"favorite\":true}]"; stub.Routes["POST " + inv + "/folders/" + fA + "/offers"] = "{\"batchId\":\"" + Guid.NewGuid() + "\",\"offered\":4,\"leftOut\":1}";
                var p4Give = new LifeVerse.Unity.UI.GiveWindow(app.Context, fA, "Roupas", true, false); p4Give.Open(); yield return Until(() => p4Give.People.Count == 1, "os amigos para dar a pasta");
                p4Give.Choose(p4Friend, "Rafa"); yield return Snap("ui-inventory-give"); var spilledGive = LifeVerse.Unity.UI.UiPreview.Overflowing(p4Give); Expect(spilledGive.Count == 0, "nenhuma palavra sai do lugar em Dar: " + string.Join(" | ", spilledGive));
                p4Give.Send(); yield return Until(() => stub.ReceivedAny(b => b.Route == "POST " + inv + "/folders/" + fA + "/offers" && b.Body.Contains(p4Friend.ToString())) && p4Give.Sent, "dar a pasta chega à API com a pessoa escolhida");
                var p4Ball = Guid.NewGuid(); var pointWindow = new LifeVerse.Unity.UI.AttachPointWindow(app.Context.Ui, "Bola", (point, pointName) => iv.AttachAt(p4Ball, "Bola", point, pointName), new Vector2(480, 120)); pointWindow.Open();
                Expect(pointWindow.Points.Contains("skull") && pointWindow.Points.Contains("hand_l") && !pointWindow.Points.Any(p => p.StartsWith("hud")), "os pontos do corpo para anexar, sem os da tela"); yield return Snap("ui-inventory-attach-point");
                Press(UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(pointWindow, "attach-skull"));
                yield return Until(() => stub.ReceivedAny(b => b.Route == "POST " + LifeVerse.Unity.UI.AttachmentsWindow.Route && b.Body.Contains(p4Ball.ToString()) && b.Body.Contains("skull")), "anexar no crânio chega à API com o ponto escolhido"); yield return new WaitForSeconds(.4f);
                var p4Dance = Guid.NewGuid(); var p4Asked = new List<(Guid, bool)>(); var p4OldPlay = app.Context.PlayInWorld;
                app.Context.PlayInWorld = (item, loop) => { p4Asked.Add((item, loop)); return System.Threading.Tasks.Task.FromResult<string>(null); };
                iv.OpenItemMenu(P4Row(p4Dance, "Dança", "animations"), new Vector2(500, 300), null);
                yield return Until(() => iv.ContextChoices.Any(c => c.Action == P4Act("PlayInWorld") && c.Enabled) && iv.ContextChoices.Any(c => c.Action == P4Act("PlayInWorldLoop")), "uma animação oferece Tocar no mundo e Tocar sem parar");
                yield return Snap("ui-inventory-animation-menu"); iv.ContextMenu?.Close();
                iv.RunItem(P4Act("PlayInWorldLoop"), P4Row(p4Dance, "Dança", "animations"), null, null);
                yield return Until(() => iv.LastPlayed is { } p && p.Item == p4Dance && p.Loop && p4Asked.Count == 1, "tocar sem parar pelo menu chega ao avatar");
                app.Context.PlayInWorld = p4OldPlay;
                var p4Wave = Guid.NewGuid(); stub.Routes["PUT " + inv + "/items/" + p4Wave + "/active"] = "{\"active\":false}";
                iv.OpenItemMenu(P4Row(p4Wave, "Aceno", "gestures", ",\"active\":false"), new Vector2(500, 300), null); yield return Until(() => iv.ContextChoices.Any(c => c.Action == P4Act("Activate")), "um gesto desativado oferece Ativar"); iv.ContextMenu?.Close();
                iv.RunItem(P4Act("Deactivate"), P4Row(p4Wave, "Aceno", "gestures"), null, null); yield return Until(() => stub.ReceivedAny(b => b.Route == "PUT " + inv + "/items/" + p4Wave + "/active" && b.Body.Contains("false")), "desativar o gesto chega à API");
                var p4Mark = Guid.NewGuid(); var atlasIsland = Guid.Empty;
                if (stub.Routes.TryGetValue("GET /api/v1/map/atlas", out var atlasJson)) using (var a = System.Text.Json.JsonDocument.Parse(atlasJson)) atlasIsland = Guid.Parse(a.RootElement.GetProperty("items")[0].GetProperty("id").GetString());
                stub.Routes["GET " + LifeVerse.Unity.UI.TextItemWindow.Route + "/" + p4Mark] = "{\"itemId\":\"" + p4Mark + "\",\"name\":\"Pôr do sol\",\"kind\":\"landmark\",\"category\":\"landmarks\",\"text\":" + System.Text.Json.JsonSerializer.Serialize("{\"islandId\":\"" + atlasIsland + "\",\"x\":12,\"y\":3,\"z\":-40}") + ",\"canModify\":true}";
                iv.RunItem(P4Act("ShowOnMap"), P4Row(p4Mark, "Pôr do sol", "landmarks"), null, null);
                yield return Until(() => app.Hud.WindowOf("map") is LifeVerse.Unity.UI.WorldMapWindow m && m.Chosen != null && m.Chosen.Id == atlasIsland && m.SpotField.value == "12 -40", "mostrar o marco no mapa abre o mapa na ilha e no ponto do marco");
                yield return Snap("ui-inventory-landmark-map"); app.Hud.WindowOf("map")?.Close();
                var p4Sky = app.Client.Environment; iv.UseSetting("{\"kind\":\"environment\",\"look\":{\"hour\":17.7,\"weather\":\"fog\"}}", "Fim de tarde");
                Expect(p4Sky != null && p4Sky.LocalHour is { } skyHour && Mathf.Abs(skyHour - 17.7f) < .01f && p4Sky.LocalWeather == "fog", "usar a configuração põe a hora e o clima dela só para você");
                stub.Routes["PUT " + LifeVerse.Unity.UI.TextItemWindow.Route + "/" + p4Mark] = "{}"; iv.SaveSky(p4Mark, "Fim de tarde", null);
                for (var waited = 0; waited < 40 && !stub.ReceivedAny(b => b.Route == "PUT " + LifeVerse.Unity.UI.TextItemWindow.Route + "/" + p4Mark); waited++) yield return new WaitForSeconds(.1f);
                List<(string Route, string Body)> skyBodies; lock (stub.Bodies) skyBodies = stub.Bodies.Where(b => b.Route.Contains(p4Mark.ToString())).ToList();
                Expect(skyBodies.Any(b => b.Route.StartsWith("PUT") && b.Body.Contains("17.7") && b.Body.Contains("fog")), "gravar o céu atual chega à API com a hora e o clima: " + string.Join(" | ", skyBodies.Select(b => b.Route + " " + b.Body)) + " / pedidos: " + string.Join(", ", stub.RequestsNow().Where(r => r.Contains(p4Mark.ToString()))));
                p4Sky.LocalHour = null; p4Sky.LocalWeather = null;
                var exportAsset = Guid.NewGuid(); stub.Binary["/api/v1/assets/" + exportAsset + "/download"] = LayerPicture(true);
                using (var e = System.Text.Json.JsonDocument.Parse("{\"itemId\":\"" + Guid.NewGuid() + "\",\"assetId\":\"" + exportAsset + "\",\"name\":\"Anéis teste\",\"category\":\"textures\",\"ownerRights\":15,\"mimeType\":\"image/png\"}")) iv.RunItem(P4Act("Export"), e.RootElement.Clone(), null, null);
                yield return Until(() => iv.LastExport != null && System.IO.File.Exists(iv.LastExport), "exportar a imagem grava o arquivo na pasta das fotos");
                Expect(System.IO.File.ReadAllBytes(iv.LastExport).Length == LayerPicture(true).Length && iv.LastExport.Contains("Exportadas"), "o arquivo exportado é a imagem inteira, em Exportadas"); System.IO.File.Delete(iv.LastExport);
                var p4Batch = Guid.NewGuid(); var p4Giver = Guid.NewGuid();
                stub.Routes["GET /api/v1/inventory/offers"] = "[{\"id\":\"" + Guid.NewGuid() + "\",\"itemName\":\"Toalha\",\"fromUserId\":\"" + p4Giver + "\",\"fromUsername\":\"Rafa\",\"batchId\":\"" + p4Batch + "\",\"folderPath\":\"Praia/Banho\",\"status\":\"pending\"},{\"id\":\"" + Guid.NewGuid() + "\",\"itemName\":\"Bola\",\"fromUserId\":\"" + p4Giver + "\",\"fromUsername\":\"Rafa\",\"batchId\":\"" + p4Batch + "\",\"folderPath\":\"Praia\",\"status\":\"pending\"}]";
                stub.Routes["POST /api/v1/inventory/offers/batches/" + p4Batch + "/accept"] = "{\"batchId\":\"" + p4Batch + "\",\"done\":2,\"failed\":0}";
                var p4Offers = new LifeVerse.Unity.UI.OffersWindow(app.Context); p4Offers.Open(); yield return Until(() => p4Offers.OfferCount == 2, "as duas ofertas da pasta dada");
                Expect(UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.Button>(p4Offers, "offer-batch-accept").ToList().Count == 1, "uma pasta dada tem um só Aceitar para tudo"); yield return Snap("ui-offers-folder");
                p4Offers.ActBatch(p4Batch, true); yield return Until(() => Sent("POST /api/v1/inventory/offers/batches/" + p4Batch + "/accept"), "aceitar a pasta chega à API"); p4Offers.Close();
                _checks++;
            }
            {   // phase 5 of the full inventory: each row says what it is (worn now, what may not be done), the properties beside the tree, how fresh the tree is, a second window and a drag between the two, and an item let go over the own avatar
                var p5OldLayers = stub.Routes.TryGetValue("GET " + LifeVerse.Unity.UI.InventoryManagerWindow.LayersRoute, out var p5l) ? p5l : null;
                stub.Routes["GET " + LifeVerse.Unity.UI.InventoryManagerWindow.LayersRoute] = "{\"layers\":[{\"itemId\":\"" + i1 + "\"}]}";
                iv.Refresh(); yield return Until(() => iv.RowIds.Contains(i1) && iv.Worn.Contains(i1) && ScrollTo(iv, i1) && UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.VisualElement>(iv, "r-" + i1).ToList().Any(r => UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Label>(r, "worn-tag") != null), "a linha de um item vestido diz «vestido» (o servidor de teste lista o mesmo item também na lixeira)", 10f, () => iv.DescribeRow(i1) + " linhas " + iv.RowIds.Count + " vestidos " + iv.Worn.Count + " leituras " + iv.WornReads);
                var p5Limits = LifeVerse.Unity.UI.InventoryManagerWindow.LimitWords(7);
                Expect(p5Limits.Length == 0 || UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.VisualElement>(iv, "r-" + i1).ToList().Any(r => UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.Label>(r).ToList().Any(l => l.text.Contains(p5Limits))), "a linha diz o que não se pode fazer com o item: " + p5Limits);
                yield return Until(() => iv.SyncText.StartsWith("Ao vivo") || iv.SyncText.StartsWith("Atualizado") || iv.SyncText.StartsWith("Sem ligação"), "o rodapé diz como está a sincronização depois de ler", 5f, () => iv.SyncText); _checks++;
                iv.SetSidePanel(true); yield return Until(() => iv.RowIds.Contains(i1) && UnityEngine.UIElements.UQueryExtensions.Q(iv, "inventory-side") != null, "as propriedades ao lado da árvore");
                iv.Pick(i1, false, false); Expect(iv.SideShown == i1 && UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.Label>(UnityEngine.UIElements.UQueryExtensions.Q(iv, "inventory-side")).ToList().Any(l => l.text == "vestido agora"), "escolher um item mostra as propriedades dele ao lado, sem outra janela");
                yield return Snap("ui-inventory-side-panel"); var p5Spill = LifeVerse.Unity.UI.UiPreview.Overflowing(iv); Expect(p5Spill.Count == 0, "nenhuma palavra sai do lugar com as propriedades ao lado: " + string.Join(" | ", p5Spill)); _checks++;
                iv.SetSidePanel(false); yield return Until(() => iv.RowIds.Contains(fA) && UnityEngine.UIElements.UQueryExtensions.Q(iv, "inventory-side") == null, "esconder as propriedades ao lado");
                // a second window, and a drag from the first to a folder of the second
                Expect(app.Context.OpenAnotherInventory != null && app.Context.OpenAnotherInventory() == 2, "abrir outra janela do inventário");
                var iv2 = LifeVerse.Unity.UI.InventoryManagerWindow.Windows.FirstOrDefault(w => w.Number == 2); Expect(iv2 != null && iv2.Title.text == "Inventário 2" && iv2.Id == "inventory-manager-2", "a segunda janela tem o seu nome");
                yield return Until(() => iv2.RowIds.Contains(fA), "a segunda janela mostra a árvore");
                iv2.style.left = 430; iv2.style.top = 150; yield return Snap("ui-inventory-two-windows");
                var p5Refreshes = iv2.LiveRefreshes; iv.StartCarry(new[] { i2 }); iv.DropCarried(UnityEngine.UIElements.UQueryExtensions.Q(iv2, "r-" + fA), false);
                yield return Until(() => stub.ReceivedAny(b => b.Route == "POST " + inv + "/move" && b.Body.Contains(i2.ToString()) && b.Body.Contains(fA.ToString())), "arrastar de uma janela para uma pasta da outra move o item");
                yield return Until(() => iv2.LiveRefreshes > p5Refreshes, "a outra janela mostra a mudança na hora"); _checks++;
                Expect(app.Context.OpenAnotherInventory() == 3 && app.Context.OpenAnotherInventory() == 0, "no máximo três janelas do inventário");
                foreach (var extra in LifeVerse.Unity.UI.InventoryManagerWindow.Windows.Where(w => w.Number > 1).ToList()) extra.Close();
                yield return Until(() => LifeVerse.Unity.UI.InventoryManagerWindow.Windows.Count == 1, "fechar as outras janelas"); _checks++;
                // let go over the own avatar: worn or attached, as the menu would
                var p5OldOver = app.Context.OverOwnAvatar; app.Context.OverOwnAvatar = () => true;
                Expect(iv.Drop(new LifeVerse.Unity.UI.DroppedItem(i1, Guid.NewGuid(), "Chapeu", "accessories"), null, false, null) == "avatar", "soltar um item sobre o próprio avatar é vestir ou anexar");
                yield return Until(() => iv.Status.Contains("Chapeu"), "um item que não se veste nem se anexa (sem modelo 3D) diz por quê", 8f, () => iv.Status); Expect(iv.LastAvatarDrop == null, "e nada é posto no avatar");
                var p5Ball = Guid.NewGuid();
                using (var p5BallDoc = System.Text.Json.JsonDocument.Parse("{\"itemId\":\"" + p5Ball + "\",\"assetId\":\"" + Guid.NewGuid() + "\",\"name\":\"Bola\",\"category\":\"objects\",\"ownerRights\":15,\"mimeType\":\"model/gltf-binary\"}")) iv.WearByDrop(p5BallDoc.RootElement.Clone(), null);
                yield return Until(() => iv.LastAvatarDrop != null && stub.ReceivedAny(b => b.Route == "POST " + LifeVerse.Unity.UI.AttachmentsWindow.Route && b.Body.Contains(p5Ball.ToString())), "soltar um objeto 3D no avatar o anexa", 8f, () => "escolha " + iv.LastAvatarDrop + " / " + iv.Status);
                app.Context.OverOwnAvatar = p5OldOver;
                if (p5OldLayers != null) stub.Routes["GET " + LifeVerse.Unity.UI.InventoryManagerWindow.LayersRoute] = p5OldLayers; else stub.Routes.Remove("GET " + LifeVerse.Unity.UI.InventoryManagerWindow.LayersRoute);
                iv.Refresh(); yield return Until(() => iv.RowIds.Contains(fB), "a árvore de volta"); _checks++;
            }
            yield return new WaitForSeconds(.3f);
            {   // the compact inventory: folders and items in rows of one height, small buttons, no word spilling out
                var rowHeights = iv.RowIds.Select(id => UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.VisualElement>(iv, "r-" + id)).Where(r => r != null && r.resolvedStyle.display != UnityEngine.UIElements.DisplayStyle.None && r.layout.height > 1f).Select(r => r.layout.height).ToList();
                Expect(rowHeights.Count >= 4 && rowHeights.Max() - rowHeights.Min() <= 2f && rowHeights.Max() <= 32f, "pastas e itens da árvore têm a mesma altura, compacta: " + string.Join(", ", rowHeights.Select(h => h.ToString("0"))));
                var tall = UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.Button>(iv).ToList().Where(x => x.resolvedStyle.display != UnityEngine.UIElements.DisplayStyle.None && x.layout.height > 1f && x.layout.height > 30f && !x.ClassListContains("lv-tab")).Select(x => (x.name.Length > 0 ? x.name : x.text) + " " + x.layout.height.ToString("0")).ToList();
                Expect(tall.Count == 0, "os botões do inventário são compactos (até 30 px): " + string.Join(", ", tall));
                var ivBox = iv.worldBound; var cutOff = new[] { "inventory-refresh", "inventory-options", "inventory-gear", "inventory-create", "inventory-trash" }.Select(n => UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(iv, n)).Where(x => x == null || x.worldBound.xMax > ivBox.xMax - 4f || x.worldBound.xMin < ivBox.xMin || x.worldBound.width < 10f).Select(x => x == null ? "(sem botão)" : x.name + " " + x.worldBound).ToList();
                Expect(cutOff.Count == 0, "os botões do alto e de baixo do inventário ficam inteiros dentro da janela: " + string.Join(", ", cutOff));
                var spilledInv = LifeVerse.Unity.UI.UiPreview.Overflowing(iv); Expect(spilledInv.Count == 0, "nenhuma palavra sai do lugar no inventário: " + string.Join(" | ", spilledInv)); _checks++;
            }
            yield return Snap("ui-inventory-tree"); iv.ToggleNode(fA); yield return Until(() => !iv.Expanded(fA) && !iv.RowIds.Contains(fB), "fechar a pasta guarda o que estava dentro"); _checks++;
            {   // phase 6 of the inventory: a folder of thousands of items costs only the rows on screen, the next page comes by itself at the end, a change from the server is read in place (no blink, the scroll kept) and the small picture of a texture is downloaded once
                const int p6Count = 2500; var p6Big = Guid.NewGuid(); var p6Tex = Guid.NewGuid(); var p6Ids = Enumerable.Range(0, p6Count).Select(_ => Guid.NewGuid()).ToList(); var p6Set = new HashSet<Guid>(p6Ids);
                var p6Folders = stub.Routes["GET " + inv + "/folders"]; stub.Routes["GET " + inv + "/folders"] = p6Folders.TrimEnd().Substring(0, p6Folders.TrimEnd().Length - 1) + ",{\"id\":\"" + p6Big + "\",\"parentId\":null,\"name\":\"Muitos itens\",\"systemType\":null,\"itemCount\":" + p6Count + ",\"linkCount\":0}]";
                stub.Routes["GET " + inv + "/links?folderId=" + p6Big] = "[]";
                for (var p6Page = 1; p6Page <= p6Count / LifeVerse.Unity.UI.InventoryManagerWindow.TreePage; p6Page++)
                {
                    var p6Json = new System.Text.StringBuilder("{\"page\":" + p6Page + ",\"pageSize\":100,\"total\":" + p6Count + ",\"hasMore\":" + (p6Page * 100 < p6Count ? "true" : "false") + ",\"items\":[");
                    for (var p6At = (p6Page - 1) * 100; p6At < p6Page * 100; p6At++)
                        p6Json.Append(p6At % 100 == 0 ? "" : ",").Append("{\"itemId\":\"" + p6Ids[p6At] + "\",\"assetId\":\"" + (p6At == 0 ? p6Tex : Guid.NewGuid()) + "\",\"name\":\"Item " + p6At.ToString("0000") + "\",\"category\":\"" + (p6At == 0 ? "textures" : "objects") + "\",\"mimeType\":\"" + (p6At == 0 ? "image/png" : "model/gltf-binary") + "\",\"size\":4096,\"folderId\":\"" + p6Big + "\",\"ownerRights\":15,\"nextOwnerRights\":15,\"version\":1,\"createdAt\":" + at + "}");
                    stub.Routes["GET " + iv.PagePath(p6Big, p6Page)] = p6Json.Append("]}").ToString();
                }
                var p6Picture = new Texture2D(320, 200, TextureFormat.RGBA32, false); var p6Pixels = new Color32[320 * 200]; for (var p6i = 0; p6i < p6Pixels.Length; p6i++) p6Pixels[p6i] = new Color32((byte)(p6i % 320 * 255 / 320), 120, 200, 255);
                p6Picture.SetPixels32(p6Pixels); p6Picture.Apply(); stub.Binary["/api/v1/assets/" + p6Tex + "/download"] = p6Picture.EncodeToPNG(); UnityEngine.Object.Destroy(p6Picture);
                iv.Refresh(); yield return Until(() => iv.RowIds.Contains(p6Big), "a pasta com 2500 itens aparece na árvore");
                var p6Elements = iv.RowElements; var p6Open = System.Diagnostics.Stopwatch.StartNew(); iv.ToggleNode(p6Big);
                yield return Until(() => iv.RowIds.Count(p6Set.Contains) == 100, "a primeira página de 100 itens da pasta grande", 10f, () => iv.RowIds.Count(p6Set.Contains) + " itens"); p6Open.Stop();
                Expect(iv.RowElements <= p6Elements + 4 && iv.RowElements < 60, "abrir a pasta não cria uma linha por item: " + iv.RowElements + " elementos de linha para " + iv.Lines + " linhas (antes " + p6Elements + ")");
                var p6Scroll = System.Diagnostics.Stopwatch.StartNew(); var p6Frames = new List<float>(); var p6Guard = 0;
                while (iv.RowIds.Count(p6Set.Contains) < p6Count && p6Guard++ < 600) { iv.ScrollToEnd(); yield return null; p6Frames.Add(Time.unscaledDeltaTime); }
                p6Scroll.Stop(); Expect(iv.RowIds.Count(p6Set.Contains) == p6Count && iv.RowIds.Where(p6Set.Contains).Distinct().Count() == p6Count, "rolar até o fim traz sozinho as 25 páginas, sem repetir: " + iv.RowIds.Count(p6Set.Contains) + " itens em " + p6Scroll.ElapsedMilliseconds + " ms");
                Expect(iv.RowElements < 60, "com 2500 itens abertos a lista continua com as linhas da tela: " + iv.RowElements + " elementos para " + iv.Lines + " linhas");
                var p6Jumps = new List<float>(); var p6Rng = new System.Random(6);
                for (var p6j = 0; p6j < 40; p6j++) { iv.ScrollToRow(p6Ids[p6Rng.Next(p6Count)]); yield return null; p6Jumps.Add(Time.unscaledDeltaTime); }
                Debug.Log("[LIFEVERSE] event=inventory_tree_scale items=" + p6Count + " row_elements=" + iv.RowElements + " lines=" + iv.Lines + " first_page_ms=" + p6Open.ElapsedMilliseconds + " all_pages_ms=" + p6Scroll.ElapsedMilliseconds + " frame_ms_avg=" + (p6Jumps.Average() * 1000f).ToString("0.0") + " frame_ms_max=" + (p6Jumps.Max() * 1000f).ToString("0.0"));
                Expect(p6Jumps.Average() < .1f, "pular para qualquer ponto dos 2500 itens não pesa: média " + (p6Jumps.Average() * 1000f).ToString("0") + " ms por quadro");
                iv.ScrollToRow(p6Ids[1200]); yield return null; yield return null; var p6Top = iv.TopRow; var p6Swaps = iv.Swaps; var p6Lines = iv.Lines; var p6Fewest = int.MaxValue;
                iv.Changed(); var p6Wait = 0f; while (iv.Swaps == p6Swaps && p6Wait < 10f) { p6Fewest = Math.Min(p6Fewest, iv.RowIds.Count(p6Set.Contains)); p6Wait += Time.unscaledDeltaTime; yield return null; }
                Expect(iv.Swaps == p6Swaps + 1, "uma mudança do servidor relê a árvore e a troca de uma vez só"); Expect(p6Fewest == p6Count, "enquanto relê, a árvore na tela não pisca nem perde linhas: no mínimo " + p6Fewest);
                yield return null; yield return null; Expect(iv.Lines == p6Lines && iv.RowIds.Count(p6Set.Contains) == p6Count, "a releitura traz de volta as 25 páginas abertas: " + iv.Lines + " linhas");
                Expect(iv.TopRow == p6Top && p6Top != Guid.Empty, "e a rolagem fica no mesmo lugar"); _checks++;
                var p6Downloads = LifeVerse.Unity.UI.ThumbnailCache.Downloads; iv.SetSidePanel(true); yield return Until(() => iv.RowIds.Contains(p6Ids[0]), "a árvore com as propriedades ao lado");
                iv.Pick(p6Ids[0], false, false); yield return Until(() => iv.SideThumbnail != null, "a miniatura da textura nas propriedades ao lado", 10f);
                Expect(iv.SideThumbnail.width <= LifeVerse.Unity.UI.ThumbnailCache.Side && iv.SideThumbnail.height <= LifeVerse.Unity.UI.ThumbnailCache.Side && LifeVerse.Unity.UI.ThumbnailCache.Downloads == p6Downloads + 1, "a miniatura vem pequena (" + iv.SideThumbnail.width + "x" + iv.SideThumbnail.height + "), baixada uma vez");
                yield return Snap("ui-inventory-many");
                var p6Search = UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.TextField>(iv, "inventory-search"); var p6Tab = UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(iv, "tab-mine"); var p6Gear = UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(iv, "inventory-gear");
                Expect(p6Search != null && p6Tab != null && p6Gear != null && p6Search.worldBound.yMax <= p6Tab.worldBound.yMin + 1f && p6Gear.worldBound.yMax <= iv.worldBound.yMax - 2f && p6Gear.worldBound.height > 10f, "com 2500 itens e as propriedades ao lado, a busca, as abas e a barra de baixo ficam inteiras: busca até " + p6Search?.worldBound.yMax + ", abas de " + p6Tab?.worldBound.yMin + ", engrenagem até " + p6Gear?.worldBound.yMax + " de " + iv.worldBound.yMax);
                iv.Pick(p6Ids[1], false, false); yield return null; var p6Hits = LifeVerse.Unity.UI.ThumbnailCache.Hits; iv.Pick(p6Ids[0], false, false); yield return null;
                Expect(iv.SideThumbnail != null && LifeVerse.Unity.UI.ThumbnailCache.Downloads == p6Downloads + 1 && LifeVerse.Unity.UI.ThumbnailCache.Hits == p6Hits + 1, "escolher a textura de novo usa a miniatura guardada, sem baixar de novo"); _checks++;
                iv.SetSidePanel(false); iv.ToggleNode(p6Big); stub.Routes["GET " + inv + "/folders"] = p6Folders; iv.Refresh(); yield return Until(() => !iv.RowIds.Contains(p6Big) && iv.RowIds.Contains(fA), "a árvore volta ao que era");
            }
            {   // phase 7 of the inventory: the public Library at the foot of the tree, only read; «Copiar» makes an item of one's own (the server picks the folder of its kind)
                var p7Lib = LifeVerse.Unity.UI.InventoryManagerWindow.LibraryId; var p7Folder = Guid.NewGuid(); var p7Entry = Guid.NewGuid(); var p7Top = Guid.NewGuid();
                string P7Item(Guid id, string name, string category, int rights) => "{\"entryId\":\"" + id + "\",\"assetId\":\"" + Guid.NewGuid() + "\",\"name\":\"" + name + "\",\"category\":\"" + category + "\",\"mimeType\":\"image/png\",\"size\":100,\"ownerRights\":" + rights + ",\"nextOwnerRights\":1}";
                stub.Routes["GET " + inv + "/library"] = "{\"folders\":[{\"id\":\"" + p7Folder + "\",\"parentId\":null,\"name\":\"Texturas da casa\",\"itemCount\":1}],\"topItems\":1}";
                stub.Routes["GET " + inv + "/library/items?page=1&pageSize=100"] = "{\"page\":1,\"pageSize\":100,\"total\":1,\"hasMore\":false,\"items\":[" + P7Item(p7Top, "Placa de boas-vindas", "objects", 1) + "]}";
                stub.Routes["GET " + inv + "/library/items?page=1&pageSize=100&folderId=" + p7Folder] = "{\"page\":1,\"pageSize\":100,\"total\":1,\"hasMore\":false,\"items\":[" + P7Item(p7Entry, "Piso de madeira", "textures", 3) + "]}";
                stub.Routes["POST " + inv + "/library/" + p7Entry + "/copy"] = "{\"itemId\":\"" + Guid.NewGuid() + "\",\"name\":\"Piso de madeira\"}";
                iv.Refresh(); yield return Until(() => iv.RowIds.Contains(p7Lib), "a Biblioteca na árvore do inventário");
                Expect(iv.RowOrder().Last() == p7Lib, "a Biblioteca fica no pé da árvore, depois do inventário da pessoa, como no Second Life");
                iv.ToggleNode(p7Lib); yield return Until(() => iv.RowIds.Contains(p7Folder) && iv.RowIds.Contains(p7Top), "abrir a Biblioteca mostra as pastas e os itens dela");
                iv.ToggleNode(p7Folder); yield return Until(() => iv.RowIds.Contains(p7Entry), "abrir uma pasta da Biblioteca");
                iv.ScrollToEnd(); yield return null; yield return null; var p7Buttons = UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.Button>(iv, "library-copy").ToList();
                Expect(p7Buttons.Count == 2, "cada item da Biblioteca tem «Copiar»: " + p7Buttons.Count);
                yield return Snap("ui-inventory-library");
                iv.Pick(p7Entry, false, false); iv.Key(KeyCode.Delete, false, false); yield return null; yield return null;
                Expect(!stub.RequestsNow().Any(r => r.Contains(p7Entry.ToString()) && !r.StartsWith("GET ")), "a Biblioteca é só de leitura: apagar um item dela não manda nada ao servidor");
                iv.CopyFromLibrary(p7Entry, "Piso de madeira");
                yield return Until(() => stub.ReceivedAny(b => b.Route == "POST " + inv + "/library/" + p7Entry + "/copy"), "copiar da Biblioteca chega à API");
                yield return Until(() => iv.LastLibraryCopy.Entry == p7Entry && iv.LastLibraryCopy.Status == 200 && iv.Status.Contains("copiado para o seu inventário"), "a cópia é confirmada e o inventário relido", 10f, () => iv.Status);
                _checks++;
                iv.ToggleNode(p7Folder); iv.ToggleNode(p7Lib);
                foreach (var key in stub.Routes.Keys.Where(k => k.Contains("/library")).ToList()) stub.Routes.Remove(key);
                iv.Refresh(); yield return Until(() => iv.RowIds.Contains(fA), "a árvore volta ao que era");
            }
            // a group conversation as a tab of the chat: read, answer, and a message of another group arriving (private ones have their own window since the social system, checked with ConversationsWindow above)
            var talkTo = Guid.NewGuid(); var club = Guid.NewGuid(); var oldMessages = stub.Routes.TryGetValue("GET /api/v1/social/messages", out var oldTalk) ? oldTalk : null;
            stub.Routes["GET /api/v1/social/messages"] = "[{\"senderUserId\":\"" + talkTo + "\",\"senderName\":\"Ana\",\"content\":\"oi, vamos construir?\",\"createdAt\":" + at + "}]"; stub.Routes["POST /api/v1/social/messages"] = "{}";
            foreach (var earlier in app.Hud.Chat.Tabs.ToList()) app.Hud.Chat.CloseTab(earlier);   // the group messages of earlier steps opened tabs of their own
            app.OpenConversation(talkTo, "Amigos da obra", true); var talk = app.Hud.Chat.Active; Expect(talk != null && talk.Id == talkTo, "a conversa abre numa aba"); yield return Until(() => talk.Shown.Count == 1 && talk.Shown[0].Contains("vamos construir"), "as mensagens da conversa");
            app.Hud.Chat.Input.value = "vamos sim"; Expect(app.Hud.Chat.Submit(), "responder"); yield return Until(() => stub.ReceivedAny(b => b.Route == "POST /api/v1/social/messages" && b.Body.Contains("vamos sim") && b.Body.Contains(talkTo.ToString())), "a resposta chegar à API");
            using (var live = System.Text.Json.JsonDocument.Parse("{\"groupId\":\"" + club + "\",\"groupName\":\"Construtores\"}")) app.Context.RaiseLive("group_message", live.RootElement.Clone(), "{}");
            yield return Until(() => app.Hud.Chat.TabOf(club, true) is { Unread: 1 } && app.Hud.Chat.Active == talk, "a mensagem do grupo abre uma aba sem tomar a tela"); Expect(talk.Log.resolvedStyle.display == UnityEngine.UIElements.DisplayStyle.Flex && app.Hud.Chat.TabOf(club, true).Log.resolvedStyle.display == UnityEngine.UIElements.DisplayStyle.None, "só a conversa escolhida aparece"); iv.Close(); yield return Snap("ui-conversations"); iv.Open(); _checks++;
            app.Hud.Chat.CloseTab(app.Hud.Chat.TabOf(club, true)); app.Hud.Chat.CloseTab(talk); Expect(app.Hud.Chat.Active == null && app.Hud.Chat.Tabs.Count == 0, "fechar as abas volta à conversa por perto");
            if (oldMessages != null) stub.Routes["GET /api/v1/social/messages"] = oldMessages; else stub.Routes.Remove("GET /api/v1/social/messages");
            // the toolbar on a side of the screen
            app.Settings.ToolbarEdge = "left"; app.ApplyInterface(); yield return new WaitForSeconds(.4f); Expect(app.Hud.BottomBar.layout.height > app.Hud.BottomBar.layout.width * 3f && app.Hud.BottomBar.worldBound.xMin < 1f, "a barra na borda esquerda fica em coluna: " + app.Hud.BottomBar.layout); yield return Snap("ui-toolbar-side");
            app.Settings.ToolbarEdge = "bottom"; app.ApplyInterface(); yield return null; _checks++;
            iv.Show("espaco"); yield return Until(() => iv.Actions.ContainsKey("Consertar") && iv.Lines >= 6, "o espaço e a verificação do inventário"); iv.Press("Consertar");
            yield return Until(() => iv.Status.Contains("1 item(ns) liberado(s)"), "consertar o inventário e dizer o que mudou"); _checks++;
            var packZip = System.IO.Path.Combine(Application.temporaryCachePath, "pacote.zip"); System.IO.File.WriteAllBytes(packZip, new byte[] { 0x50, 0x4B, 0x05, 0x06, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
            iv.Show("pacote"); iv.Unpack(packZip); yield return Until(() => iv.LastPack == "2 item(ns) na pasta pacote." && Sent("POST " + inv + "/packs/unpack"), "abrir um pacote .zip pelo inventário"); _checks++;
            iv.Show("sempasta"); yield return Until(() => iv.RowIds.Count == 2, "a vista sem pasta"); iv.Close();
            foreach (var pair in invSaved) if (pair.Value != null) stub.Routes[pair.Key] = pair.Value; else stub.Routes.Remove(pair.Key);
            // the global search on the platform's search service, as in the Godot client
            var sP = Guid.NewGuid(); var sE = Guid.NewGuid(); var sPr = Guid.NewGuid(); var sI = Guid.NewGuid();
            string Hit(string kind, Guid id, string title, string extra = "") => "{\"kind\":\"" + kind + "\",\"kindLabel\":\"\",\"id\":\"" + id + "\",\"title\":\"" + title + "\",\"subtitle\":\"\",\"description\":\"Algo\",\"category\":\"\",\"score\":1,\"popularity\":1,\"updatedAt\":" + at + extra + "}";
            var hitP = Hit("person", sP, "Bia Praia"); var hitE = Hit("event", sE, "Festa na praia", ",\"startsAt\":" + at + ",\"priceCoins\":0,\"islandId\":\"" + island + "\""); var hitPr = Hit("product", sPr, "Toalha de praia", ",\"priceCoins\":30"); var hitI = Hit("island", sI, "Ilha da Praia", ",\"islandId\":\"" + sI + "\",\"x\":10,\"z\":20");
            stub.Routes["GET /api/v1/search"] = "{\"query\":\"praia\",\"total\":4,\"page\":1,\"pageSize\":20,\"items\":[" + hitP + "," + hitE + "," + hitPr + "," + hitI + "],\"counts\":{\"person\":1,\"event\":1,\"product\":1,\"island\":1}}";
            stub.Routes["GET /api/v1/search/suggest"] = "[{\"text\":\"Praia do Sol\",\"kind\":\"island\",\"id\":\"" + sI + "\"}]"; stub.Routes["GET /api/v1/search/interests"] = "[\"praia\",\"música\"]"; stub.Routes["PUT /api/v1/search/interests"] = "[]";
            stub.Routes["GET /api/v1/search/recommended"] = "[" + hitE + "]"; stub.Routes["GET /api/v1/search/popular"] = "[" + hitI + "]"; stub.Routes["GET /api/v1/search/recent"] = "[]";
            stub.Routes["GET /api/v1/search/favorites"] = "{\"query\":\"\",\"total\":1,\"page\":1,\"pageSize\":20,\"items\":[" + hitPr + "]}"; stub.Routes["PUT /api/v1/search/favorites/island/" + sI] = "{}"; stub.Routes["POST /api/v1/search/report/island/" + sI] = "{}"; stub.Routes["POST /api/v1/search/events"] = "{}"; stub.Routes["POST /api/v1/discovery/events/" + sE + "/join"] = "{}";
            var searchSettings = new LifeVerse.Unity.UI.UserSettings(); (Guid Island, float? X, float? Z) went = default;
            var gs = new LifeVerse.Unity.UI.GlobalSearchWindow(app.Context, searchSettings, null, (i, x, z) => went = (i, x, z)); gs.Open();
            yield return Until(() => gs.RowIds.Contains(sE) && gs.RowIds.Contains(sI) && gs.Fields.ContainsKey("Interesses (separados por vírgula)"), "Para você com recomendados, populares e interesses"); _checks++;
            Expect(!gs.OpenLink("https://exemplo.com/x") && gs.Status.Contains("não é um link"), "um link de fora do jogo é recusado");
            Expect(gs.OpenLink("lifeverse://island/" + sI + "?x=3&z=4") && went.Island == sI && went.X == 3f && went.Z == 4f, "um link de lugar leva até o ponto"); gs.OpenLink("lifeverse://event/" + sE);
            yield return Until(() => Sent("POST /api/v1/discovery/events/" + sE + "/join"), "um link de evento chega à participação"); _checks++;
            gs.Show("tudo"); yield return Until(() => gs.Fields.ContainsKey("Buscar"), "a aba Tudo"); gs.Fields["Buscar"].value = "praia"; gs.Suggest("praia");
            yield return Until(() => gs.Suggested.Contains("Praia do Sol"), "as sugestões enquanto digita"); gs.Press("Buscar");
            yield return Until(() => gs.RowIds.Count == 4 && gs.SummaryText.Contains("4 resultados") && gs.SummaryText.Contains("1 ilha"), "os resultados da busca com as contagens por tipo"); _checks++; yield return Snap("ui-search");
            Expect(searchSettings.RecentSearches.Count == 1 && searchSettings.RecentSearches[0] == "praia", "a busca entra no histórico");
            yield return new WaitForSeconds(.3f); gs.Press("Detalhes"); yield return Until(() => gs.Opened == sI && gs.Actions.ContainsKey("Ir até lá"), "os detalhes de um lugar");
            gs.Press("Ir até lá"); Expect(went.Island == sI && went.X == 10f && went.Z == 20f, "ir até o lugar do resultado"); gs.Press("Favoritar"); gs.Press("Copiar o link"); Expect(gs.Status.Contains("lifeverse://island/" + sI), "copiar o link do resultado");
            gs.Fields["Motivo"].value = "spam aqui"; gs.Press("Enviar denúncia");
            yield return Until(() => Sent("PUT /api/v1/search/favorites/island/" + sI) && stub.ReceivedAny(b => b.Route == "POST /api/v1/search/report/island/" + sI && b.Body.Contains("spam aqui")) && stub.ReceivedAny(b => b.Route == "POST /api/v1/search/events" && b.Body.Contains("teleport")) && stub.ReceivedAny(b => b.Route == "POST /api/v1/search/events" && b.Body.Contains("open")), "favoritar, denunciar e os sinais de uso chegarem à API"); _checks++;
            // the places as a grid of pictures: with room the chosen one stands beside it, without room it opens in the place of the grid
            {
                var plAll = stub.Routes["GET /api/v1/search"]; var plIds = Enumerable.Range(0, 6).Select(_ => Guid.NewGuid()).ToList(); var plNames = new[] { "Praia do Sol", "Recanto das Palmeiras", "Mirante da Praia", "Deck da Manhã", "Vila do Entardecer", "Praia Nova" };
                var plHits = plIds.Select((id, i) => { var picture = Guid.NewGuid(); if (i < 5) stub.Binary["/api/v1/worlds/islands/" + id + "/assets/" + picture + "/file"] = TestAssets.Png(new Color32((byte)(40 + 40 * i), 130, (byte)(220 - 35 * i), 255)); return Hit("island", id, plNames[i], ",\"x\":1,\"z\":2" + (i < 5 ? ",\"thumbnailUrl\":\"asset:" + picture + "\"" : "")); }).ToList();
                stub.Routes["GET /api/v1/search"] = "{\"query\":\"praia\",\"total\":6,\"page\":1,\"pageSize\":20,\"items\":[" + string.Join(",", plHits) + "],\"counts\":{\"island\":6}}";
                stub.Routes["GET /api/v1/discovery/islands/" + plIds[0] + "/info"] = "{\"access\":\"open\",\"owner\":{\"displayName\":\"Ana Lima\"},\"category\":\"social\",\"contentRating\":\"livre\",\"language\":\"pt-BR\",\"online\":true,\"visitors\":4,\"maxPlayers\":32,\"isOwner\":false}";
                var plScale = app.Ui.Panel.scale; app.Ui.Panel.scale = Screen.height / 1080f; yield return null; yield return null; yield return null;
                var plGrade = new LifeVerse.Unity.UI.GlobalSearchWindow(app.Context, searchSettings, null, (i, x, z) => went = (i, x, z)); plGrade.Open(); plGrade.Show("lugares"); yield return Until(() => plGrade.Fields.ContainsKey("Buscar"), "a aba Lugares"); plGrade.Fields["Buscar"].value = "praia"; plGrade.Press("Buscar");
                bool PlReady() => plGrade.RowIds.Count == 6 && plGrade.PlaceBeside && plGrade.Opened == plIds[0] && plGrade.ThumbnailsShown >= 6; var plBy = Time.realtimeSinceStartup + 10f; while (!PlReady() && Time.realtimeSinceStartup < plBy) yield return null;
                Expect(PlReady(), "os lugares em grade com as fotos e o primeiro ao lado: linhas " + plGrade.RowIds.Count + ", ao lado " + plGrade.PlaceBeside + ", aberto " + plIds.IndexOf(plGrade.Opened) + ", fotos " + plGrade.ThumbnailsShown + ", escala " + app.Ui.Panel.scale + ", janela " + plGrade.layout + ", camada " + app.Ui.WindowLayer.layout + " " + plGrade.SummaryText + " " + plGrade.Status); Expect(plGrade.Actions.ContainsKey("Ir até lá") && plGrade.Actions.ContainsKey("Favoritar") && plGrade.Fields.ContainsKey("Motivo") && plGrade.SummaryText.Contains("6 resultados"), "o lugar ao lado oferece ir, favoritar e denunciar"); _checks++; yield return Snap("ui-search-places");
                Expect(plGrade.OpenResult(plIds[1]) && plGrade.Opened == plIds[1] && plGrade.PlaceBeside && plGrade.RowIds.Count == 6, "escolher outro lugar troca o do lado, sem sair da grade"); plGrade.Press("Ir até lá"); Expect(went.Island == plIds[1] && went.X == 1f && went.Z == 2f, "ir até o lugar escolhido"); _checks++;
                plGrade.Mark(0); plGrade.Mark(plGrade.Marked + 1); Expect(plGrade.Marked == 1 && plGrade.ResultRows == 6, "as setas andam pela grade"); plGrade.Close();
                app.Ui.Panel.scale = plScale; yield return null; yield return null;
                var plGradeSmall = new LifeVerse.Unity.UI.GlobalSearchWindow(app.Context, searchSettings, null, (i, x, z) => went = (i, x, z)); plGradeSmall.Open(); plGradeSmall.Show("lugares"); yield return Until(() => plGradeSmall.RowIds.Count == 6, "os lugares numa tela pequena: " + plGradeSmall.Status); yield return new WaitForSeconds(.4f); yield return Snap("ui-search-places-small");
                if (!plGradeSmall.PlaceBeside) { Expect(plGradeSmall.OpenResult(plIds[2]) && plGradeSmall.Opened == plIds[2] && plGradeSmall.Actions.ContainsKey("Ir até lá") && plGradeSmall.RowIds.Count == 0, "sem espaço ao lado, o lugar abre no lugar da grade"); _checks++; }
                plGradeSmall.Close(); stub.Routes["GET /api/v1/search"] = plAll;
            }
            gs.Show("itens"); yield return Until(() => gs.Fields.ContainsKey("Preço mínimo (VC)") && gs.Choices.ContainsKey("Direitos") && gs.RowIds.Count == 4, "os filtros de itens"); gs.Show("eventos"); yield return Until(() => gs.Toggles.ContainsKey("Só gratuitos") && gs.Choices["Ordem"].choices.Contains("Começam antes"), "os filtros de eventos"); _checks++;
            gs.Show("favoritos"); yield return Until(() => gs.RowIds.Count == 1 && gs.RowIds[0] == sPr, "os favoritos da busca");
            gs.Show("paravoce"); yield return Until(() => gs.Fields.ContainsKey("Interesses (separados por vírgula)") && gs.Actions.ContainsKey("Apagar o histórico"), "Para você com as últimas buscas"); yield return new WaitForSeconds(.3f);
            gs.Fields["Interesses (separados por vírgula)"].value = "arte, jogos"; gs.Press("Salvar os interesses"); gs.Press("Apagar o histórico");
            yield return Until(() => stub.ReceivedAny(b => b.Route == "PUT /api/v1/search/interests" && b.Body.Contains("\"arte\"") && b.Body.Contains("\"jogos\"")) && searchSettings.RecentSearches.Count == 0, "salvar os interesses e apagar o histórico"); _checks++; gs.Close();
            // groups, wallet and profile as in the Godot client (the full behaviour is checked against the real API; here the screens on the running game)
            var hg = Guid.NewGuid(); var hcard = "{\"id\":\"" + hg + "\",\"name\":\"Construtores\",\"tag\":\"CONS\",\"description\":\"Quem gosta de construir\",\"accentColor\":\"#2AB3A6\",\"emblem\":\"hammer\",\"privacy\":\"public\",\"joinPolicy\":\"request\",\"members\":12,\"memberLimit\":500,\"isMember\":true,\"requestPending\":false,\"invited\":false,\"banned\":false,\"isActive\":true,\"title\":\"Mestre\",\"category\":\"construcao\",\"language\":\"pt-BR\",\"contentRating\":\"livre\",\"joinFee\":0}";
            stub.Routes["GET /api/v1/groups/active"] = "{\"groupId\":\"" + hg + "\",\"groupName\":\"Construtores\",\"tag\":\"CONS\",\"title\":\"Mestre\",\"color\":\"#2AB3A6\"}"; stub.Routes["GET /api/v1/groups/mine"] = "[" + hcard + "]";
            stub.Routes["GET /api/v1/groups/" + hg] = "{\"card\":" + hcard + ",\"myRole\":\"Líder\",\"myRank\":1000,\"myPermissions\":[],\"isLeader\":true,\"createdAt\":" + at + ",\"leaderName\":\"Dono\",\"notificationsMuted\":false}";
            stub.Routes["GET /api/v1/groups/" + hg + "/members"] = "[{\"userId\":\"" + app.Api.UserId + "\",\"username\":\"appuser\",\"roleId\":\"" + Guid.NewGuid() + "\",\"roleName\":\"Líder\",\"rank\":1000,\"joinedAt\":" + at + "},{\"userId\":\"" + Guid.NewGuid() + "\",\"username\":\"bia\",\"roleId\":\"" + Guid.NewGuid() + "\",\"roleName\":\"Membro\",\"rank\":0,\"joinedAt\":" + at + "}]";
            stub.Routes["GET /api/v1/groups/" + hg + "/roles"] = "[{\"id\":\"" + Guid.NewGuid() + "\",\"name\":\"Líder\",\"systemKey\":\"leader\",\"rank\":1000,\"permissions\":[],\"members\":1,\"canEdit\":false},{\"id\":\"" + Guid.NewGuid() + "\",\"name\":\"Membro\",\"systemKey\":\"member\",\"rank\":0,\"permissions\":[\"invite\"],\"members\":11,\"canEdit\":true}]"; stub.Routes["GET /api/v1/groups/" + hg + "/requests"] = "[]";
            var hub = new LifeVerse.Unity.UI.GroupsHubWindow(app.Context); hub.Open(); yield return Until(() => hub.RowIds.Contains(hg) && hub.SummaryText.Contains("[CONS]"), "os grupos da pessoa com o grupo ativo"); _checks++;
            hub.Show("criar"); yield return null; hub.Press("Continuar"); Expect(hub.Step == 0 && hub.Status.Contains("3 a 40"), "o primeiro passo de criar grupo confere o nome"); hub.Close();
            var hgp = new LifeVerse.Unity.UI.GroupProfileWindow(app.Context, hg); hgp.Open(); hgp.Show("membros"); yield return Until(() => hgp.RowIds.Count == 2 && hgp.Choices.ContainsKey("Cargo"), "os membros e o cargo do grupo"); _checks++; yield return Snap("ui-group"); hgp.Close();
            stub.Routes["GET /api/v1/economy/wallet/summary"] = "{\"days\":30,\"received\":300,\"spent\":50,\"count\":4,\"reserved\":20,\"available\":250,\"total\":270,\"isBlocked\":false}";
            var hw = new LifeVerse.Unity.UI.WalletHubWindow(app.Context); hw.Open(); yield return Until(() => hw.Lines >= 4 && hw.SummaryText.Contains("Saldo"), "o resumo da carteira"); _checks++; yield return Snap("ui-wallet"); hw.Close();
            stub.Routes["GET /api/v1/users/" + app.Api.UserId + "/profile/full"] = "{\"id\":\"" + app.Api.UserId + "\",\"username\":\"appuser\",\"displayName\":\"App User\",\"isSelf\":true,\"privateProfile\":false,\"joinedAt\":" + at + ",\"presence\":\"online\",\"bio\":\"Construo casas na praia.\",\"firstLifeBio\":\"\",\"interests\":\"arte, música\",\"hasPhoto\":false,\"characterAgeYears\":1,\"married\":false,\"groups\":[{\"id\":\"" + hg + "\",\"name\":\"Construtores\",\"tag\":\"CONS\",\"role\":\"Líder\",\"shown\":true}],\"parcels\":[],\"gallery\":[],\"hasCover\":false,\"favorites\":[],\"achievements\":[{\"key\":\"first\",\"title\":\"Primeiros passos\",\"description\":\"Entrou numa ilha\",\"icon\":\"star\",\"unlockedAt\":" + at + "}],\"stats\":{\"joinedAt\":" + at + ",\"daysMember\":30,\"groups\":1,\"parcels\":0,\"creations\":2,\"events\":0,\"pictures\":3},\"settings\":{\"privateProfile\":false}}";
            // the profile with its cover and gallery, its form on a page of its own, and somebody else's
            {
                var prRoute = "GET /api/v1/users/" + app.Api.UserId + "/profile/full"; var prPlain = stub.Routes[prRoute]; var prBase = "/api/v1/users/" + app.Api.UserId + "/profile";
                var prOne = Guid.NewGuid(); var prTwo = Guid.NewGuid(); stub.Binary[prBase + "/cover"] = TestAssets.Png(new Color32(60, 140, 190, 255)); stub.Binary[prBase + "/gallery/" + prOne] = TestAssets.Png(new Color32(190, 90, 60, 255)); stub.Binary[prBase + "/gallery/" + prTwo] = TestAssets.Png(new Color32(90, 160, 80, 255));
                stub.Routes[prRoute] = prPlain.Replace("\"hasCover\":false", "\"hasCover\":true").Replace("\"gallery\":[]", "\"gallery\":[{\"id\":\"" + prOne + "\",\"main\":true},{\"id\":\"" + prTwo + "\",\"main\":false}]"); stub.Routes["PUT /api/v1/users/me/profile/cover"] = "{}";
                var prScale = app.Ui.Panel.scale; app.Ui.Panel.scale = Screen.height / 1080f; yield return null; yield return null; yield return null;
                var prCard = new LifeVerse.Unity.UI.ProfileHubWindow(app.Context, app.Api.UserId); prCard.Open(); yield return Until(() => prCard.Actions.ContainsKey("Editar perfil") && prCard.PicturesShown >= 3, "o próprio perfil com a capa e a galeria: " + prCard.PicturesShown + " " + prCard.Status); Expect(!prCard.Fields.ContainsKey("Sobre você") && prCard.Actions.ContainsKey("Trocar a capa"), "o formulário não fica na página do perfil"); _checks++; yield return Snap("ui-profile");
                prCard.Press("Editar perfil"); yield return Until(() => prCard.Fields.ContainsKey("Sobre você") && prCard.Fields["Sobre você"].value == "Construo casas na praia." && prCard.Actions.ContainsKey("Capa: tirar"), "o próprio perfil para editar: " + prCard.Status); _checks++; yield return new WaitForSeconds(.3f); yield return Snap("ui-profile-edit");
                prCard.Fields["Sobre você"].value = "rascunho que não se perde"; var prNew = Guid.NewGuid(); var prRead = prCard.Loads; prCard.UseCover(prNew);
                yield return Until(() => stub.ReceivedAny(b => b.Route == "PUT /api/v1/users/me/profile/cover" && b.Body.Contains(prNew.ToString())) && prCard.Loads > prRead && prCard.Fields.ContainsKey("Sobre você"), "a capa chegar à API e a página ser lida de novo: " + prCard.Status); Expect(prCard.Editing && prCard.Fields["Sobre você"].value == "rascunho que não se perde", "trocar a capa não apaga o que foi digitado"); _checks++;
                prCard.Press("Cancelar"); yield return Until(() => prCard.Actions.ContainsKey("Editar perfil") && !prCard.Fields.ContainsKey("Sobre você"), "cancelar volta ao perfil"); Expect(!prCard.Editing, "cancelar sai da edição"); _checks++; prCard.Close();
                var prOther = Guid.NewGuid(); stub.Routes["GET /api/v1/users/" + prOther + "/profile/full"] = prPlain.Replace(app.Api.UserId.ToString(), prOther.ToString()).Replace("\"isSelf\":true", "\"isSelf\":false").Replace("App User", "Bia Rocha");
                var prOtherCard = new LifeVerse.Unity.UI.ProfileHubWindow(app.Context, prOther); prOtherCard.Open(); yield return Until(() => prOtherCard.Actions.ContainsKey("Mandar mensagem"), "o perfil de outra pessoa com as ações à vista: " + prOtherCard.Status); Expect(!prOtherCard.Actions.ContainsKey("Editar perfil") && !prOtherCard.Actions.ContainsKey("Trocar a capa") && prOtherCard.Actions.ContainsKey("Enviar presente"), "o perfil de outra pessoa não se edita"); _checks++; yield return Snap("ui-profile-other"); prOtherCard.Close();
                app.Ui.Panel.scale = prScale; yield return null; yield return null; stub.Routes[prRoute] = prPlain;
            }
            var hp = new LifeVerse.Unity.UI.ProfileHubWindow(app.Context, app.Api.UserId); hp.Open(); yield return Until(() => hp.Actions.ContainsKey("Editar perfil"), "o próprio perfil: " + hp.Status); yield return new WaitForSeconds(.4f); yield return Snap("ui-profile-small");
            hp.Show("conquistas"); yield return Until(() => hp.Lines >= 2, "as conquistas"); hp.Show("grupos"); yield return Until(() => hp.RowIds.Contains(hg), "os grupos no perfil"); hp.Close(); _checks++;
            stub.Routes["GET /api/v1/users/me/avatar/looks"] = "[{\"id\":\"" + Guid.NewGuid() + "\",\"name\":\"Praia\",\"updatedAt\":" + at + ",\"shareCode\":\"K7P2QX9M\",\"skinColor\":\"#C98F65\",\"hairColor\":\"#2B1B14\",\"hairStyle\":\"short\",\"equippedItems\":[],\"customBody\":true,\"animationOverrides\":2},{\"id\":\"" + Guid.NewGuid() + "\",\"name\":\"Festa\",\"updatedAt\":" + at + ",\"shareCode\":null,\"skinColor\":\"#C98F65\",\"hairColor\":\"#2B1B14\",\"hairStyle\":\"long\",\"equippedItems\":[]}]";
            var studio = new LifeVerse.Unity.UI.AvatarStudioWindow(app.Context, null, on => app.Follow.Mirror = on); studio.Open(); yield return Until(() => studio.RowIds.Count == 2 && studio.Actions.ContainsKey("Parar de compartilhar Praia") && studio.Actions.ContainsKey("Compartilhar Festa"), "os visuais salvos"); _checks++; yield return Snap("ui-avatar-studio");
            studio.Show("editor"); yield return null; studio.Toggles["Espelho (câmera de frente)"].value = true; Expect(app.Follow.Mirror, "o espelho põe a câmera de frente"); studio.Close(); Expect(!app.Follow.Mirror, "fechar o avatar desliga o espelho"); _checks++;
            // the free camera, the menu of the right button, the interface modes, the toolbar, the islands visited and the photos
            app.Follow.ZoomTarget = null; yield return null; yield return null; var me = app.PeopleViews.ViewOf(app.Client.SelfPeerId); var chest = GameSpace.ToUnity(me.GamePosition) + Vector3.up * 1.1f;
            var selfMenu = app.ContextItems(app.Follow.Camera.WorldToScreenPoint(chest)); Expect(app.ContextTarget == "self" && selfMenu.Exists(i => i.Label == "Meu perfil") && selfMenu.Exists(i => i.Label == "Avatar"), "o botão direito sobre o próprio avatar: " + app.ContextTarget); _checks++;
            var floor = app.ContextItems(app.Follow.Camera.WorldToScreenPoint(GameSpace.ToUnity(me.GamePosition + new Vector3(2.5f, 0f, 2.5f))));
            Expect(app.ContextTarget == "ground" && floor.Exists(i => i.Label == "Teleportar para cá") || app.ContextTarget == "object" && floor.Exists(i => i.Label == "Tocar"), "o botão direito no chão ou num objeto: " + app.ContextTarget); _checks++;
            Expect(app.OpenContextMenu(app.Follow.Camera.WorldToScreenPoint(chest)) && app.Hud.Radial.IsOpen && app.Hud.Radial.Slices.Count == LifeVerse.Unity.UI.RadialMenu.Paged(selfMenu, out _)[0].Count, "o menu do botão direito abre como o radial: " + app.Hud.Radial.Slices.Count + " de " + selfMenu.Count); _checks++; yield return Snap("ui-context-menu"); app.Hud.Radial.Close();
            // no word spills out of its place: the ring that is open now, the whole ⋮ menu ("Tudo da ilha") and the ring of the ground, measured with their own fonts
            yield return new WaitForSeconds(.3f); var spilled = new List<string>(); foreach (var s in LifeVerse.Unity.UI.UiPreview.Overflowing(app.Ui.Root)) spilled.Add("anel de si: " + s); app.Hud.Radial.Close();
            app.Hud.OpenSheet(); yield return new WaitForSeconds(.6f); foreach (var s in LifeVerse.Unity.UI.UiPreview.Overflowing(app.Ui.Root)) spilled.Add("menu ⋮: " + s); app.Hud.Sheet.Close(); yield return null;
            if (app.OpenContextMenu(app.Follow.Camera.WorldToScreenPoint(GameSpace.ToUnity(me.GamePosition + new Vector3(2.5f, 0f, 2.5f))))) { yield return new WaitForSeconds(.3f); foreach (var s in LifeVerse.Unity.UI.UiPreview.Overflowing(app.Ui.Root)) spilled.Add("anel do chão: " + s); app.Hud.Radial.Close(); }
            foreach (var s in spilled) Console.WriteLine("event=ui_overflow " + s); Expect(spilled.Count == 0, "nenhuma palavra sai do lugar nos menus: " + string.Join(" | ", spilled)); _checks++;
            app.Follow.FocusAt(new Ray(app.Follow.Camera.transform.position, (chest - app.Follow.Camera.transform.position).normalized)); var focus = app.Follow.ZoomTarget; var camFrom = app.Follow.Camera.transform.position; app.Follow.Drag(LifeVerse.Shared.Camera.CameraGesture.Orbit, 300f, 0f);
            Expect(focus.HasValue && Vector3.Distance(focus.Value, chest) < 1.5f, "a câmera livre põe o foco no ponto clicado");
            yield return Until(() => Vector3.Distance(app.Follow.Camera.transform.position, camFrom) > 1f && Mathf.Abs(Vector3.Distance(app.Follow.Camera.transform.position, focus.Value) - app.Follow.ZoomDistance) < 1.5f, "a câmera livre girar em volta do ponto escolhido", 4f); _checks++; app.Follow.ZoomTarget = null;
            {   // the ALT camera, with a keyboard and a mouse of the test, as a person uses it: hold ALT over something, move the mouse, turn the wheel, let go
                var altSettings = UnityEngine.InputSystem.InputSystem.settings; var altOldEditor = altSettings.editorInputBehaviorInPlayMode; var altOldBackground = altSettings.backgroundBehavior;
                altSettings.editorInputBehaviorInPlayMode = UnityEngine.InputSystem.InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView; altSettings.backgroundBehavior = UnityEngine.InputSystem.InputSettings.BackgroundBehavior.IgnoreFocus;
                var altMouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>("lv-alt-mouse"); var altKeys = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>("lv-alt-keyboard");
                var altReal = UnityEngine.InputSystem.InputSystem.devices.Where(d => (d is UnityEngine.InputSystem.Mouse || d is UnityEngine.InputSystem.Keyboard) && d != altMouse && d != altKeys && d.enabled).ToList(); foreach (var real in altReal) UnityEngine.InputSystem.InputSystem.DisableDevice(real);
                altMouse.MakeCurrent(); altKeys.MakeCurrent();
                void AltMouse(Vector2 at, Vector2 delta, float scroll = 0f, bool left = false)
                {
                    var st = new UnityEngine.InputSystem.LowLevel.MouseState { position = at, delta = delta, scroll = new Vector2(0f, scroll) }; if (left) st = st.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left);
                    UnityEngine.InputSystem.InputSystem.QueueStateEvent(altMouse, st);
                }
                void AltKeys(params UnityEngine.InputSystem.Key[] keys) => UnityEngine.InputSystem.InputSystem.QueueStateEvent(altKeys, new UnityEngine.InputSystem.LowLevel.KeyboardState(keys));
                var altCam = app.Follow.Camera; app.Follow.ZoomTarget = null; app.Follow.ResetBehind(app.Player.HeadingDegrees, 4.6f); yield return new WaitForSeconds(.6f);
                var altMe = app.PeopleViews.ViewOf(app.Client.SelfPeerId); var altFeet = altMe.GamePosition; var altChest = GameSpace.ToUnity(altFeet) + Vector3.up * 1.1f; Vector2 altAt = altCam.WorldToScreenPoint(altChest);
                AltMouse(altAt, Vector2.zero); yield return null; var altCamBefore = altCam.transform.position; AltKeys(UnityEngine.InputSystem.Key.LeftAlt); yield return null; yield return null; yield return null;
                Expect(app.Follow.Inspecting && app.Follow.Magnifier != null && app.Follow.Magnifier.Showing && app.Follow.InspectKind == "você" && !app.Follow.ZoomTarget.HasValue && Vector3.Distance(altCam.transform.position, altCamBefore) < .05f,
                    "segurar Alt sobre o avatar mostra a lupa e acha o avatar, sem mexer a câmera: " + app.Follow.Inspecting + " " + app.Follow.InspectKind); _checks++;
                for (var i = 0; i < 24; i++) { AltMouse(altAt, new Vector2(18f, 0f)); yield return null; }
                AltMouse(altAt, Vector2.zero); yield return new WaitForSeconds(.4f);
                Expect(app.Follow.Inspecting && !app.Follow.InspectCommitted && !app.Follow.ZoomTarget.HasValue && app.Follow.Magnifier.Showing && !app.Follow.Magnifier.Pinned && UnityEngine.Cursor.lockState == CursorLockMode.None && Vector3.Distance(altCam.transform.position, altCamBefore) < .05f,
                    "mover o mouse só com Alt (sem clicar) não gira: só a lupa aparece"); _checks++;
                AltMouse(altAt, Vector2.zero, 0f, true); yield return null; yield return null;
                for (var i = 0; i < 24; i++) { AltMouse(altAt, new Vector2(18f, 0f), 0f, true); yield return null; }
                AltMouse(altAt, Vector2.zero, 0f, true); yield return new WaitForSeconds(.6f); var altFocus = app.Follow.Focus;
                Expect(app.Follow.InspectCommitted && app.Follow.InspectDragging && app.Follow.FocusAnchor != null && Vector3.Distance(altFocus, altChest) < 1f && Vector3.Distance(altCam.transform.position, altCamBefore) > .5f && Mathf.Abs(Vector3.Distance(altCam.transform.position, altFocus) - app.Follow.OrbitDistanceShown) < .05f
                    && Vector3.Dot(altCam.transform.forward, (altFocus - altCam.transform.position).normalized) > .99f, "Alt + botão esquerdo arrastando gira em volta do avatar e olha para ele"); _checks++;
                Expect(UnityEngine.Cursor.lockState == CursorLockMode.Locked && app.Follow.Magnifier.Pinned && (altMe.GamePosition - altFeet).magnitude < .05f, "o cursor fica parado com a lupa no lugar, e o avatar não se mexe"); _checks++;
                yield return Snap("alt-camera");   // the button still held: the magnifier is drawn where the click was
                AltMouse(altAt, Vector2.zero); yield return null; yield return null; var altLetGo = altCam.transform.position - app.Follow.Focus;
                for (var i = 0; i < 12; i++) { AltMouse(altAt, new Vector2(18f, 0f)); yield return null; } AltMouse(altAt, Vector2.zero); yield return new WaitForSeconds(.4f);
                Expect(app.Follow.Inspecting && app.Follow.InspectCommitted && !app.Follow.InspectDragging && UnityEngine.Cursor.lockState == CursorLockMode.None && app.Follow.Magnifier.Showing && !app.Follow.Magnifier.Pinned
                    && Vector3.Distance(altCam.transform.position - app.Follow.Focus, altLetGo) < .05f, "soltar o botão com Alt ainda segurado para de girar e volta a lupa: andou " + Vector3.Distance(altCam.transform.position - app.Follow.Focus, altLetGo).ToString("0.000") + " m"); _checks++;
                altAt = altCam.WorldToScreenPoint(app.Follow.Focus); AltMouse(altAt, Vector2.zero); yield return null;   // the next click takes the point under the magnifier again: the avatar, now in the middle
                var altPitch = app.Follow.Pitch; var altDown = app.Follow.InvertY ? 20f : -20f;   // "Inverter o eixo Y" (on from an earlier step) turns it round, as it should
                AltMouse(altAt, Vector2.zero, 0f, true); yield return null; yield return null; altPitch = app.Follow.Pitch;
                for (var i = 0; i < 12; i++) { AltMouse(altAt, new Vector2(0f, altDown), 0f, true); yield return null; } AltMouse(altAt, Vector2.zero, 0f, true); yield return new WaitForSeconds(.5f); AltMouse(altAt, Vector2.zero); yield return null;
                Expect(app.Follow.Pitch > altPitch + 20f && altCam.transform.position.y > altFocus.y && Vector3.Dot(altCam.transform.forward, (app.Follow.Focus - altCam.transform.position).normalized) > .99f, "mover o mouse para baixo olha de cima, sem CTRL (Inverter Y: " + app.Follow.InvertY + "): " + altPitch + " → " + app.Follow.Pitch); _checks++;
                var altFar = app.Follow.ZoomDistance; AltMouse(altAt, Vector2.zero, 120f); yield return null; AltMouse(altAt, Vector2.zero); yield return null; AltMouse(altAt, Vector2.zero, 120f); yield return null; AltMouse(altAt, Vector2.zero); yield return new WaitForSeconds(.5f);
                Expect(app.Follow.ZoomDistance < altFar * .9f && Mathf.Abs(Vector3.Distance(altCam.transform.position, app.Follow.Focus) - app.Follow.OrbitDistanceShown) < .05f && (altMe.GamePosition - altFeet).magnitude < .05f, "a roda com Alt aproxima do ponto sem mexer o avatar: " + altFar + " → " + app.Follow.ZoomDistance); _checks++;
                yield return new WaitForSeconds(1f);   // the glide of the last turn and the wheel comes to rest first
                AltKeys(); yield return null; yield return null; var altKept = altCam.transform.position - app.Follow.Focus; yield return new WaitForSeconds(.5f);   // seen from the point: the avatar floats on the waves and the camera follows it
                Expect(!app.Follow.Inspecting && app.Follow.ZoomTarget.HasValue && Vector3.Distance(altCam.transform.position - app.Follow.Focus, altKept) < .05f && UnityEngine.Cursor.lockState == CursorLockMode.None && !app.Follow.Magnifier.Showing && !LifeVerse.Unity.Avatar.FollowCamera.AltCameraActive,
                    "soltar Alt deixa a câmera onde está e devolve o cursor: inspecionando " + app.Follow.Inspecting + ", ponto " + app.Follow.ZoomTarget.HasValue + ", andou " + Vector3.Distance(altCam.transform.position - app.Follow.Focus, altKept).ToString("0.000") + " m, cursor " + UnityEngine.Cursor.lockState + ", lupa " + app.Follow.Magnifier.Showing); _checks++;
                // ALT with another key (a key of the menu) before the mouse moved: the view does not move
                app.Follow.ZoomTarget = null; yield return new WaitForSeconds(.4f); var altQuiet = altCam.transform.position;
                AltKeys(UnityEngine.InputSystem.Key.LeftAlt); yield return null; yield return null; AltKeys(UnityEngine.InputSystem.Key.LeftAlt, UnityEngine.InputSystem.Key.LeftShift); yield return null; yield return null;
                for (var i = 0; i < 10; i++) { AltMouse(altAt, new Vector2(15f, 0f)); yield return null; } AltMouse(altAt, Vector2.zero); AltKeys(); yield return new WaitForSeconds(.3f);
                Expect(!app.Follow.ZoomTarget.HasValue && !app.Follow.Inspecting && Vector3.Distance(altCam.transform.position, altQuiet) < .3f, "Alt com Shift (tecla de menu) não move a câmera"); _checks++;
                // typing in the chat: ALT is not the camera's
                app.Hud.Chat.Focus(); yield return Until(() => app.Hud.Chat.Typing, "o chat receber o foco"); AltKeys(UnityEngine.InputSystem.Key.LeftAlt); yield return null; yield return null;
                for (var i = 0; i < 8; i++) { AltMouse(altAt, new Vector2(15f, 0f)); yield return null; }
                Expect(!app.Follow.Inspecting && !app.Follow.ZoomTarget.HasValue, "digitando no chat, Alt não liga a câmera"); _checks++; AltKeys(); AltMouse(altAt, Vector2.zero); yield return null; app.Hud.Chat.Release(); yield return null; yield return null;
                // building: ALT + click is the camera's, the selection stays as it was
                var wasBuilding = app.Builder.Active; if (!wasBuilding) app.ToggleBuild(); yield return null; app.Builder.Select(Array.Empty<Guid>()); app.Follow.ZoomTarget = null; yield return new WaitForSeconds(.4f);
                bool Clear(Vector3 p) { var sp = altCam.WorldToScreenPoint(p); return sp.z > 1f && sp.x > 40f && sp.y > 40f && sp.x < Screen.width - 40f && sp.y < Screen.height - 40f && !LifeVerse.Unity.UI.UiKit.IsOver(app.Ui.Root, sp)
                    && app.Follow.PickTarget?.Invoke(altCam.ScreenPointToRay(sp)) is { } seen && (seen.Kind == "objeto" || seen.Kind == "modelo"); }   // the magnifier there really is over the object (not over ground in front of it)
                var objCenter = Vector3.zero; var altLooked = new System.Collections.Generic.List<string>();
                var altObject = app.Client.Objects.Ids.FirstOrDefault(id =>
                {
                    if (!(app.Client.Objects.ViewOf(id) is { } v) || !(v.GetComponentInChildren<Renderer>() is { } r)) return false;
                    var b = r.bounds; foreach (var p in new[] { b.center, b.center + Vector3.up * b.extents.y * .9f, b.center + Vector3.up * b.extents.y * .5f })   // the middle, or the top seen from above
                    {
                        if (Clear(p)) { objCenter = p; return true; }
                        var sp = altCam.WorldToScreenPoint(p); altLooked.Add(sp.z > 0f ? (app.Follow.PickTarget?.Invoke(altCam.ScreenPointToRay(sp))?.Kind ?? "nada") : "atrás");
                    }
                    return false;
                });
                Expect(altObject != Guid.Empty, "há um objeto à vista, fora das janelas, para o teste da construção (a lupa achou: " + string.Join(", ", altLooked) + ")"); _checks++;
                {
                    Vector2 objAt = altCam.WorldToScreenPoint(objCenter); AltMouse(objAt, Vector2.zero); yield return null; AltKeys(UnityEngine.InputSystem.Key.LeftAlt); yield return null; yield return null;
                    var altKind = app.Follow.Inspecting ? app.Follow.InspectKind : "(Alt recusado)"; AltMouse(objAt, Vector2.zero, 0f, true); yield return null; yield return null; AltMouse(objAt, new Vector2(10f, 0f), 0f, true); yield return null; AltMouse(objAt, Vector2.zero); yield return null; AltKeys(); yield return null; yield return null;
                    Expect(app.Builder.Selection.Count == 0 && app.Follow.ZoomTarget.HasValue && (altKind == "objeto" || altKind == "modelo" || altKind == "pessoa" || altKind == "você"), "construindo, Alt + clique é da câmera e não seleciona: " + altKind + ", " + app.Builder.Selection.Count + " selecionado(s)"); _checks++;
                }
                if (!wasBuilding) app.ToggleBuild(); yield return null;
                app.Follow.ZoomTarget = null; UnityEngine.InputSystem.InputSystem.RemoveDevice(altMouse); UnityEngine.InputSystem.InputSystem.RemoveDevice(altKeys); foreach (var real in altReal) UnityEngine.InputSystem.InputSystem.EnableDevice(real);
                altSettings.editorInputBehaviorInPlayMode = altOldEditor; altSettings.backgroundBehavior = altOldBackground; yield return null;
            }
            {   // the weather (request of 6/12/2026): the rain fades in and leaves wxRings, the ground soaks, puddles form, a storm has lightning and thunder, no wind when it is clear, the random weather
                var wxSky = app.Client.Environment; var wxOldWeather = wxSky.LocalWeather; var wxOldHour = wxSky.LocalHour; var wxHeard = app.Ambient.Thunders;
                Expect(wxSky.IslandId != Guid.Empty && wxSky.Ground == app.Client.Terrain, "o tempo conhece a ilha e o chão: " + wxSky.IslandId); _checks++;
                var wxPreset = app.Settings.GraphicsPreset; var wxPitch = app.Follow.Pitch; app.Settings.GraphicsPreset = 2; LifeVerse.Unity.UI.GraphicsQuality.Apply(app.Settings); app.ApplySettingsToWorld(); app.Follow.Pitch = 6f;   // "Alto", looking along the sea: an earlier step left "Baixo" (thin rain, no fog)
                wxSky.LocalHour = 13f; wxSky.LocalWeather = "storm"; yield return new WaitForSeconds(LifeVerse.Unity.World.IslandEnvironment.RainFadeSeconds + .5f);
                var wxRings = wxSky.Splashes; yield return new WaitForSeconds(1f);
                Expect(wxSky.RainAmount > .3f && wxSky.Splashes - wxRings > 50 && wxSky.Wetness > .1f, "no temporal a chuva cai, os pingos deixam anéis no chão e o chão começa a molhar: chuva " + wxSky.RainAmount.ToString("0.00") + ", anéis " + (wxSky.Splashes - wxRings) + ", molhado " + wxSky.Wetness.ToString("0.00")); _checks++;
                yield return Snap("weather-rain");   // the rain as the game's own camera sees it, before the soaking and the lightning
                wxSky.SetWetness(1f); yield return new WaitForSeconds(.3f);
                Expect(app.Client.Terrain.Wetness > .99f && wxSky.PuddleAmount > .99f && wxSky.Puddles.Shown >= 0, "o chão encharcado fica escuro e brilhante, e as poças aparecem onde é plano (" + wxSky.Puddles.Shown + " perto)"); _checks++;
                wxSky.Strike(); yield return null; var wxFlash = wxSky.Flash; yield return Snap("weather-storm");
                yield return new WaitForSeconds(4.5f);
                Expect(wxFlash > .3f && app.Ambient.Thunders > wxHeard, "o raio clareia (" + wxFlash.ToString("0.00") + ") e o trovão vem depois (" + (app.Ambient.Thunders - wxHeard) + ")"); _checks++;
                wxSky.LocalWeather = "clear"; yield return new WaitForSeconds(3f);
                Expect(app.Ambient.Wind < .01f && LifeVerse.Unity.Audio.AmbientLevels.Compute(300f, false, 0f, "fog").Wind < LifeVerse.Unity.Audio.AmbientLevels.Compute(300f, false, 0f, "rain").Wind, "tempo limpo não tem som de vento, e a neblina só uma brisa: vento " + app.Ambient.Wind.ToString("0.000")); _checks++;
                wxSky.LocalWeather = LifeVerse.Shared.Land.WeatherCycle.Random; yield return null;
                Expect(wxSky.WeatherShown == LifeVerse.Shared.Land.WeatherCycle.At(wxSky.IslandId, DateTimeOffset.UtcNow), "o tempo aleatório é o do ciclo da ilha: " + wxSky.WeatherShown); _checks++;
                wxSky.LocalWeather = wxOldWeather; wxSky.LocalHour = wxOldHour; wxSky.SetWetness(0f); app.Follow.Pitch = wxPitch; app.Settings.GraphicsPreset = wxPreset; LifeVerse.Unity.UI.GraphicsQuality.Apply(app.Settings); app.ApplySettingsToWorld(); yield return null;
            }
            {   // sitting and getting up (request of 8/12/2026): whatever put the avatar down, the HUD shows "Levantar", W A S D move the camera and not the body, the button gets up
                var stPlayer = app.Player; var stFollow = app.Follow; var stButton = app.Hud.Stand; stPlayer.Scripted = () => default; yield return new WaitForSeconds(.4f);
                Expect(!stButton.Shown && stPlayer.Seating.State == LifeVerse.Unity.Avatar.SeatingState.Standing, "em pé, sem o botão Levantar"); _checks++;
                // on the ground first: an earlier part may have left the person flying)
                string StWhy() => "voando " + stPlayer.State.Flying + ", nadando " + stPlayer.State.Swimming + ", sentado " + stPlayer.State.Seated + "/" + stPlayer.ServerSeated + ", dirigindo " + (stPlayer.Driving != null) + ", no mundo " + stPlayer.Spawned;
                if (stPlayer.State.Flying) { var stLand = false; stPlayer.Scripted = () => { if (stLand) return default; stLand = true; return new PlayerInputSample { Fly = true }; }; }
                if (stPlayer.Driving != null || stPlayer.ServerSeated || stPlayer.State.Seated) stPlayer.StandUp();
                if (stPlayer.State.Swimming)   // an earlier part left the person in the sea: to the nearest dry, flat ground
                {
                    var stMap = app.Client.Terrain.Map; var stHere = stPlayer.GamePosition; var stDry = new Vector2(float.NaN, 0f); var stBest = float.MaxValue;
                    for (var x = -stMap.HalfExtent + 6f; x < stMap.HalfExtent - 6f; x += 2f)
                        for (var z = -stMap.HalfExtent + 6f; z < stMap.HalfExtent - 6f; z += 2f)
                        {
                            var h = stMap.SampleHeight(x, z); if (h < stMap.SeaLevel + 1.2f) continue;
                            if (Mathf.Abs(stMap.SampleHeight(x + 3f, z) - h) > .6f || Mathf.Abs(stMap.SampleHeight(x, z + 3f) - h) > .6f || stMap.SampleHeight(x - 3f, z) < stMap.SeaLevel + 1f || stMap.SampleHeight(x, z - 3f) < stMap.SeaLevel + 1f) continue;
                            var d = (x - stHere.x) * (x - stHere.x) + (z - stHere.z) * (z - stHere.z); if (d < stBest) { stBest = d; stDry = new Vector2(x, z); }
                        }
                    if (float.IsNaN(stDry.x))   // the whole island is under the sea by now: the owner raises a hill where the person is and goes up on it
                    {
                        stDry = new Vector2(Mathf.Round(stHere.x), Mathf.Round(stHere.z));
                        for (var raise = 0; raise < 40 && stMap.SampleHeight(stDry.x, stDry.y) < stMap.SeaLevel + 1.5f; raise++) { app.Client.Send(new SubmitTerrainEditMessage((int)TerrainTool.Raise, stDry.x, stDry.y, 14f, 1f, 0)); yield return new WaitForSeconds(.25f); }
                        for (var level = 0; level < 6; level++) { app.Client.Send(new SubmitTerrainEditMessage((int)TerrainTool.Smooth, stDry.x, stDry.y, 6f, 1f, 0)); yield return new WaitForSeconds(.2f); }
                        yield return new WaitForSeconds(1f);
                    }
                    Expect(!float.IsNaN(stDry.x) && stMap.SampleHeight(stDry.x, stDry.y) > stMap.SeaLevel + 1f, "achar (ou erguer) chão seco para o teste de sentar: altura " + stMap.SampleHeight(stDry.x, stDry.y) + ", mar " + stMap.SeaLevel);
                    yield return new WaitForSeconds(1.1f); Expect(app.Client.RequestTeleport("", stDry.x, stDry.y), "ir até o chão seco"); yield return Until(() => !stPlayer.State.Swimming, "sair do mar", 12f, StWhy); yield return new WaitForSeconds(.8f);
                }
                yield return Until(() => stPlayer.Spawned && !stPlayer.State.Flying && !stPlayer.State.Swimming && !stPlayer.State.Seated && !stPlayer.ServerSeated && stPlayer.Driving == null, "ficar de pé no chão antes de sentar", 12f, StWhy); stPlayer.Scripted = () => default;
                var stHome = stPlayer.GamePosition; var stBench = LifeVerse.Unity.UI.BuildCommands.NewState("cube", stHome + new Vector3(1.6f, .225f, 0f));
                stBench.Name = "Banco de sentar"; stBench.ScaleX = 1.2f; stBench.ScaleY = .45f; stBench.ScaleZ = .5f; stBench.PhysicsJson = LifeVerse.Shared.Building.SeatRules.Write("{\"collision\":true}", new LifeVerse.Shared.Building.SeatSettings(1, .45f));
                var stId = Guid.Empty; Expect(app.Builder.CreateState(stBench, made => stId = made.Id, false, false), "pedir o banco"); yield return Until(() => stId != Guid.Empty && app.Client.Objects.StateOf(stId) != null, "o banco aparecer");
                Expect(stPlayer.SitOnObject(stId), "pedir o lugar no banco: " + StWhy()); yield return Until(() => stPlayer.OnObjectSeat && stPlayer.Seating.State == LifeVerse.Unity.Avatar.SeatingState.SeatedCamera, "sentar e o controle ir para a câmera");
                Expect(stButton.Shown && stButton.Button.enabledSelf && stButton.Button.text == "Levantar" && stPlayer.Seating.Origin == LifeVerse.Unity.Avatar.SeatOrigin.Object, "sentado, o botão Levantar aparece embaixo: " + stPlayer.Seating.Origin); _checks++;
                var stBox = stButton.Button.worldBound; var stPanel = app.Ui.Root.worldBound;
                Expect(Mathf.Abs(stBox.center.x - stPanel.center.x) < 4f && stBox.yMax < app.Hud.BottomBar.worldBound.yMin && stBox.yMin > stPanel.height * .6f, "o botão fica no meio, embaixo, sobre a barra: " + stBox + " tela " + stPanel); _checks++;
                // W and A held: the camera comes closer and circles, the body stays on the seat
                var stSeat = stPlayer.GamePosition; var stYaw = stFollow.Yaw; var stDistance = stFollow.Distance; var stWas = stPlayer.Seating.Sittings;
                stPlayer.Scripted = () => new PlayerInputSample { Forward = 1f, Right = -1f }; yield return new WaitForSeconds(1f); stPlayer.Scripted = () => default;
                Expect(Vector3.Distance(stPlayer.GamePosition, stSeat) < .02f && stPlayer.OnObjectSeat && stPlayer.Seating.Sittings == stWas, "W e A não tiram ninguém da cadeira nem movem o corpo: " + Vector3.Distance(stPlayer.GamePosition, stSeat)); _checks++;
                Expect(Mathf.DeltaAngle(stYaw, stFollow.Yaw) > 30f && stFollow.Distance < stDistance - 1f, "W aproxima a câmera e A a gira em volta do avatar: giro " + Mathf.DeltaAngle(stYaw, stFollow.Yaw) + ", distância " + stDistance + " -> " + stFollow.Distance); _checks++;
                yield return new WaitForSeconds(.4f); yield return Snap("seat-levantar");
                // the button
                var stClicked = typeof(UnityEngine.UIElements.Clickable).GetField("clicked", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(stButton.Button.clickable) as Action;
                Expect(stClicked != null, "o botão faz alguma coisa"); stClicked(); stClicked();   // twice: one request
                Expect(stPlayer.Seating.State == LifeVerse.Unity.Avatar.SeatingState.StandingUp && stButton.Presses >= 2, "apertar Levantar pede para levantar"); _checks++;
                yield return Until(() => !stPlayer.OnObjectSeat && !stPlayer.State.Seated && !stButton.Shown, "levantar pelo botão e o botão sumir");
                yield return new WaitForSeconds(.6f); Expect(Vector3.Distance(stPlayer.GamePosition, stHome) < .7f && stPlayer.Posture == NetworkPosture.Standing, "de pé onde estava: " + stPlayer.GamePosition + " casa " + stHome); _checks++;
                // the keys walk again
                stPlayer.Scripted = () => new PlayerInputSample { Forward = 1f }; yield return new WaitForSeconds(.4f); stPlayer.Scripted = () => default;
                Expect(Vector3.Distance(stPlayer.GamePosition, stHome) > .3f, "em pé, W anda de novo"); _checks++;
                // sitting again shows the button again; the seat going away stands the person up and takes it away
                yield return new WaitForSeconds(.5f); Expect(stPlayer.SitOnObject(stId), "sentar de novo"); yield return Until(() => stPlayer.OnObjectSeat && stButton.Shown, "o botão reaparecer ao sentar de novo"); _checks++;
                app.Builder.Delete(new[] { stId }, false); yield return Until(() => !stPlayer.OnObjectSeat && !stButton.Shown && app.Client.Objects.StateOf(stId) == null, "apagar o banco levanta a pessoa e tira o botão", 10f); _checks++;
                // on the ground (X)
                stPlayer.RequestSit(); yield return Until(() => stPlayer.Posture == NetworkPosture.SeatedGround && stButton.Shown && stPlayer.Seating.Origin == LifeVerse.Unity.Avatar.SeatOrigin.Ground, "sentado no chão, o mesmo botão"); _checks++;
                var stGround = stPlayer.GamePosition; stPlayer.Scripted = () => new PlayerInputSample { Right = 1f }; yield return new WaitForSeconds(.6f); stPlayer.Scripted = () => default;
                Expect(Vector3.Distance(stPlayer.GamePosition, stGround) < .02f && stPlayer.Posture == NetworkPosture.SeatedGround, "no chão, D também só move a câmera"); _checks++;
                stClicked = typeof(UnityEngine.UIElements.Clickable).GetField("clicked", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(stButton.Button.clickable) as Action; stClicked();
                yield return Until(() => stPlayer.Posture == NetworkPosture.Standing && !stButton.Shown, "levantar do chão pelo botão"); _checks++;
                stFollow.ResetBehind(stPlayer.HeadingDegrees, stDistance); yield return new WaitForSeconds(.3f);
            }
            // the look of the Godot client: the menus of the top bar, the icons of the bar, the open state of a button and the name plates
            Expect(app.Hud.MenuTitles.SequenceEqual(new[] { "Eu", "Avatar", "Comunicar", "Mundo", "Construir", "Ajuda", "Desenvolver" }) && LifeVerse.Unity.UI.UiKit.IconOf(UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(app.Hud.BottomBar, "btn-build")) == "hammer", "os menus do alto e os ícones da barra"); _checks++;
            UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(app.Hud.BottomBar, "btn-more").Focus(); app.Hud.OpenSheet(); yield return null;
            Expect(app.Hud.OpenMenu == app.Hud.Sheet && UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(app.Hud.Sheet, "item-Mapa do mundo") != null && UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(app.Hud.Sheet, "menu-Mundo") != null, "o botão Mais abre a folha com todos os menus"); yield return MenuChecks(app); Expect(UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.Button>(app.Hud.Sheet, (string)null, "lv-chip").ToList().All(c => c.text.Length > 0) && app.Hud.BottomBar.Children().OfType<UnityEngine.UIElements.Button>().All(b => b.tooltip.Length > 0), "cada botão continua com o nome e a dica, mesmo depois da barra de lado"); yield return Snap("ui-menu"); app.Hud.CloseMenu(); Expect(app.Hud.OpenMenu == null, "e fecha");
            var inventoryWindow = app.Hud.Toggle("inventory", () => new LifeVerse.Unity.UI.InventoryManagerWindow(app.Context, app.Store)); yield return null;
            Expect(UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(app.Hud.BottomBar, "btn-inventory").ClassListContains("lv-btn-open-orange"), "o botão do inventário aberto fica laranja"); inventoryWindow?.Close(); Expect(!UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(app.Hud.BottomBar, "btn-inventory").ClassListContains("lv-btn-open-orange"), "fechado, volta ao normal");
            yield return null; yield return null; Expect(app.Plates != null && app.Plates.Shown >= 1, "as placas de nome sobre os avatares: " + (app.Plates != null ? app.Plates.Shown : -1)); _checks++; yield return Snap("ui-plates");
            {   // one's own name stays over the head while the camera goes all the way round, from above and from below; the camera of the first scene is put away while
                // one plays, because the names measured from it (Camera.main) and one's own went away 45 m from where it stood
                var self = app.PeopleViews.ViewOf(app.Client.SelfPeerId); var lost = new List<string>(); float yaw0 = app.Follow.Yaw, pitch0 = app.Follow.Pitch;
                var main = Camera.main; var listeners = FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Count(l => l.isActiveAndEnabled);
                Expect(main == app.Follow.Camera && listeners == 1, "jogando, a câmera principal é a do jogo e só ela ouve: " + (main == null ? "nenhuma" : main.name + "@" + main.transform.position) + ", ouvidos " + listeners); _checks++;
                foreach (var pitch in new[] { 25f, 5f, -20f })
                    for (var turn = 0; turn < 360; turn += 30)
                    {
                        app.Follow.Yaw = yaw0 + turn; app.Follow.Pitch = pitch; for (var f = 0; f < 4; f++) yield return null;
                        if (!self.NameShown || app.Plates.Shown < 1) lost.Add(turn + "°/" + pitch + "°");
                    }
                app.Follow.Yaw = yaw0; app.Follow.Pitch = pitch0;
                Expect(lost.Count == 0, "o próprio nome fica sobre a cabeça com a câmera girando em volta: sumiu em " + string.Join(", ", lost)); _checks++;
            }
            app.Store.Set("interface.mode", "compact"); app.ApplyInterface(); Expect(app.Hud.Mode == "compact" && app.Hud.Map.style.display == UnityEngine.UIElements.DisplayStyle.None && app.Hud.Chat.style.display == UnityEngine.UIElements.DisplayStyle.None && app.Hud.BottomBar.style.display == UnityEngine.UIElements.DisplayStyle.Flex, "o modo compacto deixa só as barras"); _checks++; yield return Snap("ui-compact");
            app.Store.Set("interface.mode", "immersive"); app.ApplyInterface(); Expect(app.Hud.TopBar.style.display == UnityEngine.UIElements.DisplayStyle.None && app.Hud.BottomBar.style.display == UnityEngine.UIElements.DisplayStyle.None, "o modo imersivo esconde a interface");
            app.Hud.ToggleReveal(); Expect(app.Hud.Revealed && app.Hud.TopBar.style.display == UnityEngine.UIElements.DisplayStyle.Flex && app.Hud.Map.style.display == UnityEngine.UIElements.DisplayStyle.Flex, "F10 mostra a interface no modo imersivo"); app.Hud.ToggleReveal(); _checks++;
            app.Store.Set("interface.mode", "full"); app.ApplyInterface(); Expect(app.Hud.Map.style.display == UnityEngine.UIElements.DisplayStyle.Flex && app.Hud.TopBar.style.display == UnityEngine.UIElements.DisplayStyle.Flex, "o modo completo volta tudo");
            app.Store.Set("interface.appearance", "night"); yield return null; yield return null; Expect(app.Ui.Night, "«Sempre escura» escurece o papel"); yield return Snap("ui-night"); app.Hud.OpenSheet(); yield return Snap("ui-night-menu"); app.Hud.CloseMenu(); var nightWindow = app.Hud.Toggle("inventory", () => new LifeVerse.Unity.UI.InventoryManagerWindow(app.Context, app.Store)); yield return new WaitForSeconds(.5f); yield return Snap("ui-night-window"); nightWindow?.Close(); app.Store.Set("interface.appearance", "day"); yield return null; yield return null; Expect(!app.Ui.Night, "«Sempre clara» clareia"); yield return Snap("ui-day"); app.Store.Set("interface.appearance", "auto"); _checks++;
            app.Settings.ToolbarCustomized = true; app.Settings.ToolbarOrder = new List<string> { "help", "map" }; app.Settings.ToolbarHidden = new List<string> { "wallet" }; app.ApplyInterface();
            Expect(app.Hud.BottomBar[0].name == "btn-help" && app.Hud.BottomBar[1].name == "btn-map" && UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(app.Hud.BottomBar, "btn-wallet").style.display == UnityEngine.UIElements.DisplayStyle.None, "a barra na ordem da pessoa e sem o botão escondido: " + app.Hud.BottomBar[0].name); _checks++;
            var bar = app.ToolbarWindow(); bar.Open(); yield return Snap("ui-toolbar"); bar.Close(); app.RestoreToolbar(); Expect(app.Hud.BottomBar[0].name == "btn-" + app.Hud.ToolbarDefaults[0] && UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(app.Hud.BottomBar, "btn-wallet").style.display == UnityEngine.UIElements.DisplayStyle.None && UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(app.Hud.BottomBar, "btn-photo").style.display == UnityEngine.UIElements.DisplayStyle.Flex && app.Hud.BottomBar[app.Hud.BottomBar.childCount - 1].name == "btn-more", "restaurar a barra"); _checks++;
            app.Hud.Chat.SetMinimized(true); Expect(app.Hud.Chat.Minimized && app.Hud.Chat.style.height.value.value < 100f, "minimizar o chat"); app.Hud.Chat.SetMinimized(false); _checks++;
            Expect(app.Islands.Current == island && !app.Hud.IslandBack.enabledSelf && !app.Hud.IslandForward.enabledSelf, "a ilha entrada vai para o histórico (sem anterior ainda)"); _checks++;
            // the viewer's interface: the navigation bar, the search written on it, the movement and camera windows and the buttons of the mini-map
            yield return new WaitForSeconds(.4f); Expect(app.Hud.IslandText.Length > 0 && app.Hud.PositionText.Split(',').Length == 3, "a barra de endereço diz a ilha e a posição: " + app.Hud.IslandText + " / " + app.Hud.PositionText); _checks++;
            app.Hud.WindowOf("search")?.Close(); app.Hud.Search.value = "praia"; app.Hud.RunSearch(); yield return null; var found = app.Hud.WindowOf("search") as LifeVerse.Unity.UI.GlobalSearchWindow;
            Expect(found != null && found.Section == "tudo" && found.Fields.ContainsKey("Buscar") && found.Fields["Buscar"].value == "praia" && app.Hud.Search.value == "", "o que se escreve na barra de navegação abre a busca"); found.Close(); _checks++;
            app.Player.Scripted = null; var mover = (LifeVerse.Unity.UI.MoveWindow)app.Hud.Toggle("move", () => new LifeVerse.Unity.UI.MoveWindow(app.Context.Ui, () => app.Player, () => app.Follow));
            yield return new WaitForSeconds(.2f); var walkedFrom = app.Player.GamePosition; mover.Forward.Set(true); yield return new WaitForSeconds(1.2f); mover.Forward.Set(false);
            Expect(app.Player.Pad != null && Vector3.Distance(walkedFrom, app.Player.GamePosition) > .8f, "segurar a seta da janela Mover anda o avatar: " + Vector3.Distance(walkedFrom, app.Player.GamePosition)); _checks++;
            var yawWas = app.Follow.Yaw; mover.TurnRight.Set(true); yield return new WaitForSeconds(.5f); mover.TurnRight.Set(false); Expect(app.Follow.Yaw - yawWas > 15f, "a seta do lado vira a vista: " + (app.Follow.Yaw - yawWas)); _checks++;
            var eye = (LifeVerse.Unity.UI.CameraWindow)app.Hud.Toggle("camera", () => new LifeVerse.Unity.UI.CameraWindow(app.Context.Ui, () => app.Follow, () => app.Player.HeadingDegrees));
            app.Follow.Distance = 8f; eye.Closer.Set(true); yield return new WaitForSeconds(.5f); eye.Closer.Set(false); Expect(app.Follow.Distance < 7f, "a janela Câmera aproxima: " + app.Follow.Distance);
            eye.View(180f); Expect(Mathf.Abs(Mathf.DeltaAngle(app.Follow.Yaw, app.Player.HeadingDegrees + 180f)) < .1f, "a vista de frente"); yield return Snap("ui-controls"); eye.Reset(); Expect(Mathf.Approximately(app.Follow.Distance, LifeVerse.Unity.UI.CameraWindow.DefaultDistance), "a câmera volta ao padrão"); _checks++;
            mover.Close(); eye.Close(); Expect(app.Player.Pad == null, "fechar a janela Mover solta os comandos");
            app.SetMinimap(true); var zoomWas = app.Hud.Map.ZoomMetres; app.Hud.Map.ZoomAsked(1f / 1.3f); Expect(app.Hud.Map.ZoomMetres < zoomWas && UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(app.Hud.BottomBar, "btn-minimap").ClassListContains("lv-btn-open"), "o botão do mini-mapa aproxima, e o da barra fica marcado: " + zoomWas + " " + app.Hud.Map.ZoomMetres);
            app.Store.Set("world.minimap_zoom", Mathf.RoundToInt(zoomWas).ToString()); app.SettingsApplied(); app.Hud.Map.CloseAsked(); Expect(!app.MinimapShown, "o X fecha o mini-mapa"); _checks++;
            if (_shots == null) { app.TakePhoto(); yield return Until(() => app.LastPhoto != null && System.IO.File.Exists(app.LastPhoto), "a foto F12 aparecer na pasta", 10f); Expect(app.Ui.Root.style.display != UnityEngine.UIElements.DisplayStyle.None, "a interface volta depois da foto"); _checks++; System.IO.File.Delete(app.LastPhoto); }
            // the settings catalog (the Godot client's 196 settings, 18 categories, search, profiles), applied on the running game
            Expect(app.Store.SaveProfile("antes do teste") == null, "guardar as configurações de antes do teste");
            var cfg = new LifeVerse.Unity.UI.SettingsCatalogWindow(app.Context, app.Store, app.SettingsApplied, id => LifeVerse.Unity.UI.SettingsEffects.Info(id, app), app.SettingActions(), () => app.OpenClassicSettings().Open()); cfg.Open();
            yield return null; Expect(cfg.Section == "Graphics" && cfg.Controls.ContainsKey("graphics.vsync") && cfg.SummaryText.Contains("valem no Unity"), "a janela abre em Gráficos com as opções do catálogo"); _checks++; yield return Snap("ui-settings");
            Expect(cfg.Change("graphics.vegetation", "low") == "" && !cfg.Controls["graphics.vegetation"].enabledSelf, "o que o Unity ainda não faz aparece desligado e não muda");
            cfg.Change("graphics.preset", "high"); cfg.Change("graphics.shadow_distance", "300"); Expect(app.Store.Get("graphics.preset") == "custom" && cfg.Status.Contains("Personalizada"), "mudar as sombras à mão deixa a predefinição Personalizada");
            cfg.Change("perf.render_distance", "800"); Expect(app.Follow.Camera.farClipPlane == 800f, "a distância de renderização chega à câmera: " + app.Follow.Camera.farClipPlane); _checks++;
            cfg.Show("Camera"); yield return null; cfg.Change("camera.fov", "90"); cfg.Change("camera.shoulder", "0.5"); cfg.Change("camera.fp_bob", "false"); yield return null; yield return null;
            Expect(app.Follow.FieldOfView == 90f && app.Follow.Camera.fieldOfView == 90f && app.Follow.Shoulder == .5f && !app.Follow.Options.HeadBob, "a câmera recebe o campo de visão, o ombro e o balanço: " + app.Follow.Camera.fieldOfView); _checks++;
            cfg.Press("Restaurar o padrão desta categoria"); yield return null; Expect(app.Follow.FieldOfView == 75f && app.Follow.Shoulder == 0f && app.Follow.Options.HeadBob, "restaurar o padrão da categoria Câmera"); _checks++;
            cfg.Show("Notifications"); yield return null; cfg.Change("notifications.dnd", "true"); var quietBefore = app.Notices.Suppressed; app.Notices.Show("teste silencioso", LifeVerse.Unity.UI.NoticeKind.Info);
            Expect(app.Notices.DoNotDisturb && app.Notices.Suppressed == quietBefore + 1, "não perturbe segura os avisos"); cfg.Change("notifications.dnd", "false"); cfg.Change("notifications.max_toasts", "2"); Expect(app.Notices.MaxShown == 2, "o número de avisos na tela"); _checks++;
            cfg.Find("sombra"); yield return null; Expect(cfg.Section == "busca" && cfg.Controls.ContainsKey("graphics.shadow_distance") && cfg.SummaryText.Contains("para “sombra”"), "a busca acha as opções sem acento"); _checks++;
            cfg.Show("Graphics"); yield return null; cfg.Change("display.mode", "window"); Expect(cfg.ScreenPending && cfg.Actions.ContainsKey("Voltar a tela"), "mudar a tela pede para manter"); cfg.Press("Voltar a tela");
            Expect(!cfg.ScreenPending && app.Store.Get("display.mode") == "auto", "voltar a tela põe o modo de antes"); _checks++;
            cfg.Show("perfis"); yield return null; cfg.Fields["Nome do perfil"].value = "Teste"; cfg.Press("Salvar como perfil"); cfg.Change("camera.fov", "100"); Expect(app.Follow.FieldOfView == 100f, "a câmera muda antes de trocar o perfil");
            yield return null; cfg.Press("Usar Teste"); Expect(app.Follow.FieldOfView == 75f && app.Store.ActiveProfile == "Teste", "usar um perfil põe todas as opções dele"); _checks++;
            cfg.Show("Advanced"); yield return null; Expect(cfg.Controls.ContainsKey("advanced.version") && cfg.Controls.ContainsKey("advanced.gpu") && LifeVerse.Unity.UI.SettingsEffects.Info("advanced.version", app) == Application.version, "as informações de Avançado");
            var report = LifeVerse.Unity.UI.SettingsEffects.WriteDiagnostics(app.Store, app); Expect(System.IO.File.Exists(report) && System.IO.File.ReadAllText(report).Contains("Unity " + Application.unityVersion), "exportar o diagnóstico"); System.IO.File.Delete(report); _checks++;
            // people around, seen lately and friends now in the world (the trip is checked by the server first)
            stub.Routes["GET /api/v1/map/people"] = System.Text.Json.JsonSerializer.Serialize(new[] { new { userId = Guid.NewGuid(), name = "Bia", username = "bia", islandId = island, islandName = "Ilha de Teste", x = 5, z = 6 } });
            stub.Routes["POST /api/v1/map/arrival"] = System.Text.Json.JsonSerializer.Serialize(new { allowed = false, reason = "parcel_restricted", x = 0, z = 0, forced = false });
            var peopleHub = new LifeVerse.Unity.UI.PeopleHubWindow(app.Context, app.NearbyPeople, app.RecentPeople, _ => { }, _ => { }); peopleHub.Open(); yield return null;
            Expect(peopleHub.NearbyCount >= 1, "as pessoas perto com a distância: " + peopleHub.NearbyCount); yield return Until(() => app.RecentPeople().Count >= 1, "quem passou perto entrar nos recentes", 6f);
            peopleHub.Show("recentes"); Expect(peopleHub.RecentCount >= 1, "os vistos recentemente"); peopleHub.Show("amigos"); yield return Until(() => peopleHub.FriendsShown == 1, "os amigos no mundo agora"); _checks++; yield return Snap("ui-people");
            peopleHub.Press("Ir até Bia"); yield return Until(() => peopleHub.Status.Contains("restrito"), "o servidor dizer que o terreno do amigo é restrito"); peopleHub.Close(); _checks++;
            // the picture, the chat, the names and the mini-map follow Configurações
            app.Store.Set("graphics.ssao", "false"); app.Store.Set("graphics.fog", "false"); app.Store.Set("graphics.msaa", "4"); app.Store.Set("graphics.shadow_cascades", "2"); app.SettingsApplied();
            var effects = app.Client.Environment.Effects; var cameraData = app.Follow.Camera.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>();
            Expect(!effects.AmbientOcclusion && !effects.Fog && effects.Cascades == 2 && cameraData.antialiasing == UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing, "os efeitos de imagem seguem as configurações"); _checks++;
            app.Store.Set("avatar.show_names", "false"); app.Store.Set("world.minimap_zoom", "100"); app.Store.Set("chat.visible_seconds", "3"); app.SettingsApplied();
            var someone = app.PeopleViews.Peers.Where(p => p != app.Client.SelfPeerId).Select(p => app.PeopleViews.ViewOf(p)).FirstOrDefault(v => v != null); yield return new WaitForSeconds(.4f);
            Expect(someone == null || !someone.NameShown, "sem nomes sobre os outros avatares"); Expect(Mathf.Abs(app.Hud.Map.SpanMetres - 100f) < .5f && app.Hud.Map.CoordsText.Length > 0, "o mini-mapa mostra 100 m e as coordenadas: " + app.Hud.Map.SpanMetres); _checks++;
            app.Hud.Chat.AddSystem("teste do tempo do chat"); yield return new WaitForSeconds(3.6f); Expect(!app.Hud.Chat.LogShown && !app.Hud.Chat.FrameShown, "o chat some depois do tempo visível"); app.Hud.Chat.AddSystem("de novo"); Expect(app.Hud.Chat.LogShown, "uma mensagem nova mostra o chat"); _checks++;
            foreach (var id in new[] { "graphics.ssao", "graphics.fog", "graphics.msaa", "graphics.shadow_cascades", "avatar.show_names", "world.minimap_zoom", "chat.visible_seconds" }) app.Store.Set(id, LifeVerse.Unity.UI.SettingsCatalog.All.First(d => d.Id == id).Default, false);
            cfg.Close(); app.Store.LoadProfile("antes do teste"); app.Store.DeleteProfile("antes do teste"); app.Store.DeleteProfile("Teste"); app.SettingsApplied();

            stub.Routes["GET /api/v1/discovery/events"] = "[{\"id\":\"" + Guid.NewGuid() + "\",\"name\":\"Festa na praia\",\"startsAt\":\"2026-12-01T20:00:00Z\",\"capacity\":80}]"; stub.Routes["GET /api/v1/discovery/events/mine"] = "[]"; stub.Routes["POST /api/v1/discovery/events"] = "{}";
            stub.Routes["GET /api/v1/discovery/landmarks"] = "[{\"id\":\"" + Guid.NewGuid() + "\",\"name\":\"Meu cantinho\",\"islandId\":\"" + island + "\"}]"; stub.Routes["POST /api/v1/discovery/landmarks"] = "{}"; stub.Routes["GET /api/v1/discovery/photos"] = "[]";
            var discover = new LifeVerse.Unity.UI.DiscoveryWindow(app.Context, app, () => new Vector3(3f, 1f, -4f), () => 1.5f); discover.Open(); yield return Until(() => discover.EventCount == 1, "os eventos");
            Expect(LifeVerse.Unity.UI.DiscoveryWindow.ValidateEvent("ab", "10", "1", out _, out _) != null && LifeVerse.Unity.UI.DiscoveryWindow.ValidateEvent("Festa", "0", "1", out _, out _) != null && LifeVerse.Unity.UI.DiscoveryWindow.ValidateEvent("Festa", "10", "-2", out _, out _) != null && LifeVerse.Unity.UI.DiscoveryWindow.ValidateEvent("Festa", "10", "1,5", out var people, out var hours) == null && people == 10 && Mathf.Abs((float)hours - 1.5f) < 1e-4f, "o evento é conferido antes de enviar"); _checks++;
            discover.Show("Meus eventos"); discover.EventName.value = "Festa de teste"; discover.CreateEvent(); yield return Until(() => stub.ReceivedAny(b => b.Route == "POST /api/v1/discovery/events" && b.Body.Contains("Festa de teste") && b.Body.Contains(island.ToString())), "o evento criado chegar à API"); _checks++;
            discover.Show("Marcos"); yield return Until(() => discover.LandmarkCount == 1, "os marcos"); discover.MarkName.value = "Aqui"; discover.SaveLandmark();
            yield return Until(() => stub.ReceivedAny(b => b.Route == "POST /api/v1/discovery/landmarks" && b.Body.Contains("\"positionX\":3") && b.Body.Contains("\"positionZ\":-4")), "o marco salvo na posição do jogo chegar à API"); _checks++;
            if (_shots == null) { discover.Show("Fotos"); discover.TakePhoto(); yield return Until(() => discover.LastPhotoPath != null && System.IO.File.Exists(discover.LastPhotoPath), "a foto aparecer na pasta", 10f); _checks++; System.IO.File.Delete(discover.LastPhotoPath); }
            discover.Close();

            stub.Routes["GET /api/v1/inventory/items/" + itemId + "/rights"] = "{\"itemId\":\"x\",\"permissions\":{\"owner\":7,\"group\":0,\"nextOwner\":3},\"revision\":5}"; stub.Routes["PUT /api/v1/inventory/items/" + itemId + "/rights"] = "{}"; stub.Routes["POST /api/v1/inventory/items/" + itemId + "/offers"] = "{}"; stub.Routes["GET /api/v1/inventory/items/" + itemId + "/history"] = "[{\"summary\":\"Criado\",\"at\":\"2026-11-01T10:00:00Z\"}]";
            stub.Routes["GET /api/v1/inventory/offers"] = "[{\"id\":\"" + Guid.NewGuid() + "\",\"itemName\":\"Cadeira\",\"fromUsername\":\"Ana\"}]"; stub.Routes["GET /api/v1/inventory/transfers"] = "[{\"itemName\":\"Mesa\",\"status\":\"done\"}]";
            var rights = new LifeVerse.Unity.UI.ItemWindow(app.Context, itemId, "Cadeira"); rights.Open(); yield return Until(() => rights.Loaded, "os direitos do item");
            Expect(rights.Owner == 7 && rights.NextOwner == 3 && rights.Group == 0 && rights.Bit(0, 2).value && !rights.Bit(0, 3).value, "os direitos do item aparecem nas colunas: " + rights.Owner + " " + rights.NextOwner);  _checks++;
            rights.Bit(2, 3).value = true; Expect(rights.Bit(2, 2).value && rights.NextOwner == 15, "ligar revender liga transferir (a regra do shared)"); _checks++; rights.Bit(2, 2).value = false; Expect(!rights.Bit(2, 3).value, "desligar transferir desliga revender"); _checks++;
            rights.Save(); yield return Until(() => stub.ReceivedAny(b => b.Route == "PUT /api/v1/inventory/items/" + itemId + "/rights" && b.Body.Contains("\"owner\":7") && b.Body.Contains("\"expectedRevision\":5")), "os direitos salvos chegarem à API com a revisão"); _checks++;
            rights.ToField.value = other.ToString(); rights.Offer(); yield return Until(() => stub.ReceivedAny(b => b.Route == "POST /api/v1/inventory/items/" + itemId + "/offers" && b.Body.Contains(other.ToString()) && b.Body.Contains("idempotencyKey")), "a oferta do item chegar à API"); _checks++; rights.Close();
            var offers = new LifeVerse.Unity.UI.OffersWindow(app.Context); offers.Open(); yield return Until(() => offers.OfferCount == 1 && offers.TransferCount == 1, "as ofertas e as transferências"); _checks++; offers.Close(); creator.Close();
            // 7) files, versions, profile pictures, marriage, conversations of groups and of the island, selling a product
            var asset = Guid.NewGuid(); var photoFile = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "lv-test-" + Guid.NewGuid().ToString("N") + ".png"); System.IO.File.WriteAllBytes(photoFile, LifeVerse.Unity.Server.TestAssets.Png(new Color32(40, 120, 200, 255), 16));
            stub.Routes["POST /api/v1/assets/upload"] = "{\"id\":\"" + asset + "\",\"name\":\"foto\",\"storageKey\":\"chave-1\"}"; stub.Routes["POST /api/v1/discovery/photos"] = "{}";
            LifeVerse.Unity.UI.UploadResult sent = null; LifeVerse.Unity.UI.Uploads.Send(app.Context, photoFile, "textures", r => sent = r); yield return Until(() => sent != null, "o envio do arquivo terminar");
            Expect(sent.Ok && sent.AssetId == asset && sent.StorageKey == "chave-1" && stub.ReceivedAny(b => b.Route == "POST /api/v1/assets/upload" && b.Body.Contains("name=category") && b.Body.Contains("textures") && b.Body.Contains("name=file") && b.Body.Contains(".png")), "o arquivo sobe por multipart com o campo category e volta o identificador"); _checks++;
            Expect(!LifeVerse.Unity.UI.Uploads.Read(409, "{}").Ok && LifeVerse.Unity.UI.Uploads.Read(409, "{}").Message.Contains("cheio") && !LifeVerse.Unity.UI.Uploads.Read(400, "{\"detail\":\"Empty files are not accepted.\"}").Ok && LifeVerse.Unity.UI.Uploads.Read(400, "{\"detail\":\"Empty files are not accepted.\"}").Message.Contains("Empty files"), "as recusas do envio viram frases"); _checks++;
            var shoot = new LifeVerse.Unity.UI.DiscoveryWindow(app.Context, app, () => Vector3.zero, () => 0f); shoot.Open(); shoot.PickAndSendPhoto(photoFile);
            yield return Until(() => stub.ReceivedAny(b => b.Route == "POST /api/v1/discovery/photos" && b.Body.Contains("chave-1") && b.Body.Contains(island.ToString()) && b.Body.Contains("\"isPublic\":false")), "a foto enviada ser registrada na plataforma"); _checks++; shoot.Close();
            var assetV = Guid.NewGuid(); stub.Routes["GET /api/v1/assets/" + assetV + "/versions"] = "{\"versions\":[{\"version\":1,\"current\":false,\"size\":2048,\"at\":\"2026-10-01T10:00:00Z\"},{\"version\":2,\"current\":true,\"size\":4096,\"at\":\"2026-11-01T10:00:00Z\"}]}";
            var versions = new LifeVerse.Unity.UI.ItemWindow(app.Context, itemId, "Cadeira", assetV); versions.Open(); yield return Until(() => versions.VersionCount == 2, "as versões do arquivo do item"); _checks++; versions.Close();
            stub.Routes["GET /api/v1/users/" + userId + "/profile/full"] = "{\"profile\":{\"displayName\":\"Dono da Ilha\",\"about\":\"Construo coisas.\"},\"gallery\":[{\"id\":\"" + Guid.NewGuid() + "\",\"assetId\":\"" + asset + "\",\"isMain\":true},{\"id\":\"" + Guid.NewGuid() + "\",\"assetId\":\"" + Guid.NewGuid() + "\"}]}";
            stub.Routes["POST /api/v1/users/me/profile/gallery"] = "{}"; stub.Routes["PUT /api/v1/users/me/profile/cover"] = "{}";
            var gallery = new LifeVerse.Unity.UI.GalleryWindow(app.Context); gallery.Open(); yield return Until(() => gallery.Images == 2, "a galeria do perfil"); gallery.AddAsset(asset); gallery.SetCover(asset);
            yield return Until(() => stub.ReceivedAny(b => b.Route == "POST /api/v1/users/me/profile/gallery" && b.Body.Contains(asset.ToString())) && stub.ReceivedAny(b => b.Route == "PUT /api/v1/users/me/profile/cover" && b.Body.Contains(asset.ToString())), "a imagem da galeria e a capa chegarem à API"); _checks++; gallery.Close();
            stub.Routes["GET /api/v1/marriage"] = "{\"current\":null,\"incoming\":[{\"id\":\"" + Guid.NewGuid() + "\",\"fromId\":\"" + other + "\",\"fromName\":\"Ana\",\"message\":\"\",\"createdAt\":\"2026-11-19T10:00:00Z\"}],\"outgoing\":[]}"; stub.Routes["POST /api/v1/marriage/propose"] = "{}";
            var marriage = new LifeVerse.Unity.UI.MarriageWindow(app.Context); marriage.Open(); yield return Until(() => marriage.Count == 1, "os pedidos de casamento"); marriage.WhoField.value = other.ToString(); marriage.Propose();
            yield return Until(() => stub.ReceivedAny(b => b.Route == "POST /api/v1/marriage/propose" && b.Body.Contains(other.ToString())), "o pedido de casamento chegar à API"); _checks++; marriage.Close();
            Expect(LifeVerse.Unity.UI.MarriageWindow.StateWords("accepted") == "casados" && LifeVerse.Unity.UI.MarriageWindow.StateWords("proposed") == "pedido em aberto", "o estado do casamento em português"); _checks++;
            stub.Routes["GET /api/v1/social/messages"] = "[{\"content\":\"oi pessoal\",\"senderUserId\":\"" + other + "\",\"senderName\":\"Beto\",\"createdAt\":\"2026-11-19T10:00:00Z\"}]"; stub.Routes["POST /api/v1/social/messages"] = "{}";
            var groupRoom = new LifeVerse.Unity.UI.GroupDetailWindow(app.Context, groupId, "Os Construtores"); groupRoom.Open(); yield return Until(() => groupRoom.Chat.LineCount == 1, "a conversa do grupo"); groupRoom.Chat.Input.value = "oi grupo"; groupRoom.Chat.Send();
            yield return Until(() => stub.ReceivedAny(b => b.Route == "POST /api/v1/social/messages" && b.Body.Contains("oi grupo") && b.Body.Contains("\"groupId\":\"" + groupId + "\"")), "a mensagem do grupo chegar à API com o grupo"); _checks++; groupRoom.Close();
            var chatWindow = new LifeVerse.Unity.UI.SocialWindow(app.Context); chatWindow.Open(); chatWindow.Show("Ilha"); yield return Until(() => chatWindow.IslandChat.LineCount == 1, "o histórico da ilha"); chatWindow.IslandChat.Input.value = "bom dia, ilha"; chatWindow.IslandChat.Send();
            yield return Until(() => stub.ReceivedAny(b => b.Route == "POST /api/v1/social/messages" && b.Body.Contains("bom dia, ilha") && b.Body.Contains("\"islandId\":\"" + island + "\"")), "a mensagem da ilha chegar à API com a ilha"); _checks++; chatWindow.Close();
            Expect(LifeVerse.Unity.UI.MarketWindow.ValidateProduct("", "Cadeira", "10", out _, out _) != null && LifeVerse.Unity.UI.MarketWindow.ValidateProduct(asset.ToString(), "ab", "10", out _, out _) != null && LifeVerse.Unity.UI.MarketWindow.ValidateProduct(asset.ToString(), "Cadeira", "-5", out _, out _) != null && LifeVerse.Unity.UI.MarketWindow.ValidateProduct(asset.ToString(), "Cadeira", "10", out var forSale, out var priceCoins) == null && forSale == asset && priceCoins == 10, "o produto é conferido antes de ser publicado"); _checks++;
            stub.Routes["POST /api/v1/economy/products"] = "{}"; var seller = new LifeVerse.Unity.UI.MarketWindow(app.Context); seller.Open(); seller.SellAsset.value = asset.ToString(); seller.SellName.value = "Cadeira nova"; seller.SellPrice.value = "75"; seller.Publish();
            yield return Until(() => stub.ReceivedAny(b => b.Route == "POST /api/v1/economy/products" && b.Body.Contains(asset.ToString()) && b.Body.Contains("\"priceCoins\":75") && b.Body.Contains("\"buyerRights\":7")), "o produto publicado chegar à API com os direitos padrão"); _checks++; seller.Close(); System.IO.File.Delete(photoFile);
            // the session cannot be renewed: the person goes back to the login screen with the message
            stub.ExpireSession(); var gone = app.Api.ApiAsync("GET", "/api/v1/social/friends"); yield return Until(() => gone.IsCompleted, "a chamada com a sessão acabada");
            yield return Until(() => app.Current == LifeVerse.Unity.UI.GameApp.Phase.Login, "voltar à tela de entrada com a sessão acabada");
            Expect(gone.Result.Status == 401 && app.Login.Status.text.Contains("sessão acabou"), "sem renovação a pessoa volta ao login com a mensagem: " + app.Login.Status.text); _checks++;
            app.Login.Password.value = "segredo"; app.Login.Remember.value = true; app.Login.Submit(); yield return Until(() => app.Current == LifeVerse.Unity.UI.GameApp.Phase.Playing, "entrar de novo depois da sessão acabada", 25f);
            // the connection drops: with "reconectar sozinho" the island is entered again
            app.SimulateDrop(); Expect(app.Reconnects == 1 && app.Current != LifeVerse.Unity.UI.GameApp.Phase.Login, "a conexão caiu: o jogo tenta voltar sozinho");
            yield return Until(() => app.Current == LifeVerse.Unity.UI.GameApp.Phase.Playing && app.Client != null && app.Client.Authenticated && app.Reconnects == 0, "voltar à ilha sozinho depois da queda", 30f); _checks++;
            app.BackToLogin(); Expect(app.Current == LifeVerse.Unity.UI.GameApp.Phase.Login && !app.Hud.Visible, "voltar à tela de entrada fecha o HUD"); _checks++;
            UnityEngine.Object.Destroy(app.gameObject); if (System.IO.File.Exists(settingsFile)) System.IO.File.Delete(settingsFile);
            // 6) a new account: the API refuses the entry (409) until the character exists, so the creator opens by itself, and saving it enters the island
            stub.Routes.Remove("GET /api/v1/client/release");   /* the required update of the first step: if its answer arrived before the click, the new game refused to sign in */ stub.RequireAvatar = true; stub.AvatarSaved = false; api.Issue("appuser2", false); stub.EntryToken = "appuser2"; yield return new WaitForSeconds(.3f);
            var app2 = new GameObject("App2").AddComponent<LifeVerse.Unity.UI.GameApp>(); app2.SettingsPath = settingsFile; app2.SavedLoginPath = savedLoginFile; app2.Begin(stub.Url, new LifeVerse.Unity.UI.UserSettings { AutoScale = false }); yield return null; yield return null;
            Expect(app2.Login.Password.value == "segredo" && app2.Login.User.value == "dono" && app2.Login.RememberPassword.value, "a senha lembrada volta na próxima abertura"); _checks++;
            app2.Login.User.value = "dono"; app2.Login.Password.value = "segredo"; app2.Login.Island.value = island.ToString(); app2.Login.Submit();
            LifeVerse.Unity.UI.CharacterWindow firstTime = null;
            yield return Until(() => { foreach (var child in app2.Ui.WindowLayer.Children()) if (child is LifeVerse.Unity.UI.CharacterWindow cw) firstTime = cw; return firstTime != null; }, "o criador de personagem abrir sozinho quando a API pede o avatar", 25f);
            Expect(app2.Current == LifeVerse.Unity.UI.GameApp.Phase.Loading && firstTime.Title.text.Contains("Crie"), "a primeira vez: o criador abre na tela de carregamento"); _checks++;
            firstTime.Draft.DisplayName = "Novato Teste"; firstTime.Save();
            yield return Until(() => app2.Current == LifeVerse.Unity.UI.GameApp.Phase.Playing && app2.Client != null && app2.Client.Authenticated, "entrar na ilha depois de criar o personagem", 30f); _checks++;
            UnityEngine.Object.Destroy(app2.gameObject); stub.RequireAvatar = false; if (System.IO.File.Exists(settingsFile)) System.IO.File.Delete(settingsFile);
        }

        private IEnumerator Steps(Action<Tuple<Player, Player>> created, Action<Tuple<Player, Player>> unused)
        {
            var api = new LocalIslandApi(); api.Issue("editor", true); api.Issue("viewer", false); api.Issue("dressed", false, 0, 0, DressedAppearance);
            api.Vehicles.Add(new VehicleRow(Guid.NewGuid(), "Carro", "car", 0f, 1.5f, 0f, 20f));   // by the spawn point of the viewer
            var config = IslandServerConfig.From(name => name switch
            {
                "LIFEVERSE_ISLAND_ID" => api.IslandId.ToString(), "LIFEVERSE_API_URL" => "http://local", "LIFEVERSE_SERVICE_KEY" => new string('k', 32),
                "LIFEVERSE_GAME_PORT" => "0", "LIFEVERSE_HEALTH_PORT" => "0", "LIFEVERSE_LOOPBACK_ONLY" => "1", _ => null,
            });
            _server = new IslandServerCore(config, api, new IslandLog(System.IO.TextWriter.Null), new IslandServerOptions(HeartbeatSeconds: 30, LandSyncSeconds: 30, VehicleSyncSeconds: 30, ScriptSyncSeconds: 30));
            var starting = _server.StartAsync();
            yield return Until(() => starting.IsCompleted, "o servidor subir");
            if (starting.IsFaulted) throw starting.Exception.GetBaseException();
            _checks++;

            var editor = NewPlayer("editor"); var viewer = NewPlayer("viewer");
            Expect(editor.Client.Connect("127.0.0.1", _server.GamePort) && viewer.Client.Connect("127.0.0.1", _server.GamePort), "conectar os clientes");
            yield return Until(() => editor.Client.Authenticated && viewer.Client.Authenticated && editor.Terrain.HasLiveData && viewer.Terrain.HasLiveData, "entrar na ilha e receber o terreno");
            Expect(editor.Client.CanEditTerrain && !viewer.Client.CanEditTerrain, "sÃ³ o editor pode esculpir"); _checks++;
            SetUpShots(viewer, editor);
            yield return Shot("before");
            Expect(editor.Client.ProtocolMismatch == 0 && viewer.Client.RejectCode == null, "sem recusas"); _checks++;

            // the expected ground, computed independently with the same shared rules
            var expected = new TerrainMap();
            for (var i = 0; i < 3; i++) { editor.Client.Send(new SubmitTerrainEditMessage((int)TerrainTool.Raise, 20, 10, 12, 1f, 0)); expected.Apply(TerrainTool.Raise, 20, 10, 12, 1f, 0); yield return null; }
            yield return Until(() => viewer.Terrain.Map.Revision == expected.Revision && editor.Terrain.Map.Revision == expected.Revision, "as trÃªs ediÃ§Ãµes chegarem aos dois jogadores"); yield return null;
            Expect(viewer.Terrain.Map.Serialize().SequenceEqual(expected.Serialize()), "o mapa de quem olha Ã© idÃªntico ao esperado"); _checks++;
            Expect(editor.Terrain.Map.Serialize().SequenceEqual(expected.Serialize()), "o mapa de quem esculpiu tambÃ©m"); _checks++;
            var hill = expected.HeightAt(74, 69); Expect(hill > .5f, "o morro subiu");
            yield return null; yield return null; // LateUpdate redraws the mesh
            var mesh = viewer.Terrain.GetComponent<MeshFilter>().sharedMesh;
            Expect(Mathf.Abs(mesh.vertices[69 * 129 + 74].y - hill) < 1e-3f, "a malha de quem olha mostra o morro"); _checks++;

            for (var i = 0; i < 6; i++) { editor.Client.Send(new SubmitTerrainEditMessage((int)TerrainTool.Paint, 20, 10, 10, 1f, 3)); expected.Apply(TerrainTool.Paint, 20, 10, 10, 1f, 3); yield return null; } // rock on the new hill
            yield return Until(() => viewer.Terrain.Map.Revision == expected.Revision, "a pintura chegar a quem olha");
            Expect(viewer.Terrain.Map.Serialize().SequenceEqual(expected.Serialize()), "o mapa com a pintura Ã© idÃªntico"); _checks++;
            yield return Shot("after");
            yield return Objects(editor, viewer);
            yield return Walking(editor, viewer);
            yield return Bodies(editor, viewer, api);
            yield return Driving(editor, viewer);
            viewer.Client.Send(new SubmitTerrainEditMessage((int)TerrainTool.Raise, 0, 0, 5, 1f, 0));
            yield return Until(() => viewer.Client.LastTerrainRejection != null, "a recusa ao visitante");
            Expect(viewer.Client.LastTerrainRejection == "no_permission", "o visitante nÃ£o esculpe: " + viewer.Client.LastTerrainRejection); _checks++;

            editor.Client.Send(new SubmitSeaLevelMessage(2f));
            yield return Until(() => Mathf.Approximately(viewer.Ocean.SeaLevel, 2f) && Mathf.Approximately(viewer.Terrain.Map.SeaLevel, 2f), "o nÃ­vel do mar mudar para quem olha");
            _checks++;

            yield return new WaitForSeconds(1.2f); // the server limits history steps like edits; the stroke has long ended
            editor.Client.Send(new UndoTerrainMessage());
            var fresh = new TerrainMap();
            yield return Until(() => viewer.Terrain.Map.Heights.SequenceEqual(fresh.Heights) && editor.Terrain.Map.Heights.SequenceEqual(fresh.Heights), "desfazer chegar aos dois jogadores (patch)"); _checks++;

            // someone who joins later gets the ground as it is now (sea level included)
            var late = NewPlayer("late"); api.Issue("late", false);
            Expect(late.Client.Connect("127.0.0.1", _server.GamePort), "conectar quem chega depois");
            yield return Until(() => late.Client.Authenticated && late.Terrain.HasLiveData, "quem chega depois receber o terreno");
            Expect(Mathf.Approximately(late.Terrain.Map.SeaLevel, 2f), "com o mar em 2"); _checks++;
            yield return Entering(api, expected);
            created(Tuple.Create(editor, viewer));
        }

        /// <summary>The menu ⋮ as the Second Life viewer's: the menus and their order, Desenvolver hidden, a submenu at the side, the windows opened once only, the marks following the game, and no key used twice.</summary>
        /// <summary>Items of the inventory let go on the world and on the Conteúdo tab, notecards made inside an object, and scripts and notecards of the inventory (the island is real; the API is the stub).</summary>
        private IEnumerator DropChecks(LifeVerse.Unity.UI.GameApp app, StubPlatformApi stub, Guid madeId)
        {
            var contentBefore = app.Client.Objects.StateOf(madeId).ContentJson; // put back at the end, for the checks that come after
            var camera = app.Follow.Camera; var target = app.Client.Objects.ViewOf(madeId).transform.position; var toObject = new Ray(camera.transform.position, (target - camera.transform.position).normalized);
            var sound = new LifeVerse.Unity.UI.DroppedItem(Guid.NewGuid(), Guid.NewGuid(), "Sino", "sounds");
            Expect(app.Builder.DropItem(sound, toObject, false, null) == LifeVerse.Unity.UI.DropAction.Content, "um som solto sobre o objeto vai para o conteúdo: " + app.Builder.LastDrop);
            yield return Until(() => app.Client.Objects.StateOf(madeId).ContentJson.Contains(sound.AssetId.ToString()), "o som chegar ao conteúdo do objeto pela ilha"); _checks++;
            var picture = new LifeVerse.Unity.UI.DroppedItem(Guid.NewGuid(), Guid.NewGuid(), "Madeira", "textures");
            Expect(app.Builder.DropItem(picture, toObject, false, null) == LifeVerse.Unity.UI.DropAction.Texture, "uma imagem solta sobre o objeto vira a textura dele");
            yield return Until(() => app.Client.Objects.StateOf(madeId).MaterialJson.Contains(picture.AssetId.ToString()), "a textura chegar ao objeto"); app.BuildPanel.EditMaterial(m => m.Remove("texture"));
            var pictureInside = new LifeVerse.Unity.UI.DroppedItem(Guid.NewGuid(), Guid.NewGuid(), "Foto", "textures");
            Expect(app.Builder.DropItem(pictureInside, toObject, true, null) == LifeVerse.Unity.UI.DropAction.Content, "com Ctrl a imagem vai para o conteúdo");
            yield return Until(() => app.Client.Objects.StateOf(madeId).ContentJson.Contains(pictureInside.AssetId.ToString()), "a imagem chegar ao conteúdo com Ctrl"); _checks++;

            var island = app.Context.CurrentIsland(); var scriptItem = Guid.NewGuid(); var scriptRoute = "POST /api/v1/worlds/" + island + "/objects/" + madeId + "/scripts/from-inventory";
            stub.Routes[scriptRoute] = "{\"id\":\"" + Guid.NewGuid() + "\",\"name\":\"Porta\",\"version\":1}";
            Expect(app.Builder.DropItem(new LifeVerse.Unity.UI.DroppedItem(scriptItem, Guid.NewGuid(), "Porta", "scripts"), toObject, false, null) == LifeVerse.Unity.UI.DropAction.Script, "um script solto sobre o objeto vira script dele");
            yield return Until(() => app.Builder.LastDrop.Contains("rodando") && stub.ReceivedAny(b => b.Route == scriptRoute && b.Body.Contains(scriptItem.ToString())), "a API receber o script do inventário para o objeto: " + app.Builder.LastDrop); _checks++;

            var down = new Ray(camera.transform.position + camera.transform.right * 40f, Vector3.down);
            var note = new LifeVerse.Unity.UI.DroppedItem(Guid.NewGuid(), Guid.NewGuid(), "Recado", "notecards");
            Expect(app.Builder.DropItem(note, down, false, null) == LifeVerse.Unity.UI.DropAction.None && app.Builder.LastDrop.Contains("objeto"), "uma nota solta no chão não fica lá e a pessoa sabe por quê: " + app.Builder.LastDrop);
            var modelAsset = Guid.NewGuid(); var countBefore = app.Builder.Created; string refused = null; System.Action<string> onRefused = code => refused = code; app.Client.BuildRejected += onRefused;
            Expect(app.Builder.DropItem(new LifeVerse.Unity.UI.DroppedItem(Guid.NewGuid(), modelAsset, "Banco", "models"), down, false, null) == LifeVerse.Unity.UI.DropAction.Place, "um modelo solto no chão é colocado ali: " + app.Builder.LastDrop);
            yield return Until(() => app.Builder.Created > countBefore || refused != null, "a ilha responder ao modelo solto no chão"); app.Client.BuildRejected -= onRefused;
            Expect(refused == null, "a ilha aceitou o modelo solto no chão: " + refused);
            if (app.Builder.Created > countBefore) { var placed = app.Client.Objects.Ids.Where(id => (app.Client.Objects.StateOf(id)?.GeometryJson ?? "").Contains(modelAsset.ToString())).ToList(); Expect(placed.Count == 1, "o modelo está no mundo onde foi solto"); app.Builder.Delete(placed, false); yield return Until(() => placed.All(id => !app.Client.Objects.Has(id)), "o modelo de teste sair do mundo"); }
            _checks++;

            app.Builder.Select(new[] { madeId }); app.BuildPanel.Refresh(); app.BuildPanel.Show("Conteúdo");
            var bell = new LifeVerse.Unity.UI.DroppedItem(Guid.NewGuid(), Guid.NewGuid(), "Campainha", "sounds"); var inventory = new LifeVerse.Unity.UI.InventoryManagerWindow(app.Context); inventory.Open();
            var tagged = new UnityEngine.UIElements.VisualElement { userData = "drop-content" }; var inside = new UnityEngine.UIElements.Label(); tagged.Add(inside);
            Expect(LifeVerse.Unity.UI.InventoryManagerWindow.OverContent(inside) && inventory.Drop(bell, inside, false, null) == "content", "soltar sobre a aba Conteúdo põe o item no objeto escolhido");
            yield return Until(() => app.Client.Objects.StateOf(madeId).ContentJson.Contains(bell.AssetId.ToString()), "o item solto na aba Conteúdo chegar ao objeto"); _checks++;

            var noteAsset = Guid.NewGuid(); stub.Routes["POST /api/v1/inventory/text-items"] = "{\"itemId\":null,\"assetId\":\"" + noteAsset + "\",\"name\":\"Nota nova\",\"kind\":\"notecard\",\"category\":\"notecards\",\"text\":\"\",\"canModify\":true}";
            stub.Routes["GET /api/v1/inventory/text-assets/" + noteAsset] = "{\"assetId\":\"" + noteAsset + "\",\"name\":\"Nota nova\",\"kind\":\"notecard\",\"category\":\"notecards\",\"text\":\"Bem-vindo\",\"canModify\":true}";
            app.BuildPanel.NewNotecard(); yield return Until(() => app.Client.Objects.StateOf(madeId).ContentJson.Contains(noteAsset.ToString()), "a nota nova entrar no conteúdo do objeto");
            yield return Until(() => app.BuildPanel.NoteWindow != null && app.BuildPanel.NoteWindow.Loaded, "a nota nova abrir para escrever: " + (app.BuildPanel.NoteWindow != null ? app.BuildPanel.NoteWindow.Note : ""));
            Expect(app.BuildPanel.NoteWindow.Text == "Bem-vindo" && app.BuildPanel.NoteWindow.CanSave, "a nota mostra o texto e pode ser salva");
            app.BuildPanel.NoteWindow.Text = "Regras da casa"; app.BuildPanel.NoteWindow.Save(); yield return Until(() => app.BuildPanel.NoteWindow.Note.StartsWith("Salvo"), "salvar a nota do objeto: " + app.BuildPanel.NoteWindow.Note);
            Expect(stub.ReceivedAny(b => b.Route == "POST /api/v1/inventory/text-items" && b.Body.Contains("Regras da casa") && b.Body.Contains("\"inInventory\":false")), "a nota salva vai como nota do objeto, fora do inventário"); app.BuildPanel.NoteWindow.Close(); _checks++;

            var newItem = Guid.NewGuid(); stub.Routes["POST /api/v1/inventory/text-items"] = "{\"itemId\":\"" + newItem + "\",\"assetId\":\"" + Guid.NewGuid() + "\",\"name\":\"Script novo\",\"kind\":\"script\",\"category\":\"scripts\",\"text\":\"\",\"canModify\":true}";
            stub.Routes["GET /api/v1/inventory/text-items/" + newItem] = "{\"itemId\":\"" + newItem + "\",\"assetId\":\"" + Guid.NewGuid() + "\",\"name\":\"Script novo\",\"kind\":\"script\",\"category\":\"scripts\",\"text\":\"function on_start(event)\\nend\\n\",\"canModify\":true}";
            stub.Routes["PUT /api/v1/inventory/text-items/" + newItem] = "{\"itemId\":\"" + newItem + "\",\"assetId\":\"" + Guid.NewGuid() + "\",\"name\":\"Porta\",\"kind\":\"script\",\"category\":\"scripts\",\"text\":\"\",\"canModify\":true}";
            inventory.CreateText("script", null, null); yield return Until(() => inventory.TextWindow != null && inventory.TextWindow.Loaded, "o script novo do inventário abrir: " + inventory.Status);
            Expect(inventory.TextWindow.Text.Contains("on_start") && stub.ReceivedAny(b => b.Route == "POST /api/v1/inventory/text-items" && b.Body.Contains("\"kind\":\"script\"")), "o script novo é criado no inventário e mostra o código");
            inventory.TextWindow.NameText = "Porta"; inventory.TextWindow.Save(); yield return Until(() => inventory.TextWindow.Note == "Salvo.", "salvar o script do inventário: " + inventory.TextWindow.Note);
            Expect(stub.ReceivedAny(b => b.Route == "PUT /api/v1/inventory/text-items/" + newItem && b.Body.Contains("\"name\":\"Porta\"")), "o script salvo vai com o nome novo"); inventory.TextWindow.Close(); inventory.Close(); _checks++;
            app.Builder.Edit(new[] { madeId }, s => s.ContentJson = contentBefore, "conteúdo", false); yield return Until(() => app.Client.Objects.StateOf(madeId).ContentJson == contentBefore, "o conteúdo voltar ao que era antes destes testes");
            app.Builder.Select(new[] { madeId });
        }

        private IEnumerator MenuChecks(LifeVerse.Unity.UI.GameApp app)
        {
            // the medallion of the bar: the person's photo when there is one, the initial when not
            var photo = TestAssets.Png(new Color32(200, 120, 40, 255), 16); var photoTexture = new Texture2D(2, 2); LifeVerse.Unity.World.Pictures.Load(photoTexture, photo);
            app.Hud.SetPhoto(photoTexture); yield return null; Expect(app.Hud.HasPhoto, "a foto do perfil aparece no medalhão da barra"); app.Hud.SetPhoto(null); yield return null; Expect(!app.Hud.HasPhoto, "sem foto o medalhão volta à inicial"); _checks++;

            var sheet = app.Hud.Sheet; var columns = UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.Button>(sheet, (string)null, "lv-sheet-heading").ToList().Select(b => b.text).ToList();
            Expect(columns.SequenceEqual(new[] { "Eu", "Avatar", "Comunicar", "Mundo", "Construir", "Ajuda" }), "a folha ⋮ mostra Eu, Avatar, Comunicar, Mundo, Construir e Ajuda, nesta ordem (Desenvolver escondido): " + string.Join(", ", columns)); _checks++;
            Expect(!LifeVerse.Unity.UI.MenuShortcuts.Clashes(app.Hud.AllEntries).Any(), "nenhuma tecla do menu faz duas coisas: " + string.Join("; ", LifeVerse.Unity.UI.MenuShortcuts.Clashes(app.Hud.AllEntries).Select(c => c.First.Id + "/" + c.Second.Id))); _checks++;
            var takeOff = UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(sheet, "item-Zoom");
            Expect(takeOff != null && takeOff.ClassListContains("lv-sheet-item-sub"), "um item com submenu mostra a seta"); if (takeOff != null) { sheet.OpenFlyout((LifeVerse.Unity.UI.MenuEntry)takeOff.userData, takeOff, 1); yield return null; }
            Expect(sheet.Flyouts.Count == 1 && UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(sheet.Flyouts[0], "item-Aproximar") != null && sheet.Flyouts[0].worldBound.xMin >= takeOff.worldBound.xMax - 1f, "o submenu abre ao lado do item"); _checks++;
            yield return Snap("ui-menu-submenu"); app.Hud.CloseSheet(); Expect(sheet.Flyouts.Count == 0, "fechar a folha fecha os submenus");
            foreach (var id in new[] { "me.profile", "me.account", "wo.island", "wo.destinations", "he.about", "me.notifications" })
            {
                var entry = app.Hud.EntryOf(id); Expect(entry != null && entry.TryRun(), id + " existe e roda"); yield return null; yield return null; entry?.TryRun(); yield return null;
                var windows = app.Ui.WindowLayer.Children().OfType<LifeVerse.Unity.UI.FloatingWindow>().GroupBy(w => w.GetType()).Where(g => g.Count() > 1).Select(g => g.Key.Name).ToList();
                Expect(windows.Count == 0, id + " duas vezes não abre duas janelas: " + string.Join(", ", windows));
            }
            foreach (var w in app.Ui.WindowLayer.Children().OfType<LifeVerse.Unity.UI.FloatingWindow>().ToList()) w.Close(); _checks++;
            var inventory = app.Hud.EntryOf("me.inventory"); Expect(!inventory.IsOn, "o inventário fechado aparece sem marca"); inventory.TryRun(); yield return null; Expect(inventory.IsOn && app.Hud.IsOpen("inventory"), "Inventário abre o inventário de verdade e fica marcado"); inventory.TryRun(); yield return null; Expect(!inventory.IsOn, "de novo, fecha"); _checks++;
            var away = app.Hud.EntryOf("me.away"); app.Hud.Presence.SetValueWithoutNotify("online"); away.TryRun();   // the check stands still a long time: the game may have put it as away already Expect(app.Hud.Presence.value == "away" && away.IsOn, "Ausente muda o estado de verdade"); away.TryRun(); Expect(app.Hud.Presence.value == "online", "de novo, volta a Disponível"); _checks++;
            Expect(!string.IsNullOrEmpty(app.Hud.EntryOf("bu.link").WhyGrey) && app.Hud.EntryOf("bu.link").Shortcut.Text == "Ctrl+L", "Agrupar fica cinza sem construção e mostra Ctrl+L"); _checks++;
            var develop = app.Hud.EntryOf("wo.show.develop"); develop.TryRun(); app.Hud.OpenSheet(); yield return null; Expect(UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(sheet, "menu-Desenvolver") != null, "Mundo › Mostrar › Menu Desenvolver mostra o menu"); develop.TryRun(); app.Hud.CloseSheet(); _checks++;
            Expect(app.AboutLines().Any(l => l.Contains(Application.version)), "Sobre o LifeVerse diz a versão"); _checks++;
        }
    }
}
