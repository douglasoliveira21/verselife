using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LifeVerse.Scripting;

namespace LifeVerse.IslandServer.Scripts;

/// <summary>
/// The scripts of objects worn on the screen. When somebody arrives or changes what they wear, the island asks the platform for the scripts inside the constructions they wear as HUDs
/// and runs them here, for that person only: the HUD is not an object of the island, nobody else sees it, and its scripts' memory lasts while the person is here. What a script changes
/// in its HUD goes to its owner's game, which draws it and saves it; what the person does to the HUD (a click, moving it, hiding it) comes back as events. A script of an object of the
/// world may ask to put that object on its owner's screen.
/// </summary>
public sealed partial class IslandScripting
{
    private sealed class WornHud
    {
        public Guid AttachmentId, AvatarId, UserId; public string Name = "", Point = "hud_center"; public float[] Position = [0, 0, 0], Rotation = [0, 0, 0], Scale = [1, 1, 1];
        public bool Visible = true, Interactive = true, Leaving; public List<ScriptDefinition> Scripts = []; public (double Second, int Count) Rate;
    }

    public const int MaxHudChangesPerSecond = 20, MaxHudEventsPerSecond = 20, HudFetchesPerStep = 4;
    public const double AttachRequestSeconds = 5;
    private readonly Dictionary<Guid, WornHud> _huds = new();
    private readonly HashSet<Guid> _hudScriptIds = new();
    private readonly Dictionary<Guid, Guid> _hudsToFetch = new();   // avatar -> user
    private readonly Dictionary<Guid, double> _attachRequests = new();
    private List<ScriptDefinition> _worldDefinitions = new();
    private Func<Guid, IReadOnlyDictionary<string, string>?>? _worldState;
    public int HudScriptsRunning => _hudScriptIds.Count;
    public int HudEventsRefused { get; private set; }

    /// <summary>Somebody arrived or changed what they wear: their HUDs are read again at the next sync.</summary>
    public void HudsMayHaveChanged(Guid avatarId, Guid userId) { if (avatarId != Guid.Empty && userId != Guid.Empty) _hudsToFetch[avatarId] = userId; }

    /// <summary>Somebody left: the scripts of their HUDs stop here.</summary>
    public void HudsGone(Guid avatarId)
    {
        _hudsToFetch.Remove(avatarId);
        foreach (var gone in _huds.Values.Where(h => h.AvatarId == avatarId).ToList()) _huds.Remove(gone.AttachmentId);
        SyncAll();
    }

    /// <summary>Reads the HUDs of whoever changed (a few per step), starts the scripts of new ones, tells removed ones they were taken off and stops them a sync later.</summary>
    public async Task RefreshHudsAsync(CancellationToken ct)
    {
        var dropped = _huds.Values.Where(h => h.Leaving).ToList(); foreach (var h in dropped) _huds.Remove(h.AttachmentId);
        var changed = dropped.Count > 0;
        foreach (var (avatar, user) in _hudsToFetch.Take(HudFetchesPerStep).ToList())
        {
            _hudsToFetch.Remove(avatar);
            using var response = await _api.GetAsync($"{_config.ApiBaseUrl}/api/v1/platform/avatars/{avatar}/hud-scripts", ct);
            if (!response.IsSuccessStatusCode) { _log("hud_scripts_failed", new { avatar, status = (int)response.StatusCode }); continue; }
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (!_avatars.Any(a => a.AvatarId == avatar)) continue;   // left while the platform answered
            var fresh = new Dictionary<Guid, WornHud>();
            if (document.RootElement.TryGetProperty("huds", out var list) && list.ValueKind == JsonValueKind.Array)
                foreach (var h in list.EnumerateArray()) if (ParseHud(h, avatar, user) is { } hud) fresh[hud.AttachmentId] = hud;
            foreach (var old in _huds.Values.Where(h => h.AvatarId == avatar && !h.Leaving && !fresh.ContainsKey(h.AttachmentId)).ToList())
            {
                old.Leaving = true; changed = true;   // it hears it was taken off; the scripts stop at the next sync
                Tell(old, "hud_detached", new Dictionary<string, object?> { ["reason"] = "detached" });
            }
            foreach (var (id, hud) in fresh)
            {
                if (_huds.TryGetValue(id, out var known) && !known.Leaving)
                {
                    var same = known.Scripts.Select(s => (s.Id, s.Source)).SequenceEqual(hud.Scripts.Select(s => (s.Id, s.Source)));
                    known.Point = hud.Point; known.Name = hud.Name; known.Scripts = hud.Scripts; if (!same) changed = true;
                    continue;
                }
                _huds[id] = hud; changed = true; _pendingAttached.Add(id);
            }
        }
        if (changed) SyncAll();
        foreach (var id in _pendingAttached.ToList()) if (_huds.TryGetValue(id, out var hud)) { _pendingAttached.Remove(id); Tell(hud, "hud_attached", new Dictionary<string, object?> { ["point"] = HudPoints.ScriptName(hud.Point) }); }
    }
    private readonly HashSet<Guid> _pendingAttached = new();

