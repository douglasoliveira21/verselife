using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Users;
using LifeVerse.Shared.Avatar;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Inventory;

public sealed record OutfitSaveRequest(string Name);
public sealed record OutfitWearRequest(string? Mode);

/// <summary>An outfit as the inventory shows it: its folder inside "Aparências", the saved look it puts on, and the links to its pieces.</summary>
public sealed record OutfitView(Guid FolderId, string Name, Guid LookId, DateTimeOffset UpdatedAt, IReadOnlyList<LinkView> Links, int Broken);

/// <summary>
/// Outfits, as in the Second Life viewer, built on what the avatar already has (no second wardrobe): an outfit is a folder inside "Aparências" holding links to the pieces and
/// objects worn, tied to a saved look (<see cref="AvatarLooks"/>) that keeps the rest of the appearance. Putting an outfit on goes through the look, so it is checked like any
/// appearance and saved in one step: replacing ("Vestir") puts on the whole look, adding ("Adicionar") puts its pieces and objects over what is worn. Deleting an outfit binns its
/// folder and links, never the pieces; the look goes when the folder is removed for good. Saved looks made before outfits get their folder the first time outfits are listed.
/// </summary>
public static class InventoryOutfits
{
    /// <summary>The inventory items worn now: the objects on the body and the pieces of clothing brought by the person (matched to the item of their asset).</summary>
    public static async Task<List<InventoryItem>> WornAsync(LifeVerseDbContext db, Guid user, Avatar avatar, CancellationToken ct)
    {
        var objects = await db.AvatarAttachments.AsNoTracking().Where(a => a.AvatarId == avatar.Id && a.Equipped).OrderBy(a => a.AttachmentPoint).ThenBy(a => a.SortOrder).Select(a => a.InventoryItemId).ToListAsync(ct);
        var pieces = await db.EquippedItems.AsNoTracking().Where(e => e.AvatarId == avatar.Id).Select(e => new EquippedItemRequest(e.Slot, e.ItemKey, e.TintColor)).ToListAsync(ct);
        var layers = BodyLayerRules.ReadWorn(await db.AvatarAppearances.AsNoTracking().Where(a => a.AvatarId == avatar.Id).Select(a => a.BodyLayersJson).SingleOrDefaultAsync(ct)).Where(l => l.ItemId != null).Select(l => l.ItemId!.Value);
        return await ItemsOfAsync(db, user, pieces, [.. objects, .. layers], ct);   // the tattoos and other layers worn are pieces of the outfit too
    }

    /// <summary>The items behind the pieces and objects of a look, in order, each once; what the person no longer holds is left out.</summary>
    public static async Task<List<InventoryItem>> ItemsOfAsync(LifeVerseDbContext db, Guid user, IEnumerable<EquippedItemRequest> pieces, IEnumerable<Guid> objects, CancellationToken ct)
    {
        var wearableIds = pieces.Where(p => AvatarRules.IsCustom(p.ItemKey)).Select(p => Guid.Parse(p.ItemKey[AvatarRules.CustomPrefix.Length..])).ToList();
        var assetIds = await db.AvatarWearables.AsNoTracking().Where(w => wearableIds.Contains(w.Id) && w.AssetId != null).Select(w => w.AssetId!.Value).ToListAsync(ct);
        foreach (var piece in pieces) if (piece.ItemKey.StartsWith("asset:", StringComparison.Ordinal) && Guid.TryParse(piece.ItemKey.AsSpan(6), out var asset)) assetIds.Add(asset);
        var objectIds = objects.ToList();
        var live = await InventoryLinks.Live(db, user).AsNoTracking().Where(i => objectIds.Contains(i.Id) || assetIds.Contains(i.AssetId)).OrderBy(i => i.CreatedAt).ToListAsync(ct);
        var result = new List<InventoryItem>(); var seen = new HashSet<Guid>();
        foreach (var asset in assetIds.Distinct()) if (live.FirstOrDefault(i => i.AssetId == asset) is { } item && seen.Add(item.Id)) result.Add(item);
        foreach (var id in objectIds) if (live.FirstOrDefault(i => i.Id == id) is { } item && seen.Add(item.Id)) result.Add(item);
        return result;
    }

