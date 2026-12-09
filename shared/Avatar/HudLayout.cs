using System.Globalization;
using System.Text.Json;

namespace LifeVerse.Shared.Avatar;

/// <summary>
/// The personal settings of one object worn on the screen (a HUD): whether it shows, whether it is locked against moving by accident, how opaque it is, its layer (which one is
/// drawn over which), whether it is folded away, its own label and whether clicks on it reach it. Kept in the settings of the attachment, so they come back on the next login. Only
/// its owner ever sees them: nothing of a HUD goes to other players.
/// </summary>
public sealed record HudSettings(bool Visible = true, bool Locked = false, float Opacity = 1f, int Layer = 0, bool Minimized = false, string? Label = null, bool Interactive = true)
{
    public static readonly HudSettings Default = new();
}

/// <summary>
/// The space of the HUD, its own and not the world's:
/// <list type="bullet">
/// <item>The unit is the HUD metre: 200 pixels of the interface (the interface's own pixels, so a scaled interface or a 4K screen keeps the same layout).</item>
/// <item>Each of the eight points is an anchor on the screen (a corner, the middle of an edge, the middle). Position X goes right and Y goes up from that anchor; Z is depth: a bigger Z
/// comes closer (it is drawn over a smaller one at the same layer) and never changes the size, the projection being orthographic.</item>
/// <item>Rotation is in degrees around X (tilts the top away), Y (turns to the side) and Z (turns on the screen, counter-clockwise). Scale multiplies the cell of the point: an object
/// of scale 1 fits a square of <see cref="Cell"/> pixels.</item>
/// </list>
/// Nothing of this touches the object the HUD came from: it is the person's own copy, placed on their screen only.
/// </summary>
public static class HudLayout
{
    public const int Cell = 160, Margin = 24, PixelsPerMetre = 200;
    /// <summary>How far from its point a HUD may sit, in HUD metres: enough to reach any part of an 8K screen, or to hide most of it past an edge on purpose.</summary>
    public const float MaxOffset = 24f, MinOpacity = .05f, MaxDepth = 10f;
    public const int MinLayer = -50, MaxLayer = 50, MaxLabel = 60;
    /// <summary>How much of a HUD must stay on the screen for it to count as reachable (pixels of the interface).</summary>
    public const float Reachable = 32f;

    /// <summary>The eight starting points, in the order of the Second Life viewer's list.</summary>
    public static readonly string[] Points = ["hud_top_left", "hud_top", "hud_top_right", "hud_center", "hud_center2", "hud_bottom_left", "hud_bottom", "hud_bottom_right"];

    public static bool IsPoint(string? key) => key is not null && Points.Contains(key);

    /// <summary>The name a script may use for a point: TOP_LEFT, TOP (or TOP_CENTER), TOP_RIGHT, CENTER, CENTER_2, BOTTOM_LEFT, BOTTOM (or BOTTOM_CENTER), BOTTOM_RIGHT, or the key itself.</summary>
    public static string? PointOf(string? text)
    {
        var t = (text ?? "").Trim();
        if (IsPoint(t.ToLowerInvariant())) return t.ToLowerInvariant();
        return t.ToUpperInvariant().Replace(' ', '_').Replace("HUD_", "") switch
        {
            "TOP_LEFT" => "hud_top_left", "TOP" or "TOP_CENTER" => "hud_top", "TOP_RIGHT" => "hud_top_right",
            "CENTER" or "CENTER_1" or "CENTRE" => "hud_center", "CENTER_2" or "CENTER2" or "CENTER_ALT" => "hud_center2",
            "BOTTOM_LEFT" => "hud_bottom_left", "BOTTOM" or "BOTTOM_CENTER" => "hud_bottom", "BOTTOM_RIGHT" => "hud_bottom_right",
            _ => null
        };
    }

    /// <summary>The name of a point for scripts (the inverse of <see cref="PointOf"/>).</summary>
    public static string ScriptName(string point) => point switch
    {
        "hud_top_left" => "TOP_LEFT", "hud_top" => "TOP", "hud_top_right" => "TOP_RIGHT", "hud_center2" => "CENTER_2",
        "hud_bottom_left" => "BOTTOM_LEFT", "hud_bottom" => "BOTTOM", "hud_bottom_right" => "BOTTOM_RIGHT", _ => "CENTER"
    };

    /// <summary>Where the anchor of a point is on a screen of this size, in interface pixels with Y going down (0,0 the top-left corner): the middle of the point's cell.</summary>
    public static (float X, float Y) Anchor(string point, float width, float height)
    {
        var half = Cell / 2f;
        var left = point is "hud_top_left" or "hud_bottom_left"; var right = point is "hud_top_right" or "hud_bottom_right";
        var top = point is "hud_top_left" or "hud_top" or "hud_top_right"; var bottom = point is "hud_bottom_left" or "hud_bottom" or "hud_bottom_right";
        var x = left ? Margin + half : right ? width - Margin - half : width / 2f;
        var y = top ? Margin + half : bottom ? height - Margin - half : height / 2f;
        if (point == "hud_center2") y += Cell * .75f;   // the second middle sits just under the first, so both can be used at once
        return (x, y);
    }

