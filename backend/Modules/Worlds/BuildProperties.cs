using System.Text.Json;
using System.Text.Json.Nodes;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Platform;
using LifeVerse.Shared.Items;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Worlds;

/// <summary>
/// The "Geral" properties of an object that only its owner changes: what the owner and the next owner may do (Modify, Copy, Transfer), the group it is shared
/// with, what anyone may do with it, and whether it is for sale. Sharing and sale live inside the object's permissions JSON.
/// </summary>
public static class BuildSharing
{
    public static readonly string[] SaleTypes = ["none", "original", "copy", "contents"];
    public const int MaxPrice = 10_000_000;
    public static readonly string[] ClickActions = ["touch", "sit", "buy", "pay", "open", "zoom", "ignore", "none"];

    private static JsonObject Parse(string? json) { try { return JsonNode.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json) as JsonObject ?? new JsonObject(); } catch (JsonException) { return new JsonObject(); } }
    public static bool Flag(string? permissionsJson, string key) => Parse(permissionsJson)[key] is JsonValue v && v.TryGetValue<bool>(out var on) && on;
    public static bool AnyoneMove(string? permissionsJson) => Flag(permissionsJson, "anyoneMove");
    public static bool GroupShare(string? permissionsJson) => Flag(permissionsJson, "groupShare");
    /// <summary>"Exibir na busca": an object for sale that its owner lets the global search show (it only shows while it is on sale).</summary>
    public static bool ShowInSearch(string? permissionsJson) => Flag(permissionsJson, "showInSearch");
    public static string WithSearch(string? permissionsJson, bool? showInSearch)
    {
        if (showInSearch is not { } on) return permissionsJson ?? "{}";
        var root = Parse(permissionsJson); if (on) root["showInSearch"] = true; else root.Remove("showInSearch");
        return root.ToJsonString();
    }
    public static (string Type, int Price) Sale(string? permissionsJson)
    {
        var root = Parse(permissionsJson);
        var type = root["saleType"] is JsonValue t && t.TryGetValue<string>(out var s) && SaleTypes.Contains(s) ? s : "none";
        var price = root["salePrice"] is JsonValue p && p.TryGetValue<int>(out var n) ? Math.Clamp(n, 0, MaxPrice) : 0;
        return (type, price);
    }

    /// <summary>What a Pay click offers: the amount the window starts with (0 = none, the person types) and up to four quick buttons.</summary>
    public const int MaxPayQuick = 4;
    public static (int Default, int[] Quick) PayPrice(string? permissionsJson)
    {
        var root = Parse(permissionsJson);
        var d = root["payPrice"] is JsonValue p && p.TryGetValue<int>(out var n) ? Math.Clamp(n, 0, MaxPrice) : 0;
        var quick = root["payQuick"] is JsonArray a ? a.Select(x => x is JsonValue v && v.TryGetValue<int>(out var q) ? q : 0).Where(q => q > 0 && q <= MaxPrice).Take(MaxPayQuick).ToArray() : [];
        return (d, quick);
    }

    public static string WithPay(string? permissionsJson, int? payPrice, int[]? payQuick)
    {
        var root = Parse(permissionsJson);
        if (payPrice is { } d) { if (d > 0) root["payPrice"] = d; else root.Remove("payPrice"); }
        if (payQuick is { } q) { var list = q.Where(x => x > 0 && x <= MaxPrice).Distinct().Take(MaxPayQuick).ToArray(); if (list.Length > 0) root["payQuick"] = new JsonArray([.. list.Select(x => (JsonNode)JsonValue.Create(x)!)]); else root.Remove("payQuick"); }
        return root.ToJsonString();
    }

    public static string With(string? permissionsJson, bool? groupShare, bool? anyoneMove, bool? anyoneCopy, string? saleType, int? salePrice)
    {
        var root = Parse(permissionsJson);
        if (groupShare is { } g) root["groupShare"] = g;
        if (anyoneMove is { } m) root["anyoneMove"] = m;
        if (anyoneCopy is { } c) root["anyoneCopy"] = c;
        if (saleType is { } st) { root["saleType"] = st; if (st == "none") root.Remove("salePrice"); }
        if (salePrice is { } sp && (saleType ?? Sale(permissionsJson).Type) != "none") root["salePrice"] = sp;
        return root.ToJsonString();
    }
}

public static partial class BuildOperations
{
    /// <summary>Whether somebody who is not the owner may make this change: anyone may move/turn an object marked that way, and members of the group it is shared with may edit it.</summary>
    private static async Task<bool> SharedAccessAsync(LifeVerseDbContext db, BuildObject item, Guid actor, bool changesWhatItIs, CancellationToken ct)
    {
        if (BuildSharing.AnyoneMove(item.PermissionsJson) && !changesWhatItIs) return true;
        return BuildSharing.GroupShare(item.PermissionsJson) && item.GroupId is { } group && await db.GroupMembers.AsNoTracking().AnyAsync(m => m.GroupId == group && m.UserId == actor, ct);
    }

