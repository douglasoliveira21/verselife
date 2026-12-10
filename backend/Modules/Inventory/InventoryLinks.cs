using System.IdentityModel.Tokens.Jwt;
using LifeVerse.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Inventory;

public sealed record LinkCreateRequest(Guid TargetItemId, Guid? FolderId, string? Name);
public sealed record LinkPatchRequest(string? Name, Guid? FolderId, bool? ToTop);

/// <summary>What the inventory shows for a link: its own name and place, and what it points at (or that it is broken).</summary>
public sealed record LinkView(Guid LinkId, string Name, Guid? FolderId, Guid TargetItemId, string? TargetName, string? Category, Guid? AssetId, bool Broken, DateTimeOffset CreatedAt, Guid? TargetFolderId = null);

/// <summary>
/// Links of the inventory, as in the Second Life viewer: a link points at an item of the same person and copies nothing. A link never stands for the item: it cannot be given,
/// sold, copied or placed, and nothing that checks whether somebody holds a thing looks at links. When the item leaves the person (given, sold, used up) or goes to the bin, the link
/// is broken; when it comes back from the bin, the link works again.
/// </summary>
public static class InventoryLinks
{
    public const int MaxLinksPerPerson = 5_000;

    /// <summary>Whether a link to this item would work: the item is the person's, active and not in the bin.</summary>
    public static IQueryable<InventoryItem> Live(LifeVerseDbContext db, Guid owner) => db.InventoryItems.Where(i => i.OwnerUserId == owner && i.DeletedAt == null && i.Status != "consumed" && i.Status != "purged");

    public static async Task<InventoryOutcome> CreateAsync(LifeVerseDbContext db, Guid owner, LinkCreateRequest request, DateTimeOffset now, CancellationToken ct) =>
        await InventoryOrganizer.LockedAsync(db, owner, ct, async () =>
        {
            var target = await Live(db, owner).AsNoTracking().FirstOrDefaultAsync(i => i.Id == request.TargetItemId, ct); if (target is null) return InventoryOutcome.Fail("not_found");
            if (request.FolderId is { } folder && !await InventoryOrganizer.OwnFolderAsync(db, owner, folder, ct)) return InventoryOutcome.Fail("not_found");
            if (await TypedAsync(db, request.FolderId, target.AssetId, ct) is { } wrongType) return InventoryOutcome.Fail(wrongType);
            var name = request.Name is null ? target.DisplayName : FolderRules.CleanName(request.Name); if (name is null) return InventoryOutcome.Fail("invalid_name");
            if (await db.InventoryLinks.CountAsync(l => l.OwnerUserId == owner, ct) >= MaxLinksPerPerson) return InventoryOutcome.Fail("link_limit");
            var link = Make(owner, target, request.FolderId, name, now); db.InventoryLinks.Add(link);
            ItemRightsService.Audit(db, owner, "link_create", "ok", target.Id, target.AssetId, owner, null, $"link {link.Id} in {request.FolderId?.ToString() ?? "top"}", now);
            await db.SaveChangesAsync(ct);
            return InventoryOutcome.Done(await ViewAsync(db, owner, link, ct));
        });

    /// <summary>A new link (not saved).</summary>
    public static InventoryLink Make(Guid owner, InventoryItem target, Guid? folder, string? name, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(), OwnerUserId = owner, FolderId = folder, TargetItemId = target.Id, Name = (name ?? target.DisplayName) is { Length: > 160 } n ? n[..160] : name ?? target.DisplayName, CreatedAt = now, UpdatedAt = now,
    };

    /// <summary>The links of a folder (or of the top, or all of them), with what each one points at.</summary>
    public static async Task<List<LinkView>> ListAsync(LifeVerseDbContext db, Guid owner, Guid? folder, bool all, CancellationToken ct)
    {
        var query = db.InventoryLinks.AsNoTracking().Where(l => l.OwnerUserId == owner && l.DeletedAt == null);
        if (!all) query = query.Where(l => l.FolderId == folder);
        var links = await query.OrderBy(l => l.Name).ThenBy(l => l.Id).Take(1000).ToListAsync(ct);
        return await ViewsAsync(db, owner, links, ct);
    }

    private static async Task<LinkView> ViewAsync(LifeVerseDbContext db, Guid owner, InventoryLink link, CancellationToken ct) => (await ViewsAsync(db, owner, [link], ct))[0];

    public static async Task<List<LinkView>> ViewsAsync(LifeVerseDbContext db, Guid owner, IReadOnlyList<InventoryLink> links, CancellationToken ct)
    {
        var ids = links.Select(l => l.TargetItemId).Distinct().ToList();
        var targets = await Live(db, owner).AsNoTracking().Where(i => ids.Contains(i.Id)).Join(db.Assets.AsNoTracking(), i => i.AssetId, a => a.Id, (i, a) => new { i.Id, i.DisplayName, i.FolderId, a.Category, AssetId = a.Id }).ToDictionaryAsync(x => x.Id, ct);
        return [.. links.Select(l => targets.TryGetValue(l.TargetItemId, out var t)
            ? new LinkView(l.Id, l.Name, l.FolderId, l.TargetItemId, t.DisplayName, t.Category, t.AssetId, false, l.CreatedAt, t.FolderId)
            : new LinkView(l.Id, l.Name, l.FolderId, l.TargetItemId, null, null, null, true, l.CreatedAt))];
    }