    private static async Task<Avatar?> AvatarAsync(LifeVerseDbContext db, Guid user, CancellationToken ct) => await db.Avatars.AsNoTracking().SingleOrDefaultAsync(a => a.UserId == user, ct);

    /// <summary>Gives every saved look without an outfit folder its folder and links (the looks saved before outfits existed). Safe to run again; the caller saves.</summary>
    public static async Task EnsureAsync(LifeVerseDbContext db, Guid user, Avatar avatar, DateTimeOffset now, CancellationToken ct)
    {
        var looks = await db.AvatarLooks.Where(l => l.AvatarId == avatar.Id).ToListAsync(ct); if (looks.Count == 0) return;
        var tied = (await db.InventoryFolders.Where(f => f.OwnerUserId == user && f.LookId != null).Select(f => f.LookId!.Value).ToListAsync(ct)).ToHashSet();
        var missing = looks.Where(l => !tied.Contains(l.Id)).ToList(); if (missing.Count == 0) return;
        var outfits = (await SystemFolders.EnsureAsync(db, user, now, ct))[SystemFolders.Outfits];
        var names = (await db.InventoryFolders.Where(f => f.OwnerUserId == user && f.ParentId == outfits.Id && f.DeletedAt == null).Select(f => f.Name).ToListAsync(ct)).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        foreach (var look in missing)
        {
            var name = look.Name; for (var n = 2; names.Contains(name); n++) name = $"{look.Name} ({n})"; names.Add(name);
            var folder = new InventoryFolder { Id = Guid.NewGuid(), OwnerUserId = user, ParentId = outfits.Id, Name = name, LookId = look.Id, CreatedAt = now, UpdatedAt = now };
            db.InventoryFolders.Add(folder);
            if (AvatarLooks.SnapshotOf(look) is { } snapshot)
                foreach (var item in await ItemsOfAsync(db, user, snapshot.EquippedItems, [.. (snapshot.BodyAttachments ?? []).Select(a => a.InventoryItemId), .. BodyLayerRules.ReadWorn(snapshot.BodyLayersJson).Where(l => l.ItemId != null).Select(l => l.ItemId!.Value)], ct)) db.InventoryLinks.Add(InventoryLinks.Make(user, item, folder.Id, null, now));
        }
    }

    public static async Task<List<OutfitView>> ListAsync(LifeVerseDbContext db, Guid user, DateTimeOffset now, CancellationToken ct)
    {
        var avatar = await AvatarAsync(db, user, ct); if (avatar is null) return [];
        await InventoryOrganizer.LockedAsync(db, user, ct, async () => { await EnsureAsync(db, user, avatar, now, ct); await db.SaveChangesAsync(ct); return InventoryOutcome.Done(); });
        db.ChangeTracker.Clear();
        return await ViewsAsync(db, user, avatar, null, ct);
    }

    /// <summary>The outfits of a person as the inventory shows them (all of them, or one folder), without making the missing ones.</summary>
    private static async Task<List<OutfitView>> ViewsAsync(LifeVerseDbContext db, Guid user, Avatar avatar, Guid? only, CancellationToken ct)
    {
        var looks = await db.AvatarLooks.AsNoTracking().Where(l => l.AvatarId == avatar.Id).Select(l => l.Id).ToListAsync(ct);
        var folders = await db.InventoryFolders.AsNoTracking().Where(f => f.OwnerUserId == user && f.DeletedAt == null && f.LookId != null && looks.Contains(f.LookId!.Value) && (only == null || f.Id == only)).OrderBy(f => f.Name).ToListAsync(ct);
        var ids = folders.Select(f => (Guid?)f.Id).ToList();
        var links = await InventoryLinks.ViewsAsync(db, user, await db.InventoryLinks.AsNoTracking().Where(l => l.OwnerUserId == user && l.DeletedAt == null && ids.Contains(l.FolderId)).OrderBy(l => l.Name).ToListAsync(ct), ct);
        return [.. folders.Select(f => { var mine = links.Where(l => l.FolderId == f.Id).ToList(); return new OutfitView(f.Id, f.Name, f.LookId!.Value, f.UpdatedAt, mine, mine.Count(l => l.Broken)); })];
    }

