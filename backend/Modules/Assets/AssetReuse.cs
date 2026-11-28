using LifeVerse.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Assets;

public static class AssetReuse
{
    /// <summary>
    /// The asset a file that arrives again may use: one the sender owns, of the same category, whose current version is exactly these bytes (the oldest, when there is
    /// more than one). Never somebody else's: an item of another person's asset would hand out their work, with every right, and the versions they publish later.
    /// </summary>
    public static Task<Asset?> OwnAsync(LifeVerseDbContext db, Guid owner, string hash, string category, CancellationToken ct) =>
        db.AssetVersions.AsNoTracking()
            .Where(v => v.ContentHash == hash && v.Version == v.Asset.CurrentVersion && v.Asset.OwnerUserId == owner && v.Asset.Category == category && v.Asset.DeletedAt == null)
            .OrderBy(v => v.Asset.CreatedAt).ThenBy(v => v.AssetId)
            .Select(v => v.Asset)
            .FirstOrDefaultAsync(ct);
}
