using System.Globalization;
using System.Text.Json;

namespace LifeVerse.Shared.Avatar;

/// <summary>What a layer does to one region of the body: a picture (asset id) with its tint and opacity, and for an alpha mask whether the whole region is hidden.</summary>
public sealed record BodyLayerRegion(Guid? Texture, string Tint = "#FFFFFF", float Opacity = 1f, bool Hide = false);

/// <summary>
/// A layer worn on the skin, as the clothing layers of the Second Life viewer: a <c>tattoo</c> or a <c>universal</c> layer paints pictures over the skin of each region (head, upper,
/// lower); an <c>alpha</c> mask hides a region, or the parts of it where its picture is transparent. Pictures are made for the UVs of one body (<see cref="Uv"/>, as the skin);
/// on another body only the hidden regions of an alpha apply. <see cref="ItemId"/> and <see cref="Name"/> are set on a layer worn by an avatar.
/// </summary>
public sealed record BodyLayer(string Kind, string Uv, IReadOnlyDictionary<string, BodyLayerRegion> Regions, Guid? ItemId = null, string Name = "");

/// <summary>
/// The rules of the layers worn on the skin, the same on the platform (it refuses what breaks them) and in the game (it reads what it can). The body is drawn as: the skin,
/// then the tattoos in the order they were put on, then the universal layers in their order; alpha masks hide what they hide, under clothes or not.
/// </summary>
public static class BodyLayerRules
{
    public const string Tattoo = "tattoo", Alpha = "alpha", Universal = "universal";
    public static readonly string[] Kinds = [Tattoo, Alpha, Universal];
    /// <summary>How many layers an avatar wears at once.</summary>
    public const int MaxWorn = 10;
    public const int MaxBytes = 2048;
    /// <summary>Below this the picture of an alpha mask hides the skin (a triangle goes when its three corners are under it).</summary>
    public const float AlphaCut = .5f;

    /// <summary>The category of the inventory a kind is kept in, and back.</summary>
    public static string CategoryOf(string kind) => kind switch { Tattoo => "tattoos", Alpha => "alphas", _ => "universals" };
    public static string? KindOfCategory(string? category) => category switch { "tattoos" => Tattoo, "alphas" => Alpha, "universals" => Universal, _ => null };
    public static bool IsLayerCategory(string? category) => KindOfCategory(category) is not null;
    public static string KindLabel(string kind) => kind switch { Tattoo => "tatuagem", Alpha => "máscara alfa", Universal => "camada universal", _ => kind };

    /// <summary>The JSON a new layer of a kind starts with (nothing painted and nothing hidden yet).</summary>
    public static string Empty(string kind) => "{\"kind\":\"" + kind + "\",\"regions\":{}}";