    private WornHud? ParseHud(JsonElement h, Guid avatar, Guid user)
    {
        if (!h.TryGetProperty("attachmentId", out var a) || !a.TryGetGuid(out var id)) return null;
        if (h.TryGetProperty("ownerUserId", out var o) && o.TryGetGuid(out var owner) && owner != user) return null;   // the platform says whose it is; it must be this person's
        float[] Three(string key, float fallback) => h.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Array && v.GetArrayLength() == 3 ? v.EnumerateArray().Select(x => x.TryGetSingle(out var f) && float.IsFinite(f) ? f : fallback).ToArray() : [fallback, fallback, fallback];
        var hud = new WornHud
        {
            AttachmentId = id, AvatarId = avatar, UserId = user, Name = h.TryGetProperty("name", out var n) ? n.GetString() ?? "HUD" : "HUD",
            Point = h.TryGetProperty("point", out var p) && HudPoints.PointOf(p.GetString()) is { } point ? point : "hud_center",
            Position = Three("position", 0), Rotation = Three("rotation", 0), Scale = Three("scale", 1),
            Visible = !h.TryGetProperty("visible", out var vis) || vis.ValueKind != JsonValueKind.False, Interactive = !h.TryGetProperty("interactive", out var it) || it.ValueKind != JsonValueKind.False
        };
        if (h.TryGetProperty("scripts", out var scripts) && scripts.ValueKind == JsonValueKind.Array)
        {
            var index = 0;
            foreach (var s in scripts.EnumerateArray().Take(32))
            {
                var source = s.TryGetProperty("source", out var src) ? src.GetString() ?? "" : ""; var name = s.TryGetProperty("name", out var sn) ? sn.GetString() ?? "script" : "script";
                var status = s.TryGetProperty("status", out var st) ? st.GetString() : "active";
                if (status == "quarantined" || source.Length == 0) { index++; continue; }
                var budget = s.TryGetProperty("instructionBudget", out var b) && b.TryGetInt32(out var bi) ? Math.Clamp(bi, 1, 10000) : 10000;
                hud.Scripts.Add(new ScriptDefinition(StableId(id, index, name), id, user, "HUD " + hud.Name + " · " + name, source, 1, budget, status == "paused"));
                index++;
            }
        }
        return hud;
    }

    private static Guid StableId(Guid attachment, int index, string name) { using var md5 = MD5.Create(); return new(md5.ComputeHash(Encoding.UTF8.GetBytes(attachment.ToString("N") + "/" + index + "/" + name))); }

    /// <summary>The world's scripts (from the platform) and the HUDs' scripts run together; a sync never drops one for the other.</summary>
    private void SyncAll()
    {
        _hudScriptIds.Clear(); foreach (var s in _huds.Values.SelectMany(h => h.Scripts)) _hudScriptIds.Add(s.Id);
        _host.Sync(_worldDefinitions.Concat(_huds.Values.SelectMany(h => h.Scripts)), _worldState);
    }

