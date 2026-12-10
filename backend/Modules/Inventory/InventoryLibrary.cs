using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Platform;
using LifeVerse.Shared.Items;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Inventory;

public sealed record LibraryCopyRequest(Guid? FolderId);
public sealed record LibraryFolderRequest(string? Name, Guid? ParentId, bool? ToTop);
public sealed record LibraryEntryRequest(Guid AssetId, Guid? FolderId, string? Name, int? OwnerRights, int? NextOwnerRights);
public sealed record LibraryEntryPatch(string? Name, Guid? FolderId, bool? ToTop, int? OwnerRights, int? NextOwnerRights);

/// <summary>A thing of the Library as everybody sees it.</summary>
public sealed record LibraryItemView(Guid EntryId, Guid? FolderId, Guid AssetId, string Name, string Category, string? MimeType, long Size, int OwnerRights, int NextOwnerRights);

/// <summary>
/// The public Library, as in the Second Life viewer: folders and things shared by everybody and changed by nobody but an administrator. A person reads it beside the own inventory and
/// copies what is wanted: the copy is an ordinary item of that person (origin "library") pointing at the same asset, so the file is never duplicated. The Library starts empty;
/// an administrator fills it with assets of their own (never somebody else's) from the panel. Taking a thing out of the Library leaves the copies already made.
/// </summary>
public static class InventoryLibrary
{
    public const int MaxFolders = 500, MaxEntries = 10_000, MaxPage = 100;

    // ---- what everybody reads ----

    /// <summary>The folders of the Library, each with how many things it holds.</summary>
    public static async Task<object> FoldersAsync(LifeVerseDbContext db, CancellationToken ct)
    {
        var folders = await db.LibraryFolders.AsNoTracking().Where(f => f.DeletedAt == null).OrderBy(f => f.Name).ThenBy(f => f.Id).Take(MaxFolders).ToListAsync(ct);
        var counts = await db.LibraryEntries.AsNoTracking().Where(e => e.DeletedAt == null && e.FolderId != null).GroupBy(e => e.FolderId!.Value).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        var top = await db.LibraryEntries.AsNoTracking().CountAsync(e => e.DeletedAt == null && e.FolderId == null, ct);
        return new { folders = folders.Select(f => new { f.Id, f.ParentId, f.Name, itemCount = counts.GetValueOrDefault(f.Id) }), topItems = top };
    }

    /// <summary>The things of a folder of the Library (null: the top), a page at a time, by name.</summary>
    public static async Task<object> ItemsAsync(LifeVerseDbContext db, Guid? folder, int page, int pageSize, CancellationToken ct)
    {
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize <= 0 ? 50 : pageSize, 1, MaxPage);
        var query = Live(db).Where(x => x.Entry.FolderId == folder);
        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(x => x.Entry.Name).ThenBy(x => x.Entry.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new { page, pageSize, total, hasMore = (long)page * pageSize < total, items = await ViewsAsync(db, rows, ct) };
    }

    private sealed class Row { public LibraryEntry Entry { get; init; } = null!; public Asset Asset { get; init; } = null!; }

    /// <summary>The things of the Library whose asset is still there.</summary>
    private static IQueryable<Row> Live(LifeVerseDbContext db) =>
        from entry in db.LibraryEntries.AsNoTracking()
        join asset in db.Assets.AsNoTracking() on entry.AssetId equals asset.Id
        where entry.DeletedAt == null && asset.DeletedAt == null
        select new Row { Entry = entry, Asset = asset };

    /// <summary>The views of some rows, with the current version of each asset (its kind of file and size).</summary>
    private static async Task<List<LibraryItemView>> ViewsAsync(LifeVerseDbContext db, List<Row> rows, CancellationToken ct)
    {
        var ids = rows.Select(r => r.Asset.Id).Distinct().ToList();
        var versions = (await db.AssetVersions.AsNoTracking().Where(v => ids.Contains(v.AssetId)).Select(v => new { v.AssetId, v.Version, v.MimeType, v.ByteSize }).ToListAsync(ct)).ToLookup(v => v.AssetId);
        return [.. rows.Select(r => { var v = versions[r.Asset.Id].FirstOrDefault(x => x.Version == r.Asset.CurrentVersion); return new LibraryItemView(r.Entry.Id, r.Entry.FolderId, r.Entry.AssetId, r.Entry.Name, r.Asset.Category, v?.MimeType, v?.ByteSize ?? 0, r.Entry.OwnerRights, r.Entry.NextOwnerRights); })];
    }

