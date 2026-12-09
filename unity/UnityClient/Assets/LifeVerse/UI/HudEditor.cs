using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using LifeVerse.Shared.Avatar;
using LifeVerse.Unity.Avatar;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>What the HUD editor needs from the game: the HUD layer, a way to tell the island (the HUD's scripts hear their own moves) and what follows a save.</summary>
    public sealed class HudHost
    {
        public Func<HudAttachments> Huds;
        public Action<string> TellIsland;
        public Action Saved;
    }

    /// <summary>
    /// The editor of a HUD, as in the Second Life viewer: handles on the screen over the HUD (red X to the right, green Y up, blue Z the depth, drawn on the diagonal) that move, turn or
    /// stretch it, a drag on the HUD itself to move it freely, and a panel with every number (position, rotation, scale in X Y Z), its name, its point, whether it shows, how opaque it is,
    /// its layer, whether clicks reach it, whether it is locked or folded. Every change shows at once; "Salvar" keeps it on the platform (and comes back on the next login), "Cancelar" or
    /// closing puts it back. The units are the HUD's own (see <see cref="HudLayout"/>): 1 HUD metre is 200 pixels of the interface.
    /// </summary>
    public sealed class HudEditor : FloatingWindow
    {
        public const float HandleLength = 72f;
        private static readonly string[] PointKeys = HudLayout.Points;
        private readonly ApiContext _c; private readonly HudHost _host; private readonly AttachmentData _saved; private AttachmentData _now;
        private readonly TextField[] _fields = new TextField[9]; private readonly TextField _label, _layer; private readonly DropdownField _point; private readonly Slider _opacity;
        private readonly Toggle _visible, _interactive, _locked, _minimized, _proportions; private readonly Label _status; private readonly Gizmo _gizmo;
        private readonly Dictionary<AttachmentEditRules.Tool, Button> _tools = new Dictionary<AttachmentEditRules.Tool, Button>();
        private bool _filling, _closing, _saving; private int _axis = -1; private bool _body; private Vector2 _from; private Placement _start, _dragging;
        public AttachmentEditRules Model { get; }
        public AttachmentEditRules.Tool Tool { get; private set; } = AttachmentEditRules.Tool.Move;
        public Guid Id => _saved.Id;
        public AttachmentData Now => _now;
        public string Status => _status.text;
        public bool Saved { get; private set; }
        public IReadOnlyList<Vector2> HandleTips => _gizmo.Tips;

        public HudEditor(ApiContext context, AttachmentData target, HudHost host)
            : base(context.Ui, "hud-editor", "Editar HUD: " + target.Label, 400f, -1f, new Vector2(20, FloatingWindow.TopInset + 4f))
        {
            _c = context; _host = host; _saved = target.Copy(); _now = target.Copy(); SetIcon("monitor");
            Model = new AttachmentEditRules(new Placement(target.Position, target.Rotation, target.Scale)) { Reach = HudLayout.MaxOffset, PositionStep = 0f, RotationStep = 0f };
            var tools = UiKit.Row();
            foreach (var (tool, text) in new[] { (AttachmentEditRules.Tool.Move, "Mover"), (AttachmentEditRules.Tool.Rotate, "Girar"), (AttachmentEditRules.Tool.Scale, "Escalar") })
            { var t = tool; var b = UiKit.Button(text, () => SetTool(t)); b.tooltip = "Tecla " + (t == AttachmentEditRules.Tool.Move ? "M" : t == AttachmentEditRules.Tool.Rotate ? "R" : "E") + " com o editor aberto."; _tools[t] = b; tools.Add(b); }
            Body.Add(tools);
            string[] names = { "Posição", "Rotação", "Escala" };
            for (var row = 0; row < 3; row++)
            {
                var line = UiKit.Row(UiKit.Text(names[row], "lv-small")); line.Children().First().style.width = 64;
                for (var axis = 0; axis < 3; axis++) { var index = row * 3 + axis; var f = UiKit.Field("", false, 12); f.style.width = 82; f.tooltip = names[row] + " " + "XYZ"[axis] + (row == 0 ? " (metros da HUD: 1 = 200 pixels)" : row == 1 ? " (graus)" : " (1 = o tamanho do ponto)"); f.RegisterValueChangedCallback(_ => Typed()); _fields[index] = f; line.Add(f); }
                Body.Add(line);
            }
            _proportions = UiKit.Check("Manter as proporções ao escalar", true, on => Model.KeepProportions = on); Body.Add(_proportions);
            _label = UiKit.Field("Nome", false, HudLayout.MaxLabel, target.Hud.Label ?? ""); _label.RegisterValueChangedCallback(_ => Settings()); _label.style.flexGrow = 1;
            var pointNames = PointKeys.Select(k => AttachmentPoints.Find(k)?.Name ?? k).ToList();
            _point = new DropdownField("Ponto", pointNames, Math.Max(0, Array.IndexOf(PointKeys, target.Point))); _point.RegisterValueChangedCallback(_ => Settings()); Body.Add(_point);
            _opacity = new Slider("Opacidade", HudLayout.MinOpacity * 100f, 100f) { value = target.Hud.Opacity * 100f, showInputField = true }; _opacity.RegisterValueChangedCallback(_ => Settings()); Body.Add(_opacity);
            _layer = UiKit.Field("Camada", false, 4, target.Hud.Layer.ToString(CultureInfo.InvariantCulture)); _layer.tooltip = "De −50 a 50: a camada maior fica por cima das outras HUDs."; _layer.RegisterValueChangedCallback(_ => Settings()); _layer.style.width = 96; _layer.style.flexShrink = 0;
            Body.Add(UiKit.Row(_label, _layer));
            _visible = UiKit.Check("Visível", target.Hud.Visible, _ => Settings()); _interactive = UiKit.Check("Recebe cliques", target.Hud.Interactive, _ => Settings());
            _locked = UiKit.Check("Travada", target.Hud.Locked, _ => Settings()); _minimized = UiKit.Check("Minimizada", target.Hud.Minimized, _ => Settings());
            _locked.tooltip = "Travada: a HUD não se move sem querer (as alças e o arrasto ficam desligados)."; _minimized.tooltip = "Minimizada: a HUD fica pequena no seu ponto."; _interactive.tooltip = "Desligado, o clique passa pela HUD e vai para o mundo.";
            var options = UiKit.Row(_visible, _interactive, _locked, _minimized); options.style.flexWrap = Wrap.Wrap; Body.Add(options);
            var placeAgain = UiKit.Button("Restaurar posição", Restore); placeAgain.tooltip = "Volta ao meio do ponto, reta e no tamanho dela."; var bringBack = UiKit.Button("Trazer para a tela", Recover); bringBack.tooltip = "Traz de volta uma HUD empurrada para fora da tela.";
            Body.Add(UiKit.Row(placeAgain, bringBack));
            var undo = UiKit.Button("Desfazer", () => { Model.Undo(); Show(); }); undo.tooltip = "Ctrl+Z"; var redo = UiKit.Button("Refazer", () => { Model.Redo(); Show(); }); redo.tooltip = "Ctrl+Y";
            Body.Add(UiKit.Row(undo, redo, UiKit.Spacer(), UiKit.Button("Cancelar", Cancel), UiKit.Button("Salvar", Save, "lv-btn-primary")));
            _status = UiKit.Text("Arraste as alças sobre a HUD, ou a própria HUD para movê-la livremente. Os números mudam a HUD na hora.", "lv-small", "lv-muted"); _status.style.whiteSpace = WhiteSpace.Normal; Body.Add(_status);
            _gizmo = new Gizmo(this); context.Ui.HudLayer.Add(_gizmo);
            Body.schedule.Execute(Tick).Every(16);
            Closed += () => { if (!_closing) { _closing = true; Revert(); } _gizmo.RemoveFromHierarchy(); };
            SetTool(AttachmentEditRules.Tool.Move); Show();
        }

        public void SetTool(AttachmentEditRules.Tool tool) { Tool = tool; foreach (var p in _tools) p.Value.EnableInClassList("lv-btn-primary", p.Key == tool); }

        // ---- the numbers ----

        private static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        private static bool Parse(string text, out float value) => float.TryParse((text ?? "").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && float.IsFinite(value);

        /// <summary>A placement kept inside the HUD's limits: up to 24 HUD metres from the point, a depth of ±10, angles between −180 and 180, a scale between 0.05 and 10.</summary>
        public static Placement Limit(Placement p)
        {
            var next = p.Copy();
            for (var i = 0; i < 3; i++) { next.P[i] = Mathf.Clamp(next.P[i], -HudLayout.MaxOffset, HudLayout.MaxOffset); next.R[i] = AttachmentEditRules.Wrap(next.R[i]); next.S[i] = Mathf.Clamp(next.S[i], .05f, 10f); }
            next.P[2] = Mathf.Clamp(next.P[2], -HudLayout.MaxDepth, HudLayout.MaxDepth); return next;
        }

        /// <summary>How much a drag of some pixels along a handle changes: HUD metres for moving, degrees for turning (half a degree a pixel), a cell's worth of scale per 160 pixels.</summary>
        public static float AmountFor(AttachmentEditRules.Tool tool, float pixels) => tool == AttachmentEditRules.Tool.Move ? pixels / HudLayout.PixelsPerMetre : tool == AttachmentEditRules.Tool.Rotate ? pixels * .5f : pixels / HudLayout.Cell;

        private void Show()
        {
            _filling = true; var now = Model.Now; for (var i = 0; i < 3; i++) { _fields[i].value = F(now.P[i]); _fields[3 + i].value = F(now.R[i]); _fields[6 + i].value = F(now.S[i]); } _filling = false;
            Preview(now);
        }

        private void Preview(Placement p)
        {
            _now.Position = (float[])p.P.Clone(); _now.Rotation = (float[])p.R.Clone(); _now.Scale = (float[])p.S.Clone(); _host.Huds?.Invoke()?.Preview(_now);
        }

        private void Typed()
        {
            if (_filling) return; var values = new float[9];
            for (var i = 0; i < 9; i++) if (!Parse(_fields[i].value, out values[i])) return;
            var next = Limit(new Placement(values.Take(3).ToArray(), values.Skip(3).Take(3).ToArray(), values.Skip(6).ToArray()));
            Model.Commit(next); Preview(next);
        }

        /// <summary>The settings in the panel (name, point, opacity, layer, shown, clickable, locked, folded) shown at once.</summary>
        private void Settings()
        {
            if (_filling) return; var layer = int.TryParse(_layer.value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var l) ? Mathf.Clamp(l, HudLayout.MinLayer, HudLayout.MaxLayer) : _now.Hud.Layer;
            var label = string.IsNullOrWhiteSpace(_label.value) ? null : _label.value.Trim();
            _now.Hud = new HudSettings(_visible.value, _locked.value, Mathf.Clamp(_opacity.value / 100f, HudLayout.MinOpacity, 1f), layer, _minimized.value, label, _interactive.value);
            var index = _point.index; if (index >= 0 && index < PointKeys.Length) _now.Point = PointKeys[index];
            _host.Huds?.Invoke()?.Preview(_now);
        }

        /// <summary>Changes as the checks (and the keys) do them.</summary>
        public void SetNumbers(float[] position, float[] rotation, float[] scale) { var next = Limit(new Placement(position ?? Model.Now.P, rotation ?? Model.Now.R, scale ?? Model.Now.S)); Model.Commit(next); Show(); }
        public void SetOpacity(float opacity) { _opacity.value = Mathf.Clamp01(opacity) * 100f; Settings(); }
        public void SetLayer(int layer) { _layer.value = layer.ToString(CultureInfo.InvariantCulture); Settings(); }
        public void SetVisible(bool on) { _visible.value = on; Settings(); }
        public void SetPoint(string key) { var i = Array.IndexOf(PointKeys, key); if (i >= 0) { _point.index = i; Settings(); } }
        public void DragBy(int axis, float pixels) { if (_now.Hud.Locked) return; Model.Commit(Limit(Model.Dragged(Model.Now, Tool, axis, AmountFor(Tool, pixels)))); Show(); }

        /// <summary>"Restaurar posição": back to the middle of its point, straight, at its own size.</summary>
        public void Restore() { Model.Commit(new Placement(new float[3], new float[3], new[] { 1f, 1f, 1f })); Show(); }

        /// <summary>"Trazer para a tela": a HUD pushed off the screen comes back to the nearest place where it can be reached.</summary>
        public void Recover()
        {
            var huds = _host.Huds?.Invoke(); var space = huds != null ? huds.Space : new Vector2(Screen.width, Screen.height); var now = Model.Now;
            var (x, y) = HudLayout.Recover(_now.Point, now.P[0], now.P[1], now.S[0], now.S[1], space.x, space.y); var next = now.Copy(); next.P[0] = x; next.P[1] = y; Model.Commit(Limit(next)); Show();
        }

        // ---- the handles ----

        private void Tick()
        {
            if (Body.panel == null) return; var huds = _host.Huds?.Invoke(); var box = huds != null ? huds.BoxOf(_saved.Id) : default;
            _gizmo.Build(box, Tool, !_now.Hud.Locked && _now.Hud.Visible);
            var keyboard = Keyboard.current; var typing = _c.Ui.Root.panel?.focusController?.focusedElement is TextField;
            if (keyboard != null && !typing)
            {
                if (keyboard.mKey.wasPressedThisFrame) SetTool(AttachmentEditRules.Tool.Move); if (keyboard.rKey.wasPressedThisFrame) SetTool(AttachmentEditRules.Tool.Rotate); if (keyboard.eKey.wasPressedThisFrame) SetTool(AttachmentEditRules.Tool.Scale);
                if (keyboard.ctrlKey.isPressed && keyboard.zKey.wasPressedThisFrame) { Model.Undo(); Show(); }
                if (keyboard.ctrlKey.isPressed && keyboard.yKey.wasPressedThisFrame) { Model.Redo(); Show(); }
            }
            var mouse = Mouse.current; if (mouse == null || huds == null) return;
            var screen = mouse.position.ReadValue(); var panel = huds.UiPoint(screen);
            if (mouse.leftButton.wasPressedThisFrame && !UiKit.IsOver(_c.Ui.Root, screen) && !FollowCamera.AltCameraActive)
            {
                if (_now.Hud.Locked) { if (box.Contains(panel)) _status.text = "A HUD está travada: desmarque \"Travada\" para movê-la."; return; }
                _axis = _gizmo.HandleAt(panel); _body = _axis < 0 && box.Contains(panel) && Tool == AttachmentEditRules.Tool.Move;
                if (_axis >= 0 || _body) { _from = panel; _start = Model.Now.Copy(); }
            }
            else if ((_axis >= 0 || _body) && mouse.leftButton.isPressed)
            {
                Placement next;
                if (_body) { var d = panel - _from; next = _start.Copy(); next.P[0] += d.x / HudLayout.PixelsPerMetre; next.P[1] -= d.y / HudLayout.PixelsPerMetre; }
                else { var (a, b) = _gizmo.Segment(_axis); var along = (b - a).normalized; next = Model.Dragged(_start, Tool, _axis, AmountFor(Tool, Vector2.Dot(panel - _from, along))); }
                _dragging = Limit(next); Preview(_dragging);
            }
            else if (_axis >= 0 || _body) { _axis = -1; _body = false; if (_dragging != null) { Model.Commit(_dragging); _dragging = null; Show(); } }
        }

        // ---- saving and cancelling ----

        private bool PlacementChanged => !Model.Now.Same(new Placement(_saved.Position, _saved.Rotation, _saved.Scale)) || _now.Point != _saved.Point;
        private bool SettingsChanged => !Equals(_now.Hud, _saved.Hud);

        public void Save()
        {
            if (_saving) return; if (!PlacementChanged && !SettingsChanged) { _closing = true; Close(); return; }
            _saving = true; _status.text = "Salvando…"; _status.RemoveFromClassList("lv-bad"); var now = Model.Now; var id = _saved.Id; var route = AttachmentsWindow.Route + "/" + id; var hud = _now.Hud; var point = _now.Point;
            void Fail((int Status, string Body) r) { _saving = false; _status.text = AttachmentsWindow.Explain(r.Body) ?? UiTasks.Explain(r.Status, r.Body); _status.AddToClassList("lv-bad"); }
            bool Ok((int Status, string Body) r) => r.Status >= 200 && r.Status < 300;
            void Settings() => this.Then(_c.Api.ApiAsync("PATCH", route + "/hud", JsonSerializer.Serialize(new { visible = hud.Visible, locked = hud.Locked, opacity = hud.Opacity, layer = hud.Layer, minimized = hud.Minimized, label = hud.Label ?? "", interactive = hud.Interactive })), r =>
            {
                if (!Ok(r)) { Fail(r); return; } Done();
            });
            void Placement() => this.Then(_c.Api.ApiAsync("PATCH", route, JsonSerializer.Serialize(new { position = now.P, rotation = now.R, scale = now.S })), r => { if (!Ok(r)) { Fail(r); return; } if (SettingsChanged) Settings(); else Done(); });
            void Done()
            {
                _saving = false; Saved = true; Model.Accept();
                if (PlacementChanged) _host.TellIsland?.Invoke(JsonSerializer.Serialize(new { hud_object = true, attachmentId = id, @event = "moved", point, position = now.P, rotation = now.R, scale = now.S }));
                if (hud.Visible != _saved.Hud.Visible) _host.TellIsland?.Invoke(JsonSerializer.Serialize(new { hud_object = true, attachmentId = id, @event = "visibility", visible = hud.Visible }));
                _saved.Point = point; _saved.Position = (float[])now.P.Clone(); _saved.Rotation = (float[])now.R.Clone(); _saved.Scale = (float[])now.S.Clone(); _saved.Hud = hud;
                _c.Notices.Show("HUD salva.", NoticeKind.Good); _host.Saved?.Invoke(); _closing = true; Close();
            }
            if (point != _saved.Point) this.Then(_c.Api.ApiAsync("POST", route + "/move", JsonSerializer.Serialize(new { point, mode = "add" })), r => { if (!Ok(r)) { Fail(r); return; } Placement(); });   // the move puts it at the point's middle; the placement follows
            else if (PlacementChanged) Placement();
            else Settings();
        }

        public void Cancel() { if (_saving) return; _closing = true; Revert(); Close(); }
        private void Revert() { _now = _saved.Copy(); _host.Huds?.Invoke()?.Preview(_saved); }

        /// <summary>The handles over the HUD: an arrow (move), an arc (turn) or a square (stretch) per axis; X red to the right, Y green up, Z blue on the diagonal (depth).</summary>
        private sealed class Gizmo : VisualElement
        {
            private static readonly Color[] Colours = { new Color(.95f, .3f, .3f), new Color(.35f, .9f, .4f), new Color(.35f, .55f, 1f) };
            private static readonly Vector2[] Directions = { new Vector2(1f, 0f), new Vector2(0f, -1f), new Vector2(-.7071f, .7071f) };
            private readonly HudEditor _editor; private readonly Vector2[] _a = new Vector2[3], _b = new Vector2[3]; private bool _shown; private Rect _box; private AttachmentEditRules.Tool _tool;
            public IReadOnlyList<Vector2> Tips => _shown ? _b.ToList() : new List<Vector2>();
            public Gizmo(HudEditor editor) { _editor = editor; pickingMode = PickingMode.Ignore; style.position = Position.Absolute; style.left = style.top = style.right = style.bottom = 0; generateVisualContent += Draw; }

            public void Build(Rect box, AttachmentEditRules.Tool tool, bool active)
            {
                _box = box; _tool = tool; _shown = active && box.width > 0f;
                if (_shown) for (var axis = 0; axis < 3; axis++) { _a[axis] = box.center; _b[axis] = box.center + Directions[axis] * HandleLength; }
                MarkDirtyRepaint();
            }

            public (Vector2, Vector2) Segment(int axis) => (_a[axis], _b[axis]);
            public int HandleAt(Vector2 panel) { if (!_shown) return -1; for (var axis = 0; axis < 3; axis++) if (BuildEditor.DistanceToSegment(panel, _a[axis], _b[axis]) < 12f && (panel - _a[axis]).magnitude > 10f) return axis; return -1; }

            private void Draw(MeshGenerationContext context)
            {
                if (_box.width <= 0f) return; var painter = context.painter2D;
                painter.lineWidth = 1.5f; painter.strokeColor = new Color(.07f, .95f, .88f, .9f); painter.BeginPath(); painter.MoveTo(_box.min); painter.LineTo(new Vector2(_box.xMax, _box.yMin)); painter.LineTo(_box.max); painter.LineTo(new Vector2(_box.xMin, _box.yMax)); painter.ClosePath(); painter.Stroke();
                if (!_shown) return; painter.lineWidth = 3.2f;
                for (var axis = 0; axis < 3; axis++)
                {
                    var a = _a[axis]; var b = _b[axis]; var dir = (b - a).normalized; var side = new Vector2(-dir.y, dir.x); painter.strokeColor = Colours[axis]; painter.fillColor = Colours[axis];
                    painter.BeginPath(); painter.MoveTo(a + dir * 10f); painter.LineTo(b); painter.Stroke();
                    painter.BeginPath();
                    if (_tool == AttachmentEditRules.Tool.Move) { painter.MoveTo(b + dir * 12f); painter.LineTo(b + side * 6f); painter.LineTo(b - side * 6f); painter.ClosePath(); painter.Fill(); }
                    else if (_tool == AttachmentEditRules.Tool.Scale) { painter.MoveTo(b + (dir + side) * 6f); painter.LineTo(b + (dir - side) * 6f); painter.LineTo(b - (dir + side) * 6f); painter.LineTo(b - (dir - side) * 6f); painter.ClosePath(); painter.Fill(); }
                    else { painter.Arc(b, 8f, 0f, 360f); painter.Stroke(); }
                }
            }
        }
    }
}
