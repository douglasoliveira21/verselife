using System.Text.Json;
using System.Text.Json.Nodes;

namespace LifeVerse.Shared.Building;

/// <summary>
/// How an object takes part in physics. <see cref="Physical"/> marks an object that is a body on the island server (<c>mode</c> "physical" is dynamic: it falls and is pushed; "kinematic"
/// is a body that only moves where the builder or a script puts it, yet pushes the dynamic ones; no mode is static). When <see cref="Kinematic"/> is set <see cref="Physical"/> is set too.
/// <see cref="Drag"/>, <see cref="AngularDrag"/> and <see cref="CenterOfMass"/> (in the normalised model space, scaled by the object) are null to keep the server's defaults;
/// the settings are stored, validated and carried through saved constructions. The island server simulates those bodies (gravity, collisions, rolling) and sends their poses to everyone.
/// </summary>
public sealed record PhysicsSettings(bool Collision = true, bool Trigger = false, bool Physical = false, float Mass = 1f, float Friction = .5f, float Bounce = 0f, string CollisionShape = "box", string Material = "", bool Temporary = false,
    bool Kinematic = false, bool Gravity = true, float? Drag = null, float? AngularDrag = null, System.Numerics.Vector3? CenterOfMass = null, bool Pushable = true);

/// <summary>Reading, checking and writing the <c>PhysicsJson</c> of an object. The API keeps the same limits (a test compares both).</summary>
public static class PhysicsRules
{
    public const float MinMass = .01f, MaxMass = 10_000f, MaxDrag = 100f, MaxCenter = 1.5f;
    /// <summary>The surface materials an object can be given, with the friction and bounce they stand for (stone grips and barely bounces; rubber grips and bounces).</summary>
    public static readonly IReadOnlyDictionary<string, (string Label, float Friction, float Bounce)> Materials = new Dictionary<string, (string, float, float)>
    {
        ["stone"] = ("Pedra", .6f, .1f), ["metal"] = ("Metal", .3f, .3f), ["glass"] = ("Vidro", .2f, .6f), ["wood"] = ("Madeira", .6f, .4f),
        ["flesh"] = ("Carne", .5f, .3f), ["plastic"] = ("Plástico", .4f, .5f), ["rubber"] = ("Borracha", .9f, .9f)
    };


