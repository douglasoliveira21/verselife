#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using LifeVerse.Shared.Avatar;
using LifeVerse.Shared.Building;
using UnityEngine;
using Numerics = System.Numerics;

namespace LifeVerse.Unity.Models
{
    /// <summary>One piece of the model where the scene puts it: a triangle list with its material. The coordinates are those of the file (glTF: Y up, metres), with the skeleton at rest.</summary>
    public sealed class ScenePart
    {
        public string Name = ""; public int Node, Mesh, Primitive, Material = -1;
        public Vector3[] Positions = Array.Empty<Vector3>(); public Vector3[] Normals = Array.Empty<Vector3>(); public Vector2[] Uv = Array.Empty<Vector2>(); public int[] Indices = Array.Empty<int>();
        /// <summary>Four joints and four weights for each vertex of a skinned piece (empty otherwise). The joints are positions in <see cref="ModelScene.Joints"/>.</summary>
        public int[] Joints = Array.Empty<int>(); public float[] Weights = Array.Empty<float>();
        public bool Skinned => Weights.Length > 0;
        public int Triangles => Indices.Length / 3;
    }

    public sealed class SceneImage
    {
        public int Index; public string Name = "", Format = ""; public int Width, Height; public byte[] Bytes = Array.Empty<byte>();
        /// <summary>Why the picture cannot be used as it is, or empty.</summary>
        public string Problem = "";
    }

    public sealed class SceneMaterial
    {
        public int Index; public string Name = "", AlphaMode = "OPAQUE"; public bool DoubleSided; public float AlphaCutoff = .5f, Metallic = 1f, Roughness = 1f;
        public Color BaseColor = Color.white, Emissive = Color.black;
        /// <summary>The picture of each map the material has: its label and the picture's position in <see cref="ModelScene.Images"/>.</summary>
        public readonly List<(string Slot, int Image)> Maps = new List<(string, int)>();
        public int Surfaces, Triangles;
    }

    public sealed class SceneJoint { public string Name = ""; public int Node, Parent = -1; public Vector3 Position; public string? Standard; }

    /// <summary>
    /// Everything the upload window shows of a model, measured from the file itself (a self-contained GLB): its pieces in place, materials, pictures, skeleton and weights, and what
    /// is wrong with it. Nothing here asks the graphics card or the Unity editor for anything, and no address inside the file is ever followed.
    /// </summary>
    public sealed class ModelScene
    {
        /// <summary>The most numbers read from one list of a file, and the most vertices of a whole scene.</summary>
        public const int MaxNumbers = 6_000_000, MaxVertices = 1_500_000, MaxAvatarJoints = 128;

        public readonly List<ScenePart> Parts = new List<ScenePart>(); public readonly List<SceneImage> Images = new List<SceneImage>(); public readonly List<SceneMaterial> Materials = new List<SceneMaterial>(); public readonly List<SceneJoint> Joints = new List<SceneJoint>();
        public readonly List<ModelIssue> Issues = new List<ModelIssue>();
        public int Triangles, Vertices, MeshInstances, Nodes, Animations, Skins; public long FileSize;
        /// <summary>What a level of detail has to agree on, as the platform measures it (null when the file cannot be read).</summary>
        public ModelOutline? Outline;
        public Vector3 Min, Max;
        public Vector3 Size => Max - Min;
        public Vector3 Centre => (Max + Min) / 2f;
        public int Submeshes => Parts.Count;
        public bool Rigged => Joints.Count > 0 && Parts.Any(p => p.Skinned);
        public bool Usable => Parts.Count > 0 && !Issues.Any(i => i.IsError);
        public IEnumerable<ModelIssue> Errors => Issues.Where(i => i.IsError);

        private void Error(string code, string message) { if (!Issues.Any(i => i.Code == code)) Issues.Add(new ModelIssue(code, message, true)); }
        private void Warn(string code, string message) { if (!Issues.Any(i => i.Code == code)) Issues.Add(new ModelIssue(code, message, false)); }

