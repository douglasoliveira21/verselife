using System.Globalization;
using System.Text.Json;

namespace LifeVerse.Shared.Avatar;

/// <summary>One region of the skin: the picture painted on it and the picture of its relief (normal map), both images of the inventory (asset ids).</summary>
public sealed record SkinLayer(Guid? Texture, Guid? Normal);

/// <summary>
/// The skin beyond its colour (kept apart in <c>skinSettingsJson</c>): how glossy it is, and for each region of the body (the face and head, the upper body and arms, the lower body
/// and legs) a picture and its relief. Pictures are made for the UVs of one body: <see cref="Uv"/> names it (<see cref="DefaultUv"/> is the man of LifeVerse, <c>model:{id}</c> a body of
/// the person's own). A body with other UVs shows only the colour, so a skin made for one body never smears over another.
/// </summary>
public sealed record SkinSettings(float Gloss, string Uv, IReadOnlyDictionary<string, SkinLayer> Regions)
{
    public static readonly SkinSettings Plain = new(SkinRules.DefaultGloss, SkinRules.DefaultUv, new Dictionary<string, SkinLayer>());
    public bool HasPictures => Regions.Values.Any(r => r.Texture != null || r.Normal != null);
}

/// <summary>The rules of <c>skinSettingsJson</c>, the same on the platform (it refuses what breaks them) and in the game (it reads what it can).</summary>
public static class SkinRules
{
    public const float DefaultGloss = 30f; public const string DefaultUv = "lifeverse_man"; public const int MaxBytes = 2048;
    public static readonly string[] Regions = ["head", "upper", "lower"];
    public static string RegionLabel(string region) => region switch { "head" => "Rosto e cabeça", "upper" => "Tronco e braços", "lower" => "Pernas e pés", _ => region };

    /// <summary>The UV profile of a body: the man of LifeVerse, or the person's own model.</summary>
    public static string UvOf(Guid? customModel) => customModel is { } id ? "model:" + id.ToString("D") : DefaultUv;

    /// <summary>The region a material of the skin belongs to, by its name (the man of LifeVerse: Ga_Skin_Head, Ga_Skin_Body, Ga_Skin_Arm, Ga_Skin_Leg).</summary>
    public static string RegionOfMaterial(string name)
    {
        var n = (name ?? string.Empty).ToLowerInvariant();
        if (n.Contains("head") || n.Contains("face")) return "head";
        if (n.Contains("leg") || n.Contains("foot") || n.Contains("feet") || n.Contains("lower")) return "lower";
        return "upper";
    }

    /// <summary>Null when the JSON can be kept; otherwise the reason (<c>skin_not_object</c>, <c>bad_gloss</c>, <c>bad_region:{name}</c>, <c>bad_asset:{region}</c>, <c>bad_uv</c>, <c>skin_too_long</c>).</summary>
    public static string? Check(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        if (json.Length > MaxBytes) return "skin_too_long";
        try
        {
            using var document = JsonDocument.Parse(json); var root = document.RootElement; if (root.ValueKind != JsonValueKind.Object) return "skin_not_object";
            foreach (var p in root.EnumerateObject())
                switch (p.Name)
                {
                    case "gloss": if (p.Value.ValueKind != JsonValueKind.Number || !p.Value.TryGetSingle(out var g) || !float.IsFinite(g) || g < 0f || g > 100f) return "bad_gloss"; break;
                    case "uv": if (p.Value.ValueKind != JsonValueKind.String || !ValidUv(p.Value.GetString())) return "bad_uv"; break;
                    case "regions":
                        if (p.Value.ValueKind != JsonValueKind.Object) return "bad_region";
                        foreach (var r in p.Value.EnumerateObject())
                        {
                            if (!Regions.Contains(r.Name) || r.Value.ValueKind != JsonValueKind.Object) return "bad_region:" + r.Name;
                            foreach (var layer in r.Value.EnumerateObject())
                                if (layer.Name is not ("texture" or "normal") || (layer.Value.ValueKind != JsonValueKind.Null && (layer.Value.ValueKind != JsonValueKind.String || !Guid.TryParse(layer.Value.GetString(), out _)))) return "bad_asset:" + r.Name;
                        }
                        break;
                    default: return "unknown_skin_setting:" + p.Name;
                }
            return null;
        }
        catch (JsonException) { return "skin_not_object"; }
    }