    /// <summary>Null when the JSON of a layer item can be kept; otherwise the reason.</summary>
    public static string? Check(string? json, string? expectedKind = null)
    {
        if (string.IsNullOrWhiteSpace(json)) return "invalid_layer";
        if (json.Length > MaxBytes) return "layer_too_long";
        try
        {
            using var document = JsonDocument.Parse(json); var root = document.RootElement; if (root.ValueKind != JsonValueKind.Object) return "invalid_layer";
            var kind = root.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String ? k.GetString() : null;
            if (kind is null || !Kinds.Contains(kind)) return "bad_layer_kind";
            if (expectedKind is not null && kind != expectedKind) return "bad_layer_kind";
            foreach (var p in root.EnumerateObject())
                switch (p.Name)
                {
                    case "kind": break;
                    case "uv": if (p.Value.ValueKind != JsonValueKind.String || !SkinRulesUv(p.Value.GetString())) return "bad_uv"; break;
                    case "regions":
                        if (p.Value.ValueKind != JsonValueKind.Object) return "bad_region";
                        foreach (var r in p.Value.EnumerateObject())
                        {
                            if (!SkinRules.Regions.Contains(r.Name) || r.Value.ValueKind != JsonValueKind.Object) return "bad_region:" + r.Name;
                            foreach (var f in r.Value.EnumerateObject())
                                switch (f.Name)
                                {
                                    case "texture": if (f.Value.ValueKind != JsonValueKind.Null && (f.Value.ValueKind != JsonValueKind.String || !Guid.TryParse(f.Value.GetString(), out _))) return "bad_asset:" + r.Name; break;
                                    case "tint": if (f.Value.ValueKind != JsonValueKind.String || !IsHex(f.Value.GetString())) return "bad_tint:" + r.Name; break;
                                    case "opacity": if (f.Value.ValueKind != JsonValueKind.Number || !f.Value.TryGetSingle(out var o) || !float.IsFinite(o) || o < 0f || o > 1f) return "bad_opacity:" + r.Name; break;
                                    case "hide": if (f.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return "bad_hide:" + r.Name; if (kind != Alpha && f.Value.ValueKind == JsonValueKind.True) return "hide_only_alpha"; break;
                                    default: return "unknown_layer_setting:" + f.Name;
                                }
                        }
                        break;
                    default: return "unknown_layer_setting:" + p.Name;
                }
            return null;
        }
        catch (JsonException) { return "invalid_layer"; }
    }

    private static bool SkinRulesUv(string? uv) => uv == SkinRules.DefaultUv || (uv != null && uv.StartsWith("model:", StringComparison.Ordinal) && Guid.TryParse(uv.AsSpan(6), out _));
    private static bool IsHex(string? s) => s is { Length: 7 } && s[0] == '#' && s.Skip(1).All(Uri.IsHexDigit);

    /// <summary>Reads a layer leniently (null when it is not one).</summary>
    public static BodyLayer? Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { using var document = JsonDocument.Parse(json); return Read(document.RootElement); } catch (JsonException) { return null; }
    }

    public static BodyLayer? Read(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return null;
        var kind = root.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String ? k.GetString() : null; if (kind is null || !Kinds.Contains(kind)) return null;
        var uv = root.TryGetProperty("uv", out var u) && u.ValueKind == JsonValueKind.String && SkinRulesUv(u.GetString()) ? u.GetString()! : SkinRules.DefaultUv;
        var regions = new Dictionary<string, BodyLayerRegion>(StringComparer.Ordinal);
        if (root.TryGetProperty("regions", out var rs) && rs.ValueKind == JsonValueKind.Object)
            foreach (var r in rs.EnumerateObject())
            {
                if (!SkinRules.Regions.Contains(r.Name) || r.Value.ValueKind != JsonValueKind.Object) continue; var v = r.Value;
                Guid? texture = v.TryGetProperty("texture", out var t) && t.ValueKind == JsonValueKind.String && Guid.TryParse(t.GetString(), out var id) ? id : null;
                var tint = v.TryGetProperty("tint", out var c) && c.ValueKind == JsonValueKind.String && IsHex(c.GetString()) ? c.GetString()!.ToUpperInvariant() : "#FFFFFF";
                var opacity = v.TryGetProperty("opacity", out var o) && o.ValueKind == JsonValueKind.Number && o.TryGetSingle(out var ov) && float.IsFinite(ov) ? Math.Clamp(ov, 0f, 1f) : 1f;
                var hide = kind == Alpha && v.TryGetProperty("hide", out var h) && h.ValueKind == JsonValueKind.True;
                if (texture is null && !hide) continue;
                regions[r.Name] = new BodyLayerRegion(texture, tint, opacity, hide);
            }
        Guid? item = root.TryGetProperty("itemId", out var i) && i.ValueKind == JsonValueKind.String && Guid.TryParse(i.GetString(), out var itemId) ? itemId : null;
        var name = root.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? string.Empty : string.Empty;
        return new BodyLayer(kind, uv, regions, item, name.Length > 120 ? name[..120] : name);
    }

