using System.Security.Cryptography;
using System.Text;
using LifeVerse.Api.Data;
using LifeVerse.Shared.Building;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Assets;

/// <summary>One level of a model as the manifest of an island lists it.</summary>
public sealed record ManifestLevel(string Role, string Hash, long Size);

/// <summary>The file a download asks for: where it is, its hash and its type.</summary>
public sealed record AssetFile(string StorageKey, string Hash, string MimeType);

/// <summary>
/// The lighter levels of detail kept beside the file of a version of a model (<see cref="AssetVersionPart"/>). The routes that hand out an asset give them with
/// <c>?level=medium|low|lowest</c> under the same permissions as the file itself; a level that is not there answers "not found" and the game shows the level above.
/// </summary>
public static class AssetLevels
{
    /// <summary>One name for a set of levels, the same for the same files, empty for none.</summary>
    public static string Fingerprint(IEnumerable<(string Role, string Hash)> levels)
    {
        var text = string.Join("\n", levels.OrderBy(l => l.Role, StringComparer.Ordinal).Select(l => l.Role + ":" + l.Hash));
        return text.Length == 0 ? string.Empty : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }

    /// <summary>The file of a version, or of one of its levels when <paramref name="level"/> names one. The error is "bad_level" or "not_found".</summary>
    public static async Task<(AssetFile? File, string? Error)> PickAsync(LifeVerseDbContext db, AssetVersion version, string? level, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(level)) return (new AssetFile(version.StorageKey, version.ContentHash, version.MimeType), null);
        var index = ModelLevels.IndexOf(level); if (index < 0) return (null, "bad_level");
        var role = ModelLevels.Role(index);
        var part = await db.AssetVersionParts.AsNoTracking().SingleOrDefaultAsync(p => p.AssetVersionId == version.Id && p.Role == role, ct);
        return part is null ? (null, "not_found") : (new AssetFile(part.StorageKey, part.ContentHash, "model/gltf-binary"), null);
    }

    /// <summary>The levels of each of these versions, nearest first.</summary>
    public static async Task<Dictionary<Guid, List<ManifestLevel>>> OfAsync(LifeVerseDbContext db, IReadOnlyCollection<Guid> versions, CancellationToken ct)
    {
        var rows = await db.AssetVersionParts.AsNoTracking().Where(p => versions.Contains(p.AssetVersionId)).Select(p => new { p.AssetVersionId, p.Role, p.ContentHash, p.ByteSize }).ToListAsync(ct);
        return rows.GroupBy(r => r.AssetVersionId).ToDictionary(g => g.Key, g => g.OrderBy(r => ModelLevels.IndexOf(r.Role)).Select(r => new ManifestLevel(r.Role, r.ContentHash, r.ByteSize)).ToList());
    }
}