        public static ModelScene Read(byte[] glb)
        {
            var scene = new ModelScene { FileSize = glb?.LongLength ?? 0 };
            if (glb == null || glb.Length == 0) { scene.Error("empty", "O arquivo está vazio."); return scene; }
            try { scene.Load(glb); }
            catch (Exception exception) when (exception is InvalidOperationException || exception is FormatException || exception is KeyNotFoundException || exception is ArgumentException || exception is IndexOutOfRangeException || exception is OverflowException)
            { scene.Error("broken", "O arquivo está danificado e não pôde ser lido."); }
            scene.Outline = ModelLevels.Outline(glb);
            return scene;
        }

        private static int Int(JsonElement e, string name, int fallback = -1) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : fallback;
        private static float Float(JsonElement e, string name, float fallback) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetSingle() : fallback;
        private static string Text(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

        private void Load(byte[] glb)
        {
            var file = GlbFile.Open(glb);
            using var gltf = GltfReader.Read(glb, true, out _, out _);
            if (file == null || gltf == null) { Error("not_gltf", "O arquivo não é um modelo glTF/GLB 2.0 válido."); return; }
            if (gltf.Root.TryGetProperty("extensionsRequired", out var required) && required.ValueKind == JsonValueKind.Array)
                foreach (var extension in required.EnumerateArray().Select(x => x.GetString() ?? ""))
                    if (extension.Contains("draco") || extension.Contains("meshopt")) Error("compressed", "A malha está comprimida (" + extension + "), o que o jogo não lê. Exporte sem compressão.");
                    else if (!extension.StartsWith("KHR_materials_", StringComparison.Ordinal) && extension != "KHR_texture_transform" && extension != "KHR_mesh_quantization" && extension != "KHR_lights_punctual") Warn("extension_" + extension, "O arquivo pede a extensão " + extension + ", que o jogo pode ignorar.");
            Nodes = gltf.Count("nodes"); Animations = gltf.Count("animations"); Skins = gltf.Count("skins");
            ReadImages(gltf, file); ReadMaterials(gltf);
            if (gltf.Hierarchy() is not { } hierarchy) { Error("bad_hierarchy", "As partes do modelo não formam uma árvore válida."); return; }
            var (parents, world) = hierarchy;

            // the skeleton: the joints of the first skin a mesh uses
            var used = gltf.Items("nodes").Where(n => n.TryGetProperty("mesh", out _) && Int(n, "skin") >= 0).Select(n => Int(n, "skin")).Distinct().ToList();
            if (used.Count > 1) Warn("multiple_skins", "O modelo usa mais de um esqueleto. Só o primeiro é mostrado.");
            Matrix4x4[]? bind = null; var skinIndex = used.Count > 0 ? used[0] : -1;
            if (skinIndex >= 0 && gltf.At("skins", skinIndex) is { } skin) bind = ReadSkin(gltf, skin, parents, world);

            // what the default scene shows
            var start = new List<int>();
            if (gltf.At("scenes", Math.Max(0, Int(gltf.Root, "scene", 0))) is { } shown && shown.TryGetProperty("nodes", out var roots) && roots.ValueKind == JsonValueKind.Array) start.AddRange(roots.EnumerateArray().Select(x => x.GetInt32()));
            else start.AddRange(Enumerable.Range(0, parents.Length).Where(i => parents[i] < 0));
            var queue = new Stack<int>(start.AsEnumerable().Reverse()); var visited = new HashSet<int>(); var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue); var max = -min;
            while (queue.Count > 0)
            {
                var index = queue.Pop(); if (!visited.Add(index) || gltf.At("nodes", index) is not { } node) continue;
                if (node.TryGetProperty("children", out var children) && children.ValueKind == JsonValueKind.Array) foreach (var child in children.EnumerateArray().Reverse()) queue.Push(child.GetInt32());
                var meshIndex = Int(node, "mesh"); if (meshIndex < 0 || gltf.At("meshes", meshIndex) is not { } mesh || !mesh.TryGetProperty("primitives", out var primitives)) continue;
                MeshInstances++; var number = 0;
                foreach (var primitive in primitives.EnumerateArray())
                {
                    var part = ReadPart(gltf, node, primitive, Int(node, "skin") == skinIndex && skinIndex >= 0 ? bind : null, world[index]); var own = number++;
                    if (part == null) continue;
                    part.Node = index; part.Mesh = meshIndex; part.Primitive = own; part.Name = Text(node, "name") is { Length: > 0 } named ? named : Text(mesh, "name") is { Length: > 0 } of ? of : "peça " + (Parts.Count + 1);
                    Parts.Add(part); Triangles += part.Triangles; Vertices += part.Positions.Length;
                    foreach (var p in part.Positions) { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
                    if (part.Material >= 0 && part.Material < Materials.Count) { Materials[part.Material].Surfaces++; Materials[part.Material].Triangles += part.Triangles; }
                    if (Vertices > MaxVertices) { Error("too_many_vertices", "O modelo tem vértices demais para o jogo abrir."); return; }
                }
            }
            if (Parts.Count > 0) { Min = min; Max = max; }
            var limits = LifeVerse.Shared.Building.ModelLimits.Check(Triangles, Materials.Count, Images.Count, Nodes, FileSize); if (limits != null) Error("limits", limits);
            if (Parts.Any(p => p.Skinned) && Joints.Count > 0) CheckWeights();
        }

        private Matrix4x4[]? ReadSkin(GltfReader gltf, JsonElement skin, int[] parents, Numerics.Matrix4x4[] world)
        {
            if (!skin.TryGetProperty("joints", out var list) || list.ValueKind != JsonValueKind.Array) { Error("no_joints", "O esqueleto não tem juntas."); return null; }
            var nodes = list.EnumerateArray().Select(x => x.GetInt32()).ToArray();
            if (nodes.Length == 0 || nodes.Any(n => n < 0 || n >= parents.Length)) { Error("no_joints", "O esqueleto cita juntas que não existem."); return null; }
            float[]? inverse = Int(skin, "inverseBindMatrices") >= 0 ? gltf.ReadFloats(Int(skin, "inverseBindMatrices"), MaxNumbers) : null;
            if (inverse != null && inverse.Length < nodes.Length * 16) { Error("bad_bind_pose", "As poses de ligação do esqueleto estão incompletas."); return null; }
            var matrices = new Matrix4x4[nodes.Length]; var position = new Dictionary<int, int>();
            for (var i = 0; i < nodes.Length; i++) position[nodes[i]] = i;
            for (var i = 0; i < nodes.Length; i++)
            {
                var node = gltf.At("nodes", nodes[i])!.Value; var parent = parents[nodes[i]]; var steps = 0;
                while (parent >= 0 && !position.ContainsKey(parent) && steps++ < parents.Length) parent = parents[parent];
                var name = Text(node, "name"); var at = world[nodes[i]].Translation;
                Joints.Add(new SceneJoint { Name = name.Length > 0 ? name : "junta " + i, Node = nodes[i], Parent = parent >= 0 && position.TryGetValue(parent, out var of) ? of : -1, Position = new Vector3(at.X, at.Y, at.Z), Standard = BoneMapper.Map(name) });
                var m = world[nodes[i]];
                if (inverse != null) { var v = i * 16; m = new Numerics.Matrix4x4(inverse[v], inverse[v + 1], inverse[v + 2], inverse[v + 3], inverse[v + 4], inverse[v + 5], inverse[v + 6], inverse[v + 7], inverse[v + 8], inverse[v + 9], inverse[v + 10], inverse[v + 11], inverse[v + 12], inverse[v + 13], inverse[v + 14], inverse[v + 15]) * world[nodes[i]]; }
                matrices[i] = Convert(m);
            }
            return matrices;
        }

        // System.Numerics writes a point as a row and Unity as a column: the same transform is the transpose
        private static Matrix4x4 Convert(Numerics.Matrix4x4 m)
        {
            var r = new Matrix4x4();
            r.SetRow(0, new Vector4(m.M11, m.M21, m.M31, m.M41)); r.SetRow(1, new Vector4(m.M12, m.M22, m.M32, m.M42)); r.SetRow(2, new Vector4(m.M13, m.M23, m.M33, m.M43)); r.SetRow(3, new Vector4(m.M14, m.M24, m.M34, m.M44));
            return r;
        }

        private ScenePart? ReadPart(GltfReader gltf, JsonElement node, JsonElement primitive, Matrix4x4[]? bind, Numerics.Matrix4x4 place)
        {
            var mode = Int(primitive, "mode", 4);
            if (mode < 4) { Warn("lines", "Linhas e pontos do arquivo não são desenhados no jogo."); return null; }
            if (!primitive.TryGetProperty("attributes", out var attributes) || Int(attributes, "POSITION") < 0) { Error("no_positions", "Uma peça não tem as posições dos vértices."); return null; }
            var raw = gltf.ReadFloats(Int(attributes, "POSITION"), MaxNumbers);
            if (raw == null || raw.Length < 9 || raw.Length % 3 != 0) { Error("bad_positions", "Não foi possível ler os vértices de uma peça (lista grande demais, esparsa ou fora do arquivo)."); return null; }
            if (raw.Any(x => float.IsNaN(x) || float.IsInfinity(x))) { Error("not_numbers", "Há vértices com valores que não são números."); return null; }
            var count = raw.Length / 3; int[] indices;
            if (Int(primitive, "indices") >= 0)
            {
                var read = gltf.ReadFloats(Int(primitive, "indices"), MaxNumbers); if (read == null) { Error("bad_indices", "Não foi possível ler os triângulos de uma peça."); return null; }
                indices = new int[read.Length]; for (var i = 0; i < read.Length; i++) indices[i] = (int)read[i];
            }
            else { indices = new int[count]; for (var i = 0; i < count; i++) indices[i] = i; }
            if (indices.Any(i => i < 0 || i >= count)) { Error("bad_indices", "Um triângulo aponta para um vértice que não existe."); return null; }
            if (mode == 5 || mode == 6)   // strips and fans as lists
            {
                var list = new List<int>();
                for (var i = 2; i < indices.Length; i++) { int a = mode == 6 ? indices[0] : indices[i - 2], b = indices[i - 1], c = indices[i]; if (mode == 5 && (i & 1) == 1) (a, b) = (b, a); if (a != b && b != c && a != c) list.AddRange(new[] { a, b, c }); }
                indices = list.ToArray();
            }
            else if (indices.Length % 3 != 0) { Error("not_triangles", "Uma peça tem uma conta de índices que não forma triângulos."); return null; }
            if (indices.Length == 0) return null;
            var part = new ScenePart { Material = Int(primitive, "material"), Indices = indices, Positions = new Vector3[count] };
            float[]? Optional(string name, int width) { var index = Int(attributes, name); if (index < 0) return null; var values = gltf.ReadFloats(index, MaxNumbers); return values != null && values.Length == count * width ? values : null; }
            var normals = Optional("NORMAL", 3); var uv = Optional("TEXCOORD_0", 2); var joints = bind != null ? Optional("JOINTS_0", 4) : null; var weights = bind != null ? Optional("WEIGHTS_0", 4) : null;
            if (bind != null && (joints == null || weights == null)) Error("no_weights", "Uma peça presa ao esqueleto não diz com que força cada junta a puxa.");
            if (normals != null) part.Normals = new Vector3[count]; if (uv != null) { part.Uv = new Vector2[count]; for (var i = 0; i < count; i++) part.Uv[i] = new Vector2(uv[i * 2], uv[i * 2 + 1]); }
            var fixedPlace = Convert(place);
            if (joints != null && weights != null) { part.Joints = new int[count * 4]; part.Weights = weights; for (var i = 0; i < count * 4; i++) part.Joints[i] = (int)joints[i]; }
            for (var i = 0; i < count; i++)
            {
                var p = new Vector3(raw[i * 3], raw[i * 3 + 1], raw[i * 3 + 2]); var n = normals != null ? new Vector3(normals[i * 3], normals[i * 3 + 1], normals[i * 3 + 2]) : Vector3.zero;
                if (joints != null && weights != null)
                {
                    // a skinned piece stands where its joints at rest put it (the node it hangs on does not move it)
                    Vector3 moved = Vector3.zero, turned = Vector3.zero; var total = 0f;
                    for (var k = 0; k < 4; k++)
                    {
                        var w = weights[i * 4 + k]; var j = part.Joints[i * 4 + k]; if (!(w > 0f) || j < 0 || j >= bind!.Length) continue;
                        moved += bind[j].MultiplyPoint3x4(p) * w; turned += bind[j].MultiplyVector(n) * w; total += w;
                    }
                    part.Positions[i] = total > 1e-5f ? moved / total : p; if (normals != null) part.Normals[i] = total > 1e-5f ? turned.normalized : n;
                }
                else { part.Positions[i] = fixedPlace.MultiplyPoint3x4(p); if (normals != null) part.Normals[i] = fixedPlace.inverse.transpose.MultiplyVector(n).normalized; }
            }
            // a mirrored node turns the faces inside out: the corners are taken the other way round
            if (joints == null && fixedPlace.determinant < 0f) for (var i = 0; i + 2 < part.Indices.Length; i += 3) (part.Indices[i + 1], part.Indices[i + 2]) = (part.Indices[i + 2], part.Indices[i + 1]);
            return part;
        }

        private void CheckWeights()
        {
            long outside = 0, empty = 0, off = 0, bad = 0;
            foreach (var part in Parts.Where(p => p.Skinned))
                for (var i = 0; i < part.Positions.Length; i++)
                {
                    var sum = 0f;
                    for (var k = 0; k < 4; k++) { var w = part.Weights[i * 4 + k]; if (float.IsNaN(w) || float.IsInfinity(w) || w < -1e-4f) bad++; else { sum += w; if (w > 0f && (part.Joints[i * 4 + k] < 0 || part.Joints[i * 4 + k] >= Joints.Count)) outside++; } }
                    if (sum <= 1e-4f) empty++; else if (Mathf.Abs(sum - 1f) > .02f) off++;
                }
            if (bad > 0) Error("bad_weight", "Há " + bad + " pesos inválidos (negativos ou que não são números).");
            if (outside > 0) Error("joint_outside", "Há " + outside + " pesos apontando para juntas que não existem.");
            if (empty > 0) Error("unweighted", "Há " + empty + " vértices sem nenhuma junta que os mova.");
            if (off > 0) Warn("not_normalized", "Há " + off + " vértices cujos pesos não somam 1.");
        }

        private void ReadImages(GltfReader gltf, GlbFile file)
        {
            var index = 0;
            foreach (var image in gltf.Items("images"))
            {
                var item = new SceneImage { Index = index, Name = Text(image, "name") }; var bytes = file.ImageBytes(index); index++;
                if (item.Name.Length == 0) item.Name = "imagem " + index;
                if (bytes == null) item.Problem = "Não está dentro do arquivo.";
                else
                {
                    item.Bytes = bytes; var (format, width, height) = PictureHeader.Read(bytes); item.Format = format; item.Width = width; item.Height = height;
                    if (format.Length == 0) item.Problem = "Formato não reconhecido.";
                    else if (format != "PNG" && format != "JPEG") item.Problem = format + " não é desenhado em modelos: use PNG ou JPEG.";
                }
                if (item.Problem.Length > 0) Warn("image_" + item.Index, "Imagem «" + item.Name + "»: " + item.Problem);
                Images.Add(item);
            }
        }

        private void ReadMaterials(GltfReader gltf)
        {
            int Source(JsonElement holder, string name) => holder.ValueKind == JsonValueKind.Object && holder.TryGetProperty(name, out var info) && gltf.At("textures", Int(info, "index")) is { } texture ? Int(texture, "source") : -1;
            Color Colour(JsonElement holder, string name, Color fallback) => holder.ValueKind == JsonValueKind.Object && holder.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array && v.GetArrayLength() >= 3 ? new Color(v[0].GetSingle(), v[1].GetSingle(), v[2].GetSingle(), v.GetArrayLength() > 3 ? v[3].GetSingle() : 1f) : fallback;
            var index = 0;
            foreach (var material in gltf.Items("materials"))
            {
                var item = new SceneMaterial { Index = index++, Name = Text(material, "name"), AlphaMode = Text(material, "alphaMode") is { Length: > 0 } mode ? mode : "OPAQUE", DoubleSided = material.TryGetProperty("doubleSided", out var two) && two.ValueKind == JsonValueKind.True, AlphaCutoff = Float(material, "alphaCutoff", .5f) };
                if (item.Name.Length == 0) item.Name = "material " + index;
                var pbr = material.TryGetProperty("pbrMetallicRoughness", out var found) ? found : default;
                item.BaseColor = Colour(pbr, "baseColorFactor", Color.white); item.Metallic = Float(pbr, "metallicFactor", 1f); item.Roughness = Float(pbr, "roughnessFactor", 1f); item.Emissive = Colour(material, "emissiveFactor", Color.black);
                void Map(string label, int source) { if (source >= 0 && source < Images.Count) item.Maps.Add((label, source)); }
                Map("Cor", Source(pbr, "baseColorTexture")); Map("Metal e aspereza", Source(pbr, "metallicRoughnessTexture")); Map("Normal", Source(material, "normalTexture")); Map("Oclusão", Source(material, "occlusionTexture")); Map("Brilho próprio", Source(material, "emissiveTexture"));
                Materials.Add(item);
            }
        }
    }

