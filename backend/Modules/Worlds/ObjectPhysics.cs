using System.Text.Json;
using System.Text.Json.Nodes;
using LifeVerse.Shared.Building;

namespace LifeVerse.Api.Modules.Worlds;

/// <summary>
/// The limits of an object's physics settings (<c>PhysicsJson</c>). The client writes them with <c>LifeVerse.Shared.Building.PhysicsRules</c>; the API does not
/// reference that project, so the rules live here too and a test keeps both in step.
/// </summary>
public static class ObjectPhysics
{
    public const float MinMass = .01f, MaxMass = 10_000f;
    public static readonly HashSet<string> KnownMaterials = ["stone", "metal", "glass", "wood", "flesh", "plastic", "rubber"];

    /// <summary>Null when the settings are acceptable, otherwise why not.</summary>
    public static string? Validate(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        JsonNode? node;
        try { node = JsonNode.Parse(json); } catch (JsonException) { return "Physics settings must be valid JSON."; }
        if (node is not JsonObject o) return "Physics settings must be an object.";
        foreach (var key in new[] { "collision", "trigger", "temporary" }) if (o[key] is { } flag && !(flag is JsonValue v && v.TryGetValue<bool>(out _))) return $"Physics '{key}' must be true or false.";
        string? mode = null;
        if (o["mode"] is { } m) { if (m is not JsonValue mv || !mv.TryGetValue<string>(out mode) || mode is not ("static" or "physical" or "kinematic")) return "Physics 'mode' must be static, physical or kinematic."; }
        var shape = "box"; if (o["shape"] is { } s) { if (s is not JsonValue sv || !sv.TryGetValue<string>(out shape) || shape is not ("none" or "box" or "convex" or "triangle" or "sphere" or "cylinder")) return "Physics 'shape' must be none, box, convex, triangle, sphere or cylinder."; }
        if (o["material"] is { } material && !(material is JsonValue mv2 && mv2.TryGetValue<string>(out var materialName) && KnownMaterials.Contains(materialName))) return "Physics 'material' is not a known material.";
        if (Number(o, "mass", MinMass, MaxMass) is { } massError) return massError;
        if (Number(o, "friction", 0f, 1f) is { } frictionError) return frictionError;
        if (Number(o, "bounce", 0f, 1f) is { } bounceError) return bounceError;
        if (Number(o, "drag", 0f, 100f) is { } dragError) return dragError;
        if (Number(o, "angularDrag", 0f, 100f) is { } angularError) return angularError;
        foreach (var key in new[] { "gravity", "pushable" }) if (o[key] is { } flag2 && !(flag2 is JsonValue v2 && v2.TryGetValue<bool>(out _))) return $"Physics '{key}' must be true or false.";
        if (o["com"] is { } com && !IsCenter(com)) return "Physics 'com' must be three numbers within 1.5 of the centre.";
        if (mode is "physical" or "kinematic" && (Flag(o, "collision", true) == false || Flag(o, "trigger", false))) return "A physical object needs solid collision (not a ghost, not a trigger).";
        if (mode is "physical" or "kinematic" && shape == "triangle") return "Triangle mesh collision is static only; use box or convex for a physical object.";
        if (o["geometry"] is { } geometry && CollisionGeometry.ValidateNode(geometry) is { } geometryError) return geometryError;
        return null;
    }

    public static bool IsTemporary(string? json)
    {
        try { return !string.IsNullOrWhiteSpace(json) && JsonNode.Parse(json) is JsonObject o && o["temporary"] is JsonValue t && t.TryGetValue<bool>(out var on) && on; }
        catch (JsonException) { return false; }
    }

    public static bool IsPhysical(string? json)
    {
        try { return !string.IsNullOrWhiteSpace(json) && JsonNode.Parse(json) is JsonObject o && o["mode"] is JsonValue m && m.TryGetValue<string>(out var s) && s == "physical"; }
        catch (JsonException) { return false; }
    }

    private static bool IsCenter(JsonNode node)
    {
        if (node is not JsonArray a || a.Count != 3) return false;
        foreach (var item in a) if (item is not JsonValue n || !n.TryGetValue<double>(out var d) || !double.IsFinite(d) || Math.Abs(d) > 1.5) return false;
        return true;
    }

    private static bool Flag(JsonObject o, string key, bool fallback) => o[key] is JsonValue v && v.TryGetValue<bool>(out var b) ? b : fallback;

    private static string? Number(JsonObject o, string key, float min, float max)
    {
        if (o[key] is not { } node) return null;
        if (node is not JsonValue value || !value.TryGetValue<double>(out var number) || !double.IsFinite(number) || number < min || number > max) return $"Physics '{key}' must be between {min} and {max}.";
        return null;
    }
}
