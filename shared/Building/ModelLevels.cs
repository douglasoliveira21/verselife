using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using LifeVerse.Shared.Avatar;

namespace LifeVerse.Shared.Building;

/// <summary>What a level of detail has to agree on with the others, read from the JSON of a glTF 2.0 file.</summary>
public sealed class ModelOutline
{
    public int Triangles { get; set; }
    public int Vertices { get; set; }
    /// <summary>The places of the scene that show a mesh.</summary>
    public int Instances { get; set; }
    /// <summary>The triangle pieces shown, one for each material surface of each place.</summary>
    public int Surfaces { get; set; }
    public List<string> Materials { get; } = new List<string>();
    public bool Rigged { get; set; }
}

/// <summary>
/// The levels of detail of an imported model: the high one is the model itself, the others are lighter files kept beside it. The game and the platform judge a level by the
/// same rules, so what the upload window calls fine is what the platform accepts.
/// </summary>
public static class ModelLevels
{
    /// <summary>The lighter levels, from the nearest to the farthest: the word of the address, the role in the database and the field of the upload form.</summary>
    public static readonly string[] Names = { "medium", "low", "lowest" };
    public static string Role(int index) => "lod_" + Names[index];
    public static string Field(int index) => index == 0 ? "lodMedium" : index == 1 ? "lodLow" : "lodLowest";

    /// <summary>The position of a level by its word ("medium") or its role ("lod_medium"), or -1.</summary>
    public static int IndexOf(string? name)
    {
        for (var i = 0; i < Names.Length; i++) if (name == Names[i] || name == Role(i)) return i;
        return -1;
    }

    private static int Int(JsonElement e, string name, int fallback = -1) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : fallback;

    /// <summary>The outline of a GLB (or a glTF with everything inside it), or null when it cannot be read.</summary>
    public static ModelOutline? Outline(byte[] bytes, bool binary = true)
    {
        try
        {
            using var gltf = GltfReader.Read(bytes, binary, out _, out _);
            if (gltf == null) return null;
            var outline = new ModelOutline(); var nodes = gltf.Count("nodes");
            var start = new List<int>();
            if (gltf.At("scenes", Math.Max(0, Int(gltf.Root, "scene", 0))) is { } scene && scene.TryGetProperty("nodes", out var roots) && roots.ValueKind == JsonValueKind.Array)
                start.AddRange(roots.EnumerateArray().Select(x => x.GetInt32()));
            else
            {
                var children = new HashSet<int>();
                foreach (var node in gltf.Items("nodes")) if (node.TryGetProperty("children", out var list) && list.ValueKind == JsonValueKind.Array) foreach (var child in list.EnumerateArray()) children.Add(child.GetInt32());
                start.AddRange(Enumerable.Range(0, nodes).Where(i => !children.Contains(i)));
            }
            var pending = new Stack<int>(start); var seen = new HashSet<int>(); long triangles = 0, vertices = 0;
            while (pending.Count > 0)
            {
                var index = pending.Pop();
                if (!seen.Add(index) || gltf.At("nodes", index) is not { } node) continue;
                if (node.TryGetProperty("children", out var below) && below.ValueKind == JsonValueKind.Array) foreach (var child in below.EnumerateArray()) pending.Push(child.GetInt32());
                if (gltf.At("meshes", Int(node, "mesh")) is not { } mesh || !mesh.TryGetProperty("primitives", out var primitives) || primitives.ValueKind != JsonValueKind.Array) continue;
                outline.Instances++;
                foreach (var primitive in primitives.EnumerateArray())
                {
                    var mode = Int(primitive, "mode", 4);
                    if (mode < 4 || !primitive.TryGetProperty("attributes", out var attributes) || gltf.Accessor(Int(attributes, "POSITION")) is not { } positions) continue;
                    long corners = gltf.Accessor(Int(primitive, "indices")) is { } indices ? indices.Count : positions.Count;
                    var count = mode == 4 ? corners / 3 : Math.Max(0, corners - 2);
                    if (count <= 0) continue;
                    triangles += count; vertices += positions.Count; outline.Surfaces++;
                    var material = Int(primitive, "material"); var name = "";
                    if (gltf.At("materials", material) is { } found) name = found.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String && n.GetString() is { Length: > 0 } given ? given : "material " + (material + 1);
                    if (!outline.Materials.Contains(name)) outline.Materials.Add(name);
                    if (Int(node, "skin") >= 0 && gltf.At("skins", Int(node, "skin")) != null && attributes.TryGetProperty("WEIGHTS_0", out _)) outline.Rigged = true;
                }
            }
            outline.Triangles = (int)Math.Min(triangles, int.MaxValue); outline.Vertices = (int)Math.Min(vertices, int.MaxValue);
            return outline;
        }
        catch (Exception exception) when (exception is JsonException || exception is InvalidOperationException || exception is FormatException || exception is ArgumentException || exception is KeyNotFoundException || exception is OverflowException || exception is IndexOutOfRangeException)
        {
            return null;
        }
    }

    /// <summary>Why a level does not fit, in words for the person, or null when it does.</summary>
    /// <param name="above">The nearest level above it that has a file (the high one when there is none between).</param>
    public static string? Problem(ModelOutline level, ModelOutline high, ModelOutline above)
    {
        if (level.Triangles == 0) return "Não há triângulos.";
        if (level.Materials.Any(m => !high.Materials.Contains(m))) return "Usa um material que o nível alto não tem.";
        if (level.Instances != high.Instances) return "A quantidade de peças difere do nível alto (" + level.Instances + " e " + high.Instances + ").";
        if (level.Surfaces != high.Surfaces) return "A quantidade de superfícies difere do nível alto (" + level.Surfaces + " e " + high.Surfaces + ").";
        if (level.Rigged != high.Rigged) return high.Rigged ? "Falta o esqueleto do nível alto." : "Tem um esqueleto que o nível alto não tem.";
        if (level.Triangles > above.Triangles) return "Tem mais triângulos que o nível acima.";
        return null;
    }
}
