#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// Sending a 3D model, laid out as the "Upload Model" window of the Second Life viewer: the name, the five tabs (level of detail, physics, upload options, the avatar's
    /// skeleton and the log), a real 3D view of what will be sent, and below, the price: "Calcular peso e preço" asks the platform, and only then "Enviar" appears. Nothing is
    /// sent before that button, and any change asks for the price again. The window floats, is dragged and resized; what does not fit scrolls above buttons that stay in sight.
    /// What the platform cannot do yet is greyed out and says why.
    /// </summary>
    public sealed partial class ModelUploadWindow : FloatingWindow
    {
        public static readonly string[] Tabs = { "Level of Detail", "Physics", "Upload options", "Overrides", "Log" };
        private static readonly string[] TabNames = { "Nível de detalhe", "Física", "Opções de envio", "Substituições", "Registro" };
        private static readonly string[] TabKeys = { "lod", "physics", "options", "rigging", "log" };

        /// <summary>The collision an imported model is placed with (the setting "Colisão de modelos importados" follows it and is followed).</summary>
        public static string CollisionShape = "triangle";
        /// <summary>Told when the person picks another collision in the window.</summary>
        public static Action<string>? CollisionChosen;

        public const float DesignWidth = 1421f, DesignHeight = 906f, TitleHeight = 36f;
        private static readonly Vector2 DefaultPlace = new Vector2(249f, 87f);

        private readonly ApiContext _c; private readonly BuildEditor? _editor;
        private readonly BuildCanvas _canvas; private readonly ModelStage _stage;
        private readonly ScrollView _middle; private readonly VisualElement _page, _tabBar, _tabLine, _tools;
        private readonly Button[] _tabButtons = new Button[5];
        private readonly Dictionary<string, BuildSlot> _slots = new Dictionary<string, BuildSlot>();
        private readonly HashSet<string> _inPage = new HashSet<string>();
        private float _width = DesignWidth, _height = DesignHeight;
        private bool _closed, _ready;

        public string Tab { get; private set; } = Tabs[0];
        public BuildCanvas Canvas => _canvas;
        public ModelStage Stage => _stage;

        public ModelUploadWindow(ApiContext context, BuildEditor? editor) : base(context.Ui, "model-upload", "Importar modelo 3D", DesignWidth, DesignHeight, DefaultPlace)
        {
            _c = context; _editor = editor; SetIcon("download"); AddToClassList("bt-window"); AddToClassList("up-window");
            if (Resources.Load<StyleSheet>("LifeVerse/UI/BuildTool") is { } shared) styleSheets.Add(shared);
            if (Resources.Load<StyleSheet>("LifeVerse/UI/Upload") is { } own) styleSheets.Add(own);
            Bar.style.height = TitleHeight;
            // the coordinates are measured from the window's outer corner: the body covers the whole of it, its 1 px border taken back, and lets the title bar be dragged
            Body.pickingMode = PickingMode.Ignore; Body.style.position = Position.Absolute; Body.style.left = -1f; Body.style.top = -1f;
            this.Q("window-grip")?.BringToFront();
            _canvas = new BuildCanvas(UploadLayout.Sheet("model"));
            foreach (var slot in _canvas.Sheet.Slots) _slots[slot.Name] = slot;

            _middle = new ScrollView(ScrollViewMode.Vertical) { name = "model-middle", horizontalScrollerVisibility = ScrollerVisibility.Hidden }; _middle.AddToClassList("up-middle"); _middle.style.position = Position.Absolute;
            _page = new VisualElement { name = "model-page", pickingMode = PickingMode.Ignore }; _page.style.flexShrink = 0; _middle.Add(_page); Body.Add(_middle);
            _stage = new ModelStage(); _tools = new VisualElement { name = "camera-tools", pickingMode = PickingMode.Ignore }; _tools.AddToClassList("up-tools");

            foreach (var slot in _canvas.Sheet.Slots) Make(slot);

            _tabBar = new VisualElement { name = "tabs" }; _tabBar.AddToClassList("up-tabs"); _tabBar.style.position = Position.Absolute;
            for (var i = 0; i < Tabs.Length; i++)
            {
                var index = i; var button = new Button(() => ShowTab(Tabs[index])) { text = TabNames[i], name = "tab-" + TabKeys[i] }; button.AddToClassList("lv-btn"); button.AddToClassList("up-tab"); _tabButtons[i] = button; _tabBar.Add(button);
            }
            _tabLine = new VisualElement { pickingMode = PickingMode.Ignore }; _tabLine.AddToClassList("up-tab-line"); _tabLine.style.position = Position.Absolute; Body.Add(_tabLine); Body.Add(_tabBar);
            BuildTools();

            Wire();
            Relayout(DesignWidth, DesignHeight);
            RegisterCallback<GeometryChangedEvent>(_ => { if (Minimized) return; var w = resolvedStyle.width; var h = resolvedStyle.height; if (w > 100f && (Mathf.Abs(w - _width) > .5f || Mathf.Abs(h - _height) > .5f)) Relayout(w, h); });
            Closed += Release;
            schedule.Execute(FitToScreen);
            _ready = true; ResetForm(); ShowTab(Tabs[0]); LoadCapabilities();
        }

        // a file that is already going is let go to the end (the person is told how it went); a question for a price is dropped
        private void Release()
        {
            if (_closed) return; _closed = true; if (!_sending) _cancel?.Cancel(); _materials?.Close(); _materials = null; _stage.Dispose();
        }

        protected override void OnMinimized(bool minimized) => _stage.Run(!minimized);

        /// <summary>How much the whole window is drawn smaller to fit a screen narrower (or shorter) than it can be made.</summary>
        public float Shrink { get; private set; } = 1f;

        /// <summary>
        /// No taller than the screen: a short one takes from the preview and the tab pages. A screen still too small (the interface scaled up a lot) draws the whole window
        /// smaller, so its organisation stays and nothing falls outside.
        /// </summary>
        public void FitToScreen()
        {
            if (_closed) return; var screen = Ui.WindowLayer.layout;
            if (!(screen.height >= 300f) || !(screen.width >= 300f)) { schedule.Execute(FitToScreen).ExecuteLater(50); return; }
            const float least = DesignHeight - UploadLayout.MaxMissing;
            Shrink = Mathf.Min(1f, (screen.width - 4f) / DesignWidth, (screen.height - 4f) / least);
            style.transformOrigin = new TransformOrigin(0f, 0f); style.scale = new Scale(new Vector3(Shrink, Shrink, 1f));
            // before the first layout the window has no size of its own yet: it starts as designed
            var tall = resolvedStyle.height > 100f ? resolvedStyle.height : DesignHeight; var wide = resolvedStyle.width > 100f ? resolvedStyle.width : DesignWidth;
            var height = Mathf.Clamp(tall, least, Mathf.Max(least, (screen.height - 4f) / Shrink)); var width = Mathf.Max(DesignWidth, Mathf.Min(wide, (screen.width - 4f) / Shrink));
            style.height = height; style.width = width;
            var left = float.IsFinite(resolvedStyle.left) ? resolvedStyle.left : DefaultPlace.x; var top = float.IsFinite(resolvedStyle.top) ? resolvedStyle.top : DefaultPlace.y;
            style.left = Mathf.Clamp(left, 0f, Mathf.Max(0f, screen.width - width * Shrink)); style.top = Mathf.Clamp(top, 0f, Mathf.Max(0f, screen.height - height * Shrink)); Relayout(width, height);
        }

        /// <summary>Puts every component where it goes in a window of this size (the grip never makes it smaller than it can be used).</summary>
        public void Relayout(float width, float height)
        {
            if (!float.IsFinite(width) || !float.IsFinite(height)) return;
            var wanted = new Vector2(Mathf.Max(DesignWidth, width), Mathf.Max(DesignHeight - UploadLayout.MaxMissing, height));
            if (wanted.x - width > .5f || wanted.y - height > .5f) { style.width = wanted.x; style.height = wanted.y; }
            _width = wanted.x; _height = wanted.y; Body.style.width = _width; Body.style.height = _height;
            var extra = _height - DesignHeight; var pageTop = UploadLayout.TabsTop; var pageHeight = UploadLayout.FooterTop - UploadLayout.TabsTop;
            _middle.style.left = 0f; _middle.style.top = pageTop; _middle.style.width = UploadLayout.RightColumn + 6f; _middle.style.height = pageHeight + extra;
            _middle.verticalScrollerVisibility = extra < -.5f ? ScrollerVisibility.AlwaysVisible : ScrollerVisibility.Hidden;
            _page.style.width = UploadLayout.RightColumn; _page.style.height = pageHeight + Mathf.Max(0f, extra);
            foreach (var pair in _canvas.Parts)
            {
                if (!_slots.TryGetValue(pair.Key, out var slot)) continue; var area = UploadLayout.Model(slot, _canvas.Sheet.Size, _width, _height); var element = pair.Value;
                element.style.left = area.x; element.style.top = _inPage.Contains(pair.Key) ? area.y - pageTop : area.y; element.style.height = area.height;
                if (element is Toggle) element.style.maxWidth = area.width; else element.style.width = area.width;
            }
            var tabs = _slots["import_tab"].Area; _tabBar.style.left = tabs.x + 4f; _tabBar.style.top = tabs.y; _tabBar.style.width = tabs.width - 8f; _tabBar.style.height = 30f;
            _tabLine.style.left = tabs.x + 4f; _tabLine.style.top = tabs.y + 29f; _tabLine.style.width = tabs.width - 8f; _tabLine.style.height = 2f;
        }

        // ---- the components ------------------------------------------------------------------------------------------------------------

        private static readonly HashSet<string> Skipped = new HashSet<string> { "Retain%", "Retain%_label", "Close Holes (Slow)", "decompose_cancel", "simplify_cancel", "last_tab", "import_tab", "skin_too_many_joints", "skin_unknown_joint" };

        private void Make(BuildSlot slot)
        {
            var name = slot.Name; if (Skipped.Contains(name)) return;
            VisualElement? element = null; var words = UploadTexts.Of(name);
            switch (slot.Type)
            {
                case "panel": if (name == "preview_panel") { element = new VisualElement { name = name }; element.AddToClassList("up-preview"); _stage.View.style.flexGrow = 1; element.Add(_stage.View); element.Add(_tools); } break;
                case "text": { var label = new Label(words) { pickingMode = PickingMode.Position }; label.AddToClassList("bt-text"); element = label; if (name.EndsWith("step_name", StringComparison.Ordinal) || name == "method_label" || name == "second_step_label" || name == "text" || name == "text#2" || name == "upload_fee") label.AddToClassList("bt-title"); if (name.Contains("breakdown") || name == "warning_message" || name == "conflicts_description" || name == "status" || name.EndsWith("_message_text", StringComparison.Ordinal)) label.AddToClassList("up-lines"); break; }
                case "view_border": { var line = new VisualElement { pickingMode = PickingMode.Ignore }; line.AddToClassList(slot.Area.height < 3f || name.StartsWith("price_breakdown_border", StringComparison.Ordinal) ? "bt-line" : "up-frame"); element = line; break; }
                case "line_editor": { var field = new TextField { name = name }; field.AddToClassList("bt-input"); element = field; break; }
                case "button": { var button = new Button { text = words, name = name }; button.AddToClassList("lv-btn"); button.AddToClassList("bt-btn"); if (name == "ok_btn" || name == "calculate_btn") button.AddToClassList("lv-btn-primary"); element = button; break; }
                case "check_box": { var toggle = new Toggle { text = words, name = name }; toggle.AddToClassList("bt-check"); element = toggle; break; }
                case "spinner": element = new BuildSpinner("", 0f, name == "import_scale" ? "Escala" : name == "pelvis_offset" ? "Altura do avatar" : name == "crease_angle" ? "Ângulo" : name) { name = name }; break;
                case "combo_box": { var combo = new DropdownField(new List<string> { "—" }, 0) { name = name }; combo.AddToClassList("bt-combo"); element = combo; break; }
                case "slider": { var slider = new Slider(0f, 3f) { name = name }; slider.AddToClassList("bt-slider"); element = slider; break; }
                case "scroll_list": { var list = new ScrollView { name = name, horizontalScrollerVisibility = ScrollerVisibility.Hidden }; list.AddToClassList("up-list"); element = list; break; }
                case "text_editor": { var list = new ScrollView { name = name }; list.AddToClassList("up-list"); element = list; break; }
                case "icon": { var holder = new VisualElement { name = name, pickingMode = PickingMode.Ignore }; holder.AddToClassList("up-mark"); element = holder; break; }
            }
            if (element == null) return;
            var page = slot.Tab != null; element.name = name;
            _canvas.Put(name, element, slot.Area, page ? _page : Body);
            if (page) _inPage.Add(name);
        }

        private void BuildTools()
        {
            Button Tool(string name, string tip, string icon, Action run)
            {
                var button = new Button(run) { name = name, tooltip = tip }; button.AddToClassList("lv-btn"); button.AddToClassList("up-tool"); button.Add(new Icon(icon, 15)); _tools.Add(button); return button;
            }
            Tool("view-reset", "Restaurar a câmera (Home)", "reset", () => _stage.ResetCamera());
            Tool("view-centre", "Centralizar o modelo", "focus", () => _stage.Centre());
            _lightButton = Tool("view-light", "", "sun", () => { _stage.NextLighting(); _lightButton!.tooltip = "Iluminação: " + ModelStage.Lightings[_stage.Lighting] + " (clique para trocar)"; });
            _lightButton.tooltip = "Iluminação: " + ModelStage.Lightings[0] + " (clique para trocar)";
            _gridButton = Tool("view-grid", "Grade no chão", "grid", () => { _stage.Grid = !_stage.Grid; MarkTools(); });
            _axesButton = Tool("view-axes", "Eixos do arquivo: X vermelho, Y verde, Z azul", "move-all", () => { _stage.Axes = !_stage.Axes; MarkTools(); });
            _materialsButton = Tool("view-materials", "Materiais e texturas do modelo", "texture", ToggleMaterials);
            _pose = new DropdownField(Poses.Select(p => p.Label).ToList(), 0) { name = "view-pose", tooltip = "Ver o modelo no avatar, com as animações do jogo" }; _pose.AddToClassList("bt-combo"); _pose.AddToClassList("up-pose"); _tools.Add(_pose);
            _pose.RegisterValueChangedCallback(_ => ChoosePose(Poses[Math.Max(0, _pose.index)].State));
            MarkTools();
        }

        private Button? _lightButton, _gridButton, _axesButton, _materialsButton; private DropdownField _pose = null!;
        private static readonly (string State, string Label)[] Poses = { ("", "Pose do arquivo"), ("Idle", "Parado"), ("Walk", "Andando"), ("Run", "Correndo"), ("Dance", "Dançando") };

        private void MarkTools() { _gridButton?.EnableInClassList("lv-btn-selected", _stage.Grid); _axesButton?.EnableInClassList("lv-btn-selected", _stage.Axes); _materialsButton?.EnableInClassList("lv-btn-selected", _materials != null && _materials.IsOpen); }

        // ---- tabs -------------------------------------------------------------------------------------------------------------------------

        public void ShowTab(string tab)
        {
            var index = Array.IndexOf(Tabs, tab); if (index < 0) return; Tab = tab;
            for (var i = 0; i < Tabs.Length; i++) _tabButtons[i].EnableInClassList("lv-btn-selected", i == index);
            _middle.scrollOffset = Vector2.zero;
            Refresh();
        }

        // ---- small helpers ----------------------------------------------------------------------------------------------------------------

        private void Words(string name, string text) { if (_canvas.Part(name) is Label label) label.text = text; }
        private string WordsOf(string name) => _canvas.Part(name) is Label label ? label.text : "";
        private bool On(string name) => _canvas.Check(name)?.value == true;
        private void Set(string name, bool value) => _canvas.Check(name)?.SetValueWithoutNotify(value);
        private void Click(string name, Action run) { if (_canvas.Button(name) is { } button) button.clicked += run; }
        private void Toggled(string name, Action<bool> run) => _canvas.Check(name)?.RegisterValueChangedCallback(e => run(e.newValue));
        private void Choices(string name, IEnumerable<string> choices, int index) { var combo = _canvas.Combo(name); if (combo == null) return; combo.choices = choices.ToList(); combo.SetValueWithoutNotify(combo.choices[Mathf.Clamp(index, 0, combo.choices.Count - 1)]); }
        private void Picked(string name, Action<int> run) { var combo = _canvas.Combo(name); combo?.RegisterValueChangedCallback(_ => run(combo.index)); }
        private void Tip(string name, string tip) { if (_canvas.Part(name) is { } part) part.tooltip = tip; }
        private static readonly CultureInfo Portuguese = CultureInfo.CreateSpecificCulture("pt-BR");
        private static string Count(long n) => n.ToString("N0", Portuguese);
        private static string Bytes(long n) => n >= 1024 * 1024 ? (n / (1024f * 1024f)).ToString("0.#", Portuguese) + " MB" : n >= 1024 ? (n / 1024f).ToString("0", Portuguese) + " KB" : n + " B";
        private static string Metres(float m) => m.ToString("0.###", Portuguese);
    }
}
