using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Assets;
using LifeVerse.Shared.Avatar;
using LifeVerse.Shared.Items;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Inventory;

public sealed record TextItemCreateRequest(string Kind, string? Name, string? Text, Guid? FolderId, bool? InInventory);
public sealed record TextItemSaveRequest(string? Name, string Text);

/// <summary>What a script or a notecard holds, as the editor shows it.</summary>
public sealed record TextItemView(Guid? ItemId, Guid AssetId, string Name, string Kind, string Category, string Text, bool CanModify);

/// <summary>
/// Scripts and notecards as things of the inventory, like the Second Life viewer's "Novo script" and "Nova nota": a small text kept
/// through the same asset storage as every other item. Saving a change makes a new asset and points the item at it (as Second Life
/// does), so copies already given away or put in objects keep the text they had. A notecard (or script) made inside an object's
/// contents is an asset of its own with no inventory item; the contents only hold the reference.
/// </summary>
public static class TextItems
{
    public const int MaxBytes = 64 * 1024, MaxName = 120;
    public const string ScriptMime = "text/x-lua", NotecardMime = "text/plain", JsonMime = "application/json";
    public static readonly string[] Gestures = ["wave", "dance", "applaud", "point", "greet", "laugh", "sitfloor"];
    public const string DefaultScript = "-- Script novo: mude à vontade.\nfunction on_start(event)\n  object.set_text(\"Olá!\", \"#12F2E0\")\nend\n";

    public static string? CategoryOf(string? kind) => (kind ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "script" or "scripts" => "scripts", "notecard" or "notecards" or "nota" => "notecards", "gesture" or "gestures" or "gesto" => "gestures",
        "landmark" or "landmarks" or "marco" => "landmarks", "bodypart" or "bodyparts" or "parte" => "bodyparts",
        "callingcard" or "callingcards" or "cartao" or "cartão" => "callingcards", "material" or "materials" => "materials", "setting" or "settings" or "configuracao" or "configuração" => "settings",
        "tattoo" or "tattoos" or "tatuagem" => "tattoos", "alpha" or "alphas" or "alfa" => "alphas", "universal" or "universals" => "universals", _ => null
    };
    /// <summary>Whether the category is one of the small things this class keeps as text (a script, a note, or a gesture, landmark or body part kept as JSON).</summary>
    public static bool IsTextCategory(string? category) => category is "scripts" or "notecards" or "gestures" or "landmarks" or "bodyparts" or "callingcards" or "materials" or "settings" or "tattoos" or "alphas" or "universals";
    public static string KindOf(string category) => category switch
    {
        "scripts" => "script", "gestures" => "gesture", "landmarks" => "landmark", "bodyparts" => "bodypart", "callingcards" => "callingcard", "materials" => "material", "settings" => "setting", "tattoos" => "tattoo", "alphas" => "alpha", "universals" => "universal", _ => "notecard"
    };
    private static string MimeOf(string category) => category switch { "scripts" => ScriptMime, "notecards" => NotecardMime, _ => JsonMime };
    private static string DefaultName(string category) => category switch { "tattoos" => "Tatuagem nova", "alphas" => "Máscara alfa nova", "universals" => "Camada universal nova", "scripts" => "Script novo", "gestures" => "Gesto novo", "landmarks" => "Marco novo", "bodyparts" => "Parte do corpo nova", "callingcards" => "Cartão de contato", "materials" => "Material novo", "settings" => "Configuração nova", _ => "Nota nova" };
    private static string? DefaultText(string category) => category switch { "scripts" => DefaultScript, "notecards" => string.Empty, "gestures" => "{\"steps\":[{\"type\":\"animation\",\"id\":\"wave\"}]}", "bodyparts" => "{\"part\":\"shape\"}",
        "materials" => "{\"color\":\"#FFFFFF\",\"roughness\":0.5,\"metallic\":0}", "settings" => "{\"kind\":\"environment\",\"look\":{}}",
        "tattoos" => BodyLayerRules.Empty(BodyLayerRules.Tattoo), "alphas" => BodyLayerRules.Empty(BodyLayerRules.Alpha), "universals" => BodyLayerRules.Empty(BodyLayerRules.Universal), _ => null };

