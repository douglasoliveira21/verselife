using System.IdentityModel.Tokens.Jwt;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Assets;
using LifeVerse.Shared.Avatar;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Users;

/// <summary>
/// The pictures of a skin (<see cref="SkinRules"/>): a person may put on their skin only images that are theirs (made by them or in their inventory), and once a picture is on a skin that
/// somebody wears, anybody signed in may download it to see that person, the same way a worn piece of clothing is seen. A picture on nobody's skin is not handed out by this route.
/// </summary>
public static class AvatarSkin
{
    public const string Route = "/api/v1/avatars/skin-pictures/{assetId:guid}/file";

    /// <summary>Null when every picture of the skin is an image the person may use; otherwise why not (<c>skin_picture_not_yours</c>, <c>skin_picture_not_image</c>).</summary>
    public static async Task<string?> CheckPicturesAsync(LifeVerseDbContext db, Guid user, string? json, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        foreach (var id in SkinRules.Assets(SkinRules.Read(json)))
        {
            var asset = await db.Assets.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id && a.DeletedAt == null, ct); if (asset is null) return "skin_picture_not_yours";
            var mine = asset.OwnerUserId == user || await db.InventoryItems.AsNoTracking().AnyAsync(i => i.AssetId == id && i.OwnerUserId == user && i.DeletedAt == null, ct);
            if (!mine) return "skin_picture_not_yours";
            var version = await db.AssetVersions.AsNoTracking().SingleOrDefaultAsync(v => v.AssetId == id && v.Version == asset.CurrentVersion, ct);
            if (version is null || !MaterialAssets.IsImage(version.MimeType)) return "skin_picture_not_image";
        }
        return null;
    }

    public static void MapSkinPictureDownload(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet(Route, DownloadAsync).RequireAuthorization().WithTags("Users");

    internal static async Task<IResult> DownloadAsync(Guid assetId, HttpContext context, LifeVerseDbContext db, AssetStorageService storage, CancellationToken ct)
    {
        if (!Guid.TryParse(context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out _)) return Results.Unauthorized();
        if (!await IsOnSomeSkinAsync(db, assetId, ct)) return Results.NotFound();
        var asset = await db.Assets.AsNoTracking().SingleOrDefaultAsync(x => x.Id == assetId && x.DeletedAt == null, ct); if (asset is null) return Results.NotFound();
        var version = await db.AssetVersions.AsNoTracking().SingleAsync(x => x.AssetId == assetId && x.Version == asset.CurrentVersion, ct);
        if (!MaterialAssets.IsImage(version.MimeType)) return Results.NotFound();
        var stream = await storage.OpenReadAsync(version.StorageKey, ct); if (stream is null) return Results.NotFound();
        context.Response.Headers["Cache-Control"] = "private, max-age=86400";
        return Results.File(stream, version.MimeType, entityTag: new Microsoft.Net.Http.Headers.EntityTagHeaderValue("\"" + version.ContentHash + "\""));
    }

    /// <summary>Whether a picture is on somebody's skin (a text search, then read properly: the id must really be one of the skin's pictures).</summary>
    internal static async Task<bool> IsOnSomeSkinAsync(LifeVerseDbContext db, Guid assetId, CancellationToken ct)
    {
        var needle = assetId.ToString("D");
        List<string> skins;
        if (db.Database.IsNpgsql())
        {
            var pattern = "%" + needle + "%";   // jsonb comes back respaced: the text search is on its text, the reading below decides
            skins = await db.Database.SqlQuery<string>($"SELECT skin_settings_json::text AS \"Value\" FROM identity.avatar_appearances WHERE skin_settings_json::text ILIKE {pattern} LIMIT 20").ToListAsync(ct);
        }
        else skins = (await db.AvatarAppearances.AsNoTracking().Select(a => a.SkinSettingsJson).ToListAsync(ct)).Where(s => s.Contains(needle, StringComparison.OrdinalIgnoreCase)).Take(20).ToList();
        return skins.Any(s => SkinRules.Assets(SkinRules.Read(s)).Contains(assetId));
    }
}
