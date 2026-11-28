using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using LifeVerse.Unity.Avatar;
using LifeVerse.Unity.World;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LifeVerse.Unity.Prototypes.AssetUpload
{
    /// <summary>A rendered preview: the picture and what is drawn over it, in fractions of the picture (0 to 1, from its top left corner).</summary>
    public sealed class Render
    {
        public Texture2D Picture;
        public readonly List<(Vector2 A, Vector2 B)> Lines = new List<(Vector2, Vector2)>();
        public readonly List<Vector2[]> Faces = new List<Vector2[]>();
        public readonly List<Vector2> Points = new List<Vector2>();
    }

    /// <summary>One piece of the sample bench: a convex part, so it is also its own collision hull.</summary>
    public sealed class Piece { public string Name; public Mesh Mesh; public Material Material; public Vector3 Position; public Quaternion Turn = Quaternion.identity; public bool Round; public Vector3 Size; }

    /// <summary>
    /// The little 3D studio of the prototype: its own camera and lights, far from the world. The previews are real renders of real meshes (a bench made here, the game's own
    /// body) and every line over them is projected from the same geometry.
    /// </summary>
    public sealed class Studio : IDisposable
    {
        private static readonly Vector3 Place = new Vector3(0f, -3600f, 0f);
        private static readonly Color Backdrop = new Color(.1f, .15f, .18f);
        private readonly GameObject _root; private readonly Camera _camera; private readonly VolumeProfile _profile;
        private SkeletalBody _body; private GLTFast.GltfImport _import;

        /// <summary>The counts of the bench at each level (High, Medium, Low, Lowest): real meshes built at four resolutions, not the result of a simplifier.</summary>
        public static readonly (int Segments, int Cuts)[] Levels = { (24, 6), (14, 3), (9, 2), (6, 1) };

        public Studio()
        {
            _root = new GameObject("Upload preview studio"); _root.transform.position = Place;
            var cam = new GameObject("Camera"); cam.transform.SetParent(_root.transform, false); _camera = cam.AddComponent<Camera>(); _camera.fieldOfView = 30f; _camera.nearClipPlane = .05f; _camera.farClipPlane = 60f; _camera.enabled = false;
            var data = cam.AddComponent<HDAdditionalCameraData>(); data.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color; data.backgroundColorHDR = Backdrop; data.antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.customRenderingSettings = true; data.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.AtmosphericScattering] = true; data.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.AtmosphericScattering, false);
            Sun("Key", Quaternion.Euler(38f, 28f, 0f), 26000f, true); Sun("Fill", Quaternion.Euler(18f, -62f, 0f), 9000f, false); Sun("Rim", Quaternion.Euler(25f, 190f, 0f), 7000f, false);
            var volume = new GameObject("Exposure").AddComponent<Volume>(); volume.transform.SetParent(_root.transform, false); volume.priority = 100f; _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var exposure = _profile.Add<Exposure>(true); exposure.mode.Override(ExposureMode.Fixed); exposure.fixedExposure.Override(12.4f); volume.sharedProfile = _profile;
        }

        private void Sun(string name, Quaternion turn, float lux, bool shadows)
        {
            var o = new GameObject(name); o.transform.SetParent(_root.transform, false); o.transform.rotation = turn; var light = o.AddComponent<Light>(); light.type = LightType.Directional; light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            o.AddComponent<HDAdditionalLightData>().SetIntensity(lux, LightUnit.Lux);
        }

        public void Dispose() { UnityEngine.Object.Destroy(_root); UnityEngine.Object.Destroy(_profile); }

        public static Material Surface(Color colour, float smoothness, float metallic = 0f, Texture2D picture = null)
        {
            var prototype = Resources.Load<Material>("LifeVerse/ObjectMaterial"); var material = new Material(prototype != null ? prototype : new Material(Shader.Find("HDRP/Lit")));
            material.SetColor("_BaseColor", colour); material.SetFloat("_SmoothnessRemapMin", smoothness); material.SetFloat("_SmoothnessRemapMax", smoothness); material.SetFloat("_Smoothness", smoothness); material.SetFloat("_Metallic", metallic); material.SetFloat("_MetallicRemapMin", metallic); material.SetFloat("_MetallicRemapMax", metallic);
            if (picture != null) material.SetTexture("_BaseColorMap", picture);
            HDMaterial.ValidateMaterial(material); return material;
        }

        // ---- the sample bench ---------------------------------------------------------------------------------------------------------

        private static Mesh Box(Vector3 size, int cuts)
        {
            var vertices = new List<Vector3>(); var normals = new List<Vector3>(); var uvs = new List<Vector2>(); var triangles = new List<int>();
            foreach (var (normal, right, up) in new[] { (Vector3.forward, Vector3.left, Vector3.up), (Vector3.back, Vector3.right, Vector3.up), (Vector3.right, Vector3.forward, Vector3.up), (Vector3.left, Vector3.back, Vector3.up), (Vector3.up, Vector3.right, Vector3.forward), (Vector3.down, Vector3.right, Vector3.back) })
            {
                // the long side of a plank is cut more times than its thin ones
                int Cuts(Vector3 axis) => Mathf.Max(1, Mathf.RoundToInt(cuts * Mathf.Abs(Vector3.Dot(axis, size)) / Mathf.Max(size.x, Mathf.Max(size.y, size.z))));
                var nu = Cuts(right); var nv = Cuts(up); var start = vertices.Count;
                for (var y = 0; y <= nv; y++)
                    for (var x = 0; x <= nu; x++)
                    {
                        var p = normal * .5f + right * (x / (float)nu - .5f) + up * (y / (float)nv - .5f); vertices.Add(Vector3.Scale(p, size)); normals.Add(normal);
                        uvs.Add(new Vector2(x / (float)nu * Mathf.Abs(Vector3.Dot(right, size)), y / (float)nv * Mathf.Abs(Vector3.Dot(up, size))) * 1.4f);
                    }
                for (var y = 0; y < nv; y++)
                    for (var x = 0; x < nu; x++)
                    {
                        var a = start + y * (nu + 1) + x; var b = a + 1; var c = a + nu + 1; var d = c + 1;
                        // wound so that the face looks along its normal
                        var face = Vector3.Cross(vertices[c] - vertices[a], vertices[b] - vertices[a]);
                        if (Vector3.Dot(face, normal) > 0f) triangles.AddRange(new[] { a, c, b, b, c, d }); else triangles.AddRange(new[] { a, b, c, b, d, c });
                    }
            }
            var mesh = new Mesh(); mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0, uvs); mesh.SetTriangles(triangles, 0); mesh.RecalculateTangents(); mesh.RecalculateBounds(); return mesh;
        }

        private static Mesh Tube(float radius, float length, int segments)
        {
            var vertices = new List<Vector3>(); var normals = new List<Vector3>(); var triangles = new List<int>();
            void Triangle(int a, int b, int c) { var face = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]); if (Vector3.Dot(face, normals[a] + normals[b] + normals[c]) >= 0f) triangles.AddRange(new[] { a, b, c }); else triangles.AddRange(new[] { a, c, b }); }
            for (var i = 0; i <= segments; i++) { var angle = i * Mathf.PI * 2f / segments; var n = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)); vertices.Add(n * radius + Vector3.down * length / 2f); normals.Add(n); vertices.Add(n * radius + Vector3.up * length / 2f); normals.Add(n); }
            for (var i = 0; i < segments; i++) { var a = i * 2; Triangle(a, a + 1, a + 2); Triangle(a + 2, a + 1, a + 3); }
            foreach (var side in new[] { -1f, 1f })
            {
                var centre = vertices.Count; vertices.Add(Vector3.up * side * length / 2f); normals.Add(Vector3.up * side);
                for (var i = 0; i <= segments; i++) { var angle = i * Mathf.PI * 2f / segments; vertices.Add(new Vector3(Mathf.Cos(angle) * radius, side * length / 2f, Mathf.Sin(angle) * radius)); normals.Add(Vector3.up * side); }
                for (var i = 0; i < segments; i++) Triangle(centre, centre + 1 + i, centre + 2 + i);
            }
            var mesh = new Mesh(); mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetTriangles(triangles, 0); mesh.RecalculateBounds(); return mesh;
        }

        public static List<Piece> Bench(int level)
        {
            var (segments, cuts) = Levels[level];
            var wood = Surface(new Color(.86f, .66f, .46f), .35f, 0f, BuiltInTextures.Get("planks")); var metal = Surface(new Color(.22f, .24f, .26f), .62f, .85f); var cloth = Surface(new Color(.08f, .42f, .39f), .15f);
            var pieces = new List<Piece>();
            void Plank(string name, Vector3 at, Vector3 size, Material material, float tilt = 0f) => pieces.Add(new Piece { Name = name, Mesh = Box(size, cuts), Material = material, Position = at, Size = size, Turn = Quaternion.Euler(tilt, 0f, 0f) });
            void Leg(string name, Vector3 at, float radius, float length, Quaternion turn) => pieces.Add(new Piece { Name = name, Mesh = Tube(radius, length, segments), Material = metal, Position = at, Turn = turn, Round = true, Size = new Vector3(radius * 2f, length, radius * 2f) });
            for (var i = 0; i < 4; i++) Plank("assento " + (i + 1), new Vector3(0f, .46f, -.21f + i * .14f), new Vector3(1.5f, .05f, .12f), wood);
            for (var i = 0; i < 3; i++) Plank("encosto " + (i + 1), new Vector3(0f, .66f + i * .15f, .30f + i * .028f), new Vector3(1.5f, .12f, .045f), wood, 10f);
            Plank("almofada", new Vector3(-.38f, .52f, -.02f), new Vector3(.56f, .07f, .44f), cloth);
            foreach (var x in new[] { -.68f, .68f })
            {
                Leg("pé da frente", new Vector3(x, .22f, -.23f), .032f, .44f, Quaternion.identity); Leg("pé de trás", new Vector3(x, .49f, .27f), .032f, .98f, Quaternion.Euler(6f, 0f, 0f));
                Leg("braço", new Vector3(x, .68f, .01f), .026f, .54f, Quaternion.Euler(90f, 0f, 0f)); Leg("apoio", new Vector3(x, .575f, -.23f), .022f, .24f, Quaternion.identity);
            }
            return pieces;
        }

        public static (int Triangles, int Vertices) Count(IEnumerable<Piece> pieces) => (pieces.Sum(p => p.Mesh.triangles.Length / 3), pieces.Sum(p => p.Mesh.vertexCount));

        public static Vector3 SizeOf(IEnumerable<Piece> pieces)
        {
            var all = pieces.ToList(); var min = Vector3.one * 100f; var max = -min;
            foreach (var p in all) foreach (var v in p.Mesh.vertices) { var w = p.Position + p.Turn * v; min = Vector3.Min(min, w); max = Vector3.Max(max, w); }
            return max - min;
        }

        private GameObject Stand(IEnumerable<Piece> pieces, bool shown)
        {
            var holder = new GameObject("Bench"); holder.transform.SetParent(_root.transform, false);
            if (shown) foreach (var p in pieces) { var o = new GameObject(p.Name); o.transform.SetParent(holder.transform, false); o.transform.localPosition = p.Position; o.transform.localRotation = p.Turn; o.AddComponent<MeshFilter>().sharedMesh = p.Mesh; o.AddComponent<MeshRenderer>().sharedMaterial = p.Material; }
            return holder;
        }

        private IEnumerator Photo(Vector3 look, Vector3 from, int width, int height, Render into)
        {
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); target.Create();
            _camera.targetTexture = target; _camera.aspect = width / (float)height; _camera.transform.position = Place + look + from; _camera.transform.LookAt(Place + look); _camera.enabled = true;
            for (var i = 0; i < 30; i++) yield return null;
            var before = RenderTexture.active; RenderTexture.active = target; var picture = new Texture2D(width, height, TextureFormat.RGB24, false) { wrapMode = TextureWrapMode.Clamp }; picture.ReadPixels(new Rect(0, 0, width, height), 0, 0); picture.Apply(); RenderTexture.active = before;
            into.Picture = picture;
        }

        private void Done() { _camera.enabled = false; var target = _camera.targetTexture; _camera.targetTexture = null; if (target != null) { target.Release(); UnityEngine.Object.Destroy(target); } }

        private Vector2 Project(Vector3 local) { var v = _camera.WorldToViewportPoint(Place + local); return new Vector2(v.x, 1f - v.y); }

        /// <summary>The bench seen from the front left, framed to the picture's shape.</summary>
        public IEnumerator ShootBench(Look look, int width, int height, Render into)
        {
            var pieces = Bench(0); var hullsOnly = look == Look.BenchHullsOnly; var holder = Stand(pieces, !hullsOnly);
            var aspect = width / (float)height; var distance = (hullsOnly ? 4.9f : 3.9f) / Mathf.Min(1f, aspect * 1.05f); var from = new Vector3(-.62f, .42f, -.82f).normalized * distance;
            yield return Photo(new Vector3(0f, .48f, 0f), from, width, height, into);
            var eye = new Vector3(0f, .48f, 0f) + from; var centre = new Vector3(0f, .5f, 0f);
            if (look == Look.BenchEdges)
                foreach (var p in pieces)
                {
                    var v = p.Mesh.vertices.Select(x => p.Position + p.Turn * x).ToArray(); var t = p.Mesh.triangles; var seen = new HashSet<(int, int)>();
                    for (var i = 0; i < t.Length; i += 3)
                    {
                        var n = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]); if (Vector3.Dot(n, eye - v[t[i]]) <= 0f) continue;
                        for (var e = 0; e < 3; e++) { var a = t[i + e]; var b = t[i + (e + 1) % 3]; if (seen.Add((Mathf.Min(a, b), Mathf.Max(a, b)))) into.Lines.Add((Project(v[a]), Project(v[b]))); }
                    }
                }
            if (look == Look.BenchHulls || hullsOnly)
                foreach (var p in pieces) Hull(p, hullsOnly ? (p.Position - centre) * .35f : Vector3.zero, eye, into);
            Done(); UnityEngine.Object.Destroy(holder); yield return null;
        }

        /// <summary>The convex hull of one piece (a box or a prism of eight sides), with the faces that look at the camera.</summary>
        private void Hull(Piece p, Vector3 offset, Vector3 eye, Render into)
        {
            var sides = p.Round ? 8 : 4; var rings = new Vector3[2][];
            for (var r = 0; r < 2; r++)
            {
                rings[r] = new Vector3[sides]; var y = (r == 0 ? -.5f : .5f) * p.Size.y;
                for (var i = 0; i < sides; i++)
                {
                    var angle = (i + .5f) * Mathf.PI * 2f / sides;
                    var local = p.Round ? new Vector3(Mathf.Cos(angle) * p.Size.x / 2f, y, Mathf.Sin(angle) * p.Size.z / 2f) : new Vector3((i == 0 || i == 3 ? .5f : -.5f) * p.Size.x, y, (i < 2 ? .5f : -.5f) * p.Size.z);
                    rings[r][i] = p.Position + offset + p.Turn * local;
                }
            }
            var middle = p.Position + offset;
            void Face(params Vector3[] corners)
            {
                var c = corners.Aggregate(Vector3.zero, (a, b) => a + b) / corners.Length; var n = Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]); if (Vector3.Dot(n, c - middle) < 0f) n = -n;
                if (Vector3.Dot(n, eye - c) <= 0f) return;
                var flat = corners.Select(Project).ToArray(); into.Faces.Add(flat); for (var i = 0; i < flat.Length; i++) into.Lines.Add((flat[i], flat[(i + 1) % flat.Length]));
            }
            Face(rings[0]); Face(rings[1]); for (var i = 0; i < sides; i++) Face(rings[0][i], rings[0][(i + 1) % sides], rings[1][(i + 1) % sides], rings[1][i]);
        }

        // ---- the body of the game -----------------------------------------------------------------------------------------------------

        public readonly List<string> Joints = new List<string>();

        private IEnumerator LoadBody()
        {
            if (_body != null) yield break;
            var path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "assets", "avatars", "lifeverse_man.bin"));
            var import = new GLTFast.GltfImport(); var read = import.LoadGltfBinary(File.ReadAllBytes(path), new Uri("file:///lifeverse_man.glb"));
            while (!read.IsCompleted) yield return null;
            if (!read.Result) throw new InvalidOperationException("the body of the game could not be read");
            var holder = new GameObject("Body holder"); holder.transform.SetParent(_root.transform, false);
            var made = SkeletalBody.CreateAsync(holder.transform, import); while (!made.IsCompleted) yield return null;
            _body = made.Result; _import = import;
            var clips = DefaultClips.Preload(); while (!clips.IsCompleted) yield return null;
            Joints.AddRange(_body.GetComponentsInChildren<SkinnedMeshRenderer>(true).SelectMany(r => r.bones).Where(b => b != null).Distinct().Select(b => b.name));
            holder.SetActive(false);
        }

        public IEnumerator ShootBody(Look look, int width, int height, Render into)
        {
            yield return LoadBody();
            var holder = _body.transform.parent.gameObject; holder.SetActive(true); holder.transform.localRotation = Quaternion.Euler(0f, look == Look.BodyWalk ? 140f : 168f, 0f);
            var clip = DefaultClips.For(look == Look.BodyWalk ? "Walk" : "Idle"); if (clip != null) _body.ApplyClipAt(clip, look == Look.BodyWalk ? .32f : .6f);
            for (var i = 0; i < 3; i++) yield return null;
            var renderers = _body.GetComponentsInChildren<SkinnedMeshRenderer>(true); foreach (var r in renderers) r.updateWhenOffscreen = true;
            yield return null;
            var bounds = renderers[0].bounds; foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            var centre = bounds.center - Place; var tall = bounds.size.y; var half = Mathf.Tan(_camera.fieldOfView * Mathf.Deg2Rad / 2f);
            var distance = Mathf.Max(tall * .58f / half, Mathf.Max(bounds.size.x, bounds.size.z) * .58f / (half * width / height));
            // the previews show the body as a plain mannequin: it has no clothes of its own yet
            var plain = Surface(new Color(.62f, .6f, .57f), .22f); foreach (var r in renderers) r.sharedMaterials = Enumerable.Repeat(plain, r.sharedMaterials.Length).ToArray();
            yield return Photo(centre, new Vector3(0f, .06f, -1f).normalized * distance, width, height, into);
            if (look == Look.BodyRig)
            {
                var bones = new HashSet<Transform>(renderers.SelectMany(r => r.bones).Where(b => b != null));
                foreach (var bone in bones) { into.Points.Add(Project(bone.position - Place)); if (bone.parent != null && bones.Contains(bone.parent)) into.Lines.Add((Project(bone.parent.position - Place), Project(bone.position - Place))); }
            }
            Done(); holder.SetActive(false); yield return null;
        }

        // ---- a textured shape and a material ball --------------------------------------------------------------------------------------

        public IEnumerator ShootShape(PrimitiveType shape, Material material, int width, int height, Render into, float turn = 28f)
        {
            var o = GameObject.CreatePrimitive(shape); o.transform.SetParent(_root.transform, false); o.transform.localRotation = Quaternion.Euler(0f, turn, 0f); o.GetComponent<MeshRenderer>().sharedMaterial = material; UnityEngine.Object.Destroy(o.GetComponent<Collider>());
            var aspect = width / (float)height; var distance = (shape == PrimitiveType.Cube ? 3.9f : 2.8f) / Mathf.Min(1f, aspect);
            yield return Photo(Vector3.zero, new Vector3(0f, .5f, -1f).normalized * distance, width, height, into);
            Done(); UnityEngine.Object.Destroy(o); yield return null;
        }
    }
}