    /// <summary>Whether a person may read the file of an asset because of the Library: it is in the Library now, or the person holds a copy taken from it.</summary>
    public static async Task<bool> ReadableAsync(LifeVerseDbContext db, Guid person, Guid assetId, CancellationToken ct) =>
        await db.LibraryEntries.AnyAsync(e => e.AssetId == assetId && e.DeletedAt == null, ct)
        || await db.InventoryItems.AnyAsync(i => i.OwnerUserId == person && i.AssetId == assetId && i.Origin == "library" && i.DeletedAt == null && i.Status != "consumed" && i.Status != "purged", ct);

    /// <summary>Copies a thing of the Library into the person's inventory: into the folder asked (it must be theirs and take that kind), or into the system folder of its kind.</summary>
    public static Task<InventoryOutcome> CopyAsync(LifeVerseDbContext db, Guid person, Guid entryId, Guid? folderId, DateTimeOffset now, CancellationToken ct) => InventoryOrganizer.LockedAsync(db, person, ct, async () =>
    {
        var row = await Live(db).FirstOrDefaultAsync(x => x.Entry.Id == entryId, ct); if (row is null) return InventoryOutcome.Fail("not_found");
        if (folderId is { } folder)
        {
            if (!await InventoryOrganizer.OwnFolderAsync(db, person, folder, ct)) return InventoryOutcome.Fail("not_found");
            if (await SystemFolders.CheckTypedAsync(db, await db.InventoryFolders.AsNoTracking().FirstOrDefaultAsync(f => f.Id == folder, ct), [row.Entry.AssetId], ct) is { } wrongType) return InventoryOutcome.Fail(wrongType);
        }
        var rights = new ItemPermissions(row.Entry.OwnerRights, ItemRights.None, row.Entry.NextOwnerRights).Normalized();
        var item = new InventoryItem { Id = Guid.NewGuid(), OwnerUserId = person, AssetId = row.Entry.AssetId, DisplayName = row.Entry.Name, FolderId = folderId, OwnerRights = rights.Owner, GroupRights = ItemRights.None, NextOwnerRights = rights.NextOwner, Origin = "library", CreatedAt = now, UpdatedAt = now };
        db.InventoryItems.Add(item); ItemRightsService.RecordOwner(db, item, person, null, "library", now);
        ItemRightsService.Audit(db, person, "library_copy", "ok", item.Id, item.AssetId, null, person, $"entry {row.Entry.Id}", now);
        await db.SaveChangesAsync(ct);
        return InventoryOutcome.Done(new { itemId = item.Id, name = item.DisplayName, folderId = item.FolderId, assetId = item.AssetId, ownerRights = item.OwnerRights, nextOwnerRights = item.NextOwnerRights });
    });

    // ---- what an administrator changes ----

    /// <summary>Everything of the Library for the panel, and the administrator's own assets that can go into it.</summary>
    public static async Task<object> AdminViewAsync(LifeVerseDbContext db, Guid admin, CancellationToken ct)
    {
        var folders = await db.LibraryFolders.AsNoTracking().Where(f => f.DeletedAt == null).OrderBy(f => f.Name).Take(MaxFolders).ToListAsync(ct);
        var entries = await Live(db).OrderBy(x => x.Entry.Name).Take(2000).ToListAsync(ct);
        var mine = await db.Assets.AsNoTracking().Where(a => a.OwnerUserId == admin && a.DeletedAt == null).OrderByDescending(a => a.CreatedAt).Take(500).Select(a => new { a.Id, a.Name, a.Category }).ToListAsync(ct);
        return new { folders = folders.Select(f => new { f.Id, f.ParentId, f.Name }), entries = await ViewsAsync(db, entries, ct), myAssets = mine };
    }