    /// <summary>The format and the size in pixels written at the start of a picture file.</summary>
    public static class PictureHeader
    {
        public static (string Format, int Width, int Height) Read(byte[] b)
        {
            int Big(int at, int count) { var value = 0; for (var i = 0; i < count; i++) value = value << 8 | b[at + i]; return value; }
            if (b == null || b.Length < 12) return ("", 0, 0);
            if (b[0] == 0x89 && b[1] == (byte)'P' && b.Length >= 24) return ("PNG", Math.Max(0, Big(16, 4)), Math.Max(0, Big(20, 4)));
            if (b[0] == 0xFF && b[1] == 0xD8)
            {
                for (var at = 2; at + 9 < b.Length && b[at] == 0xFF;)
                {
                    var marker = b[at + 1]; if (marker == 0xFF) { at++; continue; }
                    if (marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC) return ("JPEG", Big(at + 7, 2), Big(at + 5, 2));
                    var length = Big(at + 2, 2); if (length < 2) break; at += 2 + length;
                }
                return ("JPEG", 0, 0);
            }
            if (b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P') return ("WebP", 0, 0);
            if (b[0] == 0xAB && b[1] == 'K' && b[2] == 'T' && b[3] == 'X') return ("KTX2", 0, 0);
            return ("", 0, 0);
        }
    }

    /// <summary>Whether the mesh of a lighter level fits the one above it, in the words of the table of the level of detail tab.</summary>
    public static class LevelCheck
    {
        /// <param name="reference">The high level.</param>
        /// <param name="above">The level just above (null for the high one).</param>
        /// <returns>Empty when the level is fine.</returns>
        public static string Problem(ModelScene level, ModelScene reference, ModelScene? above)
        {
            if (!level.Usable) return level.Errors.Select(i => i.Message).FirstOrDefault() ?? "Não há triângulos.";
            if (ReferenceEquals(level, reference)) return "";
            if (level.Outline == null || reference.Outline == null) return "Não pôde ser lido.";
            // the very rules of the platform
            return ModelLevels.Problem(level.Outline, reference.Outline, above?.Outline ?? reference.Outline) ?? "";
        }
    }
}
