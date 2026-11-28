#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using LifeVerse.Shared.Avatar;
using Vector3 = UnityEngine.Vector3;

namespace LifeVerse.Unity.Models
{
    /// <summary>
    /// A GLB opened to be changed before it is sent: its JSON and its binary part. The changes the upload window offers (leave the pictures out, put another picture in the place of
    /// one, recompute the normals) are made here, in memory; the file on the person's computer is never touched. What stops being used is taken out when the file is written.
    /// </summary>
    public sealed class GlbFile
    {
        public JsonObject Json { get; }
        private readonly List<byte> _binary; private bool _pruned;

        private GlbFile(JsonObject json, List<byte> binary) { Json = json; _binary = binary; }

        /// <summary>Opens a self-contained GLB (what the packagers make); null when it is not one.</summary>
        public static GlbFile? Open(byte[] glb)
        {
            var json = ModelInspector.JsonOf(glb); if (json == null) return null;
            var length = BitConverter.ToInt32(glb, 12); var at = 20 + ((length + 3) & ~3); var binary = new List<byte>();
            while (at + 8 <= glb.Length)
            {
                var size = BitConverter.ToInt32(glb, at); if (size < 0 || at + 8L + size > glb.Length) return null;
                if (BitConverter.ToUInt32(glb, at + 4) == 0x004E4942) { var chunk = new byte[size]; Buffer.BlockCopy(glb, at + 8, chunk, 0, size); binary = new List<byte>(chunk); break; }
                at += 8 + ((size + 3) & ~3);
            }
            if (json["buffers"] is JsonArray buffers && (buffers.Count > 1 || buffers.Count == 1 && buffers[0]?["uri"] != null)) return null;   // only the binary chunk is edited
            return new GlbFile(json, binary);
        }

        private JsonArray Array(string name) { if (Json[name] is JsonArray found) return found; var made = new JsonArray(); Json[name] = made; return made; }
        private static int Int(JsonNode? node, int fallback = -1) => node is JsonValue v && v.TryGetValue<int>(out var n) ? n : fallback;

        /// <summary>The bytes of a buffer view, or null when it points outside the file.</summary>
        public byte[]? View(int index)
        {
            if (Json["bufferViews"] is not JsonArray views || index < 0 || index >= views.Count || views[index] is not JsonObject view) return null;
            var offset = Int(view["byteOffset"], 0); var length = Int(view["byteLength"], 0); if (offset < 0 || length <= 0 || (long)offset + length > _binary.Count) return null;
            var bytes = new byte[length]; _binary.CopyTo(offset, bytes, 0, length); return bytes;
        }

        private int Append(byte[] bytes, int stride = 0)
        {
            while (_binary.Count % 4 != 0) _binary.Add(0);
            var view = new JsonObject { ["buffer"] = 0, ["byteOffset"] = _binary.Count, ["byteLength"] = bytes.Length }; if (stride > 0) view["byteStride"] = stride;
            _binary.AddRange(bytes); var views = Array("bufferViews"); views.Add(view); return views.Count - 1;
        }

        // ---- pictures ------------------------------------------------------------------------------------------------------------------

        /// <summary>The bytes of a picture of the file (embedded in a view or written as data), or null.</summary>
        public byte[]? ImageBytes(int image)
        {
            if (Json["images"] is not JsonArray images || image < 0 || image >= images.Count || images[image] is not JsonObject entry) return null;
            if (Int(entry["bufferView"]) >= 0) return View(Int(entry["bufferView"]));
            var uri = entry["uri"]?.GetValue<string>() ?? ""; var comma = uri.IndexOf(','); if (!uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || comma < 0) return null;
            try { return Convert.FromBase64String(uri.Substring(comma + 1)); } catch (FormatException) { return null; }
        }

        /// <summary>Puts another PNG or JPEG in the place of a picture; every material that used it shows the new one.</summary>
        public bool ReplaceImage(int image, byte[] bytes)
        {
            if (Json["images"] is not JsonArray images || image < 0 || image >= images.Count || images[image] is not JsonObject entry) return false;
            var mime = bytes.Length > 8 && bytes[0] == 0x89 && bytes[1] == (byte)'P' ? "image/png" : bytes.Length > 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 ? "image/jpeg" : null; if (mime == null) return false;
            entry.Remove("uri"); entry["bufferView"] = Append(bytes); entry["mimeType"] = mime; return true;
        }