    public static async Task<InventoryOutcome> CreateFolderAsync(LifeVerseDbContext db, LibraryFolderRequest request, DateTimeOffset now, CancellationToken ct)
    {
        var name = FolderRules.CleanName(request.Name); if (name is null) return InventoryOutcome.Fail("invalid_name");
        if (request.ParentId is { } parent && !await db.LibraryFolders.AnyAsync(f => f.Id == parent && f.DeletedAt == null, ct)) return InventoryOutcome.Fail("not_found");
        if (await db.LibraryFolders.CountAsync(f => f.DeletedAt == null, ct) >= MaxFolders) return InventoryOutcome.Fail("library_full");
        if (await db.LibraryFolders.AnyAsync(f => f.DeletedAt == null && f.ParentId == request.ParentId && f.Name == name, ct)) return InventoryOutcome.Fail("name_taken");
        var folder = new LibraryFolder { Id = Guid.NewGuid(), ParentId = request.ParentId, Name = name, CreatedAt = now, UpdatedAt = now };
        db.LibraryFolders.Add(folder); await db.SaveChangesAsync(ct); return InventoryOutcome.Done(new { folder.Id, folder.ParentId, folder.Name });
    }

    public static async Task<InventoryOutcome> UpdateFolderAsync(LifeVerseDbContext db, Guid id, LibraryFolderRequest request, DateTimeOffset now, CancellationToken ct)
    {
        var folder = await db.LibraryFolders.FirstOrDefaultAsync(f => f.Id == id && f.DeletedAt == null, ct); if (folder is null) return InventoryOutcome.Fail("not_found");
        if (request.Name is not null) { var name = FolderRules.CleanName(request.Name); if (name is null) return InventoryOutcome.Fail("invalid_name"); folder.Name = name; }
        if (request.ToTop == true) folder.ParentId = null;
        else if (request.ParentId is { } parent)
        {
            var parents = await db.LibraryFolders.AsNoTracking().Where(f => f.DeletedAt == null).ToDictionaryAsync(f => f.Id, f => f.ParentId, ct);
            if (!parents.ContainsKey(parent)) return InventoryOutcome.Fail("not_found");
            for (Guid? at = parent; at is { } step; at = parents.GetValueOrDefault(step)) if (step == id) return InventoryOutcome.Fail("cycle");   // not into itself or below itself
            folder.ParentId = parent;
        }
        folder.UpdatedAt = now; await db.SaveChangesAsync(ct); return InventoryOutcome.Done(new { folder.Id, folder.ParentId, folder.Name });
    }

    /// <summary>Takes a folder out of the Library with everything below it (the copies people made stay theirs).</summary>
    public static async Task<InventoryOutcome> DeleteFolderAsync(LifeVerseDbContext db, Guid id, DateTimeOffset now, CancellationToken ct)
    {
        var all = await db.LibraryFolders.Where(f => f.DeletedAt == null).ToListAsync(ct); if (all.All(f => f.Id != id)) return InventoryOutcome.Fail("not_found");
        var gone = new HashSet<Guid> { id }; bool grew; do { grew = false; foreach (var f in all) if (f.ParentId is { } p && gone.Contains(p) && gone.Add(f.Id)) grew = true; } while (grew);
        foreach (var f in all.Where(f => gone.Contains(f.Id))) { f.DeletedAt = now; f.UpdatedAt = now; }
        foreach (var e in await db.LibraryEntries.Where(e => e.DeletedAt == null && e.FolderId != null && gone.Contains(e.FolderId.Value)).ToListAsync(ct)) { e.DeletedAt = now; e.UpdatedAt = now; }
        await db.SaveChangesAsync(ct); return InventoryOutcome.Done(new { folders = gone.Count });
    }

