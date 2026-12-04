#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LifeVerse.Unity.Models;

public sealed class ObjException(string message) : Exception(message);

/// <summary>
/// Turns a Wavefront OBJ model (with its .mtl materials) into one self-contained GLB, which is what the game stores and the server checks, as <see cref="ColladaConverter"/> does for COLLADA.
/// What goes over: every object and group ("o", "g") as a node of its own, one primitive per material ("usemtl"), polygons of any size (cut into triangles), negative indices,
/// texture coordinates and normals (flat ones where the file has none), and of the materials the colour, transparency, glow, shine (as roughness), the PBR extension
/// (Pr, Pm) and the pictures of colour, relief and glow. OBJ has no skeletons and no animation. Lines the game has no use for (curves, smoothing groups, line elements) are skipped with a note.
/// It does not read any file by itself: the .mtl and the pictures come from <c>readFile</c> and <c>readImage</c>, which the caller restricts to the folder the person chose.
/// </summary>
public static class ObjConverter
{
    public const int MaxBytes = 100 * 1024 * 1024;
    public const int MaxCorners = 4_000_000;

    public static bool TryConvert(byte[] source, Func<string, byte[]?> readFile, Func<string, byte[]?> readImage, out byte[] glb, out string? error, out IReadOnlyList<string> warnings)
    {
        glb = []; error = null; var notes = new List<string>(); warnings = notes;
        try { glb = new ObjDocument(readFile, readImage, notes).Run(source); return true; }
        catch (ObjException problem) { error = problem.Message; return false; }
        catch (Exception exception) when (exception is FormatException or OverflowException or IndexOutOfRangeException or ArgumentException or InvalidOperationException or KeyNotFoundException or IOException)
        { error = "O arquivo OBJ está incompleto ou fora do padrão: " + exception.Message; return false; }
    }
}

internal sealed class ObjDocument
{
    private sealed class Material
    {
        public string Name = ""; public double[] Colour = [1, 1, 1]; public double Opacity = 1; public double[]? Glow; public double? Shine, Roughness, Metallic;
        public string? Picture, Relief, GlowPicture; public double ReliefStrength = 1;
    }
    private sealed class Group { public string Name = "Object"; public readonly List<(string? Material, List<(int V, int T, int N)> Corners)> Parts = []; }

    private readonly Func<string, byte[]?> _readFile, _readImage; private readonly List<string> _notes;
    private readonly List<double> _v = [], _vt = [], _vn = [];
    private readonly Dictionary<string, Material> _materials = new(StringComparer.Ordinal);
    private readonly List<Group> _groups = [];
    private readonly HashSet<string> _skipped = [];
    private readonly List<byte> _binary = [];
    private readonly JsonArray _views = new(), _accessors = new(), _gltfMaterials = new(), _images = new(), _textures = new(), _meshes = new(), _nodes = new();
    private readonly Dictionary<string, int> _materialIndex = new(StringComparer.Ordinal), _textureIndex = new(StringComparer.Ordinal);
    private int _corners;

    public ObjDocument(Func<string, byte[]?> readFile, Func<string, byte[]?> readImage, List<string> notes) { _readFile = readFile; _readImage = readImage; _notes = notes; }