        /// <summary>Takes one picture out of every material that uses it (the surface keeps its colour).</summary>
        public void RemoveImage(int image)
        {
            var textures = Json["textures"] as JsonArray ?? new JsonArray();
            var gone = new HashSet<int>(Enumerable.Range(0, textures.Count).Where(t => Int(textures[t]?["source"]) == image));
            foreach (var material in (Json["materials"] as JsonArray ?? new JsonArray()).OfType<JsonObject>()) Prune(material, info => gone.Contains(Int(info["index"])));
            _pruned = true;   // the picture itself goes when the file is written (until then the others keep their positions)
        }

        // takes out the textures no material uses and the pictures no texture uses, numbering the rest again
        private static void Tidy(JsonObject json)
        {
            if (json["textures"] is not JsonArray textures) return;
            var references = new List<JsonObject>();
            void Find(JsonObject node) { foreach (var pair in node) if (pair.Value is JsonObject child) { if (pair.Key.EndsWith("Texture", StringComparison.Ordinal) && Int(child["index"]) >= 0) references.Add(child); if (pair.Key != "extras") Find(child); } }
            foreach (var material in (json["materials"] as JsonArray ?? new JsonArray()).OfType<JsonObject>()) Find(material);
            var kept = Renumber(json, "textures", references.Select(r => (r, "index")).ToList());
            var sources = new List<(JsonObject, string)>();
            foreach (var texture in kept.OfType<JsonObject>()) { if (Int(texture["source"]) >= 0) sources.Add((texture, "source")); if (texture["extensions"] is JsonObject extensions) foreach (var pair in extensions) if (pair.Value is JsonObject other && Int(other["source"]) >= 0) sources.Add((other, "source")); }
            Renumber(json, "images", sources);
        }

        private static JsonArray Renumber(JsonObject json, string list, List<(JsonObject Node, string Name)> references)
        {
            var old = json[list] as JsonArray ?? new JsonArray(); var used = new SortedSet<int>(references.Select(r => Int(r.Node[r.Name])).Where(i => i < old.Count));
            var now = used.Select((was, index) => (was, index)).ToDictionary(x => x.was, x => x.index); var kept = new JsonArray(); foreach (var i in used) kept.Add(JsonNode.Parse(old[i]!.ToJsonString()));
            foreach (var (node, name) in references) if (now.TryGetValue(Int(node[name]), out var index)) node[name] = index;
            if (kept.Count > 0) json[list] = kept; else json.Remove(list); return kept;
        }

        /// <summary>Sends the model without its pictures.</summary>
        public void RemoveAllImages()
        {
            foreach (var material in (Json["materials"] as JsonArray ?? new JsonArray()).OfType<JsonObject>()) Prune(material, _ => true);
            Json.Remove("textures"); Json.Remove("images"); Json.Remove("samplers");
        }

        // a texture reference is any member whose name ends in "Texture" and holds an index, in the material or in its extensions
        private static void Prune(JsonObject node, Func<JsonObject, bool> gone)
        {
            foreach (var pair in node.ToList())
                if (pair.Value is JsonObject child) { if (pair.Key.EndsWith("Texture", StringComparison.Ordinal) && child["index"] != null) { if (gone(child)) node.Remove(pair.Key); } else if (pair.Key != "extras") Prune(child, gone); }
        }

        // ---- normals -------------------------------------------------------------------------------------------------------------------

