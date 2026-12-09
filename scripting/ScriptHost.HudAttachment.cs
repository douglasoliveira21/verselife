using MoonSharp.Interpreter;

namespace LifeVerse.Scripting;

/// <summary>The names of the eight HUD points for scripts (the same as LifeVerse.Shared.Avatar.HudLayout: a test keeps both in step; this project does not reference the shared one).</summary>
public static class HudPoints
{
    public const float MaxOffset = 24f;
    private static readonly (string Key, string Name)[] Names = [("hud_top_left", "TOP_LEFT"), ("hud_top", "TOP"), ("hud_top_right", "TOP_RIGHT"), ("hud_center", "CENTER"), ("hud_center2", "CENTER_2"), ("hud_bottom_left", "BOTTOM_LEFT"), ("hud_bottom", "BOTTOM"), ("hud_bottom_right", "BOTTOM_RIGHT")];
    public static IEnumerable<string> Keys => Names.Select(n => n.Key);
    public static string ScriptName(string key) => Names.FirstOrDefault(n => n.Key == key).Name ?? "CENTER";
    public static string? PointOf(string? text)
    {
        var t = (text ?? "").Trim(); var lower = t.ToLowerInvariant(); if (Names.Any(n => n.Key == lower)) return lower;
        var upper = t.ToUpperInvariant().Replace(' ', '_').Replace("HUD_", "");
        upper = upper switch { "TOP_CENTER" => "TOP", "BOTTOM_CENTER" => "BOTTOM", "CENTER_1" or "CENTRE" => "CENTER", "CENTER2" or "CENTER_ALT" => "CENTER_2", _ => upper };
        return Names.FirstOrDefault(n => n.Name == upper).Key;
    }
}

/// <summary>Where a HUD object is on its owner's screen (the HUD's own space: HUD metres from its point, degrees, multiples of the point's cell).</summary>
public sealed record HudPlacement(Guid AvatarId, string Point, float[] Position, float[] Rotation, float[] Scale, bool Visible, bool Interactive);

/// <summary>
/// Objects worn on the screen: a construction taken from the world and worn as a HUD keeps its scripts, which run on the island for its owner only. They read and change where the HUD
/// is on that person's screen (the person's game draws it and saves it), hear clicks on it, and may take it off. A script of an object in the world may ask to put that object on its
/// owner's screen (attachment.toHud). Nothing here reaches anybody else's screen.
/// </summary>
public sealed partial class ScriptHost
{
    public const float MinHudScale = .05f, MaxHudScale = 10f;

