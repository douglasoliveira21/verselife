using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using UnityEngine;

namespace LifeVerse.Unity.World
{
    /// <summary>
    /// Faces of imported models. A model is cut, for editing, into <b>parts</b> (each primitive of each mesh: one node, one mesh, one material slot) and each part into <b>islands</b>
    /// (groups of triangles that touch each other), so a chair leg can be painted alone even when the four legs share one mesh and one material.
    /// <list type="bullet">
    /// <item>Face ids go in the same <c>materialJson.faces[{index}]</c> as the faces of primitives: <c>1000 × (part + 1) + island</c>, island 0 being the whole part. They come from the
    /// order of the file, so they are the same on every computer and every time the model loads.</item>
    /// <item>The look of the object (the top of <c>materialJson</c>) applies to every part; a part's entry over it; an island's entry over both, the same layering primitives have.</item>
    /// <item>The file is never touched: painted parts get materials made from the original (its picture, colour, roughness and normal map stay unless changed), and a part with
    /// painted islands gets a copy of its mesh with those islands in slots of their own. Taking the paint off puts the original meshes and materials back.</item>
    /// </list>
    /// </summary>
    public sealed partial class WorldObjects
    {
        public const int ModelFaceBase = 1000, MaxModelParts = 511, MaxIslands = 64;
        /// <summary>Destroys at the end of the frame while playing, at once in the editor (the tests).</summary>
        private static void Discard(UnityEngine.Object thing) { if (thing == null) return; if (Application.isPlaying) Destroy(thing); else DestroyImmediate(thing); }
        public static int ModelFaceId(int part, int island) => ModelFaceBase * (part + 1) + island;
        public static bool IsModelFace(int id) => id >= ModelFaceBase;
        public static int PartOf(int id) => id / ModelFaceBase - 1;
        public static int IslandOf(int id) => id % ModelFaceBase;

        // the keys of a material that change how a surface looks (the rest are the animation, the light, media and so on)
        private static readonly string[] LookKeys = { "color", "transparency", "alphaMode", "roughness", "metallic", "emission", "emissionStrength", "fullBright", "texture", "builtin", "noTexture", "normalMap", "normalStrength", "ormMap", "aoStrength", "emissiveMap", "uvRepeatX", "uvRepeatY", "uvOffsetX", "uvOffsetY", "uvRotation", "flipU", "flipV", "doubleSided" };
        /// <summary>The keys of a material that make up how a surface looks ("Restaurar original" takes them all off).</summary>
        public static IReadOnlyList<string> SurfaceKeys => LookKeys;

        private sealed class ModelPart
        {
            public MeshFilter Filter; public MeshRenderer Renderer; public int SubMesh; public int[] Triangles; public List<int[]> Islands = new List<int[]>();
        }

        private sealed class ModelFaceMap
        {
            public readonly List<ModelPart> Parts = new List<ModelPart>();
            public readonly Dictionary<MeshFilter, Mesh> Meshes = new Dictionary<MeshFilter, Mesh>();
            public readonly Dictionary<MeshRenderer, Material[]> Materials = new Dictionary<MeshRenderer, Material[]>();
            public readonly List<Mesh> Copies = new List<Mesh>();
            public bool Split;

            public void Restore()
            {
                foreach (var pair in Meshes) if (pair.Key != null) pair.Key.sharedMesh = pair.Value;
                foreach (var pair in Materials) if (pair.Key != null) pair.Key.sharedMaterials = pair.Value;
                foreach (var copy in Copies) if (copy != null) Discard(copy);
                Copies.Clear(); Split = false;
            }
        }

        /// <summary>Cuts a loaded model into parts and islands (once per load).</summary>
        private static ModelFaceMap MapModel(GameObject model)
        {
            var map = new ModelFaceMap();
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                var renderer = filter.GetComponent<MeshRenderer>(); var mesh = filter.sharedMesh; if (renderer == null || mesh == null) continue;
                map.Meshes[filter] = mesh; map.Materials[renderer] = renderer.sharedMaterials;
                for (var sub = 0; sub < mesh.subMeshCount && map.Parts.Count < MaxModelParts; sub++)
                {
                    if (mesh.GetTopology(sub) != MeshTopology.Triangles) continue;
                    var part = new ModelPart { Filter = filter, Renderer = renderer, SubMesh = sub, Triangles = mesh.isReadable ? mesh.GetTriangles(sub) : Array.Empty<int>() };
                    part.Islands = mesh.isReadable ? IslandsOf(mesh.vertices, part.Triangles) : new List<int[]>();
                    map.Parts.Add(part);
                }
            }
            return map;
        }

