using LifeVerse.Api.Data;
using LifeVerse.Shared.Items;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Inventory;

public sealed record FolderCopyRequest(Guid? TargetFolderId, bool ToTop = false);
public sealed record GestureActiveRequest(bool Active);

/// <summary>
/// What the menu of the right button needs from the server beyond moving and deleting (phase 4 of the full inventory): copying a whole folder, the properties of a folder,
/// and turning a gesture on or off (Second Life's active gestures).
/// </summary>
public static class InventoryFolderTools
{
    /// <summary>The most items one folder copy makes (a copy is one save; more than this is refused, not cut).</summary>
    public const int MaxCopyItems = 500;

    public static IEndpointRouteBuilder MapInventoryFolderToolEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/inventory").WithTags("Inventory").RequireAuthorization().AddEndpointFilter(InventoryEndpoints.StaleToConflict);
        group.MapPost("/folders/{folderId:guid}/copy", async (Guid folderId, FolderCopyRequest? body, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) =>
        {
            if (!InventoryLinks.Who(c, out var me)) return Results.Unauthorized();
            var result = await CopyFolderAsync(db, me, folderId, body?.TargetFolderId, body?.ToTop == true, t.GetUtcNow(), ct);
            return result.Ok ? Results.Ok(result.Data) : Answer(result.Error!);
        });
        group.MapGet("/folders/{folderId:guid}", async (Guid folderId, HttpContext c, LifeVerseDbContext db, CancellationToken ct) =>
        {
            if (!InventoryLinks.Who(c, out var me)) return Results.Unauthorized();
            var result = await PropertiesAsync(db, me, folderId, ct);
            return result is null ? Results.NotFound(new { error = "not_found" }) : Results.Ok(result);
        });
        group.MapPut("/items/{itemId:guid}/active", async (Guid itemId, GestureActiveRequest body, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) =>
        {
            if (!InventoryLinks.Who(c, out var me)) return Results.Unauthorized();
            var error = await SetActiveAsync(db, me, itemId, body.Active, t.GetUtcNow(), ct);
            return error is null ? Results.Ok(new { itemId, active = body.Active }) : Answer(error);
        });
        return endpoints;
    }

    private static IResult Answer(string error) => error switch
    {
        "not_found" => Results.NotFound(new { error }),
        "stale" or "name_taken" or "folder_limit" or "inventory_full" or "folder_too_big" or "too_deep" or "cycle" or "wrong_clothing_type" or "nothing_to_copy" => Results.Conflict(new { error }),
        _ => Results.BadRequest(new { error }),
    };

    /// <summary>
    /// Copies a folder, its subfolders and what is inside under <paramref name="target"/> (by default next to it), in one save: the items that may be copied get a copy
    /// (the same rights a single copy gets), links are copied as links to the same originals, and an item that cannot be copied stays out (counted and named in the answer),
    /// as the Second Life viewer does. A system folder is copied as an ordinary one; an outfit folder is copied as a folder of links, without its saved look.
    /// </summary>
    public static Task<InventoryOutcome> CopyFolderAsync(LifeVerseDbContext db, Guid owner, Guid folderId, Guid? target, bool toTop, DateTimeOffset now, CancellationToken ct) =>
        InventoryOrganizer.LockedAsync(db, owner, ct, () => CopyFolderCoreAsync(db, owner, folderId, target, toTop, now, ct));

    private static async Task<InventoryOutcome> CopyFolderCoreAsync(LifeVerseDbContext db, Guid owner, Guid folderId, Guid? target, bool toTop, DateTimeOffset now, CancellationToken ct)
    {
        var live = await db.InventoryFolders.Where(f => f.OwnerUserId == owner && f.DeletedAt == null).ToListAsync(ct);
        var source = live.FirstOrDefault(f => f.Id == folderId); if (source is null) return InventoryOutcome.Fail("not_found");
        var destination = toTop ? null : target ?? source.ParentId;
        if (destination is { } d && live.All(f => f.Id != d)) return InventoryOutcome.Fail("not_found");
        if (destination is { } typed && live.First(f => f.Id == typed).SystemType?.StartsWith(SystemFolders.ClothingPrefix, StringComparison.Ordinal) == true) return InventoryOutcome.Fail("wrong_clothing_type");
        var nodes = live.Select(f => new FolderRules.Node(f.Id, f.ParentId)).ToList(); var subtree = FolderRules.Subtree(nodes, folderId);
        if (destination is { } inside && subtree.Contains(inside)) return InventoryOutcome.Fail("cycle");
        if (FolderRules.DepthOf(live.ToDictionary(f => f.Id, f => f.ParentId), destination) + FolderRules.Height(nodes, folderId) > FolderRules.MaxDepth) return InventoryOutcome.Fail("too_deep");
        if (live.Count + subtree.Count > FolderRules.MaxFolders) return InventoryOutcome.Fail("folder_limit");

        var items = await db.InventoryItems.Where(i => i.OwnerUserId == owner && i.DeletedAt == null && i.FolderId != null && subtree.Contains(i.FolderId.Value)).ToListAsync(ct);
        var copyable = items.Where(i => i.Status == ItemRightsService.Active && ItemRights.Has(i.OwnerRights, Right.Copy)).ToList(); var left = items.Except(copyable).ToList();
        if (copyable.Count > MaxCopyItems) return InventoryOutcome.Fail("folder_too_big");
        if (await db.InventoryItems.CountAsync(i => i.OwnerUserId == owner && i.DeletedAt == null, ct) + copyable.Count > ItemTransfers.MaxItemsPerPerson) return InventoryOutcome.Fail("inventory_full");
        var links = await db.InventoryLinks.Where(l => l.OwnerUserId == owner && l.DeletedAt == null && l.FolderId != null && subtree.Contains(l.FolderId.Value)).ToListAsync(ct);

        // the new folders, the copy of the top one under a free name ("Cópia de …" when the name is taken there)
        var map = new Dictionary<Guid, Guid>(); var made = new List<InventoryFolder>();
        string FreeName()
        {
            bool Taken(string n) => live.Any(f => f.ParentId == destination && string.Equals(f.Name, n, StringComparison.CurrentCultureIgnoreCase));
            if (!Taken(source.Name)) return source.Name;
            for (var n = 1; n < 1000; n++) { var name = "Cópia de " + source.Name + (n == 1 ? "" : " (" + n + ")"); if (name.Length > FolderRules.MaxNameLength) name = name[..FolderRules.MaxNameLength]; if (!Taken(name)) return name; }
            return "Cópia " + Guid.NewGuid().ToString("N")[..8];
        }
        var queue = new Queue<InventoryFolder>([source]);
        while (queue.Count > 0)
        {
            var from = queue.Dequeue(); var copy = new InventoryFolder { Id = Guid.NewGuid(), OwnerUserId = owner, ParentId = from.Id == source.Id ? destination : map[from.ParentId!.Value], Name = from.Id == source.Id ? FreeName() : from.Name, CreatedAt = now, UpdatedAt = now };
            map[from.Id] = copy.Id; made.Add(copy); foreach (var child in live.Where(f => f.ParentId == from.Id)) queue.Enqueue(child);
        }
        db.InventoryFolders.AddRange(made);
        foreach (var item in copyable)
        {
            item.Revision++;   // touching the original makes the copy and any change of it (rights, an offer, placing) take turns
            var rights = new ItemPermissions(item.OwnerRights, ItemRights.None, item.NextOwnerRights).Normalized();
            var copy = new InventoryItem { Id = Guid.NewGuid(), OwnerUserId = owner, AssetId = item.AssetId, FolderId = map[item.FolderId!.Value], DisplayName = item.DisplayName, OwnerRights = rights.Owner, GroupRights = ItemRights.None, NextOwnerRights = rights.NextOwner, CreatedAt = now, UpdatedAt = now, CopiedFromItemId = item.Id, Deactivated = item.Deactivated };
            db.InventoryItems.Add(copy); ItemRightsService.RecordOwner(db, copy, owner, null, "copy", now);
        }
        foreach (var link in links) db.InventoryLinks.Add(new InventoryLink { Id = Guid.NewGuid(), OwnerUserId = owner, FolderId = map[link.FolderId!.Value], TargetItemId = link.TargetItemId, Name = link.Name, CreatedAt = now, UpdatedAt = now });
        ItemRightsService.Audit(db, owner, "folder_copy", "ok", null, null, owner, null, $"folder {source.Id} -> {map[source.Id]}: {made.Count} folders, {copyable.Count} items, {links.Count} links, {left.Count} left out", now);
        await db.SaveChangesAsync(ct);
        return InventoryOutcome.Done(new { folderId = map[source.Id], name = made[0].Name, folders = made.Count, items = copyable.Count, links = links.Count, leftOut = left.Count, leftOutNames = left.Select(i => i.DisplayName).Take(10).ToList() });
    }

    /// <summary>
    /// The properties of a folder: where it is, whether it is a system folder or an outfit, when it was made and changed, and what it holds (directly and in all its
    /// subfolders: items, links, subfolders and the size of the files). Null when it is not a live folder of the person.
    /// </summary>
    public static async Task<object?> PropertiesAsync(LifeVerseDbContext db, Guid owner, Guid folderId, CancellationToken ct)
    {
        var live = await db.InventoryFolders.AsNoTracking().Where(f => f.OwnerUserId == owner && f.DeletedAt == null).ToListAsync(ct);
        var folder = live.FirstOrDefault(f => f.Id == folderId); if (folder is null) return null;
        var subtree = FolderRules.Subtree(live.Select(f => new FolderRules.Node(f.Id, f.ParentId)), folderId);
        var path = new List<string>(); var seen = new HashSet<Guid>(); for (var at = folder; at is not null && seen.Add(at.Id); at = live.FirstOrDefault(f => f.Id == at.ParentId)) path.Insert(0, at.Name);
        var items = db.InventoryItems.AsNoTracking().Where(i => i.OwnerUserId == owner && i.DeletedAt == null && i.FolderId != null && subtree.Contains(i.FolderId.Value));
        var direct = await items.CountAsync(i => i.FolderId == folderId, ct); var all = await items.CountAsync(ct);
        var bytes = await items.Join(db.Assets.AsNoTracking(), i => i.AssetId, a => a.Id, (i, a) => a).Select(a => db.AssetVersions.Where(v => v.AssetId == a.Id && v.Version == a.CurrentVersion).Select(v => (long?)v.ByteSize).FirstOrDefault()).SumAsync(ct) ?? 0;
        var noCopy = await items.CountAsync(i => (i.OwnerRights & (int)Right.Copy) == 0, ct);
        var links = await db.InventoryLinks.AsNoTracking().CountAsync(l => l.OwnerUserId == owner && l.DeletedAt == null && l.FolderId != null && subtree.Contains(l.FolderId.Value), ct);
        return new
        {
            id = folder.Id, name = folder.Name, path = string.Join(" / ", path), parentId = folder.ParentId, systemType = folder.SystemType, isSystem = folder.SystemType is not null, isOutfit = folder.LookId is not null,
            createdAt = folder.CreatedAt, updatedAt = folder.UpdatedAt, items = direct, itemsInside = all, subfolders = subtree.Count - 1, links, bytes, notCopyable = noCopy,
        };
    }

    /// <summary>Turns a gesture of the person on or off. Only gestures have this; an item that is not one is refused (<c>not_a_gesture</c>).</summary>
    public static async Task<string?> SetActiveAsync(LifeVerseDbContext db, Guid owner, Guid itemId, bool active, DateTimeOffset now, CancellationToken ct)
    {
        var item = await db.InventoryItems.FirstOrDefaultAsync(i => i.Id == itemId && i.OwnerUserId == owner && i.DeletedAt == null, ct); if (item is null) return "not_found";
        var category = await db.Assets.AsNoTracking().Where(a => a.Id == item.AssetId).Select(a => a.Category).FirstOrDefaultAsync(ct); if (category != "gestures") return "not_a_gesture";
        if (item.Deactivated == !active) return null;
        item.Deactivated = !active; item.UpdatedAt = now;
        ItemRightsService.Audit(db, owner, active ? "gesture_on" : "gesture_off", "ok", item.Id, item.AssetId, owner, null, "", now);
        await db.SaveChangesAsync(ct); return null;
    }
}
