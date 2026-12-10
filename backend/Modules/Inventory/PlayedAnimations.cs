using System.IdentityModel.Tokens.Jwt;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Assets;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Inventory;

/// <summary>
/// The file of an animation of the inventory that a person plays on their avatar for everyone nearby (inventory phase 4, protocol 14).
/// Whoever sees the avatar asks by the avatar and the item; the file is given only when the item is an animation that belongs to the person of that avatar
/// and is not deleted, so an id passed around by hand shows nothing. As in Second Life, playing an animation shows it to those around: no copy right is given.
/// </summary>
public static class PlayedAnimations
{
    public static IEndpointRouteBuilder MapPlayedAnimationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/avatars/{avatarId:guid}/played/{itemId:guid}/file", FileAsync).RequireAuthorization().WithTags("Users");
        return endpoints;
    }

    /// <summary>The stored file of the animation the avatar may play, or null.</summary>
    public static async Task<AssetVersion?> FindAsync(LifeVerseDbContext db, Guid avatarId, Guid itemId, CancellationToken ct)
    {
        var owner = await db.Avatars.AsNoTracking().Where(a => a.Id == avatarId).Select(a => (Guid?)a.UserId).SingleOrDefaultAsync(ct);
        if (owner is null) return null;
        var asset = await (from item in db.InventoryItems.AsNoTracking()
                           join a in db.Assets.AsNoTracking() on item.AssetId equals a.Id
                           where item.Id == itemId && item.OwnerUserId == owner && item.DeletedAt == null && item.Status == "active" && a.DeletedAt == null && a.Category == "animations"
                           select new { a.Id, a.CurrentVersion }).SingleOrDefaultAsync(ct);
        if (asset is null) return null;
        return await db.AssetVersions.AsNoTracking().SingleOrDefaultAsync(v => v.AssetId == asset.Id && v.Version == asset.CurrentVersion, ct);
    }

    private static async Task<IResult> FileAsync(Guid avatarId, Guid itemId, HttpContext context, LifeVerseDbContext db, AssetStorageService storage, CancellationToken ct)
    {
        if (!Guid.TryParse(context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out _)) return Results.Unauthorized();
        var version = await FindAsync(db, avatarId, itemId, ct); if (version is null) return Results.NotFound();
        var stream = await storage.OpenReadAsync(version.StorageKey, ct); if (stream is null) return Results.NotFound();
        context.Response.Headers["X-Content-Hash"] = version.ContentHash; context.Response.Headers["Cache-Control"] = "private, max-age=86400";
        return Results.File(stream, "model/gltf-binary");
    }
}