        /// <summary>The groups of triangles that touch (by a shared corner, the same point in space even when the file split it for a seam), in the order they first appear; one group when there are too many to be useful.</summary>
        public static List<int[]> IslandsOf(Vector3[] vertices, int[] triangles)
        {
            var count = triangles.Length / 3; var parent = new int[count]; for (var i = 0; i < count; i++) parent[i] = i;
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            var owner = new Dictionary<Vector3Int, int>();
            for (var t = 0; t < count; t++)
                for (var c = 0; c < 3; c++)
                {
                    var p = vertices[triangles[t * 3 + c]]; var key = new Vector3Int(Mathf.RoundToInt(p.x * 1e4f), Mathf.RoundToInt(p.y * 1e4f), Mathf.RoundToInt(p.z * 1e4f));
                    if (owner.TryGetValue(key, out var other)) { var a = Find(t); var b = Find(other); if (a != b) parent[Math.Max(a, b)] = Math.Min(a, b); } else owner[key] = t;
                }
            var groups = new Dictionary<int, List<int>>(); var order = new List<int>();
            for (var t = 0; t < count; t++) { var root = Find(t); if (!groups.TryGetValue(root, out var list)) { groups[root] = list = new List<int>(); order.Add(root); } list.Add(t); }
            if (order.Count <= 1 || order.Count > MaxIslands) return new List<int[]> { Enumerable.Range(0, count).SelectMany(t => new[] { triangles[t * 3], triangles[t * 3 + 1], triangles[t * 3 + 2] }).ToArray() };
            return order.Select(root => groups[root].SelectMany(t => new[] { triangles[t * 3], triangles[t * 3 + 1], triangles[t * 3 + 2] }).ToArray()).ToList();
        }

        /// <summary>The faces a model offers to paint: each island of a part that has several, else the part itself.</summary>
        private static int[] ModelFaceIds(ModelFaceMap map)
        {
            var ids = new List<int>();
            for (var k = 0; k < map.Parts.Count; k++) { var n = map.Parts[k].Islands.Count; if (n <= 1) ids.Add(ModelFaceId(k, 0)); else for (var j = 1; j <= n; j++) ids.Add(ModelFaceId(k, j)); }
            return ids.ToArray();
        }

        /// <summary>The material without its list of faces: what still needs the model rebuilt when it changes (the faces are painted on the loaded model instead).</summary>
        public static string WithoutFaces(string materialJson)
        {
            if (string.IsNullOrWhiteSpace(materialJson)) return materialJson ?? "";
            try
            {
                var node = JsonNode.Parse(materialJson) as JsonObject; if (node == null) return materialJson;
                node.Remove("faces"); foreach (var key in LookKeys) node.Remove(key); return node.ToJsonString();
            }
            catch (JsonException) { return materialJson; }
        }

        /// <summary>What, in a material, changes how a model looks: the look keys of the top and the list of faces.</summary>
        private static string ModelLookKey(string materialJson)
        {
            try
            {
                var node = JsonNode.Parse(string.IsNullOrWhiteSpace(materialJson) ? "{}" : materialJson) as JsonObject; if (node == null) return "";
                var look = new JsonObject(); foreach (var key in LookKeys) if (node[key] != null) look[key] = node[key].DeepClone();
                if (node["faces"] is JsonArray faces) look["faces"] = faces.DeepClone();
                return look.ToJsonString();
            }
            catch (JsonException) { return ""; }
        }

