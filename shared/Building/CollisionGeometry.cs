using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LifeVerse.Shared.Building;

/// <summary>One solid of a collision shape, in the space of a model that is already normalised: centred on the origin and with its longest side one metre long (the object's scale then gives the real size). Game coordinates.</summary>
/// <param name="Type"><c>box</c> (<see cref="Center"/>, <see cref="Half"/>), <c>sphere</c> (<see cref="Center"/>, <see cref="Radius"/>), <c>capsule</c> (<see cref="Center"/>, <see cref="Radius"/>, <see cref="Height"/> in all, along the Y axis) or <c>hull</c> (<see cref="Points"/> of a convex solid).</param>
public sealed record CollisionPart(string Type, Vector3 Center, Vector3 Half, float Radius, float Height, Vector3[] Points)
{
    public static CollisionPart Box(Vector3 center, Vector3 half) => new("box", center, half, 0f, 0f, []);
    public static CollisionPart Sphere(Vector3 center, float radius) => new("sphere", center, Vector3.Zero, radius, 0f, []);
    public static CollisionPart Capsule(Vector3 center, float radius, float height) => new("capsule", center, Vector3.Zero, radius, height, []);
    public static CollisionPart Hull(Vector3[] points) => new("hull", Vector3.Zero, Vector3.Zero, 0f, 0f, points);
}

/// <summary>
/// The collision shape of an imported model, worked out when the model is sent (the island server does not load models): one or more solids that together stand for it. It travels with the asset
/// and is copied into the physics settings of every object made from it (<c>"geometry"</c> inside <c>PhysicsJson</c>). The API keeps the same limits (a test compares both).
/// </summary>
public sealed record CollisionGeometry(IReadOnlyList<CollisionPart> Parts, CollisionVoxels? Voxels = null)
{
    public const int Version = 1, MaxParts = 16, MaxHullPoints = 64, MaxBytes = 24 * 1024;
    /// <summary>The model is one metre on its longest side and centred, so nothing legitimate lies further than this from the origin.</summary>
    public const float MaxCoordinate = 1.5f;
    public const float MinSize = .0005f;

    public bool IsCompound => Parts.Count > 1;

    /// <summary>Null when the geometry is acceptable (an empty text is), otherwise why not.</summary>
    public static string? Validate(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        if (json.Length > MaxBytes + 2 * CollisionVoxels.MaxData + 1024) return "Collision geometry is too big.";
        JsonNode? node; try { node = JsonNode.Parse(json); } catch (JsonException) { return "Collision geometry must be valid JSON."; }
        return ValidateNode(node);
    }

    public static string? ValidateNode(JsonNode? node)
    {
        if (node is not JsonObject o) return "Collision geometry must be an object.";
        if (o["v"] is { } v && !(v is JsonValue vv && vv.TryGetValue<int>(out var version) && version == Version)) return "Collision geometry has an unknown version.";
        if (o["parts"] is not JsonArray parts || parts.Count is < 1 or > MaxParts) return $"Collision geometry needs between 1 and {MaxParts} parts.";
        if (o["voxels"] is { } cubes && !(cubes is JsonObject cube && cube["n"] is JsonValue size && size.TryGetValue<int>(out var n) && cube["d"] is JsonValue data && data.TryGetValue<string>(out var text) && CollisionVoxels.Decode(n, text) is { } decoded && (cube["t"] is null || cube["t"] is JsonValue tops && tops.TryGetValue<string>(out var topsText) && decoded.TopsFit(topsText)))) return "The collision voxels are not valid.";
        foreach (var item in parts)
        {
            if (item is not JsonObject part || part["t"] is not JsonValue t || !t.TryGetValue<string>(out var type)) return "Each collision part needs a type.";
            switch (type)
            {
                case "box": if (Vector(part["c"]) is null || Vector(part["h"]) is not { } half || half.X < MinSize || half.Y < MinSize || half.Z < MinSize) return "A box part needs a centre and positive half sizes."; break;
                case "sphere": if (Vector(part["c"]) is null || Scalar(part["r"]) is not { } r || r < MinSize) return "A sphere part needs a centre and a positive radius."; break;
                case "capsule": if (Vector(part["c"]) is null || Scalar(part["r"]) is not { } cr || cr < MinSize || Scalar(part["h"]) is not { } ch || ch < cr * 2f) return "A capsule part needs a centre, a radius and a height of at least two radii."; break;
                case "hull":
                    if (part["p"] is not JsonArray points || points.Count < 4 || points.Count > MaxHullPoints) return $"A hull part needs between 4 and {MaxHullPoints} points.";
                    foreach (var point in points) if (Vector(point) is null) return "A hull point needs three finite numbers.";
                    break;
                default: return "A collision part must be a box, sphere, capsule or hull.";
            }
        }
        return null;
    }