        /// <summary>
        /// Computes the normals of every triangle list again: faces that meet at less than <paramref name="creaseDegrees"/> are smoothed together, the others keep a hard edge (the
        /// vertex is split). Every other attribute, the skin weights and the shapes it can take are carried along; tangents are left for the game to compute.
        /// </summary>
        public bool RecomputeNormals(float creaseDegrees, out string problem)
        {
            problem = ""; var source = Write(); using var reader = GltfReader.Read(source, true, out _, out var message); if (reader == null) { problem = message; return false; }
            var compact = Open(source)!; var limit = (float)Math.Cos(Math.Max(0f, Math.Min(180f, creaseDegrees)) * Math.PI / 180.0) - 1e-4f;
            Json.Clear(); foreach (var pair in compact.Json.ToList()) { compact.Json.Remove(pair.Key); Json[pair.Key] = pair.Value; } _binary.Clear(); _binary.AddRange(compact._binary);
            var done = 0;
            foreach (var mesh in (Json["meshes"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
                foreach (var primitive in (mesh["primitives"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
                {
                    if (Int(primitive["mode"], 4) != 4 || primitive["attributes"] is not JsonObject attributes) continue;
                    var positionAccessor = Int(attributes["POSITION"]); var raw = reader.ReadFloats(positionAccessor, ModelScene.MaxNumbers); if (raw == null) { problem = "Não foi possível ler os vértices de uma das peças."; return false; }
                    var count = raw.Length / 3; int[] indices;
                    if (Int(primitive["indices"]) >= 0) { var read = reader.ReadFloats(Int(primitive["indices"]), ModelScene.MaxNumbers); if (read == null) { problem = "Não foi possível ler os triângulos de uma das peças."; return false; } indices = read.Select(x => (int)x).ToArray(); }
                    else indices = Enumerable.Range(0, count).ToArray();
                    if (indices.Any(i => i < 0 || i >= count)) { problem = "Um triângulo aponta para um vértice que não existe."; return false; }
                    var points = new Vector3[count]; for (var i = 0; i < count; i++) points[i] = new Vector3(raw[i * 3], raw[i * 3 + 1], raw[i * 3 + 2]);
                    // each face counts at a point by the angle it has there, so the way a flat side is cut into triangles changes nothing
                    var faces = indices.Length / 3; var normals = new Vector3[faces]; var at = new Dictionary<Vector3, List<(int Face, float Angle)>>();
                    for (var f = 0; f < faces; f++)
                    {
                        var cross = Vector3.Cross(points[indices[f * 3 + 1]] - points[indices[f * 3]], points[indices[f * 3 + 2]] - points[indices[f * 3]]); var size = cross.magnitude; normals[f] = size > 1e-20f ? cross / size : Vector3.zero;
                        for (var c = 0; c < 3; c++)
                        {
                            var p = points[indices[f * 3 + c]]; if (!at.TryGetValue(p, out var list)) at[p] = list = new List<(int, float)>();
                            list.Add((f, Vector3.Angle(points[indices[f * 3 + (c + 1) % 3]] - p, points[indices[f * 3 + (c + 2) % 3]] - p)));
                        }
                    }
                    var made = new Dictionary<(int, int, int, int), int>(); var map = new List<int>(); var smooth = new List<Vector3>(); var corners = new int[faces * 3];
                    for (var f = 0; f < faces; f++)
                        for (var c = 0; c < 3; c++)
                        {
                            var old = indices[f * 3 + c]; var sum = Vector3.zero;
                            foreach (var (other, angle) in at[points[old]]) if (other == f || Vector3.Dot(normals[f], normals[other]) >= limit) sum += normals[other] * angle;
                            var length = sum.magnitude; var normal = length > 1e-20f ? sum / length : Vector3.up;
                            var key = (old, (int)Math.Round(normal.x * 2000f), (int)Math.Round(normal.y * 2000f), (int)Math.Round(normal.z * 2000f));
                            if (!made.TryGetValue(key, out var index)) { index = map.Count; made[key] = index; map.Add(old); smooth.Add(normal); }
                            corners[f * 3 + c] = index;
                        }
                    foreach (var name in attributes.Select(p => p.Key).ToList())
                    {
                        if (name == "NORMAL" || name == "TANGENT") { attributes.Remove(name); continue; }
                        var copy = Reorder(Int(attributes[name]), map); if (copy < 0) { problem = "Um dos dados dos vértices não pôde ser reorganizado."; return false; }
                        attributes[name] = copy;
                    }
                    if (primitive["targets"] is JsonArray targets)
                        foreach (var target in targets.OfType<JsonObject>())
                            foreach (var name in target.Select(p => p.Key).ToList())
                            {
                                if (name != "POSITION") { target.Remove(name); continue; }
                                var copy = Reorder(Int(target[name]), map); if (copy < 0) { problem = "Uma das formas do modelo não pôde ser reorganizada."; return false; }
                                target[name] = copy;
                            }
                    var bytes = new byte[smooth.Count * 12];
                    for (var i = 0; i < smooth.Count; i++) { Put(bytes, i * 12, smooth[i].x); Put(bytes, i * 12 + 4, smooth[i].y); Put(bytes, i * 12 + 8, smooth[i].z); }
                    attributes["NORMAL"] = Accessor(Append(bytes, 12), 5126, smooth.Count, "VEC3");
                    var wide = map.Count > 65535; var list2 = new byte[corners.Length * (wide ? 4 : 2)];
                    for (var i = 0; i < corners.Length; i++) { if (wide) Buffer.BlockCopy(BitConverter.GetBytes(corners[i]), 0, list2, i * 4, 4); else Buffer.BlockCopy(BitConverter.GetBytes((ushort)corners[i]), 0, list2, i * 2, 2); }
                    primitive["indices"] = Accessor(Append(list2), wide ? 5125 : 5123, corners.Length, "SCALAR"); done++;
                }
            if (done == 0) { problem = "O modelo não tem triângulos cujas normais possam ser calculadas."; return false; }
            return true;
        }

        private static void Put(byte[] into, int at, float value) => Buffer.BlockCopy(BitConverter.GetBytes(value), 0, into, at, 4);
        private int Accessor(int view, int type, int count, string kind) { var accessors = Array("accessors"); accessors.Add(new JsonObject { ["bufferView"] = view, ["componentType"] = type, ["count"] = count, ["type"] = kind }); return accessors.Count - 1; }

        // the elements of an accessor in the order of the map (old index of each new vertex), as a new accessor
        private int Reorder(int index, List<int> map)
        {
            if (Json["accessors"] is not JsonArray accessors || index < 0 || index >= accessors.Count || accessors[index] is not JsonObject accessor || accessor["sparse"] != null) return -1;
            var component = Int(accessor["componentType"]); var size = component is 5120 or 5121 ? 1 : component is 5122 or 5123 ? 2 : component is 5125 or 5126 ? 4 : 0;
            var kind = accessor["type"]?.GetValue<string>() ?? ""; var width = kind switch { "SCALAR" => 1, "VEC2" => 2, "VEC3" => 3, "VEC4" => 4, _ => 0 }; if (size == 0 || width == 0) return -1;
            var view = Int(accessor["bufferView"]); if (view < 0 || View(view) is not { } data) return -1;
            var element = size * width; var step = Int((Json["bufferViews"] as JsonArray)![view]!["byteStride"], element); var start = Int(accessor["byteOffset"], 0); var stride = (element + 3) & ~3;
            var bytes = new byte[map.Count * stride];
            for (var i = 0; i < map.Count; i++) { var from = start + (long)map[i] * step; if (from < 0 || from + element > data.Length) return -1; Buffer.BlockCopy(data, (int)from, bytes, i * stride, element); }
            var copy = (JsonObject)JsonNode.Parse(accessor.ToJsonString())!; copy["bufferView"] = Append(bytes, stride); copy.Remove("byteOffset"); copy["count"] = map.Count; accessors.Add(copy); return accessors.Count - 1;
        }

        // ---- writing -------------------------------------------------------------------------------------------------------------------

        /// <summary>The file as it is now, without the accessors and views nothing uses anymore.</summary>
        public byte[] Write()
        {
            var json = (JsonObject)JsonNode.Parse(Json.ToJsonString())!; if (_pruned) Tidy(json);
            var accessors = json["accessors"] as JsonArray ?? new JsonArray(); var used = new SortedSet<int>(); var places = new List<(JsonObject Node, string Name)>(); var items = new List<(JsonArray List, int At)>();
            void Member(JsonNode? node, string name) { if (node is JsonObject o && Int(o[name]) >= 0) places.Add((o, name)); }
            foreach (var mesh in (json["meshes"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
                foreach (var primitive in (mesh["primitives"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
                {
                    Member(primitive, "indices");
                    if (primitive["attributes"] is JsonObject attributes) foreach (var pair in attributes) Member(attributes, pair.Key);
                    if (primitive["targets"] is JsonArray targets) foreach (var target in targets.OfType<JsonObject>()) foreach (var pair in target) Member(target, pair.Key);
                }
            // an extension may point to accessors and views in ways of its own: such a file keeps them all, in the same order
            var extended = (json["meshes"] as JsonArray ?? new JsonArray()).OfType<JsonObject>().SelectMany(m => (m["primitives"] as JsonArray ?? new JsonArray()).OfType<JsonObject>()).Any(p => p["extensions"] != null) || (json["nodes"] as JsonArray ?? new JsonArray()).OfType<JsonObject>().Any(n => n["extensions"]?["EXT_mesh_gpu_instancing"] != null);
            foreach (var skin in (json["skins"] as JsonArray ?? new JsonArray()).OfType<JsonObject>()) Member(skin, "inverseBindMatrices");
            foreach (var animation in (json["animations"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
                foreach (var sampler in (animation["samplers"] as JsonArray ?? new JsonArray()).OfType<JsonObject>()) { Member(sampler, "input"); Member(sampler, "output"); }
            if (!extended)
            {
                foreach (var (node, name) in places) { var i = Int(node[name]); if (i < accessors.Count) used.Add(i); }
                var renumbered = used.Select((old, now) => (old, now)).ToDictionary(x => x.old, x => x.now);
                foreach (var (node, name) in places) if (renumbered.TryGetValue(Int(node[name]), out var now)) node[name] = now;
                var kept = new JsonArray(); foreach (var i in used) kept.Add(JsonNode.Parse(accessors[i]!.ToJsonString())); if (kept.Count > 0) json["accessors"] = kept; else json.Remove("accessors"); accessors = kept;
            }
            // the views still used, packed one after the other
            var references = new List<JsonObject>();
            foreach (var accessor in accessors.OfType<JsonObject>()) { if (accessor["bufferView"] != null) references.Add(accessor); if (accessor["sparse"] is JsonObject sparse) { if (sparse["indices"] is JsonObject a) references.Add(a); if (sparse["values"] is JsonObject b) references.Add(b); } }
            foreach (var image in (json["images"] as JsonArray ?? new JsonArray()).OfType<JsonObject>()) if (image["bufferView"] != null) references.Add(image);
            var views = json["bufferViews"] as JsonArray ?? new JsonArray(); var binary = new MemoryStream(); var packed = new JsonArray(); var moved = new Dictionary<int, int>();
            if (extended) foreach (var i in Enumerable.Range(0, views.Count)) Pack(i);
            foreach (var reference in references) reference["bufferView"] = Pack(Int(reference["bufferView"]));
            int Pack(int old)
            {
                if (moved.TryGetValue(old, out var now)) return now; if (old < 0 || old >= views.Count || View(old) is not { } data) return old;
                while (binary.Length % 4 != 0) binary.WriteByte(0);
                var view = (JsonObject)JsonNode.Parse(views[old]!.ToJsonString())!; view["byteOffset"] = (int)binary.Length; binary.Write(data, 0, data.Length); packed.Add(view); return moved[old] = packed.Count - 1;
            }
            if (packed.Count > 0) { json["bufferViews"] = packed; json["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = (int)binary.Length }); } else { json.Remove("bufferViews"); json.Remove("buffers"); }
            var text = Encoding.UTF8.GetBytes(json.ToJsonString()); var textLength = (text.Length + 3) & ~3; var data2 = binary.ToArray(); var dataLength = (data2.Length + 3) & ~3;
            var output = new MemoryStream(); var writer = new BinaryWriter(output);
            writer.Write(0x46546C67u); writer.Write(2u); writer.Write((uint)(12 + 8 + textLength + (dataLength > 0 ? 8 + dataLength : 0)));
            writer.Write((uint)textLength); writer.Write(0x4E4F534Au); writer.Write(text); for (var i = text.Length; i < textLength; i++) writer.Write((byte)' ');
            if (dataLength > 0) { writer.Write((uint)dataLength); writer.Write(0x004E4942u); writer.Write(data2); for (var i = data2.Length; i < dataLength; i++) writer.Write((byte)0); }
            writer.Flush(); return output.ToArray();
        }
    }
}