        /// <summary>Paints a loaded model by its material: puts the originals back, then paints what the material asks for. Cheap when nothing changed.</summary>
        private void ApplyModelFaces(Entry entry)
        {
            if (entry.Model == null || entry.State == null) return;
            var key = ModelLookKey(entry.State.MaterialJson); if (key == entry.FacesKey) return; entry.FacesKey = key;
            if (entry.LowShown) SetLod(entry, false);
            var map = entry.Faces ??= MapModel(entry.Model); map.Restore(); entry.Lods = null;
            JsonObject look; try { look = JsonNode.Parse(key) as JsonObject ?? new JsonObject(); } catch (JsonException) { look = new JsonObject(); }
            var faces = new Dictionary<int, JsonObject>();
            if (look["faces"] is JsonArray list) foreach (var item in list.OfType<JsonObject>()) if (item["index"] is JsonValue v && v.TryGetValue<int>(out var index) && IsModelFace(index)) faces[index] = item;
            look.Remove("faces"); var whole = look.Count > 0;
            if (!whole && faces.Count == 0) { ModelFacesPainted = 0; return; }

            var painted = 0; var copies = new Dictionary<MeshFilter, (Mesh Mesh, List<Material> Materials)>(); var turns = new List<(MeshFilter Filter, int Slot, float Degrees)>();
            float TurnOf(JsonObject layered) => layered["uvRotation"] is JsonValue r && r.TryGetValue<double>(out var d) ? (float)d : 0f;
            (Mesh Mesh, List<Material> Materials) Working(ModelPart part)
            {
                if (copies.TryGetValue(part.Filter, out var w)) return w;
                w = (null, map.Materials[part.Renderer].ToList()); copies[part.Filter] = w; return w;
            }
            for (var k = 0; k < map.Parts.Count; k++)
            {
                var part = map.Parts[k]; faces.TryGetValue(ModelFaceId(k, 0), out var partEntry);
                var islandEntries = new Dictionary<int, JsonObject>(); if (part.Islands.Count > 1) for (var j = 1; j <= part.Islands.Count; j++) if (faces.TryGetValue(ModelFaceId(k, j), out var e)) islandEntries[j] = e;
                if (!whole && partEntry == null && islandEntries.Count == 0) continue;
                var work = Working(part); var original = part.SubMesh < map.Materials[part.Renderer].Length ? map.Materials[part.Renderer][part.SubMesh] : null;
                if (whole || partEntry != null)
                {
                    var layered = Layered(look, partEntry, null); while (work.Materials.Count <= part.SubMesh) work.Materials.Add(original); work.Materials[part.SubMesh] = ModelMaterial(original, layered); painted++;
                    turns.Add((part.Filter, part.SubMesh, TurnOf(layered)));
                }
                if (islandEntries.Count == 0) continue;
                // the painted islands go to slots of their own on a copy of the mesh; the rest of the part keeps its slot
                if (work.Mesh == null) { var copy = Instantiate(map.Meshes[part.Filter]); copy.name = map.Meshes[part.Filter].name + " (faces)"; map.Copies.Add(copy); work = (copy, work.Materials); copies[part.Filter] = work; }
                var rest = new List<int>(); for (var j = 1; j <= part.Islands.Count; j++) if (!islandEntries.ContainsKey(j)) rest.AddRange(part.Islands[j - 1]);
                work.Mesh.SetTriangles(rest.ToArray(), part.SubMesh, false);
                foreach (var pair in islandEntries)
                {
                    var slot = work.Mesh.subMeshCount; work.Mesh.subMeshCount = slot + 1; work.Mesh.SetTriangles(part.Islands[pair.Key - 1], slot, false);
                    while (work.Materials.Count < slot) work.Materials.Add(original);
                    var layered = Layered(look, partEntry, pair.Value); work.Materials.Add(ModelMaterial(original, layered)); painted++;
                    turns.Add((part.Filter, slot, TurnOf(layered)));
                }
                map.Split = true;
            }
            // a turned picture: the corners of that slot get copies of their own with the picture's coordinates turned (the material has no turn of its own)
            foreach (var (filter, slot, degrees) in turns)
            {
                if (Mathf.Approximately(Mathf.Repeat(degrees, 360f), 0f)) continue;
                var source = map.Meshes[filter]; if (source == null || !source.isReadable || source.blendShapeCount > 0) continue;
                var work = copies[filter];
                if (work.Mesh == null) { var copy = Instantiate(source); copy.name = source.name + " (faces)"; map.Copies.Add(copy); work = (copy, work.Materials); copies[filter] = work; }
                TurnSlot(work.Mesh, slot, degrees); map.Split = true;
            }
            foreach (var pair in copies)
            {
                if (pair.Value.Mesh != null) pair.Key.sharedMesh = pair.Value.Mesh;
                var renderer = pair.Key.GetComponent<MeshRenderer>(); if (renderer != null) renderer.sharedMaterials = pair.Value.Materials.ToArray();
            }
            ModelFacesPainted = painted;
        }