    /// <summary>The JSON of a layer (with the item and name when it is worn).</summary>
    public static string Write(BodyLayer layer)
    {
        var parts = new List<string> { "\"kind\":\"" + layer.Kind + "\"" };
        if (layer.ItemId is { } item) parts.Add("\"itemId\":\"" + item.ToString("D") + "\"");
        if (layer.Name.Length > 0) parts.Add("\"name\":" + JsonSerializer.Serialize(layer.Name));
        if (layer.Regions.Values.Any(r => r.Texture != null)) parts.Add("\"uv\":\"" + layer.Uv + "\"");
        var regions = SkinRules.Regions.Where(layer.Regions.ContainsKey).Select(r =>
        {
            var x = layer.Regions[r]; var inner = new List<string>();
            if (x.Texture is { } t) inner.Add("\"texture\":\"" + t.ToString("D") + "\"");
            if (!string.Equals(x.Tint, "#FFFFFF", StringComparison.OrdinalIgnoreCase)) inner.Add("\"tint\":\"" + x.Tint + "\"");
            if (x.Opacity < .999f) inner.Add("\"opacity\":" + Math.Round(x.Opacity, 3).ToString("0.###", CultureInfo.InvariantCulture));
            if (x.Hide) inner.Add("\"hide\":true");
            return "\"" + r + "\":{" + string.Join(",", inner) + "}";
        });
        parts.Add("\"regions\":{" + string.Join(",", regions) + "}");
        return "{" + string.Join(",", parts) + "}";
    }

    /// <summary>The layers an avatar wears (a JSON array), leniently; at most <see cref="MaxWorn"/>.</summary>
    public static IReadOnlyList<BodyLayer> ReadWorn(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            using var document = JsonDocument.Parse(json); if (document.RootElement.ValueKind != JsonValueKind.Array) return [];
            return [.. document.RootElement.EnumerateArray().Select(Read).Where(l => l is not null).Select(l => l!).Take(MaxWorn)];
        }
        catch (JsonException) { return []; }
    }

    public static string WriteWorn(IEnumerable<BodyLayer> layers) => "[" + string.Join(",", layers.Take(MaxWorn).Select(Write)) + "]";

    /// <summary>The order the body draws them in: tattoos (in the order put on), then universal layers; alpha masks do not paint.</summary>
    public static IReadOnlyList<BodyLayer> PaintOrder(IEnumerable<BodyLayer> worn)
    {
        var list = worn.ToList();
        return [.. list.Where(l => l.Kind == Tattoo), .. list.Where(l => l.Kind == Universal)];
    }

    /// <summary>Every picture the layers use (the platform checks each belongs to the person and is an image; viewers download them by these ids).</summary>
    public static IReadOnlyList<Guid> Assets(IEnumerable<BodyLayer> layers) => [.. layers.SelectMany(l => l.Regions.Values).Where(r => r.Texture != null).Select(r => r.Texture!.Value).Distinct()];

    /// <summary>The regions an alpha mask hides whole, on any body.</summary>
    public static IReadOnlyCollection<string> HiddenRegions(IEnumerable<BodyLayer> worn) => [.. worn.Where(l => l.Kind == Alpha).SelectMany(l => l.Regions.Where(r => r.Value.Hide).Select(r => r.Key)).Distinct()];

    /// <summary>Whether the pictures of a layer were made for this body.</summary>
    public static bool Fits(BodyLayer layer, Guid? customModel) => layer.Uv == SkinRules.UvOf(customModel);

    /// <summary>One pixel of the skin painted by a layer: the colour of the picture times the tint, laid over with the picture's alpha times the opacity.</summary>
    public static (float R, float G, float B) Paint((float R, float G, float B) under, (float R, float G, float B, float A) picture, (float R, float G, float B) tint, float opacity)
    {
        var a = Math.Clamp(picture.A * opacity, 0f, 1f);
        return (under.R + (picture.R * tint.R - under.R) * a, under.G + (picture.G * tint.G - under.G) * a, under.B + (picture.B * tint.B - under.B) * a);
    }

    public static (float R, float G, float B) Rgb(string hex)
    {
        if (!IsHex(hex)) return (1f, 1f, 1f);
        float At(int i) => int.Parse(hex.AsSpan(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255f;
        return (At(1), At(3), At(5));
    }
}