    private static async Task<IResult> PropertiesAsync(ServerBuildOperationRequest request, Island island, Guid actor, bool isAdmin, LifeVerseDbContext db, DateTimeOffset now, CancellationToken ct)
    {
        var ids = (request.ObjectIds ?? (request.ObjectId is { } one ? [one] : [])).Distinct().ToArray();
        if (ids.Length == 0 || ids.Length > 500 || request.Properties is not { ValueKind: JsonValueKind.Object } p) return Refuse(400, "invalid_operation");
        int? Int(string key) => p.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : null;
        bool? Flag(string key) => p.TryGetProperty(key, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;
        string? Text(string key) => p.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        var ownerRights = Int("ownerRights"); var nextRights = Int("nextOwnerRights"); var saleType = Text("saleType"); var price = Int("salePrice");
        var setGroup = p.TryGetProperty("groupId", out var groupElement); Guid? group = setGroup && groupElement.ValueKind == JsonValueKind.String && Guid.TryParse(groupElement.GetString(), out var parsedGroup) ? parsedGroup : null;
        var clickAction = Text("clickAction");
        var payPrice = Int("payPrice"); int[]? payQuick = p.TryGetProperty("payQuick", out var quickElement) && quickElement.ValueKind == JsonValueKind.Array ? [.. quickElement.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out _)).Select(e => e.GetInt32())] : null;
        if (payPrice is < 0 or > BuildSharing.MaxPrice || payQuick is not null && (payQuick.Length > BuildSharing.MaxPayQuick || payQuick.Any(q => q is < 1 or > BuildSharing.MaxPrice))) return Refuse(400, "invalid_price");
        if (clickAction is not null && !BuildSharing.ClickActions.Contains(clickAction)) return Refuse(400, "invalid_click_action");
        if (saleType is not null && !BuildSharing.SaleTypes.Contains(saleType)) return Refuse(400, "invalid_sale_type");
        if (price is < 0 or > BuildSharing.MaxPrice) return Refuse(400, "invalid_price");
        if (setGroup && groupElement.ValueKind != JsonValueKind.Null && group is null) return Refuse(400, "invalid_group");
        if (group is { } wanted && !await db.GroupMembers.AsNoTracking().AnyAsync(m => m.GroupId == wanted && m.UserId == actor, ct)) return Refuse(403, "not_group_member");

        var objects = await db.BuildObjects.Where(x => ids.Contains(x.Id) && x.IslandId == island.Id && x.DeletedAt == null).ToListAsync(ct);
        if (objects.Count != ids.Length) return Refuse(404, "not_found");
        foreach (var o in objects)
        {
            if (o.OwnerUserId != actor && !isAdmin) return Refuse(403, "not_owner", $"{o.Name}: not_owner");
            if (o.EditLocked) return Refuse(403, "object_protected");
            var newOwner = ownerRights is { } r ? ItemRights.Normalize(r) : o.OwnerRights;
            if ((newOwner & ~o.OwnerRights) != 0) return Refuse(403, "cannot_raise_rights");
            var newNext = ItemRights.Clamp(nextRights ?? o.NextOwnerRights, newOwner);
            var type = saleType ?? BuildSharing.Sale(o.PermissionsJson).Type;
            if (type == "copy" && !ItemRights.IsCopyable(newOwner)) return Refuse(403, "no_copy");
            if (type is "original" && !ItemRights.Has(newOwner, Right.Transfer)) return Refuse(403, "no_transfer");
            if (clickAction == "buy" && type == "none") return Refuse(409, "buy_needs_sale"); // the click would offer nothing
        }
        var changed = new List<BuildObject>();
        foreach (var o in objects)
        {
            var before = (o.OwnerRights, o.NextOwnerRights, o.GroupId, o.PermissionsJson, o.ClickAction);
            if (ownerRights is { } r2) o.OwnerRights = ItemRights.Normalize(r2);
            o.NextOwnerRights = ItemRights.Clamp(nextRights ?? o.NextOwnerRights, o.OwnerRights);
            if (setGroup) o.GroupId = group;
            o.PermissionsJson = BuildSharing.WithSearch(BuildSharing.WithPay(BuildSharing.With(o.PermissionsJson, Flag("groupShare"), Flag("anyoneMove"), Flag("anyoneCopy"), saleType, price), payPrice, payQuick), Flag("showInSearch"));
            if (clickAction is not null) o.ClickAction = clickAction;
            if (o.ClickAction == "buy" && BuildSharing.Sale(o.PermissionsJson).Type == "none") o.ClickAction = "touch"; // taking the object off sale takes the buy click with it
            if (before == (o.OwnerRights, o.NextOwnerRights, o.GroupId, o.PermissionsJson, o.ClickAction)) continue;
            o.Revision++; o.UpdatedAt = now; changed.Add(o);
            db.BuildOperations.Add(new BuildOperation { Id = Guid.NewGuid(), IslandId = island.Id, ObjectId = o.Id, ActorUserId = actor, Operation = "properties", PayloadJson = "{}", Revision = o.Revision, CreatedAt = now });
        }
        if (changed.Count > 0 && await TrySaveAsync(db, changed[0].Id, ct) is { } conflict) return conflict;
        return Results.Ok(new { operation = "properties", objects = changed.Select(BuildEndpoints.ToResponse).ToArray() });
    }
}