    private static double Num(string text) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) ? value : throw new ObjException("O OBJ tem um número que não é número: " + Short(text));
    private static string Short(string text) => text.Length > 40 ? text[..40] + "…" : text;
    private static string[] Split(string line) => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
    private static string Rest(string line, string keyword) => line.Length > keyword.Length ? line[keyword.Length..].Trim() : "";

    private static IEnumerable<string> Lines(byte[] bytes)
    {
        var text = Encoding.UTF8.GetString(bytes); if (text.Length > 0 && text[0] == '﻿') text = text[1..];
        if (text.IndexOf('\0') >= 0) throw new ObjException("O arquivo não é um OBJ válido (é um arquivo binário).");
        var pending = "";
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r'); var hash = line.IndexOf('#'); if (hash >= 0) line = line[..hash];
            if (line.EndsWith("\\")) { pending += line[..^1] + " "; continue; }   // a line that goes on in the next one
            line = (pending + line).Trim(); pending = ""; if (line.Length > 0) yield return line;
        }
    }

    public byte[] Run(byte[] source)
    {
        var group = new Group(); _groups.Add(group); string? material = null; List<(int, int, int)>? part = null;
        List<(int V, int T, int N)> Part() { if (part is null) { part = []; group.Parts.Add((material, part)); } return part; }
        foreach (var line in Lines(source))
        {
            var words = Split(line); var keyword = words[0];
            switch (keyword)
            {
                case "v": if (words.Length < 4) throw new ObjException("Um vértice (v) do OBJ tem menos de três números."); _v.Add(Num(words[1])); _v.Add(Num(words[2])); _v.Add(Num(words[3])); break;
                case "vt": _vt.Add(words.Length > 1 ? Num(words[1]) : 0); _vt.Add(words.Length > 2 ? Num(words[2]) : 0); break;
                case "vn": if (words.Length < 4) throw new ObjException("Uma normal (vn) do OBJ tem menos de três números."); _vn.Add(Num(words[1])); _vn.Add(Num(words[2])); _vn.Add(Num(words[3])); break;
                case "f":
                {
                    if (words.Length < 4) { _skipped.Add("faces com menos de três cantos"); break; }
                    var corners = new List<(int, int, int)>(); for (var i = 1; i < words.Length; i++) corners.Add(Corner(words[i]));
                    var into = Part(); for (var i = 1; i + 1 < corners.Count; i++) { into.Add(corners[0]); into.Add(corners[i]); into.Add(corners[i + 1]); }   // a fan: polygons of any size
                    _corners += (corners.Count - 2) * 3; if (_corners > ObjConverter.MaxCorners) throw new ObjException("O OBJ tem triângulos demais (mais de " + ObjConverter.MaxCorners / 3 + ").");
                    break;
                }
                case "o": case "g":
                {
                    var name = Rest(line, keyword); if (group.Parts.Count == 0) { if (name.Length > 0) group.Name = name; } else { group = new Group { Name = name.Length > 0 ? name : "Object " + (_groups.Count + 1) }; _groups.Add(group); }
                    part = null; break;
                }
                case "usemtl": material = Rest(line, keyword); part = null; break;
                case "mtllib": ReadMaterials(Rest(line, keyword)); break;
                case "s": break;   // smoothing groups: the normals of the file (or flat ones) are used
                case "l": _skipped.Add("linhas (l)"); break;
                case "p": _skipped.Add("pontos (p)"); break;
                case "curv": case "curv2": case "surf": case "cstype": case "deg": case "parm": case "trim": case "hole": case "end": case "bmat": case "step": case "vp": _skipped.Add("curvas e superfícies"); break;
                default: _skipped.Add("'" + Short(keyword) + "'"); break;
            }
        }
        if (_groups.All(g => g.Parts.All(p => p.Corners.Count == 0))) throw new ObjException("O OBJ não tem nenhuma face para importar.");
        foreach (var skipped in _skipped) _notes.Add("Ignorado no OBJ (o jogo não usa): " + skipped + ".");
        return Write();
    }

    private (int V, int T, int N) Corner(string word)
    {
        var bits = word.Split('/'); if (bits.Length > 3 || bits[0].Length == 0) throw new ObjException("Um canto de face do OBJ está escrito fora do padrão: " + Short(word));
        int Index(string text, int count, string what)
        {
            if (text.Length == 0) return -1;
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) || i == 0) throw new ObjException("Um canto de face do OBJ tem um número inválido: " + Short(word));
            var at = i > 0 ? i - 1 : count + i;   // negative: counted back from the last one read
            if (at < 0 || at >= count) throw new ObjException("Uma face do OBJ aponta para " + what + " que não existe (" + i + ").");
            return at;
        }
        return (Index(bits[0], _v.Count / 3, "um vértice"), bits.Length > 1 ? Index(bits[1], _vt.Count / 2, "uma coordenada de textura") : -1, bits.Length > 2 ? Index(bits[2], _vn.Count / 3, "uma normal") : -1);
    }

    // ---- materials (.mtl) ----

    private void ReadMaterials(string names)
    {
        if (names.Length == 0) return;
        // usually one file; a name with spaces is tried whole first
        var candidates = new List<string> { names }; if (names.Contains(' ')) candidates.AddRange(Split(names));
        var any = false;
        foreach (var name in candidates)
        {
            byte[]? bytes; try { bytes = _readFile(name); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { bytes = null; }
            if (bytes is null) continue; any = true; ParseMaterials(bytes); if (name == names) break;
        }
        if (!any) _notes.Add("Arquivo de materiais não encontrado ao lado do .obj: " + Path.GetFileName(names.Replace('\\', '/')) + " (o modelo fica sem cores).");
    }

    private void ParseMaterials(byte[] bytes)
    {
        Material? current = null;
        foreach (var line in Lines(bytes))
        {
            var words = Split(line); var keyword = words[0];
            if (keyword == "newmtl") { current = new Material { Name = Rest(line, keyword) }; _materials[current.Name] = current; continue; }
            if (current is null) continue;
            double[] Colour() => words.Length >= 4 ? [Clamp(Num(words[1])), Clamp(Num(words[2])), Clamp(Num(words[3]))] : words.Length == 2 ? [Clamp(Num(words[1])), Clamp(Num(words[1])), Clamp(Num(words[1]))] : [1, 1, 1];
            switch (keyword.ToLowerInvariant())
            {
                case "kd": current.Colour = Colour(); break;
                case "ke": var glow = Colour(); if (glow.Any(c => c > 0)) current.Glow = glow; break;
                case "d": if (words.Length > 1 && words[1] != "-halo") current.Opacity = Clamp(Num(words[1])); break;
                case "tr": if (words.Length > 1) current.Opacity = 1 - Clamp(Num(words[1])); break;
                case "ns": if (words.Length > 1) current.Shine = Math.Max(0, Num(words[1])); break;
                case "pr": if (words.Length > 1) current.Roughness = Clamp(Num(words[1])); break;
                case "pm": if (words.Length > 1) current.Metallic = Clamp(Num(words[1])); break;
                case "map_kd": current.Picture = MapFile(words, out _); break;
                case "map_bump": case "bump": case "norm": current.Relief = MapFile(words, out var strength); current.ReliefStrength = strength; break;
                case "map_ke": current.GlowPicture = MapFile(words, out _); break;
            }
        }
    }

    private static double Clamp(double v) => Math.Clamp(v, 0, 1);

    // "map_Kd -s 2 2 1 -bm 0.5 pictures/wood grain.png": the options come first, the rest is the file name (which may have spaces)
    private static string? MapFile(string[] words, out double strength)
    {
        strength = 1; var i = 1;
        while (i < words.Length && words[i].StartsWith("-") && words[i].Length > 1 && !char.IsDigit(words[i][1]))
        {
            var option = words[i].ToLowerInvariant(); i++;
            var max = option switch { "-o" or "-s" or "-t" => 3, "-mm" => 2, _ => 1 };
            for (var k = 0; k < max && i < words.Length && (double.TryParse(words[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var n) || words[i] is "on" or "off" or "r" or "g" or "b" or "m" or "l" or "z"); k++, i++)
                if (option == "-bm" && k == 0 && double.TryParse(words[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var bm) && double.IsFinite(bm)) strength = Math.Clamp(bm, 0, 2);
        }
        return i < words.Length ? string.Join(" ", words.Skip(i)) : null;
    }

    private static string? MimeOf(byte[] b) =>
        b.Length >= 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47 ? "image/png"
        : b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF ? "image/jpeg"
        : b.Length >= 12 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P' ? "image/webp" : null;

    private int? Texture(string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (_textureIndex.TryGetValue(path, out var known)) return known < 0 ? null : known;
        byte[]? bytes; try { bytes = _readImage(path); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { bytes = null; }
        var mime = bytes is null ? null : MimeOf(bytes);
        if (bytes is null || mime is null)
        {
            _notes.Add(bytes is null ? "Textura não encontrada ao lado do .obj: " + Path.GetFileName(path.Replace('\\', '/')) : "Textura em formato que o jogo não aceita (use PNG, JPG ou WebP): " + Path.GetFileName(path.Replace('\\', '/')));
            _textureIndex[path] = -1; return null;
        }
        _images.Add(new JsonObject { ["bufferView"] = View(bytes, null), ["mimeType"] = mime });
        _textures.Add(new JsonObject { ["source"] = _images.Count - 1 });
        return _textureIndex[path] = _textures.Count - 1;
    }

    private int? MaterialOf(string? name)
    {
        if (name is null) return null;
        if (_materialIndex.TryGetValue(name, out var known)) return known;
        var m = _materials.TryGetValue(name, out var found) ? found : null;
        if (m is null) { _notes.Add("Material sem definição no .mtl: " + Short(name) + " (fica branco)."); m = new Material { Name = name }; }
        var roughness = m.Roughness ?? (m.Shine is { } ns ? Math.Clamp(1 - Math.Sqrt(Math.Min(ns, 1000) / 1000), 0, 1) : .7);
        var pbr = new JsonObject { ["baseColorFactor"] = new JsonArray(m.Colour[0], m.Colour[1], m.Colour[2], m.Opacity), ["metallicFactor"] = m.Metallic ?? 0, ["roughnessFactor"] = roughness };
        if (Texture(m.Picture) is { } picture) pbr["baseColorTexture"] = new JsonObject { ["index"] = picture };
        var json = new JsonObject { ["name"] = m.Name, ["pbrMetallicRoughness"] = pbr };
        if (m.Opacity < .999) json["alphaMode"] = "BLEND";
        if (Texture(m.Relief) is { } relief) json["normalTexture"] = new JsonObject { ["index"] = relief, ["scale"] = m.ReliefStrength };
        var glowPicture = Texture(m.GlowPicture);
        if (m.Glow is { } glow || glowPicture is not null) json["emissiveFactor"] = m.Glow is { } g ? new JsonArray(g[0], g[1], g[2]) : new JsonArray(1, 1, 1);
        if (glowPicture is { } gp) json["emissiveTexture"] = new JsonObject { ["index"] = gp };
        _gltfMaterials.Add(json); return _materialIndex[name] = _gltfMaterials.Count - 1;
    }

    // ---- the file ----

    private int View(byte[] data, int? target)
    {
        while (_binary.Count % 4 != 0) _binary.Add(0);
        var view = new JsonObject { ["buffer"] = 0, ["byteOffset"] = _binary.Count, ["byteLength"] = data.Length }; if (target is { } t) view["target"] = t;
        _binary.AddRange(data); if (_binary.Count > ObjConverter.MaxBytes) throw new ObjException("O modelo convertido ultrapassa o limite de 100 MB.");
        _views.Add(view); return _views.Count - 1;
    }

    private int Accessor(byte[] data, int componentType, int count, string type, int? target, double[]? min = null, double[]? max = null)
    {
        var accessor = new JsonObject { ["bufferView"] = View(data, target), ["componentType"] = componentType, ["count"] = count, ["type"] = type };
        if (min is not null && max is not null) { accessor["min"] = new JsonArray(min.Select(x => (JsonNode?)x).ToArray()); accessor["max"] = new JsonArray(max.Select(x => (JsonNode?)x).ToArray()); }
        _accessors.Add(accessor); return _accessors.Count - 1;
    }

    private static byte[] Floats(List<float> values) { var bytes = new byte[values.Count * 4]; for (var i = 0; i < values.Count; i++) BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(i * 4), BitConverter.SingleToInt32Bits(values[i])); return bytes; }
    private static byte[] Ints(List<int> values) { var bytes = new byte[values.Count * 4]; for (var i = 0; i < values.Count; i++) BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i * 4), (uint)values[i]); return bytes; }

    private JsonObject Primitive(List<(int V, int T, int N)> corners, string? material)
    {
        // one glTF vertex per distinct (position, picture point, normal); corners without a normal get the flat normal of their triangle
        var positions = new List<float>(); var uvs = new List<float>(); var normals = new List<float>(); var indices = new List<int>();
        var made = new Dictionary<(int, int, int, int, int, int), int>(); var hasUv = corners.Any(c => c.T >= 0);
        double[] min = [double.MaxValue, double.MaxValue, double.MaxValue], max = [double.MinValue, double.MinValue, double.MinValue];
        for (var t = 0; t + 2 < corners.Count; t += 3)
        {
            (double X, double Y, double Z) P(int i) => (_v[i * 3], _v[i * 3 + 1], _v[i * 3 + 2]);
            var a = P(corners[t].V); var b = P(corners[t + 1].V); var c = P(corners[t + 2].V);
            var nx = (b.Y - a.Y) * (c.Z - a.Z) - (b.Z - a.Z) * (c.Y - a.Y); var ny = (b.Z - a.Z) * (c.X - a.X) - (b.X - a.X) * (c.Z - a.Z); var nz = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
            var length = Math.Sqrt(nx * nx + ny * ny + nz * nz); if (length > 1e-20) { nx /= length; ny /= length; nz /= length; } else { nx = 0; ny = 1; nz = 0; }
            for (var k = 0; k < 3; k++)
            {
                // a flat normal belongs to the side it faces: the triangles of one flat polygon share their corners, the sides of a box do not
                var (v, tx, n) = corners[t + k]; var key = n < 0 ? (v, tx, n, (int)Math.Round(nx * 1000), (int)Math.Round(ny * 1000), (int)Math.Round(nz * 1000)) : (v, tx, n, 0, 0, 0);
                if (!made.TryGetValue(key, out var index))
                {
                    index = positions.Count / 3; made[key] = index;
                    for (var c3 = 0; c3 < 3; c3++) { var value = _v[v * 3 + c3]; positions.Add((float)value); min[c3] = Math.Min(min[c3], value); max[c3] = Math.Max(max[c3], value); }
                    if (n >= 0) { var x = _vn[n * 3]; var y = _vn[n * 3 + 1]; var z = _vn[n * 3 + 2]; var l = Math.Sqrt(x * x + y * y + z * z); if (l < 1e-20) { x = nx; y = ny; z = nz; l = 1; } normals.Add((float)(x / l)); normals.Add((float)(y / l)); normals.Add((float)(z / l)); }
                    else { normals.Add((float)nx); normals.Add((float)ny); normals.Add((float)nz); }
                    if (hasUv) { uvs.Add(tx >= 0 ? (float)_vt[tx * 2] : 0f); uvs.Add(tx >= 0 ? 1f - (float)_vt[tx * 2 + 1] : 0f); }   // OBJ counts v from the bottom, glTF from the top
                }
                indices.Add(index);
            }
        }
        var count = positions.Count / 3;
        var attributes = new JsonObject { ["POSITION"] = Accessor(Floats(positions), 5126, count, "VEC3", 34962, min, max), ["NORMAL"] = Accessor(Floats(normals), 5126, count, "VEC3", 34962) };
        if (hasUv) attributes["TEXCOORD_0"] = Accessor(Floats(uvs), 5126, count, "VEC2", 34962);
        var primitive = new JsonObject { ["attributes"] = attributes, ["indices"] = Accessor(Ints(indices), 5125, indices.Count, "SCALAR", 34963) };
        if (MaterialOf(material) is { } m) primitive["material"] = m;
        return primitive;
    }

    private byte[] Write()
    {
        var sceneNodes = new JsonArray();
        foreach (var group in _groups)
        {
            var primitives = new JsonArray();
            foreach (var (material, corners) in group.Parts) if (corners.Count >= 3) primitives.Add(Primitive(corners, material));
            if (primitives.Count == 0) continue;
            _meshes.Add(new JsonObject { ["name"] = group.Name, ["primitives"] = primitives });
            _nodes.Add(new JsonObject { ["name"] = group.Name, ["mesh"] = _meshes.Count - 1 }); sceneNodes.Add(_nodes.Count - 1);
        }
        while (_binary.Count % 4 != 0) _binary.Add(0);
        var root = new JsonObject
        {
            ["asset"] = new JsonObject { ["version"] = "2.0", ["generator"] = "LifeVerse OBJ importer" }, ["scene"] = 0, ["scenes"] = new JsonArray(new JsonObject { ["nodes"] = sceneNodes }),
            ["nodes"] = _nodes, ["meshes"] = _meshes, ["accessors"] = _accessors, ["bufferViews"] = _views, ["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = _binary.Count })
        };
        if (_gltfMaterials.Count > 0) root["materials"] = _gltfMaterials;
        if (_textures.Count > 0) { root["textures"] = _textures; root["images"] = _images; }
        var json = Encoding.UTF8.GetBytes(root.ToJsonString(new JsonSerializerOptions { WriteIndented = false, TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver() }));
        var jsonLength = (json.Length + 3) & ~3; var total = 12L + 8 + jsonLength + 8L + _binary.Count;
        if (total > ObjConverter.MaxBytes) throw new ObjException("O modelo convertido ultrapassa o limite de 100 MB.");
        var glb = new byte[(int)total];
        "glTF"u8.CopyTo(glb); BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(4), 2); BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(8), (uint)total);
        BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(12), (uint)jsonLength); BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(16), 0x4E4F534A);
        json.CopyTo(glb, 20); Array.Fill(glb, (byte)' ', 20 + json.Length, jsonLength - json.Length);
        var start = 20 + jsonLength; BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(start), (uint)_binary.Count); BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(start + 4), 0x004E4942);
        _binary.CopyTo(glb, start + 8); return glb;
    }
}