    public static async Task<InventoryOutcome> UpdateAsync(LifeVerseDbContext db, Guid owner, Guid linkId, LinkPatchRequest request, DateTimeOffset now, CancellationToken ct) =>
        await InventoryOrganizer.LockedAsync(db, owner, ct, async () =>
        {
            var link = await db.InventoryLinks.FirstOrDefaultAsync(l => l.Id == linkId && l.OwnerUserId == owner && l.DeletedAt == null, ct); if (link is null) return InventoryOutcome.Fail("not_found");
            if (request.Name is not null) { if (FolderRules.CleanName(request.Name) is not { } name) return InventoryOutcome.Fail("invalid_name"); link.Name = name; }
            if (request.ToTop == true) link.FolderId = null;
            else if (request.FolderId is { } folder)
            {
                if (!await InventoryOrganizer.OwnFolderAsync(db, owner, folder, ct)) return InventoryOutcome.Fail("not_found");
                var asset = await db.InventoryItems.AsNoTracking().Where(i => i.Id == link.TargetItemId).Select(i => (Guid?)i.AssetId).FirstOrDefaultAsync(ct);
                if (asset is { } a && await TypedAsync(db, folder, a, ct) is { } wrongType) return InventoryOutcome.Fail(wrongType);
                link.FolderId = folder;
            }
            link.UpdatedAt = now; ItemRightsService.Audit(db, owner, "link_update", "ok", link.TargetItemId, null, owner, null, $"link {link.Id}: \"{link.Name}\" in {link.FolderId?.ToString() ?? "top"}", now);
            await db.SaveChangesAsync(ct); return InventoryOutcome.Done(await ViewAsync(db, owner, link, ct));
        });

    /// <summary>Deletes a link for good: it is only a pointer, so the item it points at is never touched.</summary>
    public static async Task<InventoryOutcome> DeleteAsync(LifeVerseDbContext db, Guid owner, Guid linkId, DateTimeOffset now, CancellationToken ct) =>
        await InventoryOrganizer.LockedAsync(db, owner, ct, async () =>
        {
            var link = await db.InventoryLinks.FirstOrDefaultAsync(l => l.Id == linkId && l.OwnerUserId == owner && l.DeletedAt == null, ct); if (link is null) return InventoryOutcome.Fail("not_found");
            db.InventoryLinks.Remove(link); ItemRightsService.Audit(db, owner, "link_delete", "ok", link.TargetItemId, null, owner, null, $"link {link.Id} \"{link.Name}\"", now);
            await db.SaveChangesAsync(ct); return InventoryOutcome.Done();
        });

    /// <summary>How many links point at an item, and the outfits among their folders: what would break if the item were deleted or given away (the viewer asks before).</summary>
    public static async Task<object> PointingAtAsync(LifeVerseDbContext db, Guid owner, Guid itemId, CancellationToken ct)
    {
        var links = await db.InventoryLinks.AsNoTracking().Where(l => l.OwnerUserId == owner && l.TargetItemId == itemId && l.DeletedAt == null).ToListAsync(ct);
        var folders = links.Where(l => l.FolderId != null).Select(l => l.FolderId!.Value).Distinct().ToList();
        var outfits = await db.InventoryFolders.AsNoTracking().Where(f => folders.Contains(f.Id) && f.LookId != null && f.DeletedAt == null).OrderBy(f => f.Name).Select(f => f.Name).ToListAsync(ct);
        return new { itemId, count = links.Count, outfits };
    }

    public static IEndpointRouteBuilder MapInventoryLinkEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/inventory").WithTags("Inventory links").RequireAuthorization().AddEndpointFilter(InventoryEndpoints.StaleToConflict);
        group.MapGet("/links", async (Guid? folderId, bool? all, HttpContext c, LifeVerseDbContext db, CancellationToken ct) => Who(c, out var me) ? Results.Ok(await ListAsync(db, me, folderId, all == true, ct)) : Results.Unauthorized());
        group.MapPost("/links", async (LinkCreateRequest body, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => Who(c, out var me) ? Answer(await CreateAsync(db, me, body, t.GetUtcNow(), ct), created: true) : Results.Unauthorized());
        group.MapPatch("/links/{linkId:guid}", async (Guid linkId, LinkPatchRequest body, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => Who(c, out var me) ? Answer(await UpdateAsync(db, me, linkId, body, t.GetUtcNow(), ct)) : Results.Unauthorized());
        group.MapDelete("/links/{linkId:guid}", async (Guid linkId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => Who(c, out var me) ? Answer(await DeleteAsync(db, me, linkId, t.GetUtcNow(), ct)) : Results.Unauthorized());
        group.MapGet("/items/{itemId:guid}/links", async (Guid itemId, HttpContext c, LifeVerseDbContext db, CancellationToken ct) => Who(c, out var me) ? Results.Ok(await PointingAtAsync(db, me, itemId, ct)) : Results.Unauthorized());
        return endpoints;
    }

    internal static IResult Answer(InventoryOutcome outcome, bool created = false) => outcome.Ok ? (created ? Results.Created("/api/v1/inventory/links", outcome.Data) : outcome.Data is null ? Results.NoContent() : Results.Ok(outcome.Data)) : outcome.Error switch
    {
        "not_found" => Results.NotFound(new { error = outcome.Error }),
        "stale" or "name_taken" or "link_limit" or "outfit_limit" or "not_an_outfit" => Results.Conflict(new { error = outcome.Error }),
        _ => Results.BadRequest(new { error = outcome.Error }),
    };

    private static async Task<string?> TypedAsync(LifeVerseDbContext db, Guid? folderId, Guid assetId, CancellationToken ct) =>
        folderId is { } id ? await SystemFolders.CheckTypedAsync(db, await db.InventoryFolders.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id, ct), [assetId], ct) : null;

    internal static bool Who(HttpContext c, out Guid user) => Guid.TryParse(c.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out user);
}
