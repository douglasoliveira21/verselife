using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace LifeVerse.Unity.World
{
    /// <summary>
    /// The outline of the objects being edited: a thin shell around each piece the object shows (primitive, imported model, part of a linkset), drawn behind it in one flat colour, so only a rim shows
    /// round the edges. It is a copy of the shape pushed out along its rounded normals, never a change to the object's own meshes or materials: light, shadows and textures stay as they are.
    /// The rim keeps about the same width on the screen at any distance (the shell is pushed again when the camera moves far enough), and follows the object as it moves, turns and grows.
    /// </summary>
    public sealed partial class WorldObjects
    {
        /// <summary>Pieces above this many vertices in all get no outline (the box still shows them).</summary>
        public const int MaxOutlineVertices = 400_000;
        /// <summary>The rim's width as a share of the distance to the camera (about 4 pixels at 1080p with the usual field of view).</summary>
        public const float OutlineShare = .0045f;
        public static readonly Color OutlineColour = new Color(.07f, .95f, .88f);

        private sealed class Shell { public MeshFilter Source; public Mesh SourceMesh; public GameObject Object; public Mesh Mesh; public Vector3[] Base, Push; public Vector3 Scale; public float Width = -1f; }
        private sealed class Outline { public readonly List<Shell> Shells = new List<Shell>(); public float Checked = -1f; }
        private readonly Dictionary<Guid, Outline> _outlines = new Dictionary<Guid, Outline>();
        private Material _outlineInk;

        /// <summary>How many objects are outlined now, and how many shells (pieces) they have.</summary>
        public int OutlinedObjects => _outlines.Count;
        public int OutlineShells => _outlines.Values.Sum(o => o.Shells.Count);
        public bool IsOutlined(Guid id) => _outlines.ContainsKey(id);

        /// <summary>True for what the editor draws over an object (the outline, the face mark, the collider wires): not part of the object, so its box, alignment and size leave it out.</summary>
        public static bool IsEditorMark(Renderer renderer)
        {
            for (var t = renderer.transform; t != null; t = t.parent)
                if (t.name == "Outline" || t.name == "Face mark" || t.name == "Collider wires") return true;
                else if (t.name.StartsWith("Object ", StringComparison.Ordinal)) return false;
            return false;
        }

        /// <summary>Outlines exactly these objects (and takes the outline off any other). An empty list clears all of them.</summary>
        public void ShowOutline(IEnumerable<Guid> ids)
        {
            var wanted = new HashSet<Guid>(ids ?? Array.Empty<Guid>());
            foreach (var gone in _outlines.Keys.Where(id => !wanted.Contains(id) || !_objects.ContainsKey(id)).ToList()) DropOutline(gone);
            foreach (var id in wanted) if (_objects.ContainsKey(id) && !_outlines.ContainsKey(id)) _outlines[id] = new Outline();
        }

        /// <summary>Keeps the outlines right for the camera: the pieces each object shows now (a model arrives, a lighter level takes over) and the rim width for the distance.</summary>
        public void TickOutline(Camera camera, float now)
        {
            if (_outlines.Count == 0 || camera == null) return;
            foreach (var pair in _outlines.ToList())
            {
                if (!_objects.TryGetValue(pair.Key, out var entry) || entry.Object == null) { DropOutline(pair.Key); continue; }
                var outline = pair.Value;
                if (entry.Culled) { foreach (var shell in outline.Shells) if (shell.Object != null && shell.Object.activeSelf) shell.Object.SetActive(false); continue; }
                if (now - outline.Checked > .25f || outline.Checked < 0f) { outline.Checked = now; Gather(entry, outline); }
                foreach (var shell in outline.Shells)
                {
                    if (shell.Object == null || shell.Source == null) continue;
                    var show = shell.Source.TryGetComponent<MeshRenderer>(out var renderer) && renderer.enabled && shell.Source.gameObject.activeInHierarchy;
                    if (shell.Object.activeSelf != show) shell.Object.SetActive(show); if (!show) continue;
                    var distance = Vector3.Distance(camera.transform.position, shell.Source.transform.position);
                    var width = Mathf.Max(.002f, distance * OutlineShare * Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad) / Mathf.Tan(30f * Mathf.Deg2Rad));
                    var scale = shell.Source.transform.lossyScale;
                    if ((scale - shell.Scale).sqrMagnitude > 1e-8f) { Directions(shell); shell.Width = -1f; }
                    if (shell.Width < 0f || Mathf.Abs(width / shell.Width - 1f) > .2f) Push(shell, width);
                }
            }
        }

        // the pieces the object draws now: one shell per mesh shown (the shapes of a model, or the primitive itself), made again only when they change
        private void Gather(Entry entry, Outline outline)
        {
            var filters = entry.Object.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh != null && f.GetComponent<MeshRenderer>() is { } r && r.enabled && !f.name.StartsWith("Outline", StringComparison.Ordinal) && f.name != "Collider wires").ToList();
            var same = filters.Count == outline.Shells.Count && filters.Zip(outline.Shells, (f, s) => f == s.Source && f.sharedMesh == s.SourceMesh).All(x => x);
            if (same) return;
            foreach (var shell in outline.Shells) DropShell(shell); outline.Shells.Clear();
            var total = 0; foreach (var f in filters) total += f.sharedMesh.isReadable ? f.sharedMesh.vertexCount : 0;
            if (total > MaxOutlineVertices) return;
            foreach (var filter in filters)
            {
                var mesh = filter.sharedMesh; if (!mesh.isReadable || mesh.vertexCount == 0) continue;
                var shell = new Shell { Source = filter, SourceMesh = mesh, Base = mesh.vertices };
                var copy = new Mesh { name = "Outline " + mesh.name, indexFormat = mesh.indexFormat }; copy.vertices = shell.Base;
                var triangles = new List<int>(); for (var s = 0; s < mesh.subMeshCount; s++) if (mesh.GetTopology(s) == MeshTopology.Triangles) triangles.AddRange(mesh.GetTriangles(s));
                if (triangles.Count == 0) { Destroy(copy); continue; }
                copy.SetTriangles(triangles, 0); copy.MarkDynamic(); shell.Mesh = copy;
                var view = new GameObject("Outline"); view.layer = filter.gameObject.layer; view.transform.SetParent(filter.transform, false); view.AddComponent<MeshFilter>().sharedMesh = copy;
                var renderer = view.AddComponent<MeshRenderer>(); renderer.sharedMaterial = OutlineInk(); renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off; renderer.reflectionProbeUsage = ReflectionProbeUsage.Off; renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                shell.Object = view; Directions(shell); outline.Shells.Add(shell);
            }
        }

        /// <summary>
        /// Which way each corner of the shell is pushed, in the piece's own space, for one metre in the world: along the normal shared by every corner at the same place (so the sides of a box do not
        /// part at the edges), turned by the piece's scale so a stretched box gets an even rim.
        /// </summary>
        private static void Directions(Shell shell)
        {
            var t = shell.Source.transform; shell.Scale = t.lossyScale; var vertices = shell.Base; var push = new Vector3[vertices.Length];
            var sums = new Dictionary<Vector3Int, Vector3>(); Vector3Int Key(Vector3 v) => new Vector3Int(Mathf.RoundToInt(v.x * 1e4f), Mathf.RoundToInt(v.y * 1e4f), Mathf.RoundToInt(v.z * 1e4f));
            var mesh = shell.Mesh; var triangles = mesh.triangles;
            for (var i = 0; i + 2 < triangles.Length; i += 3)
            {
                Vector3 a = vertices[triangles[i]], b = vertices[triangles[i + 1]], c = vertices[triangles[i + 2]];
                var normal = Vector3.Cross(t.TransformVector(b - a), t.TransformVector(c - a)); if (normal.sqrMagnitude < 1e-20f) continue; normal.Normalize();   // in the world, so the scale is in it
                foreach (var v in new[] { a, b, c }) { var key = Key(v); sums[key] = (sums.TryGetValue(key, out var s) ? s : Vector3.zero) + normal; }
            }
            for (var i = 0; i < vertices.Length; i++)
            {
                var world = sums.TryGetValue(Key(vertices[i]), out var s) && s.sqrMagnitude > 1e-12f ? s.normalized : Vector3.zero;
                push[i] = t.InverseTransformVector(world);
            }
            shell.Push = push;
        }

        private static void Push(Shell shell, float width)
        {
            var moved = new Vector3[shell.Base.Length]; for (var i = 0; i < moved.Length; i++) moved[i] = shell.Base[i] + shell.Push[i] * width;
            shell.Mesh.vertices = moved; shell.Mesh.RecalculateBounds(); shell.Width = width;
        }

        /// <summary>One flat colour, drawn only on the far side of the shell (the near side is cut away), tested against depth: the object hides it except at its rim.</summary>
        private Material OutlineInk()
        {
            if (_outlineInk != null) return _outlineInk;
            var proto = Resources.Load<Material>("LifeVerse/EffectMaterial"); var material = proto != null ? new Material(proto) : new Material(Shader.Find("HDRP/Unlit")); material.name = "Outline";
            var linear = OutlineColour.linear; material.SetVector("_UnlitColor", new Vector4(linear.r, linear.g, linear.b, 1f)); material.SetTexture("_UnlitColorMap", Texture2D.whiteTexture);
            material.DisableKeyword("_DOUBLESIDED_ON"); material.SetFloat("_DoubleSidedEnable", 0f);
            foreach (var cull in new[] { "_CullMode", "_CullModeForward", "_TransparentCullMode" }) if (material.HasProperty(cull)) material.SetFloat(cull, (float)CullMode.Front);
            material.SetFloat("_ZTestTransparent", (float)CompareFunction.LessEqual); material.renderQueue = 3000;
            return _outlineInk = material;
        }

        /// <summary>The material the outline is drawn with (for the tests: it must cut the near side and keep the depth test).</summary>
        public Material OutlineMaterial => OutlineInk();

        private void DropOutline(Guid id)
        {
            if (!_outlines.TryGetValue(id, out var outline)) return; _outlines.Remove(id);
            foreach (var shell in outline.Shells) DropShell(shell);
        }

        private static void DropShell(Shell shell)
        {
            if (shell.Object != null) { if (Application.isPlaying) Destroy(shell.Object); else DestroyImmediate(shell.Object); }
            if (shell.Mesh != null) { if (Application.isPlaying) Destroy(shell.Mesh); else DestroyImmediate(shell.Mesh); }
        }

        // ---- the box of an object in its own space ----

        /// <summary>
        /// The box around what an object shows, in the object's own space (it turns and grows with the object): the unit box of a primitive, the pieces of a model where they stand.
        /// False when the object is not here.
        /// </summary>
        public bool LocalBoundsOf(Guid id, out Bounds bounds)
        {
            bounds = new Bounds(Vector3.zero, Vector3.one); if (!_objects.TryGetValue(id, out var entry) || entry.Object == null) return false;
            var root = entry.Object.transform; var any = false;
            foreach (var filter in entry.Object.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null || !filter.TryGetComponent<MeshRenderer>(out var r) || !r.enabled || filter.name.StartsWith("Outline", StringComparison.Ordinal) || filter.name == "Collider wires") continue;
                var b = filter.sharedMesh.bounds;
                for (var i = 0; i < 8; i++)
                {
                    var corner = root.InverseTransformPoint(filter.transform.TransformPoint(new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z)));
                    if (!any) { bounds = new Bounds(corner, Vector3.zero); any = true; } else bounds.Encapsulate(corner);
                }
            }
            return true;
        }
    }
}
