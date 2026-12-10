using LifeVerse.Api.Modules.Assets.Uploads;
using LifeVerse.Api.Modules.Inventory;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text.Json;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Worlds;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Assets;

public sealed record AssetPermissionRequest(Guid? UserId, Guid? GroupId, string PrincipalType, string Flags);
public sealed record InventoryFolderRequest(string Name, Guid? ParentId);
public sealed record InventoryItemUpdateRequest(string? DisplayName, Guid? FolderId, bool? IsFavorite = null, bool? ClearFolder = null);
public sealed record PlaceAssetRequest(Guid IslandId, float PositionX, float PositionY, float PositionZ, float RotationX, float RotationY, float RotationZ);
public sealed record EquipAssetRequest(string Slot);

public static class AssetEndpoints
{
    public static IEndpointRouteBuilder MapAssetEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapUploadEndpoints();
        endpoints.MapMeshAssetEndpoints();
        endpoints.MapInventoryOrganizerEndpoints();
        var assets = endpoints.MapGroup("/api/v1/assets").WithTags("Assets").RequireAuthorization(); assets.MapPost("/upload", UploadAsync).DisableAntiforgery().RequireRateLimiting("upload"); assets.MapGet("/{assetId:guid}/download", DownloadAsync); assets.MapPost("/{assetId:guid}/permissions", GrantPermissionAsync); assets.MapPut("/{assetId:guid}/collision", AssetCollision.SetAsync);
        var inventory = endpoints.MapGroup("/api/v1/inventory").WithTags("Inventory").RequireAuthorization().AddEndpointFilter(InventoryEndpoints.StaleToConflict); inventory.MapPatch("/items/{itemId:guid}", UpdateItemAsync); inventory.MapPost("/items/{itemId:guid}/favorite", FavoriteAsync); inventory.MapDelete("/items/{itemId:guid}/favorite", UnfavoriteAsync); inventory.MapDelete("/items/{itemId:guid}", DeleteItemAsync); inventory.MapPost("/items/{itemId:guid}/restore", RestoreItemAsync); inventory.MapPost("/items/{itemId:guid}/copy", CopyItemAsync); inventory.MapPost("/items/{itemId:guid}/place", PlaceAsync); inventory.MapPost("/items/{itemId:guid}/equip", EquipAsync);
        return endpoints;
    }

    private static async Task<IResult> UploadAsync(HttpRequest request, HttpContext context, LifeVerseDbContext db, AssetStorageService storage, TimeProvider clock, CancellationToken ct)
    {
        if (!TryUser(context, out var owner)) return Results.Unauthorized(); var form = await request.ReadFormAsync(ct); var file = form.Files.GetFile("file"); var category = form["category"].ToString().Trim().ToLowerInvariant(); var allowedCategories = UploadPaths.Categories;
        if (file is null) return Results.BadRequest(new { error = "missing_file", detail = "The upload did not contain a file field." });
        if (file.Length == 0) return Results.BadRequest(new { error = "empty_file", detail = "Empty files are not accepted." });
        if (file.Length > 100 * 1024 * 1024) return Results.BadRequest(new { error = "file_too_large", detail = "The file exceeds the 100 MB limit." });
        if (!allowedCategories.Contains(category)) return Results.BadRequest(new { error = "invalid_category", detail = "The upload category is not supported." });
        await using var input = file.OpenReadStream(); using var memory = new MemoryStream(); await input.CopyToAsync(memory, ct);
        var configuration = context.RequestServices.GetService<IConfiguration>(); var now = clock.GetUtcNow(); var upload = new UploadInput(owner, UploadPaths.Asset, category, file.FileName, memory.ToArray());
        if (await UploadService.PriceGateAsync(db, UploadPrices.From(configuration), upload, ct) is { } priced) return Results.Json(priced.Body, statusCode: priced.Status);
        var stored = await UploadStores.AssetAsync(db, storage, upload, now, InventoryStorage.QuotaOf(configuration), ct);
        await UploadService.RememberAsync(db, upload, stored.Ok, stored.Error, stored.AssetId, stored.ItemId, now);
        if (stored.Error == "invalid_file") return Results.ValidationProblem(new Dictionary<string, string[]> { ["file"] = [stored.Detail] });
        return stored.Status == StatusCodes.Status201Created ? Results.Created($"/api/v1/assets/{stored.AssetId}", stored.Body) : Results.Json(stored.Body, statusCode: stored.Status);
    }



    /// <summary>Renames an item, moves it to a folder or marks it a favourite. It runs under the person's inventory lock, so a folder cannot go to the bin between the check and the move.</summary>
    internal static async Task<IResult> UpdateItemAsync(Guid itemId, InventoryItemUpdateRequest request, HttpContext context, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (!TryUser(context, out var owner)) return Results.Unauthorized();
        return Locked(await InventoryOrganizer.LockedAsync(db, owner, ct, async () =>
        {
            var item = await db.InventoryItems.SingleOrDefaultAsync(x => x.Id == itemId && x.OwnerUserId == owner && x.DeletedAt == null && x.Status == "active", ct); if (item is null) return InventoryOutcome.Fail("not_found");
            if (request.DisplayName is not null) item.DisplayName = request.DisplayName.Trim()[..Math.Min(request.DisplayName.Trim().Length, 160)];
            if (request.FolderId is not null || request.ClearFolder == true) { if (request.FolderId is { } target && !await InventoryOrganizer.OwnFolderAsync(db, owner, target, ct)) return InventoryOutcome.Fail("not_found"); item.FolderId = request.FolderId; }
            if (request.IsFavorite is not null) item.IsFavorite = request.IsFavorite.Value; item.UpdatedAt = clock.GetUtcNow();
            var changed = db.Entry(item).Properties.Where(p => p.IsModified && p.Metadata.Name is "DisplayName" or "FolderId").Select(p => $"{p.Metadata.Name}: {p.OriginalValue} -> {p.CurrentValue}").ToList();
            if (changed.Count > 0) ItemRightsService.Audit(db, owner, "update", "ok", item.Id, item.AssetId, owner, null, string.Join("; ", changed), item.UpdatedAt);
            await db.SaveChangesAsync(ct); return InventoryOutcome.Done(item);
        }));
    }

    /// <summary>The answer of an item change made under the inventory lock: the item, 404, or 409 when somebody changed it at the same moment.</summary>
    private static IResult Locked(InventoryOutcome outcome) => outcome.Ok ? Results.Ok((InventoryItem)outcome.Data!) : outcome.Error == "not_found" ? Results.NotFound() : Results.Conflict(new { error = outcome.Error });
    private static async Task<IResult> FavoriteAsync(Guid itemId, HttpContext context, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct) => await SetFavoriteAsync(itemId, true, context, db, clock, ct);
    private static async Task<IResult> UnfavoriteAsync(Guid itemId, HttpContext context, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct) => await SetFavoriteAsync(itemId, false, context, db, clock, ct);
    private static async Task<IResult> SetFavoriteAsync(Guid itemId, bool value, HttpContext context, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct) { if (!TryUser(context, out var owner)) return Results.Unauthorized(); var item = await db.InventoryItems.SingleOrDefaultAsync(x => x.Id == itemId && x.OwnerUserId == owner && x.DeletedAt == null && x.Status == "active", ct); if (item is null) return Results.NotFound(); item.IsFavorite = value; item.UpdatedAt = clock.GetUtcNow(); await db.SaveChangesAsync(ct); return Results.Ok(new { itemId, favorite = value }); }
    internal static async Task<IResult> DeleteItemAsync(Guid itemId, HttpContext context, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct) { if (!TryUser(context, out var owner)) return Results.Unauthorized(); var item = await db.InventoryItems.SingleOrDefaultAsync(x => x.Id == itemId && x.OwnerUserId == owner && x.DeletedAt == null && x.Status == "active", ct); if (item is null) return Results.NotFound(); item.DeletedAt = clock.GetUtcNow(); ItemRightsService.Audit(db, owner, "delete", "ok", item.Id, item.AssetId, owner, null, $"to the bin from folder {item.FolderId?.ToString() ?? "top"}", item.DeletedAt.Value); await db.SaveChangesAsync(ct); return Results.NoContent(); }
    /// <summary>Brings an item back from the bin into its folder (or, when the folder is gone, the folder of its kind), under the person's inventory lock like the folder operations.</summary>
    internal static async Task<IResult> RestoreItemAsync(Guid itemId, HttpContext context, LifeVerseDbContext db, CancellationToken ct)
    {
        if (!TryUser(context, out var owner)) return Results.Unauthorized();
        return Locked(await InventoryOrganizer.LockedAsync(db, owner, ct, async () =>
        {
            var item = await db.InventoryItems.SingleOrDefaultAsync(x => x.Id == itemId && x.OwnerUserId == owner && x.Status == "active", ct); if (item is null) return InventoryOutcome.Fail("not_found"); // an item used up by placing it in the world is not in the bin: it cannot be brought back
            item.DeletedAt = null; item.DeletedWithFolderId = null;
            if (item.FolderId is { } at && !await InventoryOrganizer.OwnFolderAsync(db, owner, at, ct)) item.FolderId = null; // its folder is gone: back to the top level, which puts it in the system folder of its kind
            item.UpdatedAt = DateTimeOffset.UtcNow; ItemRightsService.Audit(db, owner, "restore", "ok", item.Id, item.AssetId, owner, null, $"back from the bin into {item.FolderId?.ToString() ?? "the folder of its kind"}", item.UpdatedAt);
            await db.SaveChangesAsync(ct); return InventoryOutcome.Done(item);
        }));
    }
    private static async Task<IResult> CopyItemAsync(Guid itemId, HttpContext context, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct) { if (!TryUser(context, out var owner)) return Results.Unauthorized(); var result = await ItemTransfers.CopyAsync(db, owner, itemId, clock.GetUtcNow(), ct); return result.Ok ? Results.Ok(result.Item) : result.Error switch { "not_found" => Results.NotFound(), "inventory_full" => Results.Conflict(new { error = result.Error }), _ => Results.Json(new { error = result.Error }, statusCode: StatusCodes.Status403Forbidden) }; }
    private static async Task<IResult> GrantPermissionAsync(Guid assetId, AssetPermissionRequest request, HttpContext context, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct) { if (!TryUser(context, out var owner)) return Results.Unauthorized(); var asset = await db.Assets.SingleOrDefaultAsync(x => x.Id == assetId && x.OwnerUserId == owner && x.DeletedAt == null, ct); if (asset is null) return Results.NotFound(); if (request.PrincipalType is not ("user" or "group") || request.Flags.Length > 256) return Results.BadRequest(); var permission = new AssetPermission { Id = Guid.NewGuid(), AssetId = assetId, UserId = request.UserId, GroupId = request.GroupId, PrincipalType = request.PrincipalType, Flags = request.Flags.ToLowerInvariant(), CreatedAt = clock.GetUtcNow() }; db.AssetPermissions.Add(permission); await db.SaveChangesAsync(ct); return Results.Ok(permission); }
    private static async Task<IResult> DownloadAsync(Guid assetId, HttpContext context, LifeVerseDbContext db, AssetStorageService storage, CancellationToken ct) { if (!TryUser(context, out var owner)) return Results.Unauthorized(); var asset = await db.Assets.AsNoTracking().SingleOrDefaultAsync(x => x.Id == assetId && x.DeletedAt == null, ct); if (asset is null) return Results.NotFound(); if (asset.OwnerUserId != owner && !await db.AssetPermissions.AnyAsync(x => x.AssetId == assetId && x.UserId == owner && x.RevokedAt == null && (x.Flags.Contains("use") || x.Flags.Contains("copy")), ct) && !await InventoryLibrary.ReadableAsync(db, owner, assetId, ct)) return Results.Forbid(); /* the Library is public: its things, and the copies taken from it, can be read */ var wanted = asset.OwnerUserId == owner && int.TryParse(context.Request.Query["version"], out var asked) ? asked : asset.CurrentVersion; /* the creator can fetch any of the versions */ var version = await db.AssetVersions.AsNoTracking().SingleOrDefaultAsync(x => x.AssetId == assetId && x.Version == wanted, ct); if (version is null) return Results.NotFound(); var level = context.Request.Query["level"].ToString(); var (picked, wrong) = await AssetLevels.PickAsync(db, version, level, ct); /* a lighter level of a model, under the same permissions */ if (picked is null) return wrong == "bad_level" ? Results.BadRequest(new { error = wrong }) : Results.NotFound(); var stream = await storage.OpenReadAsync(picked.StorageKey, ct); return stream is null ? Results.NotFound() : Results.File(stream, picked.MimeType, asset.Name + (level.Length == 0 ? Path.GetExtension(version.StorageKey) : ".glb")); }
    internal static async Task<IResult> EquipAsync(Guid itemId, EquipAssetRequest request, HttpContext context, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct) { if (!TryUser(context, out var owner)) return Results.Unauthorized(); var item = await db.InventoryItems.AsNoTracking().SingleOrDefaultAsync(x => x.Id == itemId && x.OwnerUserId == owner && x.DeletedAt == null && x.Status == "active", ct); if (item is null) return Results.NotFound(); var avatar = await db.Avatars.Include(x => x.EquippedItems).SingleOrDefaultAsync(x => x.UserId == owner, ct); if (avatar is null) return Results.NotFound(); var slot = request.Slot.Trim().ToLowerInvariant(); var existing = avatar.EquippedItems.SingleOrDefault(x => x.Slot == slot); if (existing is null) db.EquippedItems.Add(new EquippedItem { Id = Guid.NewGuid(), AvatarId = avatar.Id, Slot = slot, ItemKey = $"asset:{item.AssetId}", TintColor = "#FFFFFF", EquippedAt = clock.GetUtcNow() }); else { existing.ItemKey = $"asset:{item.AssetId}"; existing.EquippedAt = clock.GetUtcNow(); } await db.SaveChangesAsync(ct); await InventoryOrganizer.TouchAsync(db, owner, itemId, clock.GetUtcNow(), ct); return Results.NoContent(); }
    internal static async Task<IResult> PlaceAsync(Guid itemId, PlaceAssetRequest request, HttpContext context, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct) { if (!TryUser(context, out var owner)) return Results.Unauthorized(); var item = await db.InventoryItems.AsNoTracking().SingleOrDefaultAsync(x => x.Id == itemId && x.OwnerUserId == owner && x.DeletedAt == null && x.Status == "active", ct); if (item is null) return Results.NotFound(); if (!LifeVerse.Shared.Items.ItemRights.IsCopyable(item.OwnerRights)) return Results.Json(new { error = "use_rez" }, statusCode: StatusCodes.Status409Conflict); /* placing without using the item up would copy it: items that cannot be copied are placed by the server */ var island = await db.Islands.SingleOrDefaultAsync(x => x.Id == request.IslandId && x.DeletedAt == null, ct); if (island is null) return Results.NotFound(); if (island.OwnerUserId != owner && !await db.IslandPermissions.AnyAsync(x => x.IslandId == island.Id && x.UserId == owner && x.RevokedAt == null && (x.Permission == "build" || x.Permission == "admin"), ct)) return Results.Forbid(); var now = clock.GetUtcNow(); var placed = new WorldAssetInstance { Id = Guid.NewGuid(), IslandId = island.Id, AssetId = item.AssetId, OwnerUserId = owner, PositionX = request.PositionX, PositionY = request.PositionY, PositionZ = request.PositionZ, RotationX = request.RotationX, RotationY = request.RotationY, RotationZ = request.RotationZ, CreatedAt = now, UpdatedAt = now }; db.WorldAssetInstances.Add(placed); await db.SaveChangesAsync(ct); await InventoryOrganizer.TouchAsync(db, owner, itemId, now, ct); return Results.Created($"/api/v1/worlds/islands/{island.Id}/assets/{placed.Id}", placed); }
    private static bool TryUser(HttpContext context, out Guid id) => Guid.TryParse(context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out id);
}