    /// <summary>Puts an asset of the administrator in the Library. Only their own assets: the Library never hands out somebody else's work.</summary>
    public static async Task<InventoryOutcome> AddEntryAsync(LifeVerseDbContext db, Guid admin, LibraryEntryRequest request, DateTimeOffset now, CancellationToken ct)
    {
        var asset = await db.Assets.AsNoTracking().FirstOrDefaultAsync(a => a.Id == request.AssetId && a.DeletedAt == null, ct); if (asset is null) return InventoryOutcome.Fail("not_found");
        if (asset.OwnerUserId != admin) return InventoryOutcome.Fail("not_your_asset");
        if (request.FolderId is { } folder && !await db.LibraryFolders.AnyAsync(f => f.Id == folder && f.DeletedAt == null, ct)) return InventoryOutcome.Fail("not_found");
        if (await db.LibraryEntries.CountAsync(e => e.DeletedAt == null, ct) >= MaxEntries) return InventoryOutcome.Fail("library_full");
        var name = request.Name is null ? (asset.Name.Length > 160 ? asset.Name[..160] : asset.Name) : FolderRules.CleanName(request.Name); if (name is null) return InventoryOutcome.Fail("invalid_name");
        var rights = new ItemPermissions(request.OwnerRights ?? ItemRights.All, ItemRights.None, request.NextOwnerRights ?? ItemRights.All).Normalized();
        if (!ItemRights.IsCopyable(rights.Owner)) return InventoryOutcome.Fail("library_needs_copy");   // everybody takes a copy: the copy keeps the right to be copied, as in the Second Life Library
        var entry = new LibraryEntry { Id = Guid.NewGuid(), FolderId = request.FolderId, AssetId = asset.Id, Name = name, OwnerRights = rights.Owner, NextOwnerRights = rights.NextOwner, AddedByUserId = admin, CreatedAt = now, UpdatedAt = now };
        db.LibraryEntries.Add(entry); ItemRightsService.Audit(db, admin, "library_add", "ok", null, asset.Id, admin, null, $"entry {entry.Id}", now);
        await db.SaveChangesAsync(ct); return InventoryOutcome.Done(new { entry.Id, entry.FolderId, entry.AssetId, entry.Name, entry.OwnerRights, entry.NextOwnerRights });
    }

    public static async Task<InventoryOutcome> UpdateEntryAsync(LifeVerseDbContext db, Guid id, LibraryEntryPatch request, DateTimeOffset now, CancellationToken ct)
    {
        var entry = await db.LibraryEntries.FirstOrDefaultAsync(e => e.Id == id && e.DeletedAt == null, ct); if (entry is null) return InventoryOutcome.Fail("not_found");
        if (request.Name is not null) { var name = FolderRules.CleanName(request.Name); if (name is null) return InventoryOutcome.Fail("invalid_name"); entry.Name = name; }
        if (request.ToTop == true) entry.FolderId = null;
        else if (request.FolderId is { } folder) { if (!await db.LibraryFolders.AnyAsync(f => f.Id == folder && f.DeletedAt == null, ct)) return InventoryOutcome.Fail("not_found"); entry.FolderId = folder; }
        if (request.OwnerRights is not null || request.NextOwnerRights is not null)
        {
            var rights = new ItemPermissions(request.OwnerRights ?? entry.OwnerRights, ItemRights.None, request.NextOwnerRights ?? entry.NextOwnerRights).Normalized();
            if (!ItemRights.IsCopyable(rights.Owner)) return InventoryOutcome.Fail("library_needs_copy");
            entry.OwnerRights = rights.Owner; entry.NextOwnerRights = rights.NextOwner;
        }
        entry.UpdatedAt = now; await db.SaveChangesAsync(ct); return InventoryOutcome.Done(new { entry.Id, entry.FolderId, entry.Name, entry.OwnerRights, entry.NextOwnerRights });
    }

    public static async Task<InventoryOutcome> RemoveEntryAsync(LifeVerseDbContext db, Guid admin, Guid id, DateTimeOffset now, CancellationToken ct)
    {
        var entry = await db.LibraryEntries.FirstOrDefaultAsync(e => e.Id == id && e.DeletedAt == null, ct); if (entry is null) return InventoryOutcome.Fail("not_found");
        entry.DeletedAt = now; entry.UpdatedAt = now; ItemRightsService.Audit(db, admin, "library_remove", "ok", null, entry.AssetId, admin, null, $"entry {entry.Id}", now);
        await db.SaveChangesAsync(ct); return InventoryOutcome.Done(null);
    }