    private static float? Scalar(JsonNode? node) => node is JsonValue v && v.TryGetValue<double>(out var d) && double.IsFinite(d) && Math.Abs(d) <= MaxCoordinate * 2 ? (float)d : null;

    private static Vector3? Vector(JsonNode? node)
    {
        if (node is not JsonArray a || a.Count != 3) return null;
        var values = new float[3];
        for (var i = 0; i < 3; i++) { if (a[i] is not JsonValue v || !v.TryGetValue<double>(out var d) || !double.IsFinite(d) || Math.Abs(d) > MaxCoordinate) return null; values[i] = (float)d; }
        return new Vector3(values[0], values[1], values[2]);
    }

    /// <summary>The geometry in a text (a document of its own, as kept with an asset), or null when there is none or it is not acceptable.</summary>
    public static CollisionGeometry? Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || Validate(json) is not null) return null;
        return FromNode(JsonNode.Parse(json));
    }

    /// <summary>The geometry kept in the physics settings of an object (<c>"geometry"</c>), or null.</summary>
    public static CollisionGeometry? FromPhysics(string? physicsJson)
    {
        if (string.IsNullOrWhiteSpace(physicsJson)) return null;
        try { return JsonNode.Parse(physicsJson) is JsonObject o && o["geometry"] is { } g && ValidateNode(g) is null ? FromNode(g) : null; }
        catch (JsonException) { return null; }
    }

    private static CollisionGeometry FromNode(JsonNode? node)
    {
        var parts = new List<CollisionPart>();
        foreach (var item in node!["parts"]!.AsArray())
        {
            var part = item!.AsObject(); var c = Vector(part["c"]) ?? Vector3.Zero;
            switch (part["t"]!.GetValue<string>())
            {
                case "box": parts.Add(CollisionPart.Box(c, Vector(part["h"])!.Value)); break;
                case "sphere": parts.Add(CollisionPart.Sphere(c, Scalar(part["r"])!.Value)); break;
                case "capsule": parts.Add(CollisionPart.Capsule(c, Scalar(part["r"])!.Value, Scalar(part["h"])!.Value)); break;
                default: parts.Add(CollisionPart.Hull(part["p"]!.AsArray().Select(p => Vector(p)!.Value).ToArray())); break;
            }
        }
        CollisionVoxels? voxels = null;
        if (node["voxels"] is JsonObject cube && cube["n"] is JsonValue size && size.TryGetValue<int>(out var n) && cube["d"] is JsonValue data && data.TryGetValue<string>(out var text)) voxels = CollisionVoxels.Cached(n, text, cube["t"] is JsonValue tops && tops.TryGetValue<string>(out var topsText) ? topsText : null);
        return new CollisionGeometry(parts, voxels);
    }

    private static JsonArray Array3(Vector3 v) => [Math.Round(v.X, 4), Math.Round(v.Y, 4), Math.Round(v.Z, 4)];

    /// <summary>The geometry as a document (what is kept with an asset and sent to the API).</summary>
    public string ToJson() => ToNode().ToJsonString();

    public JsonObject ToNode()
    {
        var parts = new JsonArray();
        foreach (var p in Parts)
        {
            var o = new JsonObject { ["t"] = p.Type };
            switch (p.Type)
            {
                case "box": o["c"] = Array3(p.Center); o["h"] = Array3(p.Half); break;
                case "sphere": o["c"] = Array3(p.Center); o["r"] = Math.Round(p.Radius, 4); break;
                case "capsule": o["c"] = Array3(p.Center); o["r"] = Math.Round(p.Radius, 4); o["h"] = Math.Round(p.Height, 4); break;
                default: o["p"] = new JsonArray(p.Points.Select(x => (JsonNode)Array3(x)).ToArray()); break;
            }
            parts.Add(o);
        }
        var result = new JsonObject { ["v"] = Version, ["parts"] = parts };
        if (Voxels is { } voxels) { var cube = new JsonObject { ["n"] = voxels.Size, ["d"] = voxels.Encode() }; if (voxels.EncodeTops() is { } tops) cube["t"] = tops; result["voxels"] = cube; }
        return result;
    }

    /// <summary>The physics settings with this geometry written into them (the other keys are kept).</summary>
    public string WriteInto(string? physicsJson)
    {
        JsonObject o; try { o = JsonNode.Parse(string.IsNullOrWhiteSpace(physicsJson) ? "{}" : physicsJson) as JsonObject ?? []; } catch (JsonException) { o = []; }
        o["geometry"] = ToNode(); return o.ToJsonString();
    }
}