        /// <summary>How many parts and islands the last painting coloured (for the tests).</summary>
        public int ModelFacesPainted { get; private set; }

        private static JsonObject Layered(JsonObject whole, JsonObject part, JsonObject island)
        {
            var merged = new JsonObject();
            foreach (var layer in new[] { whole, part, island }) if (layer != null) foreach (var pair in layer) if (pair.Key != "index" && LookKeys.Contains(pair.Key) && pair.Value != null) merged[pair.Key] = pair.Value.DeepClone();
            return merged;
        }

        /// <summary>Turns the picture on some corners by an angle (degrees, the picture turns counter-clockwise for a positive one), around the middle of the area those corners cover in the picture.</summary>
        public static void TurnUvs(IList<Vector2> uvs, IReadOnlyList<int> which, float degrees)
        {
            if (which.Count == 0 || Mathf.Approximately(Mathf.Repeat(degrees, 360f), 0f)) return;
            var min = uvs[which[0]]; var max = min; foreach (var i in which) { min = Vector2.Min(min, uvs[i]); max = Vector2.Max(max, uvs[i]); }
            var centre = (min + max) * .5f; var a = -degrees * Mathf.Deg2Rad; var c = Mathf.Cos(a); var s = Mathf.Sin(a);
            foreach (var i in which) { var d = uvs[i] - centre; uvs[i] = centre + new Vector2(d.x * c - d.y * s, d.x * s + d.y * c); }
        }

