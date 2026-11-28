using LifeVerse.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Assets;

public static class AssetReuse
{
    /// <summary>
    /// The asset a file that arrives again may use: one the sender owns, of the same category, whose current version is exactly these bytes, with exactly the same levels of
    /// detail beside it (the oldest, when there is more than one). Never somebody else's: an item of another person's asset would hand out their work, with every right, and
    /// the versions they publish later.
    /// </summary>
    /// <param name="levels">The fingerprint of the levels that come with the file (<see cref="AssetLevels.Fingerprint"/>), empty when it comes alone.</param>
    public static async Task<Asset?> OwnAsync(LifeVerseDbContext db, Guid owner, string hash, string category, CancellationToken ct, string levels = "")
    {
        var same = await db.AssetVersions.AsNoTracking()
            .Where(v => v.ContentHash == hash && v.Version == v.Asset.CurrentVersion && v.Asset.OwnerUserId == owner && v.Asset.Category == category && v.Asset.DeletedAt == null)
            .OrderBy(v => v.Asset.CreatedAt).ThenBy(v => v.AssetId)
            .Select(v => new { v.Id, v.Asset })
            .Take(MostCompared).ToListAsync(ct);
        if (same.Count == 0) return null;
        var ids = same.Select(v => v.Id).ToList();
        var parts = await db.AssetVersionParts.AsNoTracking().Where(p => ids.Contains(p.AssetVersionId)).Select(p => new { p.AssetVersionId, p.Role, p.ContentHash }).ToListAsync(ct);
        return same.FirstOrDefault(v => AssetLevels.Fingerprint(parts.Where(p => p.AssetVersionId == v.Id).Select(p => (p.Role, p.ContentHash))) == levels)?.Asset;
    }

    private const int MostCompared = 50;
}