    /// <summary>Where the middle of a HUD is, in interface pixels with Y going down.</summary>
    public static (float X, float Y) Center(string point, float x, float y, float width, float height)
    {
        var (ax, ay) = Anchor(point, width, height); return (ax + x * PixelsPerMetre, ay - y * PixelsPerMetre);
    }

    /// <summary>The offset (HUD metres) that puts the middle of a HUD at a pixel of the screen (Y going down), seen from its point: the inverse of <see cref="Center"/>.</summary>
    public static (float X, float Y) OffsetFor(string point, float pixelX, float pixelY, float width, float height)
    {
        var (ax, ay) = Anchor(point, width, height); return ((pixelX - ax) / PixelsPerMetre, (ay - pixelY) / PixelsPerMetre);
    }

    /// <summary>The size of a HUD's square on the screen, in interface pixels, for the largest of its scales.</summary>
    public static float Size(float sx, float sy) => Cell * Math.Max(Math.Abs(sx), Math.Abs(sy));

    /// <summary>Whether enough of a HUD is on the screen to be clicked (a HUD pushed past an edge on purpose may hide most of itself, never all).</summary>
    public static bool IsReachable(string point, float x, float y, float sx, float sy, float width, float height)
    {
        var (cx, cy) = Center(point, x, y, width, height); var half = Size(sx, sy) / 2f;
        return cx + half >= Reachable && cx - half <= width - Reachable && cy + half >= Reachable && cy - half <= height - Reachable;
    }

    /// <summary>The nearest offset that brings a HUD back on the screen ("Recuperar HUDs fora da tela"): it stays where it is if already reachable, otherwise its middle is put inside the screen.</summary>
    public static (float X, float Y) Recover(string point, float x, float y, float sx, float sy, float width, float height)
    {
        if (IsReachable(point, x, y, sx, sy, width, height)) return (x, y);
        var (cx, cy) = Center(point, x, y, width, height); var half = Math.Min(Size(sx, sy) / 2f, Math.Min(width, height) / 2f);
        cx = Math.Clamp(cx, half, Math.Max(half, width - half)); cy = Math.Clamp(cy, half, Math.Max(half, height - half));
        return OffsetFor(point, cx, cy, width, height);
    }

    /// <summary>Which HUD is drawn over which: the bigger layer first, then the bigger depth (Z), then the one attached later.</summary>
    public static int Compare((int Layer, float Depth, int Order) a, (int Layer, float Depth, int Order) b)
    {
        var c = a.Layer.CompareTo(b.Layer); if (c != 0) return c;
        c = a.Depth.CompareTo(b.Depth); return c != 0 ? c : a.Order.CompareTo(b.Order);
    }

    // ---- the settings ---------------------------------------------------------------------------------------------------------------------

    /// <summary>The code of what is wrong with settings asked for, or null when they can be kept.</summary>
    public static string? Check(HudSettings s)
    {
        if (!float.IsFinite(s.Opacity) || s.Opacity < MinOpacity || s.Opacity > 1f) return "bad_opacity";
        if (s.Layer < MinLayer || s.Layer > MaxLayer) return "bad_layer";
        if (s.Label is { } label && (label.Length > MaxLabel || label.Any(char.IsControl))) return "bad_label";
        return null;
    }

    /// <summary>Reads the "hud" part of an attachment's settings; anything missing or wrong is the default.</summary>
    public static HudSettings Read(JsonElement? settings)
    {
        if (settings is not { ValueKind: JsonValueKind.Object } root || !root.TryGetProperty("hud", out var h) || h.ValueKind != JsonValueKind.Object) return HudSettings.Default;
        bool B(string k, bool d) => h.TryGetProperty(k, out var v) ? v.ValueKind == JsonValueKind.True || (v.ValueKind != JsonValueKind.False && d) : d;
        var opacity = h.TryGetProperty("opacity", out var o) && o.ValueKind == JsonValueKind.Number && o.TryGetSingle(out var op) && float.IsFinite(op) ? Math.Clamp(op, MinOpacity, 1f) : 1f;
        var layer = h.TryGetProperty("layer", out var l) && l.ValueKind == JsonValueKind.Number && l.TryGetInt32(out var ly) ? Math.Clamp(ly, MinLayer, MaxLayer) : 0;
        var label = h.TryGetProperty("label", out var n) && n.ValueKind == JsonValueKind.String && n.GetString() is { Length: > 0 and <= MaxLabel } text ? text : null;
        return new HudSettings(B("visible", true), B("locked", false), opacity, layer, B("minimized", false), label, B("interactive", true));
    }

    /// <summary>The "hud" part of the settings, only what is not the default (an untouched HUD stores nothing).</summary>
    public static Dictionary<string, object>? Write(HudSettings s)
    {
        var map = new Dictionary<string, object>();
        if (!s.Visible) map["visible"] = false;
        if (s.Locked) map["locked"] = true;
        if (s.Opacity < 1f) map["opacity"] = Math.Round(s.Opacity, 3);
        if (s.Layer != 0) map["layer"] = s.Layer;
        if (s.Minimized) map["minimized"] = true;
        if (!string.IsNullOrEmpty(s.Label)) map["label"] = s.Label!;
        if (!s.Interactive) map["interactive"] = false;
        return map.Count == 0 ? null : map;
    }

    public static string Describe(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
}