    private static bool ValidUv(string? uv) => uv == DefaultUv || (uv != null && uv.StartsWith("model:", StringComparison.Ordinal) && Guid.TryParse(uv.AsSpan(6), out _));

    /// <summary>Reads what it can (a bad part is left out).</summary>
    public static SkinSettings Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return SkinSettings.Plain;
        try
        {
            using var document = JsonDocument.Parse(json); var root = document.RootElement; if (root.ValueKind != JsonValueKind.Object) return SkinSettings.Plain;
            var gloss = root.TryGetProperty("gloss", out var g) && g.ValueKind == JsonValueKind.Number && g.TryGetSingle(out var gv) && float.IsFinite(gv) ? Math.Clamp(gv, 0f, 100f) : DefaultGloss;
            var uv = root.TryGetProperty("uv", out var u) && u.ValueKind == JsonValueKind.String && ValidUv(u.GetString()) ? u.GetString()! : DefaultUv;
            var regions = new Dictionary<string, SkinLayer>(StringComparer.Ordinal);
            if (root.TryGetProperty("regions", out var rs) && rs.ValueKind == JsonValueKind.Object)
                foreach (var r in rs.EnumerateObject())
                {
                    if (!Regions.Contains(r.Name) || r.Value.ValueKind != JsonValueKind.Object) continue;
                    Guid? Id(string name) => r.Value.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && Guid.TryParse(v.GetString(), out var id) ? id : null;
                    var layer = new SkinLayer(Id("texture"), Id("normal")); if (layer.Texture != null || layer.Normal != null) regions[r.Name] = layer;
                }
            return new SkinSettings(gloss, uv, regions);
        }
        catch (JsonException) { return SkinSettings.Plain; }
    }

    /// <summary>The JSON kept (only what differs from a plain skin; a plain skin is <c>{}</c>).</summary>
    public static string Write(SkinSettings skin)
    {
        var parts = new List<string>();
        if (Math.Abs(skin.Gloss - DefaultGloss) > .05f) parts.Add("\"gloss\":" + Math.Round(Math.Clamp(skin.Gloss, 0f, 100f), 1).ToString("0.#", CultureInfo.InvariantCulture));
        var regions = Regions.Where(r => skin.Regions.TryGetValue(r, out var l) && (l.Texture != null || l.Normal != null)).Select(r =>
        {
            var l = skin.Regions[r]; var inner = new List<string>(); if (l.Texture is { } t) inner.Add("\"texture\":\"" + t.ToString("D") + "\""); if (l.Normal is { } n) inner.Add("\"normal\":\"" + n.ToString("D") + "\"");
            return "\"" + r + "\":{" + string.Join(",", inner) + "}";
        }).ToList();
        if (regions.Count > 0) { parts.Add("\"uv\":\"" + skin.Uv + "\""); parts.Add("\"regions\":{" + string.Join(",", regions) + "}"); }
        return "{" + string.Join(",", parts) + "}";
    }

    /// <summary>Every picture the skin uses (the platform checks each belongs to the person and is an image; viewers download them by these ids).</summary>
    public static IReadOnlyList<Guid> Assets(SkinSettings skin) => skin.Regions.Values.SelectMany(l => new[] { l.Texture, l.Normal }).Where(x => x != null).Select(x => x!.Value).Distinct().ToList();

    /// <summary>Whether the pictures were made for this body (otherwise only the colour and the gloss show).</summary>
    public static bool Fits(SkinSettings skin, Guid? customModel) => skin.Uv == UvOf(customModel);

    /// <summary>The smoothness of the surface (0 to 1) for a gloss from 0 to 100: matte skin is about .25, oily about .7.</summary>
    public static float Smoothness(float gloss) => .15f + Math.Clamp(gloss, 0f, 100f) / 100f * .6f;
}
