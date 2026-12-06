using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// Photographs the interface on a real GPU and checks how it behaves with a real panel:
    ///   LifeVerse.exe -screen-width 1280 -screen-height 720 -screen-fullscreen 0 -lifeverse-ui-shots C:\out\ui
    /// (in the editor, without -batchmode: EditorChecks.Play -lifeverse-editor-run OUT.log -lifeverse-ui-shots C:\out\ui)
    /// writes ui-login.png, ui-register.png, ui-loading.png, ui-hud.png (HUD, chat, notices, settings and help windows) and prints "event=ui_check result=passed|failed".
    /// </summary>
    public sealed class UiPreview : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            var args = Environment.GetCommandLineArgs(); var index = Array.IndexOf(args, "-lifeverse-ui-shots"); if (index < 0 || index + 1 >= args.Length) return;
            new GameObject("UI Preview").AddComponent<UiPreview>().Prefix = args[index + 1];
        }

        public string Prefix; private int _checks;

        private static void Expect(bool condition, string what) { if (!condition) throw new InvalidOperationException(what); }

        private IEnumerator Shot(string name)
        {
            for (var i = 0; i < 20; i++) yield return null;
            var path = Prefix + "-" + name + ".png"; Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))); if (File.Exists(path)) File.Delete(path);
            ScreenCapture.CaptureScreenshot(path); var waited = 0; while (!File.Exists(path) && waited++ < 120) yield return null;
            for (var i = 0; i < 5; i++) yield return null; Console.WriteLine($"event=ui_shot name={name} saved={File.Exists(path)}");
            foreach (var problem in Overflowing(_root)) Console.WriteLine($"event=ui_overflow shot={name} {problem}");
        }
        private VisualElement _root;

        /// <summary>
        /// Every text on the screen that does not fit its element: wider than its box when it may not break, or taller than its box once broken in lines. The words are measured with the
        /// element's own font, so this finds what a person would see spilling out of a button, a menu line or a slice of the ring.
        /// </summary>
        public static List<string> Overflowing(VisualElement root)
        {
            var found = new List<string>(); if (root == null) return found;
            root.Query<TextElement>().ForEach(t =>
            {
                if (string.IsNullOrEmpty(t.text) || t.resolvedStyle.display == DisplayStyle.None || t.resolvedStyle.visibility == Visibility.Hidden || t.worldBound.width < 1f || t.resolvedStyle.opacity < .05f) return;
                for (var up = t.parent; up != null; up = up.parent) if (up is TextField) return;   // what is typed in a field scrolls inside it
                var cut = t.resolvedStyle.textOverflow == TextOverflow.Ellipsis;   // a text cut with "…" on purpose may be longer than its box, but a word of it may never be broken
                var r = t.contentRect; if (r.width < 4f || r.height < 4f) return;
                var nowrap = t.resolvedStyle.whiteSpace == WhiteSpace.NoWrap;
                var size = nowrap ? t.MeasureTextSize(t.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined) : t.MeasureTextSize(t.text, r.width, VisualElement.MeasureMode.Exactly, 0, VisualElement.MeasureMode.Undefined);
                var longestWord = 0f; foreach (var word in t.text.Split(' ', '\n')) if (word.Length > 0) longestWord = Mathf.Max(longestWord, t.MeasureTextSize(word, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x);
                if ((!cut && (size.x > r.width + 2f || size.y > r.height + 3f)) || longestWord > r.width + 2f) found.Add($"text=\"{t.text.Replace('\n', ' ')}\" box={r.width:0}x{r.height:0} needs={Mathf.Max(size.x, longestWord):0}x{size.y:0}");
            });
            return found;
        }

        private static byte[] TestAssetsPng() { var t = new Texture2D(16, 16); var pixels = new Color32[256]; for (var i = 0; i < pixels.Length; i++) pixels[i] = i % 16 < 8 ? new Color32(214, 126, 44, 255) : new Color32(30, 120, 140, 255); t.SetPixels32(pixels); t.Apply(); var bytes = t.EncodeToPNG(); UnityEngine.Object.Destroy(t); return bytes; }

        private IEnumerator Start()
        {
            string failure = null; var steps = Run();
            while (true) { try { if (!steps.MoveNext()) break; } catch (Exception exception) { failure = exception.Message; break; } yield return steps.Current; }
            Console.WriteLine(failure == null ? $"event=ui_check result=passed checks={_checks}" : $"event=ui_check result=failed error={failure}"); LifeVerse.Unity.World.CheckRun.Quit(failure == null ? 0 : 1);
        }

        private IEnumerator Run()
        {
            Application.targetFrameRate = 30;
            var camera = new GameObject("Camera") { tag = "MainCamera" }.AddComponent<Camera>(); camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.35f, .5f, .62f); camera.gameObject.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>();
            var path = Path.Combine(Application.temporaryCachePath, "ui-preview-settings.json"); if (File.Exists(path)) File.Delete(path);
            var settings = new UserSettings { AutoScale = Array.IndexOf(Environment.GetCommandLineArgs(), "-lifeverse-editor-size") >= 0, InterfaceScale = 1f };   /* at another size, the automatic scale is what is checked */ var ui = UiRoot.Create(settings); _root = ui.Root; var notices = new NotificationCenter(ui); var hud = new Hud(ui, notices);
            yield return null;

            // login
            var login = new LoginView(settings, "Versão de teste  •  Unity"); ui.ScreenLayer.Add(login); yield return null; yield return null;
            Expect(login.resolvedStyle.width > 100f && login.User.resolvedStyle.width > 50f, "a tela de entrada tem tamanho (o painel desenhou): " + login.resolvedStyle.width); _checks++;
            login.Island.value = Guid.NewGuid().ToString(); login.User.value = "douglas"; login.Fail("Usuário ou senha incorretos."); yield return Shot("login");
            login.ToggleMode(); yield return Shot("register");
            Expect(login.Registering && login.Email.resolvedStyle.display != DisplayStyle.None && login.Enter.text.Contains("Criar"), "o modo de cadastro mostra o e-mail e muda o botão"); _checks++;
            login.ToggleMode(); login.RemoveFromHierarchy();

            // loading
            var loading = new LoadingView(); ui.ScreenLayer.Add(loading); loading.SetStatus("waiting_island 2/15"); yield return Shot("loading");
            Expect(loading.StatusText.Contains("Iniciando a ilha") && loading.Progress > .2f, "a espera pelo servidor aparece em português"); _checks++;
            loading.RemoveFromHierarchy();

            // HUD
            hud.Show(); hud.SetIsland("Praia do Sol"); hud.SetPosition(new Vector3(128f, 4f, -62f)); hud.SetBalance(12450); hud.SetConnection(true, 3); hud.SetPeople("Douglas", new[] { "Ana", "Beto" }); hud.SetBell(2);
            hud.AddMenu("Eu", new (string, string, Action)[] { ("Inventário", "bag", null) }); hud.AddMenu("Comunicar", new (string, string, Action)[] { ("Pessoas", "people", null), ("Gestos", "hand", null) }); var world = new (string, string, Action)[] { ("Mapa do mundo", "globe", null), ("Buscar no LifeVerse", "search", null), (Hud.MenuLine, "", null), ("Sobre a ilha", "info", null), ("Tirar foto   F12", "photo", null) }; var worldMenu = hud.AddMenu("Mundo", world); hud.AddMenu("Conteúdo", new (string, string, Action)[0]); hud.AddMenu("Ajuda", new (string, string, Action)[0]);
            hud.Register("Chat", "chat", () => null); hud.Register("Pessoas", "people", () => null); foreach (var (label, id) in new[] { ("Social", "social"), ("Inventário", "inventory"), ("Carteira", "wallet"), ("Buscar", "search"), ("Construir", "build"), ("Voz", "voice"), ("Avisos", "notifications"), ("Mapa", "map"), ("Mais", "more") }) hud.Register(label, id, () => null); hud.Register("Configurações", "settings", () => new SettingsWindow(ui, path)); hud.Register("Ajuda", "help", () => Hud.HelpWindow(ui));
            foreach (var (label, id) in new[] { ("Gestos", "gestures"), ("Foto", "photo"), ("Mini-mapa", "minimap") }) hud.Register(label, id, () => null);
            hud.Register("Mover", "move", () => new MoveWindow(ui, () => null, () => null)); hud.Register("Câmera", "camera", () => new CameraWindow(ui, () => null, () => 0f));
            hud.SetDefaultOrder("chat", "voice", "gestures", "people", "map", "build", "inventory", "photo", "move", "camera", "minimap", "search", "wallet", "notifications"); hud.ApplyLayout("full", false, null, Hud.DefaultHidden); UiKit.Alert(hud.BottomBar.Q<Button>("btn-notifications"), true);
            var island = new LifeVerse.Shared.Terrain.TerrainMap(); island.Apply(LifeVerse.Shared.Terrain.TerrainTool.Raise, 20, 10, 60, 14f); hud.Map.Paint(island); hud.Map.Place(new Vector3(12f, 2f, -20f), new[] { new Vector3(30f, 2f, -10f), new Vector3(-24f, 2f, 18f) }, new[] { "Ana", "Beto" });
            hud.Chat.Add(7, "Ana", "Oi, tudo bem?", DateTimeOffset.Now.AddMinutes(-2)); hud.Chat.Add(9, "Beto", "Cheguei agora, que ilha linda!", DateTimeOffset.Now.AddMinutes(-1)); hud.Chat.AddSystem("Você entrou na ilha."); hud.Chat.Add(7, "Ana", "Vem ver a casa que eu construí perto do lago <3", DateTimeOffset.Now);
            notices.Show("Beto chegou.", NoticeKind.Info); notices.Show("Conexão estável.", NoticeKind.Good); notices.Show("Sua mensagem não foi enviada.", NoticeKind.Warn);
            var sent = ""; hud.Chat.Send = text => { sent = text; return true; }; hud.Chat.Input.value = "  Olá \u0007 mundo  "; Expect(hud.Chat.Submit() && sent == "Olá  mundo", "o chat limpa e envia o texto: [" + sent + "]"); _checks++;
            hud.Toggle("settings", () => new SettingsWindow(ui, path)); hud.Toggle("help", () => Hud.HelpWindow(ui)); yield return null; yield return null;
            var window = hud.WindowOf("settings"); Expect(window != null && window.IsOpen && window.resolvedStyle.width > 100f, "a janela de configurações abre e desenha"); _checks++;
            Expect(notices.VisibleCount >= 1 && notices.Unread >= 3, "as notificações aparecem e contam como não lidas: " + notices.VisibleCount + " " + notices.Unread); _checks++;
            yield return Shot("hud");
            // the radial menu with the real (long) words of the right button: the owner's object, another person, and the ring at the smallest and largest sizes
            hud.WindowOf("settings")?.Close(); hud.WindowOf("help")?.Close();
            var me = Guid.NewGuid(); var centre = new Vector2(ui.Root.layout.width / 2f, ui.Root.layout.height / 2f);
            List<RadialItem> Ring(IEnumerable<(string Label, bool Enabled)> words) { var list = new List<RadialItem>(); foreach (var (label, enabled) in words) list.Add(new RadialItem(label, () => { }, enabled)); return list; }
            var owner = LifeVerse.Shared.Building.ObjectContextActions.Quick(LifeVerse.Shared.Building.ObjectContextActions.For(new LifeVerse.Shared.Building.ObjectFacts(me, me, LifeVerse.Shared.Items.ItemRights.Standard, LinksetSize: 3)));
            var ownerRing = Ring(owner.Select(c => (c.Label, c.Enabled))); ownerRing.Add(new RadialItem("Mais…", () => { }));
            var person = Ring(new[] { ("Ver perfil", true), ("Enviar mensagem", true), ("Oferecer teletransporte", true), ("Pedir para ir até", true), ("Remover silêncio", true), ("Parar de seguir", true), ("Convidar para grupo…", false), ("Mais…", true) });
            var ground = Ring(new[] { ("Ir até aqui", true), ("Sentar aqui", true), ("Voar", true), ("Teleportar para cá", true), ("Editar terreno", true), ("Sobre este terreno", true), ("Gerenciar terrenos", true), ("Copiar local", true), ("Marcar localização", true), ("Informações da região", true), ("Criar objeto aqui", true) });
            foreach (var (name, items, scale) in new[] { ("radial-object", ownerRing, 1f), ("radial-person", person, 1f), ("radial-ground", ground, 1f), ("radial-small", person, .6f), ("radial-large", ownerRing, 1.5f) })
            {
                RadialMenu.Scale = scale; hud.Radial.Open(ui, items, centre); yield return null; yield return null; yield return null; yield return Shot(name);
                var ring = new Rect(hud.Radial.Centre.x - hud.Radial.RingOuter, hud.Radial.Centre.y - hud.Radial.RingOuter, hud.Radial.RingOuter * 2f, hud.Radial.RingOuter * 2f); var outside = 0;
                foreach (var label in hud.Radial.Query<Label>(className: "lv-radial-label").ToList()) { var b = label.layout; if (b.width <= 0f) continue; if (b.xMin < ring.xMin - 2f || b.xMax > ring.xMax + 2f || b.yMin < ring.yMin - 2f || b.yMax > ring.yMax + 2f) outside++; }
                Expect(outside == 0, "as palavras do menu radial ficam dentro do anel (" + name + "): " + outside + " fora"); _checks++; hud.Radial.Close();
            }
            RadialMenu.Scale = 1f;
            // the signature windows of the viewer, a menu, a list of choices and a hint
            window.Close(); hud.WindowOf("help")?.Close();
            hud.Toggle("move", () => new MoveWindow(ui, () => null, () => null)); hud.Toggle("camera", () => new CameraWindow(ui, () => null, () => 0f)); yield return null; yield return null;
            var move = (MoveWindow)hud.WindowOf("move"); move.SetRunning(true); move.Forward.Set(true); Expect(move.Sample().Forward == 1f && move.Sample().Run, "segurar a seta anda, correndo quando pedido"); move.Forward.Set(false); Expect(move.Sample().Forward == 0f, "soltar para"); _checks++;
            yield return Shot("controls"); hud.OpenSheet(); yield return Shot("sheet"); Expect(hud.OpenMenu != null && hud.OpenMenu.resolvedStyle.width > 200f, "o menu desenha"); _checks++; hud.CloseMenu();
            ui.SetNight(true); hud.Chat.Add(7, "Ana", "A noite chegou.", DateTimeOffset.Now); notices.Show("Boa noite.", NoticeKind.Good); yield return Shot("night"); hud.OpenSheet(); yield return Shot("night-sheet"); hud.CloseMenu(); ui.SetNight(false);
            var minimized = hud.WindowOf("camera"); minimized.SetMinimized(true); yield return null; yield return null; Expect(minimized.Minimized && minimized.resolvedStyle.height < 60f, "minimizada fica só a barra do título: " + minimized.resolvedStyle.height); _checks++;
            ui.Hints.Show(hud.NavigationBar.Q<VisualElement>("address")); Expect(ui.Hints.Shown, "a dica aparece"); 
            var list = hud.Presence.Q(null, "unity-popup-field__input"); using (var press = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = list.worldBound.center })) { press.target = list; hud.Presence.SendEvent(press); }
            yield return Shot("dropdown"); ui.Hints.Hide(); minimized.Close(); move.Close(); ui.Root.panel.visualTree.Q<VisualElement>(null, "unity-base-dropdown")?.RemoveFromHierarchy();
            hud.Toggle("settings", () => new SettingsWindow(ui, path)); hud.Toggle("help", () => Hud.HelpWindow(ui)); yield return null; window = hud.WindowOf("settings");
            // the icons of the Godot client, all of them, drawn by the interface
            var bad = UiIconData.Icons.Keys.Where(k => IconShapes.Of(k).Count == 0).ToList(); Expect(bad.Count == 0, "todos os ícones viram desenho: " + string.Join(", ", bad)); _checks++;
            var sheet = new FloatingWindow(ui, "icons", "Ícones (" + UiIconData.Icons.Count + ")", 1240f, 680f, new Vector2(20, 20)); var grid = new VisualElement(); grid.style.flexDirection = FlexDirection.Row; grid.style.flexWrap = Wrap.Wrap; sheet.Body.Add(grid);
            foreach (var key in UiIconData.Icons.Keys) { var cell = new VisualElement(); cell.style.width = 108; cell.style.height = 52; cell.style.alignItems = Align.Center; cell.Add(new Icon(key, 26)); var name = UiKit.Text(key, "lv-small", "lv-muted"); name.style.fontSize = 10; cell.Add(name); grid.Add(cell); }
            sheet.Open(); yield return Shot("icons"); sheet.Close();
            // the medallion shows the person's photo (the initial when there is none) and the long names of the bar shrink to fit instead of ending in "…"
            var photoTexture = new Texture2D(2, 2); LifeVerse.Unity.World.Pictures.Load(photoTexture, TestAssetsPng()); hud.SetPhoto(photoTexture); yield return null; yield return null; Expect(hud.HasPhoto, "a foto do perfil aparece no medalhão"); yield return Shot("medal-photo");
            hud.SetPhoto(null); yield return null; Expect(!hud.HasPhoto, "sem foto o medalhão mostra a inicial");
            yield return null; yield return null; var fitted = 0; var misfits = "";
            foreach (var tool in hud.BottomBar.Children().OfType<Button>().Where(b => b.resolvedStyle.display != DisplayStyle.None && b.contentRect.width > 1f && !string.IsNullOrEmpty(b.text)))
            {
                var wide = tool.MeasureTextSize(tool.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x; var size = tool.resolvedStyle.fontSize; fitted++;
                if (size < UiKit.ToolFontMin - .01f || size > UiKit.ToolFontMax + .01f || (wide > tool.contentRect.width + 1f && size > UiKit.ToolFontMin + .01f)) misfits += tool.name + " (fonte " + size + ", texto " + wide + ", espaço " + tool.contentRect.width + ") ";
            }
            Expect(fitted >= 5 && misfits.Length == 0, "os nomes da barra cabem, encolhendo até 10 se for preciso (" + fitted + " botões): " + misfits); _checks++;
            UiKit.IconOnly(hud.BottomBar.Q<Button>("btn-chat"), true); Expect(UiKit.IconOf(hud.BottomBar.Q<Button>("btn-chat")) == "chat" && hud.BottomBar.Q<Button>("btn-chat").text == "Chat", "o botão tem ícone e continua dizendo o nome"); UiKit.IconOnly(hud.BottomBar.Q<Button>("btn-chat"), false); _checks++;
            // the settings window changes things for real
            ((SettingsWindow)window).Show("Interface"); yield return Shot("settings-interface");
            // ⋮ › Comunicar › Microfone: the device, how to speak, the meter with the mark of the sensitivity, gain, automatic gain, noise reduction, low-cut, echo, test and recording
            { var micSettings = new UserSettings(); var micTest = new GameObject("mic-test").AddComponent<LifeVerse.Unity.Audio.MicTest>(); var micWindow = MicrophonePanel.Build(ui, micSettings, new SettingsStore(micSettings), micTest, null, null);
              yield return Shot("microphone"); Expect(micWindow.IsOpen && micWindow.resolvedStyle.width > 300f, "a janela do microfone abre e desenha"); _checks++; micWindow.Close(); Destroy(micTest.gameObject); }
            // the thumb of a scroll bar runs from one end of the bar to the other
            {
                var scrolled = new FloatingWindow(ui, "scroll-check", "Rolagem", 300f, 300f, new Vector2(700, 150)); var view = new ScrollView(); view.style.flexGrow = 1; view.style.minHeight = 0; for (var i = 0; i < 40; i++) view.Add(UiKit.Text("linha " + i)); scrolled.Body.style.flexGrow = 1; scrolled.Body.style.minHeight = 0; scrolled.Body.Add(view); scrolled.Open(); yield return null; yield return null; yield return null;
                var bar = view.verticalScroller; var thumb = bar.Q<VisualElement>("unity-dragger"); Expect(thumb != null && bar.worldBound.height > 50f, "a barra de rolagem aparece"); Expect(Mathf.Abs(thumb.worldBound.yMin - bar.worldBound.yMin) < 2f, "no começo o trilho está no topo: " + thumb.worldBound + " em " + bar.worldBound);
                bar.value = bar.highValue; yield return null; yield return null; Expect(Mathf.Abs(thumb.worldBound.yMax - bar.worldBound.yMax) < 2f, "no fim o trilho está embaixo: " + thumb.worldBound + " em " + bar.worldBound); yield return Shot("scroll-bar"); scrolled.Close(); _checks++;
            }
            window = hud.WindowOf("settings"); window.Close(); Expect(hud.WindowOf("settings") == null, "fechar a janela a tira"); _checks++;
            hud.Toggle("help", () => Hud.HelpWindow(ui)); Expect(hud.WindowOf("help") == null, "o botão de novo fecha a janela aberta"); _checks++;
            // the build tool and its terrain, as they open before any island answers
            var context = new ApiContext { Ui = ui, Api = new LifeVerse.Unity.World.IslandEntryClient("http://127.0.0.1:1"), Notices = notices, CurrentIsland = () => Guid.Empty };
            var builder = new BuildEditor(context, () => null, () => null, () => Vector3.zero, () => null); var terrainTools = new TerrainEditor(context, () => null, () => null, () => null);
            var build = new BuildWindow(context, builder, new BuildLinks { Terrain = terrainTools }); build.Open(); build.SetMode(BuildMode.Create); yield return null; yield return null; yield return Shot("build-create");
            build.SetMode(BuildMode.Edit); build.Show("Objeto"); yield return null; yield return Shot("build-object"); Expect(build.resolvedStyle.width > 300f, "a janela de construção abre e desenha");
            build.SetMode(BuildMode.Land); build.Terrain.Select(LifeVerse.Shared.Terrain.TerrainTool.Paint); yield return null; yield return null; yield return Shot("terrain-paint"); Expect(build.Terrain.PaintVisible && build.Terrain.LayerButtons == 8, "o terreno mostra os oito materiais ao pintar"); _checks++; build.Close();           
            // (scaled down, as at 1280x720, the measure of every text of the screen comes out twice as tall, the HUD's included, so the words are checked only at the size they are drawn)
            // the tutorial of the first entry over the whole screen: the welcome, a page of keys, flying, buying, the last page and one at night; every page fits its card
            var guide = new WelcomeWindow(ui, false, _ => { }); guide.Open();
            foreach (var (page, name) in new[] { (0, "tutorial-welcome"), (1, "tutorial-walk"), (3, "tutorial-fly"), (6, "tutorial-buy"), (9, "tutorial-explore") }) { guide.Show(page); yield return Shot(name); }
            for (var page = 0; page < guide.PageCount; page++)
            {
                guide.Show(page); yield return null; yield return null; var card = guide.Card.worldBound; var foot = guide.Q(null, "lv-tutorial-foot").worldBound; var stepList = guide.Q("tutorial-steps"); var steps = stepList.childCount > 0 ? stepList[stepList.childCount - 1].worldBound : stepList.worldBound; var rail = guide.Q("tutorial-rail").worldBound;
                Expect(card.width > 500f && card.yMax <= ui.Root.worldBound.yMax + 1f && foot.yMax <= card.yMax + 1f && steps.yMax <= rail.yMin + 1f && rail.yMax <= foot.yMin + 1f, "a página " + page + " do tutorial cabe no cartão: " + card + " " + steps + " " + foot);
                var spilled = Overflowing(guide); Expect(spilled.Count == 0 || Mathf.Abs(ui.Root.layout.height - Screen.height) > 1f, "nenhum texto do tutorial transborda (página " + page + "): " + string.Join("; ", spilled));
            }
            _checks++; ui.SetNight(true); guide.Show(4); yield return Shot("tutorial-night"); ui.SetNight(false); guide.Close();
            // "Aparência": the shape by groups, the skin and the compatibility of the body, as the person sees them before saving
            var looks = new AppearanceEditorWindow(context, new AppearanceHost(), "corpo"); looks.Open();
            looks.Preview("{\"displayName\":\"Douglas\",\"baseModel\":\"lifeverse_man\",\"skinColor\":\"#C89878\",\"hairColor\":\"#2A1A10\",\"hairStyle\":\"short\",\"eyeColor\":\"#3A5A40\",\"beardStyle\":\"none\",\"bodySettingsJson\":\"{\\\"belly\\\":40}\",\"faceSettingsJson\":\"{}\",\"skinSettingsJson\":\"{\\\"gloss\\\":55}\",\"equippedItems\":[]}");
            foreach (var (section, name) in new[] { ("corpo", "appearance-body"), ("nariz", "appearance-nose"), ("tronco", "appearance-torso"), ("pele", "appearance-skin"), ("compat", "appearance-compat") })
            {
                looks.Show(section); yield return Shot(name);
                Expect(looks.resolvedStyle.width > 300f, "o editor de aparência abre e desenha (" + section + ")");
                Expect(section is "pele" or "compat" || looks.Sliders.Count > 0, "a página " + section + " tem controles: " + looks.Sliders.Count);
            }
            _checks++; looks.Close();
        }
    }
}