    private static readonly Regex Hex = new("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled), Trigger = new("^/[a-z0-9]{2,16}$", RegexOptions.Compiled);

    /// <summary>Null when the JSON of a gesture, landmark or body part holds what that kind needs (notes and scripts are free text).</summary>
    public static async Task<string?> CheckContentAsync(LifeVerseDbContext db, string category, string text, CancellationToken ct, Guid? actor = null, Guid? maker = null)
    {
        if (category is "scripts" or "notecards") return null;
        if (text.Length > 4096) return "text_too_long";
        JsonDocument document; try { document = JsonDocument.Parse(text); } catch (JsonException) { return "invalid_json"; }
        using (document)
        {
            var root = document.RootElement; if (root.ValueKind != JsonValueKind.Object) return "invalid_json";
            switch (category)
            {
                case "gestures": return CheckGesture(root);
                case "bodyparts": return CheckBodyPart(root);
                case "callingcards": return await CheckCallingCardAsync(db, root, ct);
                case "materials": return actor is { } who && await LifeVerse.Api.Modules.Assets.MaterialAssets.ValidateAsync(db, who, text, null, ct) is null ? null : "invalid_material";
                case "settings": return CheckSetting(root);
                case "tattoos" or "alphas" or "universals":
                    if (BodyLayerRules.Check(text, BodyLayerRules.KindOfCategory(category)) is { } badLayer) return badLayer;
                    return actor is { } wearer ? await LifeVerse.Api.Modules.Users.AvatarSkin.CheckAssetsAsync(db, wearer, BodyLayerRules.Assets([BodyLayerRules.Read(text)!]), ct, maker) : null;
                default: return await CheckLandmarkAsync(db, root, ct);
            }
        }
    }

    private static string? CheckGesture(JsonElement root)
    {
        if (root.TryGetProperty("trigger", out var trigger) && trigger.ValueKind != JsonValueKind.Null && (trigger.ValueKind != JsonValueKind.String || !Trigger.IsMatch(trigger.GetString() ?? string.Empty))) return "invalid_trigger";
        if (!root.TryGetProperty("steps", out var steps) || steps.ValueKind != JsonValueKind.Array || steps.GetArrayLength() is < 1 or > 10) return "invalid_steps";
        foreach (var step in steps.EnumerateArray())
        {
            if (step.ValueKind != JsonValueKind.Object || !step.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String) return "invalid_steps";
            switch (type.GetString())
            {
                case "animation": if (!step.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String || !Gestures.Contains(id.GetString())) return "invalid_animation"; break;
                case "chat": if (!step.TryGetProperty("text", out var say) || say.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(say.GetString()) || say.GetString()!.Length > 200) return "invalid_chat"; break;
                case "wait": if (!step.TryGetProperty("seconds", out var wait) || !wait.TryGetDouble(out var seconds) || double.IsNaN(seconds) || seconds < .1 || seconds > 10) return "invalid_wait"; break;
                default: return "invalid_steps";
            }
        }
        return null;
    }

    private static string? CheckBodyPart(JsonElement root)
    {
        if (!root.TryGetProperty("part", out var part) || part.ValueKind != JsonValueKind.String) return "invalid_part";
        string? Color() => root.TryGetProperty("color", out var c) && c.ValueKind == JsonValueKind.String && Hex.IsMatch(c.GetString() ?? string.Empty) ? null : "invalid_color";
        switch (part.GetString())
        {
            case "shape":
                foreach (var (name, ranges) in new[] { ("body", AvatarRules.BodyRanges), ("face", AvatarRules.FaceRanges) })
                    if (root.TryGetProperty(name, out var sliders) && AvatarRules.CheckSettings(sliders.GetRawText(), ranges) is { } problem) return problem;
                return null;
            case "hair": return root.TryGetProperty("style", out var style) && style.ValueKind == JsonValueKind.String && AvatarRules.HairStyles.Contains(style.GetString()) ? (root.TryGetProperty("color", out _) ? Color() : null) : "invalid_style";
            case "skin": return Color() ?? (root.TryGetProperty("settings", out var skin) ? (skin.ValueKind == JsonValueKind.Object ? SkinRules.Check(skin.GetRawText()) : "invalid_skin") : null);
            case "eyes": return Color();
            default: return "invalid_part";
        }
    }

    /// <summary>A calling card points at a person who exists (as in the Second Life viewer, a card per friend; opening it shows their profile).</summary>
    private static async Task<string?> CheckCallingCardAsync(LifeVerseDbContext db, JsonElement root, CancellationToken ct)
    {
        if (!root.TryGetProperty("userId", out var user) || user.ValueKind != JsonValueKind.String || !Guid.TryParse(user.GetString(), out var userId)) return "invalid_person";
        return await db.Users.AsNoTracking().AnyAsync(u => u.Id == userId && u.DeletedAt == null, ct) ? null : "invalid_person";
    }

    /// <summary>A personal setting kept as an item: for now the look of the sky and light (the same settings an island's environment takes), applied only for the person.</summary>
    private static string? CheckSetting(JsonElement root)
    {
        if (!root.TryGetProperty("kind", out var kind) || kind.ValueKind != JsonValueKind.String || kind.GetString() != "environment") return "invalid_setting";
        if (!root.TryGetProperty("look", out var look)) return "invalid_setting";
        return LifeVerse.Api.Modules.Worlds.IslandEnvironmentManagement.Check(look).Json is null ? "invalid_setting" : null;
    }

    private static async Task<string?> CheckLandmarkAsync(LifeVerseDbContext db, JsonElement root, CancellationToken ct)
    {
        if (!root.TryGetProperty("islandId", out var island) || island.ValueKind != JsonValueKind.String || !Guid.TryParse(island.GetString(), out var islandId)) return "invalid_island";
        foreach (var axis in new[] { "x", "y", "z" }) if (!root.TryGetProperty(axis, out var v) || !v.TryGetDouble(out var d) || !double.IsFinite(d) || Math.Abs(d) > 5000) return "invalid_position";
        if (root.TryGetProperty("note", out var note) && note.ValueKind != JsonValueKind.Null && (note.ValueKind != JsonValueKind.String || note.GetString()!.Length > 200)) return "invalid_note";
        return await db.Islands.AnyAsync(i => i.Id == islandId && i.DeletedAt == null, ct) ? null : "invalid_island";
    }

    /// <summary>The name as kept, or null when it cannot be used (empty is replaced by the default name).</summary>
    public static string? CleanName(string? name, string category)
    {
        var clean = (name ?? string.Empty).Trim(); if (clean.Length == 0) return DefaultName(category);
        return clean.Length > MaxName || clean.Any(char.IsControl) ? null : clean;
    }

    /// <summary>Null when the text can be kept.</summary>
    public static string? CheckText(string? text) => text is null ? null : text.Contains('\0') ? "invalid_text" : Encoding.UTF8.GetByteCount(text) > MaxBytes ? "text_too_long" : null;

    private static async Task<Asset> StoreAsync(LifeVerseDbContext db, AssetStorageService storage, Guid owner, Guid creator, string name, string category, string text, DateTimeOffset now, CancellationToken ct)
    {
        var bytes = Encoding.UTF8.GetBytes(text); var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        var asset = new Asset { Id = Guid.NewGuid(), OwnerUserId = owner, CreatorUserId = creator, Name = name, Category = category, LicenseJson = "{\"source\":\"text-item\"}", Status = "ready", CreatedAt = now, UpdatedAt = now };
        var key = await storage.PutAsync(owner, hash, bytes, ct);
        db.Assets.Add(asset);
        db.AssetVersions.Add(new AssetVersion { Id = Guid.NewGuid(), AssetId = asset.Id, Version = 1, ContentHash = hash, StorageKey = key, MimeType = MimeOf(category), ByteSize = bytes.Length, ValidationJson = "{}", CreatedAt = now });
        return asset;
    }

    /// <summary>A new script or notecard: in the inventory (an item, in the folder asked for) or only as an asset for an object's contents.</summary>
    public static async Task<InventoryOutcome> CreateAsync(LifeVerseDbContext db, AssetStorageService storage, Guid owner, TextItemCreateRequest request, long quota, DateTimeOffset now, CancellationToken ct)
    {
        if (CategoryOf(request.Kind) is not { } category) return InventoryOutcome.Fail("invalid_kind");
        if (CleanName(request.Name, category) is not { } name) return InventoryOutcome.Fail("invalid_name");
        var text = request.Text ?? DefaultText(category); if (text is null) return InventoryOutcome.Fail("invalid_text"); if (CheckText(text) is { } bad) return InventoryOutcome.Fail(bad);
        if (await CheckContentAsync(db, category, text, ct, owner) is { } badContent) return InventoryOutcome.Fail(badContent);
        var inInventory = request.InInventory != false;
        if (inInventory)
        {
            if (request.FolderId is { } folder && !await db.InventoryFolders.AnyAsync(f => f.Id == folder && f.OwnerUserId == owner && f.DeletedAt == null, ct)) return InventoryOutcome.Fail("not_found");
            if (request.FolderId is { } typed && await db.InventoryFolders.AsNoTracking().Where(f => f.Id == typed).Select(f => f.SystemType).FirstOrDefaultAsync(ct) is { } system
                && system.StartsWith(SystemFolders.ClothingPrefix, StringComparison.Ordinal) && system != SystemFolders.ClothingKeyOf(category)) return InventoryOutcome.Fail("wrong_clothing_type");
            if (await db.InventoryItems.CountAsync(i => i.OwnerUserId == owner && i.DeletedAt == null, ct) >= ItemTransfers.MaxItemsPerPerson) return InventoryOutcome.Fail("inventory_full");
        }
        if (!await InventoryStorage.FitsAsync(db, owner, Encoding.UTF8.GetByteCount(text), quota, ct)) return InventoryOutcome.Fail("storage_full");
        var asset = await StoreAsync(db, storage, owner, owner, name, category, text, now, ct);
        InventoryItem? item = null;
        if (inInventory) { item = new InventoryItem { Id = Guid.NewGuid(), OwnerUserId = owner, AssetId = asset.Id, FolderId = request.FolderId, DisplayName = name, Origin = "created", CreatedAt = now, UpdatedAt = now }; db.InventoryItems.Add(item); }
        await db.SaveChangesAsync(ct);
        return InventoryOutcome.Done(new TextItemView(item?.Id, asset.Id, name, KindOf(category), category, text, true));
    }

    private static async Task<string?> ReadTextAsync(LifeVerseDbContext db, AssetStorageService storage, Asset asset, CancellationToken ct)
    {
        var version = await db.AssetVersions.AsNoTracking().SingleOrDefaultAsync(v => v.AssetId == asset.Id && v.Version == asset.CurrentVersion, ct);
        if (version is null || (version.MimeType is not (ScriptMime or NotecardMime or JsonMime))) return null;
        await using var stream = await storage.OpenReadAsync(version.StorageKey, ct); if (stream is null) return null;
        using var reader = new StreamReader(stream, Encoding.UTF8); return await reader.ReadToEndAsync(ct);
    }

    private static async Task<(InventoryItem? Item, Asset? Asset)> MineAsync(LifeVerseDbContext db, Guid user, Guid itemId, bool tracking, CancellationToken ct)
    {
        var items = tracking ? db.InventoryItems : db.InventoryItems.AsNoTracking();
        var item = await items.SingleOrDefaultAsync(i => i.Id == itemId && i.OwnerUserId == user && i.DeletedAt == null && i.Status == "active", ct); if (item is null) return (null, null);
        var asset = await db.Assets.AsNoTracking().SingleOrDefaultAsync(a => a.Id == item.AssetId && a.DeletedAt == null && (a.Category == "scripts" || a.Category == "notecards" || a.Category == "gestures" || a.Category == "landmarks" || a.Category == "bodyparts" || a.Category == "callingcards" || a.Category == "materials" || a.Category == "settings" || a.Category == "tattoos" || a.Category == "alphas" || a.Category == "universals"), ct);
        return (item, asset);
    }

    /// <summary>Opens a script or notecard of the person's inventory. A notecard is always readable by whoever holds it; a script only when it may be modified (its source is what the Modify right protects).</summary>
    public static async Task<InventoryOutcome> ReadAsync(LifeVerseDbContext db, AssetStorageService storage, Guid user, Guid itemId, CancellationToken ct)
    {
        var (item, asset) = await MineAsync(db, user, itemId, false, ct); if (item is null || asset is null) return InventoryOutcome.Fail("not_found");
        if (asset.Category == "scripts" && !ContentRules.CanReadSource(ContentKind.Script, item.OwnerRights)) return InventoryOutcome.Fail("no_modify");
        var text = await ReadTextAsync(db, storage, asset, ct); if (text is null) return InventoryOutcome.Fail("missing_data");
        return InventoryOutcome.Done(new TextItemView(item.Id, asset.Id, item.DisplayName, KindOf(asset.Category), asset.Category, text, ItemRights.Has(item.OwnerRights, Right.Modify)));
    }

    /// <summary>Saves a changed text (and name): a new asset for this item only, which needs the Modify right.</summary>
    public static async Task<InventoryOutcome> SaveAsync(LifeVerseDbContext db, AssetStorageService storage, Guid user, Guid itemId, TextItemSaveRequest request, long quota, DateTimeOffset now, CancellationToken ct)
    {
        var (item, asset) = await MineAsync(db, user, itemId, true, ct); if (item is null || asset is null) return InventoryOutcome.Fail("not_found");
        if (!ItemRights.Has(item.OwnerRights, Right.Modify)) return InventoryOutcome.Fail("no_modify");
        if (CleanName(request.Name ?? item.DisplayName, asset.Category) is not { } name) return InventoryOutcome.Fail("invalid_name");
        var text = request.Text ?? string.Empty; if (CheckText(text) is { } bad) return InventoryOutcome.Fail(bad);
        if (await CheckContentAsync(db, asset.Category, text, ct, user, asset.CreatorUserId) is { } badContent) return InventoryOutcome.Fail(badContent);
        if (!await InventoryStorage.FitsAsync(db, user, Encoding.UTF8.GetByteCount(text), quota, ct)) return InventoryOutcome.Fail("storage_full");
        var saved = await StoreAsync(db, storage, user, asset.CreatorUserId, name, asset.Category, text, now, ct);
        item.AssetId = saved.Id; item.DisplayName = name; item.UpdatedAt = now; item.LastUsedAt = now; item.Revision++;
        if (BodyLayerRules.IsLayerCategory(saved.Category)) await LifeVerse.Api.Modules.Users.BodyLayers.RefreshAsync(db, user, item.Id, name, text, now, ct);   // a worn layer shows the change at once
        await db.SaveChangesAsync(ct);
        return InventoryOutcome.Done(new TextItemView(item.Id, saved.Id, name, KindOf(saved.Category), saved.Category, text, true));
    }

    /// <summary>
    /// Opens a notecard by its asset: one the person made or holds, or one in the contents of an object of an island they may build on
    /// (what the Conteúdo tab opens). Scripts are not read this way: an object's scripts have their own editor.
    /// </summary>
    public static async Task<InventoryOutcome> ReadAssetAsync(LifeVerseDbContext db, AssetStorageService storage, Guid user, Guid assetId, Guid? islandId, Guid? objectId, CancellationToken ct)
    {
        var asset = await db.Assets.AsNoTracking().SingleOrDefaultAsync(a => a.Id == assetId && a.DeletedAt == null && a.Category == "notecards", ct); if (asset is null) return InventoryOutcome.Fail("not_found");
        var allowed = asset.OwnerUserId == user || await db.InventoryItems.AsNoTracking().AnyAsync(i => i.OwnerUserId == user && i.AssetId == assetId && i.DeletedAt == null && i.Status == "active", ct);
        if (!allowed && islandId is { } island && objectId is { } objectKey)
        {
            var target = await db.BuildObjects.AsNoTracking().Where(o => o.Id == objectKey && o.IslandId == island && o.DeletedAt == null).Select(o => new { o.ContentJson }).SingleOrDefaultAsync(ct);
            allowed = target is not null && ContentAssets.AssetIds(target.ContentJson).Contains(assetId) && await CanBuildAsync(db, island, user, ct);
        }
        if (!allowed) return InventoryOutcome.Fail("not_found");
        var text = await ReadTextAsync(db, storage, asset, ct); if (text is null) return InventoryOutcome.Fail("missing_data");
        return InventoryOutcome.Done(new TextItemView(null, asset.Id, asset.Name, "notecard", asset.Category, text, asset.OwnerUserId == user));
    }

    private static async Task<bool> CanBuildAsync(LifeVerseDbContext db, Guid islandId, Guid user, CancellationToken ct) =>
        await db.Islands.AnyAsync(i => i.Id == islandId && i.DeletedAt == null && i.OwnerUserId == user, ct)
        || await db.IslandPermissions.AnyAsync(p => p.IslandId == islandId && p.UserId == user && p.RevokedAt == null && (p.Permission == "edit" || p.Permission == "build" || p.Permission == "admin"), ct);

    /// <summary>The text of a script of the person's inventory for putting it in an object: it must be theirs, copyable (the inventory keeps it) and modifiable (an object's scripts can be read by whoever builds there).</summary>
    public static async Task<(string? Name, string? Source, string? Error)> ScriptForObjectAsync(LifeVerseDbContext db, AssetStorageService storage, Guid user, Guid itemId, CancellationToken ct)
    {
        var (item, asset) = await MineAsync(db, user, itemId, false, ct); if (item is null || asset is null || asset.Category != "scripts") return (null, null, "not_found");
        if (!ItemRights.Has(item.OwnerRights, Right.Copy)) return (null, null, "no_copy");
        if (!ItemRights.Has(item.OwnerRights, Right.Modify)) return (null, null, "no_modify");
        var text = await ReadTextAsync(db, storage, asset, ct); return text is null ? (null, null, "missing_data") : (item.DisplayName, text, null);
    }

    // ---- endpoints -------------------------------------------------------------------------------------------------------------

    public static IEndpointRouteBuilder MapTextItemEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/inventory/text-items").WithTags("Inventory").RequireAuthorization().RequireRateLimiting("social").AddEndpointFilter(InventoryEndpoints.StaleToConflict);
        group.MapPost("", async (TextItemCreateRequest request, HttpContext context, LifeVerseDbContext db, AssetStorageService storage, IConfiguration configuration, TimeProvider clock, CancellationToken ct) =>
            !TryUser(context, out var me) ? Results.Unauthorized() : Respond(await CreateAsync(db, storage, me, request, InventoryStorage.QuotaOf(configuration), clock.GetUtcNow(), ct), created: true));
        group.MapGet("/{itemId:guid}", async (Guid itemId, HttpContext context, LifeVerseDbContext db, AssetStorageService storage, CancellationToken ct) =>
            !TryUser(context, out var me) ? Results.Unauthorized() : Respond(await ReadAsync(db, storage, me, itemId, ct)));
        group.MapPut("/{itemId:guid}", async (Guid itemId, TextItemSaveRequest request, HttpContext context, LifeVerseDbContext db, AssetStorageService storage, IConfiguration configuration, TimeProvider clock, CancellationToken ct) =>
            !TryUser(context, out var me) ? Results.Unauthorized() : Respond(await SaveAsync(db, storage, me, itemId, request, InventoryStorage.QuotaOf(configuration), clock.GetUtcNow(), ct)));
        endpoints.MapGet("/api/v1/inventory/text-assets/{assetId:guid}", async (Guid assetId, Guid? islandId, Guid? objectId, HttpContext context, LifeVerseDbContext db, AssetStorageService storage, CancellationToken ct) =>
            !TryUser(context, out var me) ? Results.Unauthorized() : Respond(await ReadAssetAsync(db, storage, me, assetId, islandId, objectId, ct))).WithTags("Inventory").RequireAuthorization();
        return endpoints;
    }

    private static bool TryUser(HttpContext context, out Guid id) => Guid.TryParse(context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out id);

    private static IResult Respond(InventoryOutcome outcome, bool created = false) => outcome.Ok
        ? (created && outcome.Data is TextItemView view ? Results.Created(view.ItemId is { } id ? $"/api/v1/inventory/text-items/{id}" : $"/api/v1/inventory/text-assets/{view.AssetId}", view) : Results.Ok(outcome.Data))
        : outcome.Error switch
        {
            "not_found" => Results.NotFound(new { error = outcome.Error }),
            "no_modify" or "no_copy" => Results.Json(new { error = outcome.Error }, statusCode: StatusCodes.Status403Forbidden),
            "inventory_full" or "storage_full" => Results.Conflict(new { error = outcome.Error }),
            "missing_data" => Results.Problem(statusCode: 502, title: "The stored text could not be read."),
            _ => Results.BadRequest(new { error = outcome.Error })
        };
}