    // ---- routes ----

    public static IEndpointRouteBuilder MapInventoryLibraryEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var mine = endpoints.MapGroup("/api/v1/inventory/library").WithTags("Inventory library").RequireAuthorization();
        mine.MapGet("", async (HttpContext c, LifeVerseDbContext db, CancellationToken ct) => InventoryLinks.Who(c, out _) ? Results.Ok(await FoldersAsync(db, ct)) : Results.Unauthorized());
        mine.MapGet("/items", async (Guid? folderId, int? page, int? pageSize, HttpContext c, LifeVerseDbContext db, CancellationToken ct) => InventoryLinks.Who(c, out _) ? Results.Ok(await ItemsAsync(db, folderId, page ?? 1, pageSize ?? 50, ct)) : Results.Unauthorized());
        mine.MapPost("/{entryId:guid}/copy", async (Guid entryId, LibraryCopyRequest? body, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => InventoryLinks.Who(c, out var me) ? Answer(await CopyAsync(db, me, entryId, body?.FolderId, t.GetUtcNow(), ct), created: true) : Results.Unauthorized());

        var admin = endpoints.MapGroup("/api/v1/admin/library").WithTags("Administration library").RequireAuthorization();
        admin.MapGet("", async (HttpContext c, LifeVerseDbContext db, CancellationToken ct) => AdminEndpoints.Admin(c, out var a) ? Results.Ok(await AdminViewAsync(db, a, ct)) : Results.Forbid());
        admin.MapPost("/folders", async (LibraryFolderRequest body, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => AdminEndpoints.Admin(c, out _) ? Answer(await CreateFolderAsync(db, body, t.GetUtcNow(), ct), created: true) : Results.Forbid());
        admin.MapPatch("/folders/{id:guid}", async (Guid id, LibraryFolderRequest body, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => AdminEndpoints.Admin(c, out _) ? Answer(await UpdateFolderAsync(db, id, body, t.GetUtcNow(), ct)) : Results.Forbid());
        admin.MapDelete("/folders/{id:guid}", async (Guid id, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => AdminEndpoints.Admin(c, out _) ? Answer(await DeleteFolderAsync(db, id, t.GetUtcNow(), ct)) : Results.Forbid());
        admin.MapPost("/entries", async (LibraryEntryRequest body, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => AdminEndpoints.Admin(c, out var a) ? Answer(await AddEntryAsync(db, a, body, t.GetUtcNow(), ct), created: true) : Results.Forbid());
        admin.MapPatch("/entries/{id:guid}", async (Guid id, LibraryEntryPatch body, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => AdminEndpoints.Admin(c, out _) ? Answer(await UpdateEntryAsync(db, id, body, t.GetUtcNow(), ct)) : Results.Forbid());
        admin.MapDelete("/entries/{id:guid}", async (Guid id, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => AdminEndpoints.Admin(c, out var a) ? Answer(await RemoveEntryAsync(db, a, id, t.GetUtcNow(), ct)) : Results.Forbid());
        return endpoints;
    }

    internal static IResult Answer(InventoryOutcome outcome, bool created = false) => outcome.Ok ? (created ? Results.Created("/api/v1/inventory/library", outcome.Data) : outcome.Data is null ? Results.NoContent() : Results.Ok(outcome.Data)) : outcome.Error switch
    {
        "not_found" => Results.NotFound(new { error = outcome.Error }),
        "not_your_asset" => Results.Json(new { error = outcome.Error }, statusCode: StatusCodes.Status403Forbidden),
        "stale" or "name_taken" or "library_full" or "cycle" => Results.Conflict(new { error = outcome.Error }),
        _ => Results.BadRequest(new { error = outcome.Error }),
    };
}