    /// <summary>"Salvar como outfit": a saved look of what is worn now, and its folder of links inside "Aparências".</summary>
    public static async Task<InventoryOutcome> SaveAsync(LifeVerseDbContext db, Guid user, string? name, DateTimeOffset now, CancellationToken ct) =>
        await InventoryOrganizer.LockedAsync(db, user, ct, async () =>
        {
            var avatar = await db.Avatars.SingleOrDefaultAsync(a => a.UserId == user, ct); if (avatar is null) return InventoryOutcome.Fail("not_found");
            var outfits = (await SystemFolders.EnsureAsync(db, user, now, ct))[SystemFolders.Outfits]; await db.SaveChangesAsync(ct);
            var clean = (name ?? string.Empty).Trim();
            if (clean.Length > 0 && await db.InventoryFolders.AnyAsync(f => f.OwnerUserId == user && f.ParentId == outfits.Id && f.DeletedAt == null && f.Name.ToLower() == clean.ToLower(), ct)) return InventoryOutcome.Fail("name_taken");
            var saved = await AvatarLooks.SaveCurrentAsync(db, user, clean, now, ct); if (!saved.Ok) return InventoryOutcome.Fail(saved.Error ?? "conflict");
            var look = (LookSummary)saved.Data!;
            var folder = new InventoryFolder { Id = Guid.NewGuid(), OwnerUserId = user, ParentId = outfits.Id, Name = look.Name, LookId = look.Id, CreatedAt = now, UpdatedAt = now };
            db.InventoryFolders.Add(folder);
            var pieces = await WornAsync(db, user, avatar, ct); foreach (var item in pieces) db.InventoryLinks.Add(InventoryLinks.Make(user, item, folder.Id, null, now));
            ItemRightsService.Audit(db, user, "outfit_save", "ok", null, null, user, null, $"outfit {folder.Id} \"{folder.Name}\" with {pieces.Count} link(s)", now);
            await db.SaveChangesAsync(ct);
            return InventoryOutcome.Done((await ViewsAsync(db, user, avatar, folder.Id, ct)).First());
        });

    /// <summary>"Atualizar": the outfit takes what is worn now (its look is saved over and its links made again).</summary>
    public static async Task<InventoryOutcome> UpdateAsync(LifeVerseDbContext db, Guid user, Guid folderId, DateTimeOffset now, CancellationToken ct) =>
        await InventoryOrganizer.LockedAsync(db, user, ct, async () =>
        {
            var folder = await db.InventoryFolders.FirstOrDefaultAsync(f => f.Id == folderId && f.OwnerUserId == user && f.DeletedAt == null, ct); if (folder is null) return InventoryOutcome.Fail("not_found");
            if (folder.LookId is not { } lookId) return InventoryOutcome.Fail("not_an_outfit");
            var avatar = await db.Avatars.SingleOrDefaultAsync(a => a.UserId == user, ct); if (avatar is null) return InventoryOutcome.Fail("not_found");
            var saved = await AvatarLooks.OverwriteAsync(db, user, lookId, now, ct); if (!saved.Ok) return InventoryOutcome.Fail(saved.Error ?? "conflict");
            db.InventoryLinks.RemoveRange(await db.InventoryLinks.Where(l => l.FolderId == folder.Id && l.OwnerUserId == user && l.DeletedAt == null).ToListAsync(ct));
            var pieces = await WornAsync(db, user, avatar, ct); foreach (var item in pieces) db.InventoryLinks.Add(InventoryLinks.Make(user, item, folder.Id, null, now));
            folder.UpdatedAt = now; ItemRightsService.Audit(db, user, "outfit_update", "ok", null, null, user, null, $"outfit {folder.Id} \"{folder.Name}\" with {pieces.Count} link(s)", now);
            await db.SaveChangesAsync(ct);
            return InventoryOutcome.Done((await ViewsAsync(db, user, avatar, folder.Id, ct)).First());
        });

