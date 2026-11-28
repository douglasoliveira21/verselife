using System.Security.Cryptography;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Inventory;
using LifeVerse.Api.Modules.Users;
using LifeVerse.Shared.Avatar;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Assets.Uploads;

/// <summary>The ways a person's file comes in. Each has its own rules for what it takes and what it makes.</summary>
public static class UploadPaths
{
    public const string Asset = "asset", Version = "version", Pack = "pack", AvatarModel = "avatar-model", AvatarWearable = "avatar-wearable", AvatarAnimation = "avatar-animation";
    public static readonly string[] All = [Asset, Version, Pack, AvatarModel, AvatarWearable, AvatarAnimation];
    public static readonly string[] Categories = ["objects", "textures", "sounds", "animations", "clothing", "accessories", "models"];
    public const long MaxBytes = 100L * 1024 * 1024;
}

/// <summary>What one upload asks for. <see cref="AssetId"/> and <see cref="Notes"/> are for a new version; the name, description and folder for a file or an avatar item.</summary>
public sealed record UploadInput(Guid User, string Path, string Category, string FileName, byte[] Bytes, string? Name = null, string? Description = null, Guid? FolderId = null, Guid? AssetId = null, string? Notes = null);

/// <summary>What a way in answered: the status and body its own route would give, and what it made.</summary>
public sealed record StoreResult(bool Ok, int Status, object? Body, string Error = "", Guid? AssetId = null, Guid? ItemId = null, string Detail = "")
{
    public static StoreResult Refused(int status, string error, object? body = null) => new(false, status, body ?? new { error }, error);
}

/// <summary>Measuring a file for its price, and putting it in. Both go by the same checks.</summary>
public static class UploadStores
{
    public const int MaxName = 63, MaxDescription = 127;