    /// <summary>Null when the physics settings are acceptable, otherwise why not.</summary>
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
        if (o["material"] is { } material && !(material is JsonValue mv2 && mv2.TryGetValue<string>(out var materialName) && Materials.ContainsKey(materialName))) return "Physics 'material' is not a known material.";
        if (Number(o, "mass", MinMass, MaxMass) is { } massError) return massError;
        if (Number(o, "friction", 0f, 1f) is { } frictionError) return frictionError;
        if (Number(o, "bounce", 0f, 1f) is { } bounceError) return bounceError;
        if (Number(o, "drag", 0f, MaxDrag) is { } dragError) return dragError;
        if (Number(o, "angularDrag", 0f, MaxDrag) is { } angularError) return angularError;
        foreach (var key in new[] { "gravity", "pushable" }) if (o[key] is { } flag2 && !(flag2 is JsonValue v2 && v2.TryGetValue<bool>(out _))) return $"Physics '{key}' must be true or false.";
        if (o["com"] is { } com && !IsCenter(com)) return "Physics 'com' must be three numbers within " + MaxCenter + " of the centre.";
        if (mode is "physical" or "kinematic" && (Flag(o, "collision", true) == false || Flag(o, "trigger", false))) return "A physical object needs solid collision (not a ghost, not a trigger).";
        if (mode is "physical" or "kinematic" && shape == "triangle") return "Triangle mesh collision is static only; use box or convex for a physical object.";
        if (o["geometry"] is { } geometry && CollisionGeometry.ValidateNode(geometry) is { } geometryError) return geometryError;
        return null;
    }

    private static bool IsCenter(JsonNode node) => Center(node) is not null;

    private static System.Numerics.Vector3? Center(JsonNode? node)
    {
        if (node is not JsonArray a || a.Count != 3) return null;
        var v = new float[3];
        for (var i = 0; i < 3; i++) { if (a[i] is not JsonValue n || !n.TryGetValue<double>(out var d) || !double.IsFinite(d) || Math.Abs(d) > MaxCenter) return null; v[i] = (float)d; }
        return new System.Numerics.Vector3(v[0], v[1], v[2]);
    }

    private static bool Flag(JsonObject o, string key, bool fallback) => o[key] is JsonValue v && v.TryGetValue<bool>(out var b) ? b : fallback;

    private static string? Number(JsonObject o, string key, float min, float max)
    {
        if (o[key] is not { } node) return null;
        if (node is not JsonValue value || !value.TryGetValue<double>(out var number) || !double.IsFinite(number) || number < min || number > max) return $"Physics '{key}' must be between {min} and {max}.";
        return null;
    }

    public static PhysicsSettings Read(string? json)
    {
        try
        {
            if (JsonNode.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json) is not JsonObject o) return new PhysicsSettings();
            float F(string key, float fallback, float min, float max) => o[key] is JsonValue v && v.TryGetValue<double>(out var n) && double.IsFinite(n) ? Math.Clamp((float)n, min, max) : fallback;
            var shape = o["shape"] is JsonValue sh && sh.TryGetValue<string>(out var value) && value is "none" or "box" or "convex" or "triangle" or "sphere" or "cylinder" ? value : "box";
            var modeName = o["mode"] is JsonValue m && m.TryGetValue<string>(out var s) ? s : "";
            float? Opt(string key, float max) => o[key] is JsonValue v && v.TryGetValue<double>(out var n) && double.IsFinite(n) ? Math.Clamp((float)n, 0f, max) : null;
            return new PhysicsSettings(Flag(o, "collision", true), Flag(o, "trigger", false), modeName is "physical" or "kinematic", F("mass", 1f, MinMass, MaxMass), F("friction", .5f, 0f, 1f), F("bounce", 0f, 0f, 1f), shape, o["material"] is JsonValue mat && mat.TryGetValue<string>(out var materialName) && Materials.ContainsKey(materialName) ? materialName : "", Flag(o, "temporary", false),
                modeName == "kinematic", Flag(o, "gravity", true), Opt("drag", MaxDrag), Opt("angularDrag", MaxDrag), Center(o["com"]), Flag(o, "pushable", true));
        }
        catch (JsonException) { return new PhysicsSettings(); }
    }

    /// <summary>Densest guess for a thing of this size: a solid object is not a full block, so a third of its bounding box at the weight of wood.</summary>
    public const float ImportFill = .35f, ImportDensity = 600f, MaxImportedLongest = 6f, MaxImportedMass = 2000f;

    /// <summary>
    /// The physics settings an imported model is placed with: a body that falls and can be pushed, with a mass worked out from its size, so it works with no setup. Buildings and other big things
    /// (the longest side over <see cref="MaxImportedLongest"/> m, or heavier than <see cref="MaxImportedMass"/> kg) and models with no collision stay static, as before. A "triangle" choice (the
    /// mesh, static only) becomes the convex shape, since a body cannot use it.
    /// </summary>
    public static string ForImport(float sizeX, float sizeY, float sizeZ, string chosenShape)
    {
        var x = Math.Max(.01f, Math.Abs(sizeX)); var y = Math.Max(.01f, Math.Abs(sizeY)); var z = Math.Max(.01f, Math.Abs(sizeZ));
        var mass = x * y * z * ImportFill * ImportDensity; var shape = chosenShape is "box" or "convex" or "triangle" or "sphere" or "cylinder" or "none" ? chosenShape : "triangle";
        var stays = shape == "none" || Math.Max(x, Math.Max(y, z)) > MaxImportedLongest || mass > MaxImportedMass;
        return Write(null, new PhysicsSettings(Collision: shape != "none", Physical: !stays, Mass: Math.Clamp(mass, .1f, MaxImportedMass), CollisionShape: !stays && shape == "triangle" ? "convex" : shape));
    }

    /// <summary>The settings written into the existing JSON (other keys are kept). A static object carries no mode or numbers, so old objects stay exactly as they were.</summary>
    public static string Write(string? existing, PhysicsSettings settings)
    {
        JsonObject o;
        try { o = JsonNode.Parse(string.IsNullOrWhiteSpace(existing) ? "{}" : existing) as JsonObject ?? []; } catch (JsonException) { o = []; }
        o["collision"] = settings.Collision;
        if (!settings.Collision || settings.CollisionShape == "none") o["shape"] = "none"; else o["shape"] = settings.CollisionShape is "box" or "convex" or "triangle" or "sphere" or "cylinder" ? settings.CollisionShape : "box";
        if (settings.Trigger) o["trigger"] = true; else o.Remove("trigger");
        if (Materials.ContainsKey(settings.Material)) o["material"] = settings.Material; else o.Remove("material");
        if (settings.Temporary) o["temporary"] = true; else o.Remove("temporary");
        if (settings.Physical && settings.Collision && !settings.Trigger)
        {
            o["mode"] = settings.Kinematic ? "kinematic" : "physical"; o["mass"] = Math.Round(Math.Clamp(settings.Mass, MinMass, MaxMass), 3);
            o["friction"] = Math.Round(Math.Clamp(settings.Friction, 0f, 1f), 3); o["bounce"] = Math.Round(Math.Clamp(settings.Bounce, 0f, 1f), 3);
            if (!settings.Gravity) o["gravity"] = false; else o.Remove("gravity");
            if (!settings.Pushable) o["pushable"] = false; else o.Remove("pushable");
            if (settings.Drag is { } drag) o["drag"] = Math.Round(Math.Clamp(drag, 0f, MaxDrag), 3); else o.Remove("drag");
            if (settings.AngularDrag is { } angular) o["angularDrag"] = Math.Round(Math.Clamp(angular, 0f, MaxDrag), 3); else o.Remove("angularDrag");
            if (settings.CenterOfMass is { } c) o["com"] = new JsonArray(Math.Round(Math.Clamp(c.X, -MaxCenter, MaxCenter), 4), Math.Round(Math.Clamp(c.Y, -MaxCenter, MaxCenter), 4), Math.Round(Math.Clamp(c.Z, -MaxCenter, MaxCenter), 4)); else o.Remove("com");
        }
        else { foreach (var key in new[] { "mode", "mass", "friction", "bounce", "gravity", "pushable", "drag", "angularDrag", "com" }) o.Remove(key); }
        return o.ToJsonString();
    }
}