    private void Tell(WornHud hud, string name, Dictionary<string, object?> data)
    {
        if (name != "hud_attached" && !_host.Wants(hud.AttachmentId, name)) return;   // a HUD just started has not declared its functions yet: its first event waits in the queue behind on_start
        var who = _avatars.FirstOrDefault(a => a.AvatarId == hud.AvatarId);
        data["avatar_id"] = hud.AvatarId; data["avatar"] = new Dictionary<string, object?> { ["id"] = hud.AvatarId, ["name"] = who?.Name ?? "" };
        _host.HudEvent(hud.AttachmentId, name, data);
    }

    // ---- what scripts ask ------------------------------------------------------------------------------------------------------------------

    public HudPlacement? HudOf(ScriptDefinition script) => _huds.TryGetValue(script.ObjectId, out var h) && !h.Leaving ? new HudPlacement(h.AvatarId, h.Point, [.. h.Position], [.. h.Rotation], [.. h.Scale], h.Visible, h.Interactive) : null;

    public string? ChangeHud(ScriptDefinition script, string what, float[]? values, bool? flag)
    {
        if (!_huds.TryGetValue(script.ObjectId, out var hud) || hud.Leaving) return "not_hud";
        var second = Math.Floor(Now); hud.Rate = hud.Rate.Second == second ? (second, hud.Rate.Count + 1) : (second, 1);
        if (hud.Rate.Count > MaxHudChangesPerSecond) return "too_fast";
        switch (what)
        {
            case "position" when values is { Length: 3 }: hud.Position = values; break;
            case "rotation" when values is { Length: 3 }: hud.Rotation = values; break;
            case "scale" when values is { Length: 3 }: hud.Scale = values; break;
            case "visible": hud.Visible = flag == true; break;
            case "interactive": hud.Interactive = flag == true; break;
            case "detach": break;
            default: return "bad_change";
        }
        SendToAvatar?.Invoke(hud.AvatarId, JsonSerializer.Serialize(new { operation = "hud_object", attachmentId = hud.AttachmentId, change = what, values, flag }));
        return null;
    }

    public string? AttachToHud(ScriptDefinition script, Guid avatarId, string point)
    {
        if (_huds.ContainsKey(script.ObjectId)) return "already_hud";
        if (!_objects.TryGetValue(script.ObjectId, out var thing)) return "not_found";
        if (_avatars.FirstOrDefault(a => a.AvatarId == avatarId) is not { } avatar) return "not_here";
        if (thing.OwnerUserId != avatar.UserId) return "not_owner";   // only one's own object goes to one's own screen (it is taken into their inventory)
        if (_attachRequests.TryGetValue(script.Id, out var last) && Now - last < AttachRequestSeconds) return "too_fast";
        _attachRequests[script.Id] = Now;
        SendToAvatar?.Invoke(avatarId, JsonSerializer.Serialize(new { operation = "hud_attach_request", objectId = script.ObjectId, point, objectName = thing.Name, script = script.Name }));
        return null;
    }

    // ---- what the person did to a HUD -------------------------------------------------------------------------------------------------------