        /// <summary>Turns the picture of one slot of a mesh: its corners get copies of their own (other slots may share them), with the picture's coordinates turned.</summary>
        public static void TurnSlot(Mesh mesh, int slot, float degrees)
        {
            if (slot < 0 || slot >= mesh.subMeshCount) return; var triangles = mesh.GetTriangles(slot); if (triangles.Length == 0) return;
            var count = mesh.vertexCount; var uv = new List<Vector2>(); mesh.GetUVs(0, uv); if (uv.Count != count) return;   // no picture coordinates: nothing to turn
            var vertices = new List<Vector3>(); mesh.GetVertices(vertices); var normals = new List<Vector3>(); mesh.GetNormals(normals); var tangents = new List<Vector4>(); mesh.GetTangents(tangents);
            var colours = new List<Color>(); mesh.GetColors(colours); var uv1 = new List<Vector2>(); mesh.GetUVs(1, uv1);
            bool hasNormals = normals.Count == count, hasTangents = tangents.Count == count, hasColours = colours.Count == count, hasUv1 = uv1.Count == count;
            var made = new Dictionary<int, int>(); var turned = new List<int>();
            for (var i = 0; i < triangles.Length; i++)
            {
                var old = triangles[i];
                if (!made.TryGetValue(old, out var now))
                {
                    now = vertices.Count; made[old] = now; turned.Add(now); vertices.Add(vertices[old]); uv.Add(uv[old]);
                    if (hasNormals) normals.Add(normals[old]); if (hasTangents) tangents.Add(tangents[old]); if (hasColours) colours.Add(colours[old]); if (hasUv1) uv1.Add(uv1[old]);
                }
                triangles[i] = now;
            }
            TurnUvs(uv, turned, degrees);
            if (vertices.Count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(vertices); mesh.SetUVs(0, uv); if (hasNormals) mesh.SetNormals(normals); if (hasColours) mesh.SetColors(colours); if (hasUv1) mesh.SetUVs(1, uv1);
            mesh.SetTriangles(triangles, slot, false);
            if (hasTangents) { mesh.SetTangents(tangents); mesh.RecalculateTangents(); }   // the relief follows the turned picture
        }

        // each original material gets a number of its own, so painted copies are shared only between parts painted alike over the same original
        private static readonly Dictionary<Material, int> OriginalNumbers = new Dictionary<Material, int>();
        private static int OriginalNumber(Material original) { if (original == null) return 0; if (!OriginalNumbers.TryGetValue(original, out var n)) { foreach (var dead in OriginalNumbers.Keys.Where(m => m == null).ToList()) OriginalNumbers.Remove(dead); OriginalNumbers[original] = n = OriginalNumbers.Count + 1 + _numbered++; } return n; }
        private static int _numbered;

        /// <summary>A material for a painted part: the LifeVerse surface, started from the original's picture, colour, roughness, metal and normal map, with what the material sets on top.</summary>
        private Material ModelMaterial(Material original, JsonObject look)
        {
            var text = look.ToJsonString(); var cacheKey = "model#" + OriginalNumber(original) + "#" + text;
            if (MaterialCache.TryGetValue(cacheKey, out var cached) && cached != null) return cached;
            using var document = JsonDocument.Parse(text); var layer = document.RootElement;
            Color FromOriginal(string gltf, string hdrp, Color fallback) => original == null ? fallback : original.HasProperty(gltf) ? original.GetColor(gltf) : original.HasProperty(hdrp) ? original.GetColor(hdrp) : fallback;
            float NumberOf(string gltf, float fallback) => original != null && original.HasProperty(gltf) ? original.GetFloat(gltf) : fallback;
            var originalColour = FromOriginal("baseColorFactor", "_BaseColor", Color.white); var originalBlend = original != null && original.renderQueue >= 3000;
            var color = ColorOf(Text(layer, null, "color"), originalColour);
            var opacity = Mathf.Clamp01(Number(layer, null, "transparency", originalBlend ? originalColour.a : 1f)); var alphaMode = Text(layer, null, "alphaMode");
            var blend = alphaMode != "none" && opacity < .999f;
            var doubleSided = Flag(layer, null, "doubleSided") || original != null && original.HasProperty("_CullMode") && Mathf.Approximately(original.GetFloat("_CullMode"), 0f);
            var roughness = Mathf.Clamp01(Number(layer, null, "roughness", NumberOf("roughnessFactor", .7f))); var metallic = Mathf.Clamp01(Number(layer, null, "metallic", NumberOf("metallicFactor", 0f)));
            var material = new Material(blend ? (doubleSided ? _blendDouble : _blend) : (doubleSided ? _opaqueDouble : _opaque)) { name = "Model face" };
            material.SetColor("_BaseColor", new Color(color.r, color.g, color.b, blend ? opacity : 1f)); SetSurface(material, roughness, metallic);
            var glow = Text(layer, null, "emission");
            if (glow != null) { var strength = Mathf.Clamp(Number(layer, null, "emissionStrength", 1f), 0f, 16f); var e = ColorOf(glow, Color.black); material.SetColor("_EmissiveColor", new Color(e.r, e.g, e.b) * strength * 25f); }
            else if (original != null && original.HasProperty("emissiveFactor")) material.SetColor("_EmissiveColor", original.GetColor("emissiveFactor") * 25f);
            if (Flag(layer, null, "fullBright")) material.SetColor("_EmissiveColor", color * 40f);
            var (repeat, offset) = Placement(layer, null);
            if (!Flag(layer, null, "noTexture"))
            {
                var own = AssetOf(layer, null, "texture") != null || BuiltInTextures.Get(Text(layer, null, "builtin")) != null;
                if (own && AssetLoader != null) ApplyPictures(material, layer, null, color, glow != null);
                if (AssetOf(layer, null, "texture") == null && BuiltInTextures.Get(Text(layer, null, "builtin")) is { } pattern) { material.SetTexture("_BaseColorMap", pattern); material.SetTextureScale("_BaseColorMap", repeat); material.SetTextureOffset("_BaseColorMap", offset); }
                if (!own && original != null)
                {
                    // the model's own picture, where the file put it, then repeated and moved as asked
                    var picture = original.HasProperty("baseColorTexture") ? original.GetTexture("baseColorTexture") : original.HasProperty("_BaseColorMap") ? original.GetTexture("_BaseColorMap") : null;
                    if (picture != null)
                    {
                        var st = original.HasProperty("baseColorTexture_ST") ? original.GetVector("baseColorTexture_ST") : new Vector4(1f, 1f, 0f, 0f);
                        material.SetTexture("_BaseColorMap", picture); material.SetTextureScale("_BaseColorMap", new Vector2(st.x * repeat.x, st.y * repeat.y)); material.SetTextureOffset("_BaseColorMap", new Vector2(st.z + offset.x, st.w + offset.y));
                    }
                }
            }
            if (AssetOf(layer, null, "normalMap") == null && original != null && original.HasProperty("normalTexture") && original.GetTexture("normalTexture") is { } bumps)
            { material.SetTexture("_NormalMap", bumps); material.SetFloat("_NormalScale", original.HasProperty("normalTexture_scale") ? original.GetFloat("normalTexture_scale") : 1f); material.EnableKeyword("_NORMALMAP"); material.EnableKeyword("_NORMALMAP_TANGENT_SPACE"); }
            MaterialCache[cacheKey] = material; return material;
        }

        // ---- choosing a face of a model ----

        private bool PickModelFace(Entry entry, Ray ray, out int faceId)
        {
            faceId = -1; if (entry.Model == null) return false; var map = entry.Faces ??= MapModel(entry.Model); var best = float.MaxValue;
            for (var k = 0; k < map.Parts.Count; k++)
            {
                var part = map.Parts[k]; if (part.Filter == null || part.Triangles.Length == 0) continue; var vertices = VerticesOf(map, part);
                var toLocal = part.Filter.transform.worldToLocalMatrix; var origin = toLocal.MultiplyPoint3x4(ray.origin); var direction = toLocal.MultiplyVector(ray.direction);
                var scaleBack = direction.magnitude; if (scaleBack < 1e-9f) continue;
                for (var j = 0; j < part.Islands.Count; j++)
                {
                    var tris = part.Islands[j];
                    for (var i = 0; i + 2 < tris.Length; i += 3)
                    {
                        if (!Hit(origin, direction, vertices[tris[i]], vertices[tris[i + 1]], vertices[tris[i + 2]], out var t)) continue;
                        var world = t;   // the same parameter along the ray in every space
                        if (world < best) { best = world; faceId = part.Islands.Count > 1 ? ModelFaceId(k, j + 1) : ModelFaceId(k, 0); }
                    }
                }
            }
            return faceId >= 0;
        }

        private readonly Dictionary<Mesh, Vector3[]> _vertexCache = new Dictionary<Mesh, Vector3[]>();
        private Vector3[] VerticesOf(ModelFaceMap map, ModelPart part) { var mesh = map.Meshes[part.Filter]; if (!_vertexCache.TryGetValue(mesh, out var v)) _vertexCache[mesh] = v = mesh.vertices; return v; }

        // ---- the highlight of the chosen face ----

        private GameObject _faceMark; private Material _faceInk; private (Guid Id, string Faces, int Generation, string Key) _faceMarked;
        public static readonly Color FaceMarkColour = new Color(.07f, .95f, .88f, .28f);

        /// <summary>Lights up the chosen face of an object (a primitive's face, a model's part or island) with a see-through tint over it; none for -1.</summary>
        public void ShowFace(Guid id, int face) => ShowFaces(id, face < 0 ? Array.Empty<int>() : new[] { face });

        /// <summary>Lights up the chosen faces of an object (several with Shift in the face tool); none for an empty list.</summary>
        public void ShowFaces(Guid id, IReadOnlyList<int> faces)
        {
            if (faces == null || faces.Count == 0 || !_objects.TryGetValue(id, out var entry)) { HideFace(); return; }
            var key = entry.ShapeKey + "|" + entry.FacesKey + "|" + (entry.Model != null); var chosen = string.Join(",", faces);
            if (_faceMark != null && _faceMarked == (id, chosen, entry.Generation, key)) return;
            HideFace(); _faceMarked = (id, chosen, entry.Generation, key);
            var pieces = faces.Where(f => f >= 0).Distinct().SelectMany(f => FacePieces(entry, f)).ToList(); if (pieces.Count == 0) return;
            foreach (var (owner, allVertices, allNormals, allTriangles) in pieces)
            {
                // only the corners the face uses
                var remap = new Dictionary<int, int>(); var vertices = new List<Vector3>(); var normals = new List<Vector3>(); var triangles = new int[allTriangles.Length];
                for (var i = 0; i < allTriangles.Length; i++)
                {
                    var old = allTriangles[i]; if (!remap.TryGetValue(old, out var now)) { now = vertices.Count; remap[old] = now; vertices.Add(allVertices[old]); normals.Add(allNormals != null && old < allNormals.Length ? allNormals[old] : Vector3.zero); }
                    triangles[i] = now;
                }
                // under the part that draws the face, so it follows the object and the model's own motion
                var piece = new GameObject("Face mark"); piece.transform.SetParent(owner, false); _faceMark ??= piece; _faceMarkPieces.Add(piece);
                var mesh = new Mesh { name = "Face mark", indexFormat = vertices.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
                // lifted a hair off the surface along its normals, so it is not lost in the surface it covers
                var lifted = new Vector3[vertices.Count]; var bounds = new Bounds(vertices.Count > 0 ? vertices[0] : Vector3.zero, Vector3.zero); foreach (var v in vertices) bounds.Encapsulate(v);
                var lift = Mathf.Max(bounds.size.magnitude, 1e-3f) * .004f; for (var i = 0; i < vertices.Count; i++) lifted[i] = vertices[i] + normals[i] * lift;
                mesh.vertices = lifted; mesh.triangles = triangles; mesh.RecalculateBounds();
                piece.AddComponent<MeshFilter>().sharedMesh = mesh; var r = piece.AddComponent<MeshRenderer>(); r.sharedMaterial = FaceInk(); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            }
        }

        private readonly List<GameObject> _faceMarkPieces = new List<GameObject>();
        public void HideFace()
        {
            foreach (var piece in _faceMarkPieces) if (piece != null) { var f = piece.GetComponent<MeshFilter>(); if (f != null && f.sharedMesh != null) Discard(f.sharedMesh); Discard(piece); }
            _faceMarkPieces.Clear(); _faceMark = null; _faceMarked = default;
        }
        public bool FaceShown => _faceMark != null;
        public int FaceMarkTriangles => _faceMarkPieces.Where(p => p != null).Sum(p => p.GetComponent<MeshFilter>()?.sharedMesh is { } m ? m.triangles.Length / 3 : 0);

        private Material FaceInk()
        {
            if (_faceInk != null) return _faceInk;
            var prototype = Resources.Load<Material>("LifeVerse/EffectMaterial"); _faceInk = prototype != null ? new Material(prototype) : new Material(Shader.Find("HDRP/Unlit"));
            _faceInk.name = "Face mark"; _faceInk.SetColor("_UnlitColor", FaceMarkColour); _faceInk.renderQueue = 3001; return _faceInk;
        }

        /// <summary>The triangles of a face (in the space of the transform that draws them), with the corners and normals they use.</summary>
        private List<(Transform Owner, Vector3[] Vertices, Vector3[] Normals, int[] Triangles)> FacePieces(Entry entry, int face)
        {
            var pieces = new List<(Transform, Vector3[], Vector3[], int[])>();
            if (IsModelFace(face))
            {
                if (entry.Model == null) return pieces; var map = entry.Faces ??= MapModel(entry.Model); var k = PartOf(face); var j = IslandOf(face); if (k < 0 || k >= map.Parts.Count) return pieces;
                var part = map.Parts[k]; if (part.Filter == null || part.Triangles.Length == 0) return pieces; var mesh = map.Meshes[part.Filter];
                var tris = j == 0 ? part.Triangles : j <= part.Islands.Count ? part.Islands[j - 1] : null; if (tris == null) return pieces;
                pieces.Add((part.Filter.transform, VerticesOf(map, part), mesh.normals, tris)); return pieces;
            }
            if (entry.State == null) return pieces; var own = FaceMesh(entry); if (own == null || own.subMeshCount < 2) return pieces;   // the mesh with its faces apart, whatever is drawn
            var ids = FaceIdsOf(entry.State); var sub = Array.IndexOf(ids, face); if (sub < 0 || sub >= own.subMeshCount) return pieces;
            pieces.Add((entry.Object.transform, own.vertices, own.normals, own.GetTriangles(sub))); return pieces;
        }
    }
}
