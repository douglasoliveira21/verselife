using System;
using System.Collections.Generic;
using System.Linq;
using LifeVerse.Shared.Avatar;
using LifeVerse.Unity.Avatar;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// The screen's own layer of 3D objects (HUDs, as in the Second Life viewer). Each object worn at a HUD point is the real thing (a model, a picture, a construction with its parts),
    /// built far above the island on a layer of its own and drawn by an orthographic camera of its own over the game's picture, after the post effects (so turning the camera never
    /// blurs it and the island's light and exposure still reach it). Its space is the HUD's (see <see cref="HudLayout"/>): interface pixels, so a 4K screen, an ultrawide one or a
    /// bigger interface keep the same layout. It takes the mouse where it has shapes: a click reaches its parts (and its scripts); the rest of the screen still belongs to the world.
    /// Only its owner ever sees it: nothing of it goes to the island.
    /// </summary>
    public sealed class HudAttachments
    {
        public const int Cell = HudLayout.Cell, Margin = HudLayout.Margin, PixelsPerMetre = HudLayout.PixelsPerMetre;
        /// <summary>The layer the HUD objects are on (no other camera draws it) and how high above the island their space is (above any fog, far from anything of the world).</summary>
        public const int Layer = 29;
        public const float Height = 30000f, Slab = 4000f, MinimizedSize = .35f;
        /// <summary>An object of scale 1 fits 80% of its point's cell.</summary>
        public const float Fill = .8f;

        public sealed class Shown
        {
            public AttachmentData Data; public GameObject Root, Turn, Content; public AvatarAttachments.ContentKind Kind; public bool Loading, Failed;
            public readonly List<(Renderer Renderer, Material[] Originals)> Materials = new List<(Renderer, Material[])>(); public float AppliedOpacity = 1f; public bool OpacityWorks;
            public readonly List<(Material Original, Material Copy)> Copies = new List<(Material, Material)>();
            public int Rank; public Rect Box;   // the square it fills on the screen, in interface pixels (y going down)
        }

        /// <summary>What is under a point of the screen: the HUD, which part (the order of the construction's parts; 0 for a model or a picture), its name, and where on the HUD (0..1, from its top-left corner).</summary>
        public sealed class Hit { public Guid Id; public int Part; public string PartName = ""; public Vector2 Local; public bool Interactive; }

        private sealed class PartTag : MonoBehaviour { public Shown Owner; public int Part; }
        private sealed class Driver : MonoBehaviour { public HudAttachments Owner; private void LateUpdate() { Owner?.Follow(); } }

        /// <summary>Draws the HUD's layer from its own camera over the game's picture, for the game's camera only.</summary>
        private sealed class HudPass : CustomPass
        {
            public Camera View; public Func<Camera> Main;
            protected override void Execute(CustomPassContext ctx)
            {
                var main = Main?.Invoke(); if (View == null || main == null || ctx.hdCamera.camera != main || !View.gameObject.activeInHierarchy) return;
                View.aspect = main.aspect;
                // the game's camera never sees this layer (nor this far up), so the HUD's camera culls it itself: the pass would otherwise draw from the game's culling and find nothing
                if (!View.TryGetCullingParameters(out var culling)) return; culling.cullingMask = 1u << Layer;
                var own = ctx; own.cullingResults = ctx.renderContext.Cull(ref culling);
                // opaque Lit draws its Forward pass with ZTest Equal (it expects the depth prepass): here nothing wrote depth before, so the test is set to LessEqual, writing
                CustomPassUtils.RenderFromCamera(own, View, ctx.cameraColorBuffer, ctx.customDepthBuffer.Value, ClearFlag.Depth, 1 << Layer, RenderQueueType.All, null, 0, DepthOverride);
                Drawn++;
            }
            public int Drawn;
            private static readonly RenderStateBlock DepthOverride = new RenderStateBlock(RenderStateMask.Depth) { depthState = new DepthState(true, CompareFunction.LessEqual) };
        }

        private readonly UiRoot _ui; private readonly Func<Camera> _main; private readonly Dictionary<Guid, Shown> _shown = new Dictionary<Guid, Shown>();
        private readonly GameObject _host; private readonly Camera _camera; private readonly CustomPassVolume _volume; private readonly HudPass _pass;
        private static Material _unlit;

        public int Count => _shown.Values.Count(s => s.Root != null);
        public IEnumerable<AttachmentData> Items => _shown.Values.Select(s => s.Data);
        public Camera Camera => _camera;
        /// <summary>How many frames the layer was drawn over the game's picture (for the checks).</summary>
        public int Drawn => _pass.Drawn;
        /// <summary>Every HUD off the screen for now (menu Eu › Mostrar anexos de tela, Alt+Shift+H); they stay worn and come back as they were.</summary>
        public bool Hidden { get => !_host.activeSelf; set { _host.SetActive(!value); HiddenChanged?.Invoke(); } }
        public event Action HiddenChanged;
        public Transform RootOf(Guid id) => _shown.TryGetValue(id, out var s) && s.Root != null ? s.Root.transform : null;
        public AttachmentData DataOf(Guid id) => _shown.TryGetValue(id, out var s) ? s.Data : null;
        public Shown StateOf(Guid id) => _shown.TryGetValue(id, out var s) ? s : null;
        /// <summary>The size of the HUD's space now (the interface's own pixels).</summary>
        public Vector2 Space { get; private set; } = new Vector2(1280, 720);

        public HudAttachments(UiRoot ui, Func<Camera> main)
        {
            _ui = ui; _main = main; _host = new GameObject("HudAttachments"); _host.AddComponent<Driver>().Owner = this;
            var eye = new GameObject("HudCamera"); eye.transform.SetParent(_host.transform, false); eye.transform.position = new Vector3(0f, Height, 0f); eye.transform.rotation = Quaternion.identity;
            _camera = eye.AddComponent<Camera>(); _camera.enabled = false; _camera.orthographic = true; _camera.cullingMask = 1 << Layer; _camera.nearClipPlane = 1f; _camera.farClipPlane = Slab * 4f; _camera.clearFlags = CameraClearFlags.Nothing;
            eye.AddComponent<HDAdditionalCameraData>();
            _volume = _host.AddComponent<CustomPassVolume>(); _volume.isGlobal = true; _volume.injectionPoint = CustomPassInjectionPoint.AfterPostProcess;
            _pass = new HudPass { name = "HUD", View = _camera, Main = main, targetColorBuffer = CustomPass.TargetBuffer.Camera, targetDepthBuffer = CustomPass.TargetBuffer.Custom }; _volume.customPasses.Add(_pass);
            KeepOutOfWorldCamera();
        }

        /// <summary>The game's camera never draws the HUD's layer itself (only the HUD's camera does, over it).</summary>
        private void KeepOutOfWorldCamera() { var main = _main?.Invoke(); if (main != null) main.cullingMask &= ~(1 << Layer); }

        // ---- the old helpers (the first HUD, held in front of the camera), kept for whoever still asks ----------------------------------------------

        /// <summary>Where a HUD point puts the top-left corner of the model's cell, for a screen of this size and an offset in HUD metres (the screen's y grows downwards).</summary>
        public static Vector2 Anchor(string point, Vector2 screen, Vector2 offsetMetres)
        {
            var (x, y) = HudLayout.Center(point, offsetMetres.x, offsetMetres.y, screen.x, screen.y); return new Vector2(x - Cell / 2f, y - Cell / 2f);
        }

        /// <summary>Where the middle of a HUD is on the screen, in pixels with y going up.</summary>
        public static Vector2 ScreenPoint(AttachmentData data, Vector2 screen)
        {
            var (x, y) = HudLayout.Center(data.Point, data.Position[0], data.Position[1], screen.x, screen.y); return new Vector2(x, screen.y - y);
        }

        // ---- what is worn -------------------------------------------------------------------------------------------------------------------------

        /// <summary>Shows what is worn at HUD points and removes the rest; a HUD already shown takes its new placement and settings without loading again.</summary>
        public void Apply(IReadOnlyList<AttachmentData> list)
        {
            var wanted = (list ?? new List<AttachmentData>()).Where(a => a.Equipped && a.IsHud).ToList(); var ids = new HashSet<Guid>(wanted.Select(a => a.Id));
            foreach (var id in _shown.Keys.Where(k => !ids.Contains(k)).ToList()) Remove(id);
            foreach (var data in wanted)
            {
                if (_shown.TryGetValue(data.Id, out var current) && current.Data.AssetId == data.AssetId) { current.Data = data.Copy(); continue; }
                if (_shown.ContainsKey(data.Id)) Remove(data.Id);
                var shown = new Shown { Data = data.Copy(), Loading = true }; _shown[data.Id] = shown; _ = Load(shown);
            }
        }

        /// <summary>Shows a HUD at another placement or with other settings at once (the editor while dragging); what is saved comes back with the next list.</summary>
        public bool Preview(AttachmentData data)
        {
            if (data == null || !_shown.TryGetValue(data.Id, out var shown)) return false; shown.Data = data.Copy(); return true;
        }

        private async System.Threading.Tasks.Task Load(Shown shown)
        {
            try
            {
                var root = new GameObject("Hud " + shown.Data.Label); root.transform.SetParent(_host.transform, false); root.layer = Layer; root.SetActive(false);
                var turn = new GameObject("Turn"); turn.transform.SetParent(root.transform, false); turn.layer = Layer;
                var built = await AvatarAttachments.BuildAsync(shown.Data.AssetId, turn.transform);
                if (_host == null || !_shown.TryGetValue(shown.Data.Id, out var still) || still != shown || built == null) { if (root != null) UnityEngine.Object.Destroy(root); shown.Loading = false; shown.Failed = built == null; return; }
                var content = built.Value.Content; shown.Kind = built.Value.Kind;
                foreach (var collider in content.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.Destroy(collider);
                foreach (var t in content.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
                var renderers = content.GetComponentsInChildren<Renderer>(true); if (renderers.Length == 0) { UnityEngine.Object.Destroy(root); shown.Loading = false; shown.Failed = true; return; }
                foreach (var r in renderers) { r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion; shown.Materials.Add((r, r.sharedMaterials)); }
                // measured at the origin: its longest side becomes one unit and its middle the origin of the turn
                root.transform.position = Vector3.zero; root.transform.rotation = Quaternion.identity; root.transform.localScale = Vector3.one;
                var bounds = renderers[0].bounds; foreach (var r in renderers) bounds.Encapsulate(r.bounds); var longest = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z)); var factor = longest > 1e-5f ? 1f / longest : 1f;
                content.transform.localScale = content.transform.localScale * factor; content.transform.localPosition -= bounds.center * factor;
                // the parts take the mouse: one box per part (a construction's parts are the children of its content, in its order; a model or a picture is one part)
                var parts = shown.Kind == AvatarAttachments.ContentKind.Construction ? Enumerable.Range(0, content.transform.childCount).Select(i => content.transform.GetChild(i)).ToList() : new List<Transform> { content.transform };
                for (var i = 0; i < parts.Count; i++)
                    foreach (var r in parts[i].GetComponentsInChildren<Renderer>(true))
                    {
                        var box = r.gameObject.AddComponent<BoxCollider>(); var local = r.localBounds; box.center = local.center; box.size = Vector3.Max(local.size, Vector3.one * .02f);
                        var tag = r.gameObject.AddComponent<PartTag>(); tag.Owner = shown; tag.Part = i;
                    }
                shown.Root = root; shown.Turn = turn; shown.Content = content; shown.Loading = false; root.SetActive(true);
                LifeVerse.Unity.World.ModelAnimations.StartFirst(content); Follow();
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException)) { shown.Loading = false; shown.Failed = true; Debug.LogWarning("[LifeVerse] anexo de tela " + shown.Data.Name + ": " + exception.Message); }
        }

        // ---- every frame: where each HUD is ---------------------------------------------------------------------------------------------------------

        /// <summary>The order the HUDs are drawn in: the first is on top (layer, then depth, then the one attached later).</summary>
        public List<Shown> Ordered() => _shown.Values.OrderByDescending(s => (s.Data.Hud.Layer, s.Data.Position[2], s.Data.Order), Comparer<(int, float, int)>.Create((a, b) => HudLayout.Compare(a, b))).ToList();

        /// <summary>Puts every HUD where its point and placement say, in the HUD's own space; sizes the HUD's camera to the interface.</summary>
        public void Follow()
        {
            KeepOutOfWorldCamera();
            var main = _main?.Invoke(); var screen = main != null ? new Vector2(main.pixelWidth, main.pixelHeight) : new Vector2(Screen.width, Screen.height); if (screen.x < 2f || screen.y < 2f) return;
            var panel = _ui != null && _ui.Root != null && _ui.Root.resolvedStyle.width > 1f && _ui.Root.resolvedStyle.height > 1f ? new Vector2(_ui.Root.resolvedStyle.width, _ui.Root.resolvedStyle.height) : screen; Space = panel;
            _camera.orthographicSize = panel.y / 2f; _camera.aspect = screen.x / screen.y; if (main != null) _camera.pixelRect = main.pixelRect;
            var ordered = Ordered(); _camera.farClipPlane = Slab * (ordered.Count + 2);
            for (var rank = 0; rank < ordered.Count; rank++)
            {
                var shown = ordered[rank]; shown.Rank = rank; if (shown.Root == null) continue; var d = shown.Data;
                if (shown.Root.activeSelf != d.Hud.Visible) shown.Root.SetActive(d.Hud.Visible);
                var (cx, cy) = HudLayout.Center(d.Point, d.Position[0], d.Position[1], panel.x, panel.y);
                var size = Cell * Fill * (d.Hud.Minimized ? MinimizedSize : 1f);
                var t = shown.Root.transform; t.position = new Vector3(cx - panel.x / 2f, Height + panel.y / 2f - cy, Slab * (rank + 1)); t.rotation = Quaternion.identity; t.localScale = Vector3.one * size;
                var rotation = Quaternion.Euler(d.Rotation[0], d.Rotation[1], d.Rotation[2]); shown.Turn.transform.localRotation = new Quaternion(-rotation.x, -rotation.y, rotation.z, rotation.w);
                shown.Turn.transform.localScale = new Vector3(Mathf.Max(.001f, d.Scale[0]), Mathf.Max(.001f, d.Scale[1]), Mathf.Max(.001f, d.Scale[2]));
                var side = size * Mathf.Max(Mathf.Abs(d.Scale[0]), Mathf.Abs(d.Scale[1])); shown.Box = new Rect(cx - side / 2f, cy - side / 2f, side, side);
                if (!shown.OpacityWorks || !Mathf.Approximately(shown.AppliedOpacity, d.Hud.Opacity)) ApplyLook(shown, d.Hud.Opacity);
                else { var opaque = d.Hud.Opacity >= .999f; foreach (var (original, copy) in shown.Copies) if (copy != null) CopyLook(original, copy, d.Hud.Opacity, opaque); }
            }
        }

        /// <summary>
        /// How a HUD looks: like the Second Life viewer's HUDs it is drawn full bright (unlit), its colours and pictures exactly as they are whatever the island's light (rain, night);
        /// each material is swapped for an unlit copy with its colour, picture and the opacity (opaque at 1, blended below), and the object's own materials are never touched.
        /// </summary>
        private static void ApplyLook(Shown shown, float opacity)
        {
            shown.AppliedOpacity = opacity; shown.OpacityWorks = false;
            if (_unlit == null) _unlit = Resources.Load<Material>("LifeVerse/EffectMaterial");
            if (_unlit == null) return;
            var opaque = opacity >= .999f; shown.Copies.Clear();
            foreach (var (renderer, originals) in shown.Materials)
            {
                if (renderer == null) continue;
                var copies = new Material[originals.Length];
                for (var i = 0; i < originals.Length; i++)
                {
                    var o = originals[i]; var m = new Material(_unlit) { name = "HUD " + (o != null ? o.name : "") };
                    if (opaque)
                    {
                        m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.SetFloat("_SurfaceType", 0f); m.SetFloat("_SrcBlend", 1f); m.SetFloat("_DstBlend", 0f); m.SetFloat("_AlphaSrcBlend", 1f); m.SetFloat("_AlphaDstBlend", 0f);
                        m.SetFloat("_ZWrite", 1f); m.renderQueue = (int)RenderQueue.Geometry;
                    }
                    copies[i] = m; shown.Copies.Add((o, m)); CopyLook(o, m, opaque ? 1f : opacity, opaque);
                }
                foreach (var old in renderer.sharedMaterials) if (old != null && old.name.StartsWith("HUD ") && !originals.Contains(old)) UnityEngine.Object.Destroy(old);
                renderer.sharedMaterials = copies;
            }
            shown.OpacityWorks = true;
        }

        private static readonly string[] Colours = { "baseColorFactor", "_BaseColor", "_UnlitColor", "_Color" }, Pictures = { "baseColorTexture", "_BaseColorMap", "_UnlitColorMap", "_MainTex" };

        /// <summary>The colour and picture of the object's material onto the HUD's copy; again whenever they change (a picture arrives after the object is built, a script recolours it).</summary>
        private static void CopyLook(Material o, Material m, float opacity, bool opaque)
        {
            var color = Color.white; Texture picture = null; var tiling = Vector2.one; var offset = Vector2.zero;
            if (o != null)
            {
                foreach (var name in Colours) if (o.HasProperty(name)) { color = o.GetColor(name); break; }
                foreach (var name in Pictures) if (o.HasProperty(name)) { picture = o.GetTexture(name); if (picture != null) { tiling = o.GetTextureScale(name); offset = o.GetTextureOffset(name); break; } }
            }
            var wanted = new Color(color.r, color.g, color.b, opaque ? 1f : color.a * opacity);
            if (m.GetColor("_UnlitColor") != wanted) m.SetColor("_UnlitColor", wanted);
            if (m.GetTexture("_UnlitColorMap") != picture) m.SetTexture("_UnlitColorMap", picture);
            if (m.GetTextureScale("_UnlitColorMap") != tiling) m.SetTextureScale("_UnlitColorMap", tiling);
            if (m.GetTextureOffset("_UnlitColorMap") != offset) m.SetTextureOffset("_UnlitColorMap", offset);
        }

        /// <summary>Gives a renderer its own materials back (when the HUD goes away), freeing the copies.</summary>
        private static void RestoreLook(Shown shown)
        {
            foreach (var (renderer, originals) in shown.Materials)
            {
                if (renderer == null) continue;
                foreach (var old in renderer.sharedMaterials) if (old != null && old.name.StartsWith("HUD ") && !originals.Contains(old)) UnityEngine.Object.Destroy(old);
                renderer.sharedMaterials = originals;
            }
        }

        // ---- the mouse ----------------------------------------------------------------------------------------------------------------------------

        /// <summary>
        /// The HUD under a point of the screen (pixels, y going up, as the mouse gives it), the one on top when several overlap. A HUD that does not take clicks lets them through to the
        /// world unless <paramref name="evenPassive"/> (the editor and its menu still reach it). Null over nothing (or when the HUDs are hidden).
        /// </summary>
        public Hit Pick(Vector2 screen, bool evenPassive = false)
        {
            if (Hidden || _shown.Count == 0) return null; Follow(); Physics.SyncTransforms();
            var ray = _camera.ScreenPointToRay(new Vector3(screen.x, screen.y, 0f));
            var hits = Physics.RaycastAll(ray, Slab * (_shown.Count + 3), 1 << Layer, QueryTriggerInteraction.Collide);
            Hit best = null; var bestRank = int.MaxValue; var bestDistance = float.MaxValue;
            foreach (var h in hits)
            {
                var tag = h.collider.GetComponent<PartTag>(); if (tag == null || tag.Owner?.Root == null || !tag.Owner.Data.Hud.Visible) continue;
                if (!evenPassive && !tag.Owner.Data.Hud.Interactive) continue;
                if (tag.Owner.Rank > bestRank || tag.Owner.Rank == bestRank && h.distance >= bestDistance) continue;
                bestRank = tag.Owner.Rank; bestDistance = h.distance;
                var box = tag.Owner.Box; var ui = UiPoint(screen);
                var name = tag.Owner.Kind == AvatarAttachments.ContentKind.Construction && tag.Owner.Content != null && tag.Part < tag.Owner.Content.transform.childCount ? tag.Owner.Content.transform.GetChild(tag.Part).name : tag.Owner.Data.Label;
                best = new Hit { Id = tag.Owner.Data.Id, Part = tag.Part, PartName = name, Local = box.width > 0f ? new Vector2((ui.x - box.x) / box.width, (ui.y - box.y) / box.height) : Vector2.zero, Interactive = tag.Owner.Data.Hud.Interactive };
            }
            return best;
        }

        /// <summary>A point of the screen (mouse pixels, y up) in the HUD's space (interface pixels, y down).</summary>
        public Vector2 UiPoint(Vector2 screen)
        {
            var main = _main?.Invoke(); var pixels = main != null ? new Vector2(main.pixelWidth, main.pixelHeight) : new Vector2(Screen.width, Screen.height);
            var scale = pixels.x > 0f ? Space.x / pixels.x : 1f; return new Vector2(screen.x * scale, (pixels.y - screen.y) * scale);
        }

        /// <summary>The square a HUD fills on the screen, in interface pixels (y down).</summary>
        public Rect BoxOf(Guid id) => _shown.TryGetValue(id, out var s) ? s.Box : default;

        private void Remove(Guid id)
        {
            if (!_shown.TryGetValue(id, out var s)) return; _shown.Remove(id);
            RestoreLook(s); if (s.Root != null) UnityEngine.Object.Destroy(s.Root);
        }

        public void Clear() { foreach (var id in _shown.Keys.ToList()) Remove(id); if (_host != null) UnityEngine.Object.Destroy(_host); }
    }
}