    /// <summary>{"hud_object":true, "attachmentId", "event": clicked | moved | visibility, ...} from the owner's game; nobody else's HUD can be named.</summary>
    private bool TryHudObjectEvent(AvatarPresence who, JsonElement root)
    {
        if (!root.TryGetProperty("hud_object", out var flag) || flag.ValueKind != JsonValueKind.True) return false;
        if (!root.TryGetProperty("attachmentId", out var a) || !Guid.TryParse(a.GetString(), out var id) || !_huds.TryGetValue(id, out var hud) || hud.AvatarId != who.AvatarId || hud.Leaving) { HudEventsRefused++; return true; }
        var second = Math.Floor(Now); hud.Rate = hud.Rate.Second == second ? (second, hud.Rate.Count + 1) : (second, 1);
        if (hud.Rate.Count > MaxHudEventsPerSecond) { HudEventsRefused++; return true; }
        float[]? Three(string key) => root.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Array && v.GetArrayLength() == 3 && v.EnumerateArray().All(x => x.TryGetSingle(out var f) && float.IsFinite(f) && Math.Abs(f) <= 36000f) ? v.EnumerateArray().Select(x => x.GetSingle()).ToArray() : null;
        float Num(string key) => root.TryGetProperty(key, out var v) && v.TryGetSingle(out var f) && float.IsFinite(f) ? Math.Clamp(f, -1e4f, 1e4f) : 0f;
        switch (root.TryGetProperty("event", out var e) ? e.GetString() : null)
        {
            case "clicked":
                if (!hud.Interactive) { HudEventsRefused++; return true; }
                var part = root.TryGetProperty("part", out var p) && p.TryGetInt32(out var pi) ? Math.Clamp(pi, 0, 499) : 0;
                var partName = root.TryGetProperty("partName", out var pn) && pn.ValueKind == JsonValueKind.String ? (pn.GetString() ?? "") : "";
                Tell(hud, "hud_clicked", new Dictionary<string, object?> { ["part"] = part, ["part_name"] = partName.Length > 60 ? partName[..60] : partName, ["x"] = (double)Num("x"), ["y"] = (double)Num("y"), ["button"] = root.TryGetProperty("button", out var bt) && bt.ValueKind == JsonValueKind.String && bt.GetString() == "right" ? "right" : "left" });
                break;
            case "moved":
                if (Three("position") is { } position && position.All(v => Math.Abs(v) <= HudPoints.MaxOffset)) hud.Position = position;
                if (Three("rotation") is { } rotation) hud.Rotation = rotation;
                if (Three("scale") is { } scale && scale.All(v => v >= ScriptHost.MinHudScale && v <= ScriptHost.MaxHudScale)) hud.Scale = scale;
                if (root.TryGetProperty("point", out var pt) && HudPoints.PointOf(pt.GetString()) is { } moved) hud.Point = moved;
                Tell(hud, "hud_position_changed", new Dictionary<string, object?> { ["point"] = HudPoints.ScriptName(hud.Point), ["position"] = Vec(hud.Position), ["rotation"] = Vec(hud.Rotation), ["scale"] = Vec(hud.Scale) });
                break;
            case "visibility":
                hud.Visible = root.TryGetProperty("visible", out var vis) && vis.ValueKind == JsonValueKind.True;
                Tell(hud, "hud_visibility_changed", new Dictionary<string, object?> { ["visible"] = hud.Visible });
                break;
            default: HudEventsRefused++; break;
        }
        return true;
    }

    private static Dictionary<string, object?> Vec(float[] v) => new() { ["x"] = (double)v[0], ["y"] = (double)v[1], ["z"] = (double)v[2] };

    /// <summary>A HUD hears as its owner does: whoever speaks within 20 m of the person wearing it.</summary>
    private bool HudHears(Guid attachmentId, AvatarPresence speaker)
    {
        if (!_huds.TryGetValue(attachmentId, out var hud) || hud.Leaving || _avatars.FirstOrDefault(a => a.AvatarId == hud.AvatarId) is not { } owner) return false;
        float dx = owner.X - speaker.X, dy = owner.Y - speaker.Y, dz = owner.Z - speaker.Z; return dx * dx + dy * dy + dz * dz <= 400f;
    }

    /// <summary>A HUD's script talks from where its owner stands, with the HUD's name.</summary>
    private bool SayFromHud(ScriptDefinition script, string text, float distance = 30f)
    {
        if (!_huds.TryGetValue(script.ObjectId, out var hud) || _avatars.FirstOrDefault(a => a.AvatarId == hud.AvatarId) is not { } who) return false;
        _say(hud.Name, new Vec3(who.X, who.Y, who.Z), text, distance); return true;
    }
}