    private void InstallAttachmentApi(Instance instance)
    {
        var script = instance.Sandbox.Script; var table = new Table(script); script.Globals["attachment"] = table;
        DynValue Fn(Func<CallbackArguments, DynValue> body) => DynValue.NewCallback((_, args) => { instance.Metrics.ApiCalls++; return body(args); });
        HudPlacement Mine() => world.HudOf(instance.Definition) ?? throw new ScriptRuntimeException("this script is not in an object worn on the screen (attachment.isHud() is false)");
        float N(CallbackArguments args, int index, string what) => args.Count > index && args[index].Type == DataType.Number && double.IsFinite(args[index].Number) ? (float)args[index].Number : throw new ScriptRuntimeException("expected a number for " + what);
        float[] Three(CallbackArguments args, string what) => args.Count > 0 && args[0].Type == DataType.Table
            ? [(float)(args[0].Table.Get("x").CastToNumber() ?? 0), (float)(args[0].Table.Get("y").CastToNumber() ?? 0), (float)(args[0].Table.Get("z").CastToNumber() ?? 0)]
            : [N(args, 0, what + " x"), N(args, 1, what + " y"), args.Count > 2 ? N(args, 2, what + " z") : 0f];
        DynValue Vec(float[] v) { var t = new Table(script); t["x"] = (double)v[0]; t["y"] = (double)v[1]; t["z"] = (double)v[2]; return DynValue.NewTable(t); }
        DynValue Change(string what, float[]? values = null, bool? flag = null) { Mine(); return DynValue.NewBoolean(world.ChangeHud(instance.Definition, what, values, flag) is null); }

        table["isHud"] = Fn(_ => DynValue.NewBoolean(world.HudOf(instance.Definition) is not null));
        table["getHudPoint"] = Fn(_ => DynValue.NewString(HudPoints.ScriptName(Mine().Point)));
        table["getHudPosition"] = Fn(_ => Vec(Mine().Position));
        table["getHudRotation"] = Fn(_ => Vec(Mine().Rotation));
        table["getHudScale"] = Fn(_ => Vec(Mine().Scale));
        table["isHudVisible"] = Fn(_ => DynValue.NewBoolean(Mine().Visible));
        table["getOwner"] = Fn(_ => DynValue.NewString(Mine().AvatarId.ToString()));
        table["setHudPosition"] = Fn(args =>
        {
            var v = Three(args, "the position"); var limit = HudPoints.MaxOffset;
            if (v.Any(n => Math.Abs(n) > limit)) throw new ScriptRuntimeException($"a HUD stays within {limit} HUD metres of its point (1 = 200 pixels)");
            return Change("position", v);
        });
        table["setHudRotation"] = Fn(args => { var v = Three(args, "the rotation"); if (v.Any(n => Math.Abs(n) > 36000f)) throw new ScriptRuntimeException("rotation is in degrees, at most 36000"); return Change("rotation", v); });
        table["setHudScale"] = Fn(args =>
        {
            var v = args.Count == 1 && args[0].Type == DataType.Number ? [N(args, 0, "the scale"), N(args, 0, "the scale"), N(args, 0, "the scale")] : Three(args, "the scale");
            if (v.Any(n => n < MinHudScale || n > MaxHudScale)) throw new ScriptRuntimeException($"a HUD's scale goes from {MinHudScale} to {MaxHudScale}");
            return Change("scale", v);
        });
        table["setHudVisible"] = Fn(args => Change("visible", null, args.Count > 0 && args[0].CastToBool()));
        table["setHudInteractive"] = Fn(args => Change("interactive", null, args.Count > 0 && args[0].CastToBool()));
        table["detach"] = Fn(_ => Change("detach"));
        table["toHud"] = Fn(args =>
        {
            var avatar = AvatarId(args, 0);
            var point = HudPoints.PointOf(args.Count > 1 && args[1].Type == DataType.String ? args[1].String : "CENTER") ?? throw new ScriptRuntimeException("unknown HUD point (TOP_LEFT, TOP, TOP_RIGHT, CENTER, CENTER_2, BOTTOM_LEFT, BOTTOM, BOTTOM_RIGHT)");
            var refused = world.AttachToHud(instance.Definition, avatar, point);
            return refused is null ? DynValue.True : DynValue.NewTuple(DynValue.False, DynValue.NewString(refused));
        });
        // the same functions under the names of the request (in the style of other worlds' scripting), so either style works
        foreach (var (alias, name) in Aliases) table[alias] = table.Get(name);
    }

    /// <summary>Other names of the HUD functions: AttachToHUD, DetachFromHUD, SetHUDPosition… (attachment.AttachToHUD is attachment.toHud).</summary>
    public static readonly (string Alias, string Name)[] Aliases =
    [
        ("AttachToHUD", "toHud"), ("DetachFromHUD", "detach"), ("SetHUDPosition", "setHudPosition"), ("SetHUDRotation", "setHudRotation"), ("SetHUDScale", "setHudScale"),
        ("SetHUDVisible", "setHudVisible"), ("SetHUDInteractive", "setHudInteractive"), ("GetHUDPosition", "getHudPosition"), ("GetHUDAttachmentPoint", "getHudPoint"),
    ];

    /// <summary>Something happened to a HUD object (attached, detached, clicked, moved, shown or hidden): its scripts hear on_hud_attached, on_hud_detached, on_hud_clicked, on_hud_position_changed, on_hud_visibility_changed.</summary>
    public void HudEvent(Guid attachmentId, string name, IReadOnlyDictionary<string, object?> data) => Enqueue(new ScriptEvent(attachmentId, name, data));
}