    private static string Clean(string? text, int max)
    {
        var kept = new string([.. (text ?? string.Empty).Where(c => !char.IsControl(c) && c != '|')]).Trim(); return kept.Length > max ? kept[..max].TrimEnd() : kept;
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    // ---- measuring ---------------------------------------------------------------------------------------------------------------

    /// <summary>The parts a price comes from, or the answer that refuses the file.</summary>
    public static async Task<(List<UploadPart> Parts, StoreResult? Refusal)> MeasureAsync(LifeVerseDbContext db, UploadInput input, CancellationToken ct)
    {
        var parts = new List<UploadPart>();
        (List<UploadPart>, StoreResult?) Refuse(int status, string error, object? body = null) => (parts, StoreResult.Refused(status, error, body));
        if (input.Path == UploadPaths.Pack)
        {
            var read = await PackUnzip.ReadAsync(input.Bytes, ct); if (!read.Ok) return Refuse(422, read.Error!, new { error = read.Error, report = read.Report });
            foreach (var file in read.Files)
            {
                var part = Part(file.Path, file.Category, file.Bytes, file.Width, file.Height);
                parts.Add(part with { Owned = await AssetReuse.OwnAsync(db, input.User, Hash(file.Bytes), file.Category, ct) is not null });
            }
            return (parts, null);
        }
        if (input.Path is UploadPaths.AvatarModel or UploadPaths.AvatarWearable or UploadPaths.AvatarAnimation)
        {
            if (System.IO.Path.GetExtension(input.FileName).ToLowerInvariant() != ".glb" || GltfLimits.Inspect(input.Bytes, binary: true, out _) is null) return Refuse(400, "bad_file");
            var hash = Hash(input.Bytes); var avatar = await db.Avatars.AsNoTracking().SingleOrDefaultAsync(a => a.UserId == input.User, ct); if (avatar is null) return Refuse(404, "not_found");
            var owned = input.Path switch
            {
                UploadPaths.AvatarModel => await db.AvatarModels.AnyAsync(m => m.AvatarId == avatar.Id && m.ContentHash == hash && m.DeletedAt == null, ct),
                UploadPaths.AvatarAnimation => await db.AvatarAnimationFiles.AnyAsync(f => f.AvatarId == avatar.Id && f.ContentHash == hash && f.DeletedAt == null, ct),
                _ => await db.AvatarWearables.AnyAsync(w => w.AvatarId == avatar.Id && w.ContentHash == hash && w.DeletedAt == null && w.AssetId != null && db.InventoryItems.Any(i => i.OwnerUserId == input.User && i.AssetId == w.AssetId && i.DeletedAt == null), ct),
            };
            var part = Part(input.FileName, input.Path == UploadPaths.AvatarAnimation ? "animations" : "models", input.Bytes, null, null);
            parts.Add(part with { Owned = owned }); return (parts, null);
        }
        var category = input.Category;
        if (input.Path == UploadPaths.Version)
        {
            var asset = await db.Assets.AsNoTracking().FirstOrDefaultAsync(a => a.Id == input.AssetId && a.OwnerUserId == input.User && a.DeletedAt == null, ct); if (asset is null) return Refuse(404, "not_found");
            category = asset.Category;
        }
        else if (!UploadPaths.Categories.Contains(category)) return Refuse(400, "invalid_category", new { error = "invalid_category", detail = "The upload category is not supported." });
        var inspection = await AssetValidator.InspectAsync(input.FileName, string.Empty, input.Bytes, ct, category);
        if (!inspection.Valid) return Refuse(400, "invalid_file", new { error = "invalid_file", detail = inspection.Error });
        category = inspection.Category ?? category;
        var one = Part(input.FileName, category, input.Bytes, inspection.Width, inspection.Height);
        // a file the person already has makes no new asset, and costs nothing; a new version always counts
        if (input.Path == UploadPaths.Asset && await AssetReuse.OwnAsync(db, input.User, Hash(input.Bytes), category, ct) is not null) one = one with { Owned = true };
        parts.Add(one); return (parts, null);
    }

    private static UploadPart Part(string fileName, string category, byte[] bytes, int? width, int? height)
    {
        switch (System.IO.Path.GetExtension(fileName).ToLowerInvariant())
        {
            case ".png" or ".jpg" or ".jpeg" or ".webp": return new UploadPart("image", width ?? 0, height ?? 0);
            case ".ogg" or ".wav" or ".mp3": return new UploadPart("sound");
            default:
                if (category == "animations") return new UploadPart("animation");
                var stats = GltfLimits.Inspect(bytes, System.IO.Path.GetExtension(fileName).ToLowerInvariant() == ".glb", out _);
                return new UploadPart("model", Triangles: stats?.Triangles ?? 0, Textures: stats?.Images ?? 0);
        }
    }

    // ---- putting it in -----------------------------------------------------------------------------------------------------------

    public static async Task<StoreResult> StoreAsync(LifeVerseDbContext db, AssetStorageService storage, UploadInput input, DateTimeOffset now, long quota, CancellationToken ct)
    {
        switch (input.Path)
        {
            case UploadPaths.Asset: return await AssetAsync(db, storage, input, now, quota, ct);
            case UploadPaths.Version:
            {
                var result = await AssetVersioning.PublishAsync(db, storage, input.User, input.AssetId ?? Guid.Empty, input.FileName, input.Bytes, input.Notes, now, ct, quota);
                if (result.Ok) return new StoreResult(true, 200, result.Data, AssetId: input.AssetId);
                var status = result.Error switch { "not_found" => 404, "invalid_file" or "wrong_kind" or "not_versionable" => 400, _ => 409 };
                return StoreResult.Refused(status, result.Error ?? "refused", new { error = result.Error, detail = result.Data });
            }
            case UploadPaths.Pack:
            {
                var (ok, error, report) = await PackUnzip.UnpackAsync(db, storage, input.User, input.FileName, input.Bytes, now, ct, quota);
                return ok ? new StoreResult(true, 200, report) : StoreResult.Refused(error is "inventory_full" or "folder_limit" or "storage_full" ? 409 : 422, error ?? "refused", new { error, report });
            }
            default:
            {
                var result = input.Path switch
                {
                    UploadPaths.AvatarModel => await AvatarModels.UploadAsync(db, storage, input.User, input.FileName, input.Bytes, input.Name, now, ct),
                    UploadPaths.AvatarWearable => await AvatarWearables.UploadAsync(db, storage, input.User, input.FileName, input.Bytes, input.Name, now, ct),
                    _ => await AvatarAnimations.UploadAsync(db, storage, input.User, input.FileName, input.Bytes, input.Name, now, ct),
                };
                if (result.Ok) return new StoreResult(true, 200, result.Data);
                var status = result.Error is "invalid_model" or "invalid_wearable" or "invalid_animation" ? 422 : result.Error == "bad_file" ? 400 : result.Error == "not_found" ? 404 : 409;
                return StoreResult.Refused(status, result.Error ?? "refused", new { error = result.Error, report = result.Data });
            }
        }
    }

    /// <summary>One file as an asset of the inventory: another item of the person's own asset when they already have it, or an asset, its first version and an item.</summary>
    public static async Task<StoreResult> AssetAsync(LifeVerseDbContext db, AssetStorageService storage, UploadInput input, DateTimeOffset now, long quota, CancellationToken ct)
    {
        var owner = input.User; var category = input.Category;
        if (!UploadPaths.Categories.Contains(category)) return StoreResult.Refused(400, "invalid_category", new { error = "invalid_category", detail = "The upload category is not supported." });
        var inspection = await AssetValidator.InspectAsync(input.FileName, string.Empty, input.Bytes, ct, category);
        if (!inspection.Valid) return StoreResult.Refused(400, "invalid_file", new { error = "invalid_file", detail = inspection.Error }) with { Detail = inspection.Error ?? string.Empty };
        category = inspection.Category ?? category;
        if (input.FolderId is { } folder && !await InventoryOrganizer.OwnFolderAsync(db, owner, folder, ct)) return StoreResult.Refused(400, "bad_folder");
        if (!await InventoryStorage.FitsAsync(db, owner, input.Bytes.Length, quota, ct)) return StoreResult.Refused(409, "storage_full");
        var hash = Hash(input.Bytes); var name = Clean(input.Name, MaxName);
        var mine = await AssetReuse.OwnAsync(db, owner, hash, category, ct);
        if (mine is not null)
        {
            var again = new InventoryItem { Id = Guid.NewGuid(), OwnerUserId = owner, AssetId = mine.Id, DisplayName = name.Length > 0 ? name : mine.Name, FolderId = input.FolderId, CreatedAt = now, UpdatedAt = now };
            db.InventoryItems.Add(again); await db.SaveChangesAsync(ct);
            return new StoreResult(true, 200, new { assetId = mine.Id, reused = true, hash }, AssetId: mine.Id, ItemId: again.Id);
        }
        if (name.Length == 0)
        {
            // the name of the file, as before there were names to give
            name = Path.GetFileNameWithoutExtension(input.FileName); name = new string([.. name.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_')]).Trim();
            if (name.Length == 0) name = "asset"; name = name[..Math.Min(name.Length, 160)];
        }
        var asset = new Asset { Id = Guid.NewGuid(), OwnerUserId = owner, CreatorUserId = owner, Name = name, Category = category, Description = Clean(input.Description, MaxDescription), LicenseJson = "{\"source\":\"user-upload\",\"moderation\":\"pending\"}", Status = "ready", CreatedAt = now, UpdatedAt = now };
        var key = await storage.PutAsync(owner, hash, input.Bytes, ct);
        db.Assets.Add(asset);
        db.AssetVersions.Add(new AssetVersion { Id = Guid.NewGuid(), AssetId = asset.Id, Version = 1, ContentHash = hash, StorageKey = key, MimeType = inspection.MimeType, ByteSize = input.Bytes.Length, Width = inspection.Width, Height = inspection.Height, DurationSeconds = inspection.DurationSeconds, ValidationJson = inspection.MetadataJson, CreatedAt = now });
        var item = new InventoryItem { Id = Guid.NewGuid(), OwnerUserId = owner, AssetId = asset.Id, DisplayName = asset.Name, FolderId = input.FolderId, CreatedAt = now, UpdatedAt = now };
        db.InventoryItems.Add(item); await db.SaveChangesAsync(ct);
        return new StoreResult(true, 201, new { assetId = asset.Id, version = 1, hash, category, mimeType = inspection.MimeType, width = inspection.Width, height = inspection.Height, metadata = inspection.MetadataJson }, AssetId: asset.Id, ItemId: item.Id);
    }
}