    /// <summary>Puts an outfit on: "replace" (the whole look, as "Vestir") or "add" (its pieces and objects over what is worn). Returns the avatar as saved and what could not come back.</summary>
    public static async Task<LookResult> WearAsync(LifeVerseDbContext db, Guid user, Guid folderId, string? mode, DateTimeOffset now, CancellationToken ct)
    {
        var folder = await db.InventoryFolders.AsNoTracking().FirstOrDefaultAsync(f => f.Id == folderId && f.OwnerUserId == user && f.DeletedAt == null, ct); if (folder is null) return new LookResult(false, "not_found");
        if (folder.LookId is not { } lookId) return new LookResult(false, "not_an_outfit");
        var result = (mode ?? "replace").ToLowerInvariant() switch { "add" => await AvatarLooks.AddAsync(db, user, lookId, now, ct), "replace" => await AvatarLooks.ApplyAsync(db, user, lookId, now, ct), _ => new LookResult(false, "bad_mode") };
        if (result.Ok) { db.ChangeTracker.Clear(); ItemRightsService.Audit(db, user, "outfit_wear", "ok", null, null, user, null, $"outfit {folder.Id} \"{folder.Name}\" ({mode ?? "replace"})", now); await db.SaveChangesAsync(ct); }
        return result;
    }

    public static IEndpointRouteBuilder MapInventoryOutfitEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/inventory/outfits").WithTags("Inventory outfits").RequireAuthorization().AddEndpointFilter(InventoryEndpoints.StaleToConflict);
        group.MapGet("", async (HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => InventoryLinks.Who(c, out var me) ? Results.Ok(await ListAsync(db, me, t.GetUtcNow(), ct)) : Results.Unauthorized());
        group.MapGet("/current", async (HttpContext c, LifeVerseDbContext db, CancellationToken ct) =>
        {
            if (!InventoryLinks.Who(c, out var me)) return Results.Unauthorized();
            var avatar = await AvatarAsync(db, me, ct); if (avatar is null) return Results.NotFound();
            return Results.Ok((await WornAsync(db, me, avatar, ct)).Select(i => new { itemId = i.Id, name = i.DisplayName, assetId = i.AssetId }));
        });
        group.MapPost("", async (OutfitSaveRequest body, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => InventoryLinks.Who(c, out var me) ? Answer(await SaveAsync(db, me, body.Name, t.GetUtcNow(), ct)) : Results.Unauthorized());
        group.MapPut("/{folderId:guid}", async (Guid folderId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => InventoryLinks.Who(c, out var me) ? Answer(await UpdateAsync(db, me, folderId, t.GetUtcNow(), ct)) : Results.Unauthorized());
        group.MapPost("/{folderId:guid}/wear", async (Guid folderId, OutfitWearRequest body, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) =>
        {
            if (!InventoryLinks.Who(c, out var me)) return Results.Unauthorized();
            var result = await WearAsync(db, me, folderId, body.Mode, t.GetUtcNow(), ct);
            return result.Ok ? Results.Ok(result.Data ?? new { }) : result.Error switch
            {
                "not_found" => Results.NotFound(new { error = result.Error }),
                "bad_mode" or "look_invalid" => Results.BadRequest(new { error = result.Error }),
                _ => Results.Conflict(new { error = result.Error }),
            };
        });
        return endpoints;
    }

    private static IResult Answer(InventoryOutcome outcome) => outcome.Ok ? Results.Ok(outcome.Data) : outcome.Error switch
    {
        "not_found" => Results.NotFound(new { error = outcome.Error }),
        "bad_name" => Results.BadRequest(new { error = outcome.Error }),
        _ => Results.Conflict(new { error = outcome.Error }),
    };
}
