#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using LifeVerse.Shared.Avatar;
using LifeVerse.Unity.Avatar;
using LifeVerse.Unity.Models;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>What a collision of the platform looks like around a model.</summary>
    public enum ColliderShape { None, Box, Convex, Triangle, Sphere, Cylinder }

    /// <summary>
    /// The 3D view of the model upload window: its own camera and lights in a corner of the scene far from the island, drawing into a picture the window shows. The model is the one
    /// that will be sent (read by the same loader the world uses), with lines over it for the edges, the collision, the skeleton, the grid and the axes. Drag to turn, drag with the
    /// right button (or Shift) to slide, wheel to come closer. Everything it made is destroyed with <see cref="Dispose"/>; nothing of it is known to the island or sent to anybody.
    /// </summary>
    public sealed class ModelStage : IDisposable
    {
        public const float StageY = -3600f, Aside = 400f, FieldOfView = 32f;
        // the exposure of the preview (EV): it lights the model; the lines and the backdrop keep their own colours
        private const float Exposure = 13f;
        public static readonly string[] Lightings = { "Estúdio", "De frente", "Sol alto" };
        public static readonly Color Backdrop = new Color(.1f, .15f, .18f);

        public readonly Image View = new Image { scaleMode = ScaleMode.StretchToFill };
        public RenderTexture? Texture { get; private set; }
        private readonly GameObject _root, _holder, _overlay; private readonly Camera _camera; private readonly VolumeProfile _profile; private readonly Light[] _lights = new Light[3];
        private readonly List<UnityEngine.Object> _made = new List<UnityEngine.Object>();
        private GameObject? _model, _posed; private GLTFast.GltfImport? _import, _garment; private ModelScene? _scene; private int _generation, _poseGeneration;
        private readonly Dictionary<Renderer, Material[]> _own = new Dictionary<Renderer, Material[]>(); private Material? _plain;
        private SkeletalBody? _body; private SkeletonClip? _clip; private float _clipTime; private readonly IVisualElementScheduledItem _tick;
        private bool _disposed;

        // what is shown
        private bool _edges, _physics, _textures = true, _weights, _skeleton, _grid = true, _axes = true; private int _joint; private float _scale = 1f; private ColliderShape _collider = ColliderShape.Box;
        // the lines are made again only when something changes: a model may have hundreds of thousands of edges
        public bool Edges { get => _edges; set { if (_edges == value) return; _edges = value; Redraw(); } }
        public bool Physics { get => _physics; set { if (_physics == value) return; _physics = value; Redraw(); } }
        public ColliderShape Collider { get => _collider; set { if (_collider == value) return; _collider = value; if (_physics) Redraw(); } }
        public bool Textures { get => _textures; set { _textures = value; Paint(); } }
        public bool Skeleton { get => _skeleton; set { if (_skeleton == value) return; _skeleton = value; Redraw(); } }
        public bool Weights { get => _weights; set { if (_weights == value) return; _weights = value; Redraw(); } }
        public int Joint { get => _joint; set { if (_joint == value) return; _joint = value; if (_weights || _skeleton) Redraw(); } }
        public bool Grid { get => _grid; set { if (_grid == value) return; _grid = value; Redraw(); } }
        public bool Axes { get => _axes; set { if (_axes == value) return; _axes = value; Redraw(); } }
        public float ModelScale { get => _scale; set { var wanted = Mathf.Max(.0001f, value); if (Mathf.Approximately(_scale, wanted)) return; _scale = wanted; Redraw(); } }
        public int Lighting { get; private set; }

        // the camera: it turns around a point
        public float Yaw { get; private set; } = 28f;
        public float Pitch { get; private set; } = 18f;
        public float Distance { get; private set; } = 4f;
        public Vector3 Target { get; private set; }

        public bool Loaded { get; private set; }
        public string Problem { get; private set; } = "";
        public string PoseName { get; private set; } = "";
        public ModelScene? Scene => _scene;
        public ConvexHull.Result? Hull { get; private set; }
        private bool _hullMade;
        public event Action? Changed;
        /// <summary>How many line pictures are over the model now (for the tests).</summary>
        public int Overlays => _overlay.transform.childCount;
        public bool Alive => !_disposed && _root != null;
        public GameObject Root => _root;

        private static int _stages;

        public ModelStage()
        {
            View.AddToClassList("up-view"); View.focusable = true;
            _root = new GameObject("Upload preview"); _root.transform.position = new Vector3(Aside + 60f * (_stages++ % 8), StageY, 0f);
            _holder = Child("Model", _root.transform); _overlay = Child("Lines", _root.transform);
            var cameraObject = Child("Camera", _root.transform); _camera = cameraObject.AddComponent<Camera>(); _camera.fieldOfView = FieldOfView; _camera.nearClipPlane = .02f; _camera.farClipPlane = 2000f; _camera.enabled = false;
            var data = cameraObject.AddComponent<HDAdditionalCameraData>(); data.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color; data.backgroundColorHDR = Backdrop.linear; data.antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.customRenderingSettings = true;
            foreach (var off in new[] { FrameSettingsField.AtmosphericScattering, FrameSettingsField.Volumetrics, FrameSettingsField.MotionBlur, FrameSettingsField.DepthOfField, FrameSettingsField.Bloom }) { data.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)off] = true; data.renderingPathCustomFrameSettings.SetEnabled(off, false); }
            for (var i = 0; i < _lights.Length; i++) { var o = Child("Light " + i, _root.transform); var light = o.AddComponent<Light>(); light.type = LightType.Directional; o.AddComponent<HDAdditionalLightData>(); _lights[i] = light; }
            // the exposure of the preview is its own: a volume only the camera inside it sees, so the island keeps its light
            var area = Child("Exposure", _root.transform); var box = area.AddComponent<BoxCollider>(); box.isTrigger = true; box.size = Vector3.one * 55f;
            var volume = area.AddComponent<Volume>(); volume.isGlobal = false; volume.priority = 100f; _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var exposure = _profile.Add<UnityEngine.Rendering.HighDefinition.Exposure>(true); exposure.mode.Override(ExposureMode.Fixed); exposure.fixedExposure.Override(Exposure); volume.sharedProfile = _profile;
            SetLighting(0); Place();
            View.RegisterCallback<GeometryChangedEvent>(_ => Fit());
            Pointer();
            _tick = View.schedule.Execute(Animate).Every(30);
        }

        private static GameObject Child(string name, Transform parent) { var o = new GameObject(name); o.transform.SetParent(parent, false); return o; }

        private void Fit()
        {
            if (_disposed) return;
            var width = Mathf.Clamp(Mathf.RoundToInt(View.layout.width * 1.5f), 64, 1600); var height = Mathf.Clamp(Mathf.RoundToInt(View.layout.height * 1.5f), 64, 1600);
            if (float.IsNaN(View.layout.width) || Texture != null && Texture.width == width && Texture.height == height) return;
            Free(); Texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { name = "Upload preview" }; Texture.Create(); _camera.targetTexture = Texture; _camera.aspect = width / (float)height; _camera.enabled = _running; View.image = Texture;
            // until the person moves the camera, the model is framed for the shape the picture really has
            if (!_moved) { Frame(); Place(); }
        }
        private bool _moved;

        private void Free() { _camera.targetTexture = null; if (Texture != null) { Texture.Release(); Destroy(Texture); Texture = null; } View.image = null; }

        private bool _running = true;
        /// <summary>Stops drawing while nobody sees the window.</summary>
        public void Run(bool running) { _running = running; if (!_disposed) _camera.enabled = running && Texture != null; }

        // ---- the camera -----------------------------------------------------------------------------------------------------------------

        private void Pointer()
        {
            var turning = false; var sliding = false; var last = Vector2.zero;
            View.RegisterCallback<PointerDownEvent>(e => { if (e.button > 2) return; sliding = e.button != 0 || e.shiftKey; turning = !sliding; last = e.position; View.CapturePointer(e.pointerId); View.Focus(); e.StopPropagation(); });
            View.RegisterCallback<PointerMoveEvent>(e => { if (!turning && !sliding) return; var now = (Vector2)e.position; var delta = now - last; last = now; if (turning) Orbit(delta.x * .4f, delta.y * .4f); else Pan(-delta.x / Mathf.Max(1f, View.layout.height), delta.y / Mathf.Max(1f, View.layout.height)); });
            View.RegisterCallback<PointerUpEvent>(e => { if (!turning && !sliding) return; turning = sliding = false; View.ReleasePointer(e.pointerId); });
            View.RegisterCallback<WheelEvent>(e => { Zoom(e.delta.y > 0 ? 1 : -1); e.StopPropagation(); });
            View.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.LeftArrow) Orbit(-10f, 0f); else if (e.keyCode == KeyCode.RightArrow) Orbit(10f, 0f); else if (e.keyCode == KeyCode.UpArrow) Orbit(0f, 8f); else if (e.keyCode == KeyCode.DownArrow) Orbit(0f, -8f);
                else if (e.keyCode == KeyCode.PageUp) Zoom(-1); else if (e.keyCode == KeyCode.PageDown) Zoom(1); else if (e.keyCode == KeyCode.Home) ResetCamera(); else return;
                e.StopPropagation();
            });
        }

        public void Orbit(float yaw, float pitch) { _moved = true; Yaw = Mathf.Repeat(Yaw + yaw, 360f); Pitch = Mathf.Clamp(Pitch + pitch, -85f, 85f); Place(); }
        /// <summary>One notch of the wheel: nearer (-1) or farther (1).</summary>
        public void Zoom(int notches) { _moved = true; Distance = Mathf.Clamp(Distance * Mathf.Pow(1.12f, notches), _radius * .15f, _radius * 40f); Place(); }
        /// <summary>Slides the view; 1 is the height of the picture.</summary>
        public void Pan(float x, float y) { _moved = true; var span = 2f * Distance * Mathf.Tan(FieldOfView * Mathf.Deg2Rad / 2f); var turn = Quaternion.Euler(Pitch, Yaw + 180f, 0f); Target += turn * new Vector3(x * span, y * span, 0f); Place(); }
        /// <summary>Puts the model back in the middle, keeping the angle.</summary>
        public void Centre() { Frame(); Place(); }
        public void ResetCamera() { _moved = false; Yaw = 28f; Pitch = 18f; Frame(); Place(); }

        private float _radius = 1f;

        private void Frame()
        {
            var centre = Vector3.up * .5f; var radius = 1f;
            if (_scene != null && _scene.Parts.Count > 0) { centre = Show(_scene.Centre) * _scale; radius = Mathf.Max(.001f, _scene.Size.magnitude / 2f * _scale); }
            if (_body != null) { centre = new Vector3(0f, SkeletalBody.Height / 2f, 0f); radius = SkeletalBody.Height * .62f; }
            _radius = radius; Target = centre; var aspect = Texture != null ? Texture.width / (float)Texture.height : .8f;
            Distance = radius / Mathf.Sin(FieldOfView * Mathf.Deg2Rad / 2f) / Mathf.Min(1f, aspect) * 1.02f;
        }

        private void Place()
        {
            // the front of a glTF is +Z, and the loader keeps it there
            var turn = Quaternion.Euler(Pitch, Yaw + 180f, 0f); _camera.transform.localPosition = Target - turn * Vector3.forward * Distance; _camera.transform.localRotation = turn;
            _camera.nearClipPlane = Mathf.Max(.001f, Distance - _radius * 6f); _camera.farClipPlane = Distance + _radius * 20f + 10f;
            // the exposure is felt where the camera is
            var area = _root.transform.Find("Exposure"); if (area != null) area.localPosition = _camera.transform.localPosition;
            Changed?.Invoke();
        }

        public void SetLighting(int preset)
        {
            Lighting = ((preset % Lightings.Length) + Lightings.Length) % Lightings.Length;
            // no shadows: only one directional light of the scene may cast them, and that one is the island's sun
            var set = Lighting == 0 ? new[] { (38f, 208f, 26000f), (18f, 118f, 9000f), (25f, 10f, 7000f) }
                : Lighting == 1 ? new[] { (12f, 180f, 30000f), (-30f, 180f, 5000f), (60f, 0f, 3000f) }
                : new[] { (72f, 215f, 38000f), (-40f, 30f, 3500f), (10f, 40f, 2000f) };
            for (var i = 0; i < _lights.Length; i++)
            {
                var (pitch, yaw, lux) = set[i]; _lights[i].transform.localRotation = Quaternion.Euler(pitch, yaw, 0f); _lights[i].shadows = LightShadows.None;
                _lights[i].color = Lighting == 2 && i == 0 ? new Color(1f, .94f, .84f) : Color.white; _lights[i].GetComponent<HDAdditionalLightData>().SetIntensity(lux, LightUnit.Lux);
            }
        }

        public void NextLighting() { SetLighting(Lighting + 1); Changed?.Invoke(); }

        // ---- the model -------------------------------------------------------------------------------------------------------------------

        /// <summary>A point of the file as the preview (and glTFast) places it: the side to side axis mirrored.</summary>
        public static Vector3 Show(Vector3 file) => new Vector3(-file.x, file.y, file.z);

        /// <summary>Shows a model: the bytes that would be sent and what was measured in them.</summary>
        public async Task ShowAsync(byte[]? glb, ModelScene? scene, bool keepCamera = false)
        {
            if (_disposed) return;
            var generation = ++_generation; var before = _scene; Clear(); _scene = scene; Loaded = false; Problem = ""; Hull = null; _hullMade = false;
            if (!keepCamera || before == null) Frame(); Place(); Redraw();
            if (glb == null || scene == null || scene.Parts.Count == 0) { Changed?.Invoke(); return; }
            try
            {
                var import = new GLTFast.GltfImport(); var read = await import.LoadGltfBinary(glb, new Uri("file:///preview.glb"));
                if (generation != _generation || _disposed) { import.Dispose(); return; }
                if (!read) { import.Dispose(); Problem = "Não foi possível desenhar o modelo."; Changed?.Invoke(); return; }
                var model = Child("Shown", _holder.transform); var made = await import.InstantiateMainSceneAsync(model.transform);
                if (generation != _generation || _disposed) { Destroy(model); import.Dispose(); return; }
                if (!made) { Destroy(model); import.Dispose(); Problem = "Não foi possível desenhar o modelo."; Changed?.Invoke(); return; }
                foreach (var c in model.GetComponentsInChildren<UnityEngine.Collider>(true)) Destroy(c);
                foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true)) skin.updateWhenOffscreen = true;
                foreach (var animation in model.GetComponentsInChildren<Animation>(true)) animation.enabled = false;
                _model = model; _import = import; Loaded = true; Paint(); Redraw();
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException)) { Problem = "Não foi possível desenhar o modelo: " + exception.Message; }
            Changed?.Invoke();
        }

        private void Clear()
        {
            ClearPose();
            _own.Clear(); if (_model != null) Destroy(_model); _model = null; _import?.Dispose(); _import = null;
        }

        private void Paint()
        {
            var holder = _posed != null ? _posed : _model; if (holder == null) return;
            foreach (var renderer in holder.GetComponentsInChildren<Renderer>(true))
            {
                if (!_own.TryGetValue(renderer, out var own)) _own[renderer] = own = renderer.sharedMaterials;
                if (_textures) renderer.sharedMaterials = own;
                else
                {
                    if (_plain == null) { var proto = Resources.Load<Material>("LifeVerse/ObjectMaterial"); _plain = Keep(proto != null ? new Material(proto) : new Material(Shader.Find("HDRP/Lit"))); _plain.SetColor("_BaseColor", new Color(.62f, .62f, .6f)); _plain.SetFloat("_Smoothness", .25f); _plain.SetFloat("_Metallic", 0f); }
                    renderer.sharedMaterials = Enumerable.Repeat(_plain, own.Length).ToArray();
                }
            }
            Changed?.Invoke();
        }

        private T Keep<T>(T made) where T : UnityEngine.Object { _made.Add(made); return made; }

        // ---- the lines -------------------------------------------------------------------------------------------------------------------

        private readonly Dictionary<(Color, bool), Material> _inks = new Dictionary<(Color, bool), Material>(); private Texture2D? _ramp;

        private Material Ink(Color colour, bool through = false)
        {
            if (_inks.TryGetValue((colour, through), out var found)) return found;
            var proto = Resources.Load<Material>("LifeVerse/EffectMaterial"); var material = Keep(proto != null ? new Material(proto) : new Material(Shader.Find("HDRP/Unlit")));
            var linear = colour.linear; material.SetVector("_UnlitColor", new Vector4(linear.r, linear.g, linear.b, colour.a)); material.SetTexture("_UnlitColorMap", Texture2D.whiteTexture);
            // drawn over everything: the forward pass of the unlit shader reads its depth test from the second of these
            if (through) { material.SetFloat("_ZTestTransparent", (float)CompareFunction.Always); material.SetFloat("_ZTestDepthEqualForOpaque", (float)CompareFunction.Always); material.renderQueue = 3050; }
            return _inks[(colour, through)] = material;
        }

        private readonly List<Mesh> _lines = new List<Mesh>();

        private void Put(string name, List<Vector3> points, List<int> indices, MeshTopology topology, Material material, Vector2[]? uv = null)
        {
            if (indices.Count == 0) return;
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 }; mesh.SetVertices(points); if (uv != null) mesh.uv = uv; mesh.SetIndices(indices.ToArray(), topology, 0); mesh.RecalculateBounds(); _lines.Add(mesh);
            var o = Child(name, _overlay.transform); o.AddComponent<MeshFilter>().sharedMesh = mesh; var renderer = o.AddComponent<MeshRenderer>(); renderer.sharedMaterial = material; renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
        }

        private sealed class Ruler
        {
            public readonly List<Vector3> Points = new List<Vector3>(); public readonly List<int> Indices = new List<int>();
            public void Line(Vector3 a, Vector3 b) { Indices.Add(Points.Count); Points.Add(a); Indices.Add(Points.Count); Points.Add(b); }
        }

        private void Redraw()
        {
            if (_disposed) return;
            for (var i = _overlay.transform.childCount - 1; i >= 0; i--) { var child = _overlay.transform.GetChild(i); child.SetParent(null); Destroy(child.gameObject); }
            foreach (var mesh in _lines) Destroy(mesh); _lines.Clear();
            _holder.transform.localScale = Vector3.one * _scale;
            var posed = _posed != null;
            if (_model != null) _model.SetActive(!posed && !(_weights && _scene != null && _scene.Rigged));
            var scene = _scene; var some = scene != null && scene.Parts.Count > 0;
            var span = posed ? SkeletalBody.Height : some ? Mathf.Max(.001f, Mathf.Max(scene!.Size.x, Mathf.Max(scene.Size.y, scene.Size.z)) * _scale) : 1f;
            var floor = posed ? 0f : some ? scene!.Min.y * _scale : 0f;
            if (_grid)
            {
                var step = 1f; while (span * 1.4f / step > 40f) step *= 10f; while (span * 1.4f / step < 3f && step > .001f) step /= 10f;
                var half = Mathf.CeilToInt(span * .9f / step); var centre = posed || !some ? Vector3.zero : Show(scene!.Centre) * _scale; var lines = new Ruler();
                for (var i = -half; i <= half; i++) { lines.Line(new Vector3(centre.x + i * step, floor, centre.z - half * step), new Vector3(centre.x + i * step, floor, centre.z + half * step)); lines.Line(new Vector3(centre.x - half * step, floor, centre.z + i * step), new Vector3(centre.x + half * step, floor, centre.z + i * step)); }
                Put("Grid", lines.Points, lines.Indices, MeshTopology.Lines, Ink(new Color(.35f, .46f, .5f, .55f)));
                GridStep = step;
            }
            if (_axes)
            {
                var length = span * .65f;
                foreach (var (direction, colour, name) in new[] { (new Vector3(-1f, 0f, 0f), new Color(.93f, .3f, .27f), "Axis X"), (Vector3.up, new Color(.45f, .85f, .35f), "Axis Y"), (Vector3.forward, new Color(.3f, .55f, .98f), "Axis Z") })
                { var lines = new Ruler(); lines.Line(Vector3.zero, direction * length); Put(name, lines.Points, lines.Indices, MeshTopology.Lines, Ink(colour, true)); }
            }
            if (!some || posed) return;
            var offset = span * .0012f;
            Vector3 At(ScenePart part, int i) => (Show(part.Positions[i]) * _scale) + (part.Normals.Length > i ? Show(part.Normals[i]) * offset : Vector3.zero);
            void Wires(string name, Color colour)
            {
                var points = new List<Vector3>(); var indices = new List<int>();
                foreach (var part in scene!.Parts)
                {
                    var start = points.Count; for (var i = 0; i < part.Positions.Length; i++) points.Add(At(part, i));
                    var seen = new HashSet<long>();
                    for (var t = 0; t + 2 < part.Indices.Length; t += 3)
                        for (var e = 0; e < 3; e++) { int a = part.Indices[t + e], b = part.Indices[t + (e + 1) % 3]; if (seen.Add((long)Mathf.Min(a, b) << 32 | (uint)Mathf.Max(a, b))) { indices.Add(start + a); indices.Add(start + b); } }
                }
                Put(name, points, indices, MeshTopology.Lines, Ink(colour));
            }
            if (_weights && scene!.Rigged)
            {
                if (_ramp == null) { _ramp = Keep(new Texture2D(64, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp }); for (var x = 0; x < 64; x++) _ramp.SetPixel(x, 0, WeightColour(x / 63f)); _ramp.Apply(); }
                var proto = Ink(Color.white); var paint = Keep(new Material(proto)); paint.SetTexture("_UnlitColorMap", _ramp);
                foreach (var part in scene.Parts)
                {
                    var points = new List<Vector3>(); var uv = new Vector2[part.Positions.Length];
                    for (var i = 0; i < part.Positions.Length; i++)
                    {
                        points.Add(Show(part.Positions[i]) * _scale); var w = 0f;
                        if (part.Skinned) for (var k = 0; k < 4; k++) if (part.Joints[i * 4 + k] == _joint) w += part.Weights[i * 4 + k];
                        uv[i] = new Vector2(Mathf.Clamp(w, 0f, 1f) * .98f + .01f, .5f);
                    }
                    var indices = new List<int>(part.Indices.Length); for (var t = 0; t + 2 < part.Indices.Length; t += 3) { indices.Add(part.Indices[t]); indices.Add(part.Indices[t + 2]); indices.Add(part.Indices[t + 1]); }
                    Put("Weights", points, indices, MeshTopology.Triangles, paint, uv);
                }
            }
            if (_edges) Wires("Edges", new Color(.05f, .5f, .95f, 1f));   // seen over light and dark surfaces alike
            if (_physics) Collision(span, Wires);
            if (_skeleton && scene!.Joints.Count > 0)
            {
                var bones = new Ruler(); var dots = new Ruler(); var dot = span * .008f;
                for (var j = 0; j < scene.Joints.Count; j++)
                {
                    var joint = scene.Joints[j]; var at = Show(joint.Position) * _scale; if (joint.Parent >= 0) bones.Line(Show(scene.Joints[joint.Parent].Position) * _scale, at);
                    var size = _weights && j == _joint ? dot * 2.5f : dot;
                    dots.Line(at - Vector3.right * size, at + Vector3.right * size); dots.Line(at - Vector3.up * size, at + Vector3.up * size); dots.Line(at - Vector3.forward * size, at + Vector3.forward * size);
                }
                Put("Bones", bones.Points, bones.Indices, MeshTopology.Lines, Ink(new Color(.35f, .95f, .85f), true));
                Put("Joints", dots.Points, dots.Indices, MeshTopology.Lines, Ink(new Color(1f, .85f, .35f), true));
            }
            Changed?.Invoke();
        }

        /// <summary>The side of a square of the grid, in metres.</summary>
        public float GridStep { get; private set; } = 1f;

        /// <summary>From none (blue) to the whole (red).</summary>
        public static Color WeightColour(float weight) => weight < .001f ? new Color(.06f, .09f, .28f) : Color.HSVToRGB(Mathf.Lerp(.62f, 0f, Mathf.Clamp01(weight)), .85f, .95f);

        /// <summary>The convex hull of every vertex of the model (made once, when first asked), in the coordinates of the file.</summary>
        public ConvexHull.Result? MakeHull()
        {
            if (!_hullMade && _scene != null) { _hullMade = true; Hull = ConvexHull.Of(_scene.Parts.SelectMany(p => p.Positions).ToList()); }
            return Hull;
        }

        private void Collision(float span, Action<string, Color> wires)
        {
            var scene = _scene!; var orange = new Color(.98f, .6f, .2f); var low = scene.Min; var high = scene.Max; var centre = Show(scene.Centre) * _scale; var size = scene.Size * _scale; var grow = span * .004f;
            var lines = new Ruler();
            switch (_collider)
            {
                case ColliderShape.Box:
                {
                    var half = size / 2f + Vector3.one * grow; Vector3 Corner(int i) => centre + new Vector3((i & 1) == 0 ? -half.x : half.x, (i & 2) == 0 ? -half.y : half.y, (i & 4) == 0 ? -half.z : half.z);
                    for (var i = 0; i < 8; i++) foreach (var bit in new[] { 1, 2, 4 }) if ((i & bit) == 0) lines.Line(Corner(i), Corner(i | bit));
                    break;
                }
                case ColliderShape.Sphere:
                {
                    var radius = Mathf.Max(size.x, Mathf.Max(size.y, size.z)) / 2f + grow;
                    foreach (var (a, b) in new[] { (Vector3.right, Vector3.up), (Vector3.right, Vector3.forward), (Vector3.forward, Vector3.up) }) Ring(lines, centre, a * radius, b * radius);
                    break;
                }
                case ColliderShape.Cylinder:
                {
                    var radius = Mathf.Max(size.x, size.z) / 2f + grow; var up = Vector3.up * (size.y / 2f + grow);
                    Ring(lines, centre + up, Vector3.right * radius, Vector3.forward * radius); Ring(lines, centre - up, Vector3.right * radius, Vector3.forward * radius);
                    for (var i = 0; i < 8; i++) { var side = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.right * radius; lines.Line(centre - up + side, centre + up + side); }
                    break;
                }
                case ColliderShape.Convex:
                {
                    var hull = MakeHull(); if (hull == null) break;
                    var middle = Vector3.zero; foreach (var p in hull.Points) middle += p; middle /= hull.Points.Count;
                    var points = hull.Points.Select(p => Show(middle + (p - middle) * 1.006f) * _scale).ToList();
                    for (var t = 0; t + 2 < hull.Indices.Count; t += 3) for (var e = 0; e < 3; e++) { int a = hull.Indices[t + e], b = hull.Indices[t + (e + 1) % 3]; if (a < b) lines.Line(points[a], points[b]); }
                    var faces = new List<int>(); for (var t = 0; t + 2 < hull.Indices.Count; t += 3) { faces.Add(hull.Indices[t]); faces.Add(hull.Indices[t + 2]); faces.Add(hull.Indices[t + 1]); }
                    Put("Collision faces", points, faces, MeshTopology.Triangles, Ink(new Color(orange.r, orange.g, orange.b, .18f)));
                    break;
                }
                case ColliderShape.Triangle: wires("Collision mesh", orange); return;
                default: return;
            }
            Put("Collision", lines.Points, lines.Indices, MeshTopology.Lines, Ink(orange));
        }

        private static void Ring(Ruler lines, Vector3 centre, Vector3 a, Vector3 b)
        {
            for (var i = 0; i < 40; i++) { float from = i / 40f * Mathf.PI * 2f, to = (i + 1) / 40f * Mathf.PI * 2f; lines.Line(centre + a * Mathf.Cos(from) + b * Mathf.Sin(from), centre + a * Mathf.Cos(to) + b * Mathf.Sin(to)); }
        }

        // ---- on an avatar ----------------------------------------------------------------------------------------------------------------

        /// <summary>
        /// Shows a rigged model alive: as a whole body (an avatar model) or worn by the body of the game (a garment), playing one of the game's animations.
        /// With an empty <paramref name="state"/> the model goes back to the way the file left it. Answers why it cannot, or empty.
        /// </summary>
        public async Task<string> PoseAsync(byte[]? glb, string state, bool garment)
        {
            var generation = ++_poseGeneration; ClearPose();
            if (string.IsNullOrEmpty(state) || glb == null || _disposed) { Redraw(); Centre(); return ""; }
            try
            {
                await DefaultClips.Preload(); var clip = DefaultClips.For(state);
                if (generation != _poseGeneration || _disposed) return "";
                if (clip == null) return "As animações do jogo não estão disponíveis.";
                var holder = Child("On a body", _root.transform); SkeletalBody? body;
                if (garment)
                {
                    var import = await BuiltInBodies.ImportAsync(); body = import != null ? await SkeletalBody.CreateAsync(holder.transform, import) : null;
                    if (generation != _poseGeneration || _disposed) { Destroy(holder); return ""; }
                    if (body == null) { Destroy(holder); return "O corpo do jogo não está disponível aqui."; }
                    var piece = new GLTFast.GltfImport(); var worn = Child("Garment", holder.transform);
                    if (!await piece.LoadGltfBinary(glb, new Uri("file:///wearable.glb")) || !await piece.InstantiateMainSceneAsync(worn.transform)) { Destroy(holder); piece.Dispose(); return "Não foi possível vestir o modelo."; }
                    if (generation != _poseGeneration || _disposed) { Destroy(holder); piece.Dispose(); return ""; }
                    var skins = worn.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    if (skins.Length == 0 || !AvatarWardrobe.Bind(skins, body, worn.transform)) { Destroy(holder); piece.Dispose(); return "As juntas do modelo não combinam com o corpo do jogo: ele não pode ser vestido."; }
                    worn.transform.SetParent(body.Content, false); _garment = piece;
                }
                else
                {
                    body = await SkeletalBody.CreateAsync(holder.transform, glb);
                    if (generation != _poseGeneration || _disposed) { Destroy(holder); return ""; }
                    if (body == null) { Destroy(holder); return "O modelo não tem as juntas de um corpo humano (quadril, cabeça, braços e pernas)."; }
                }
                _posed = holder; _body = body; _clip = clip; _clipTime = 0f; PoseName = state; body.ApplyClipAt(clip, 0f);
                Paint(); Redraw(); Centre(); return "";
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException)) { ClearPose(); Redraw(); return "Não foi possível mostrar a pose: " + exception.Message; }
        }

        private void ClearPose()
        {
            if (_posed != null) { foreach (var renderer in _posed.GetComponentsInChildren<Renderer>(true)) _own.Remove(renderer); Destroy(_posed); }
            _posed = null; _body = null; _clip = null; PoseName = ""; _garment?.Dispose(); _garment = null;
        }

        private void Animate(TimerState time)
        {
            if (_disposed || _body == null || _clip == null || !_running) return;
            _clipTime += time.deltaTime / 1000f; _body.ApplyClipAt(_clip, _clip.Duration > 0f ? _clipTime % _clip.Duration : 0f);
        }

        // ---- the end ----------------------------------------------------------------------------------------------------------------------

        private static void Destroy(UnityEngine.Object o) { if (Application.isPlaying) UnityEngine.Object.Destroy(o); else UnityEngine.Object.DestroyImmediate(o); }

        public void Dispose()
        {
            if (_disposed) return; _generation++; _poseGeneration++; _disposed = true; _tick.Pause();
            Clear(); Free(); foreach (var mesh in _lines) Destroy(mesh); _lines.Clear(); foreach (var made in _made) Destroy(made); _made.Clear(); _inks.Clear();
            Destroy(_profile); Destroy(_root);
        }
    }
}
