using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Assets;
using LifeVerse.Api.Modules.Inventory;
using LifeVerse.Shared.Avatar;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Users;

public sealed record BodyLayerWearRequest(int? Position = null);

/// <summary>
/// The layers worn on the skin (tattoos, alpha masks, universal layers), as the clothing layers of the Second Life viewer. A layer is an item of the inventory (its JSON is
/// <see cref="BodyLayerRules"/>); wearing it copies what it holds onto the avatar (<see cref="AvatarAppearance.BodyLayersJson"/>), in the order put on, so everybody who sees the
/// avatar gets it with the appearance and nothing has to be read from the inventory of somebody else. Changing a worn layer changes the copy; an item that is given away,
/// deleted or binned leaves the avatar the next time it is looked at.
/// </summary>
public static class BodyLayers
{
    private static async Task<Avatar?> AvatarOfAsync(LifeVerseDbContext db, Guid user, CancellationToken ct) =>
        await db.Avatars.Include(a => a.Appearance).SingleOrDefaultAsync(a => a.UserId == user, ct);

    /// <summary>The layer items the person holds, by item, with their category, maker and name.</summary>
    private static async Task<Dictionary<Guid, (InventoryItem Item, Asset Asset)>> HeldAsync(LifeVerseDbContext db, Guid user, IEnumerable<Guid> itemIds, CancellationToken ct)
    {
        var ids = itemIds.Distinct().ToList(); if (ids.Count == 0) return [];
        var rows = await (from i in InventoryLinks.Live(db, user).AsNoTracking()
                          join a in db.Assets.AsNoTracking() on i.AssetId equals a.Id
                          where ids.Contains(i.Id) && a.DeletedAt == null && (a.Category == "tattoos" || a.Category == "alphas" || a.Category == "universals")
                          select new { i, a }).ToListAsync(ct);
        return rows.ToDictionary(r => r.i.Id, r => (r.i, r.a));
    }

    /// <summary>
    /// Of the layers of a saved look (or of an avatar), the ones the person may still wear: the item is still theirs and still a layer, and its pictures still pass the check.
    /// The kept ones are read again from the item (it may have changed since). Returns the names of the ones dropped.
    /// </summary>
    public static async Task<(List<BodyLayer> Kept, List<string> Dropped)> KeepAsync(LifeVerseDbContext db, Guid user, IReadOnlyList<BodyLayer> layers, CancellationToken ct)
    {
        var held = await HeldAsync(db, user, layers.Where(l => l.ItemId != null).Select(l => l.ItemId!.Value), ct);
        var kept = new List<BodyLayer>(); var dropped = new List<string>();
        foreach (var layer in layers)
        {
            if (layer.ItemId is not { } id || !held.TryGetValue(id, out var row)) { dropped.Add(layer.Name.Length > 0 ? layer.Name : layer.Kind); continue; }
            kept.Add(layer);
        }
        return (kept, dropped);
    }

    /// <summary>Takes off the layers whose item the person no longer holds (true when something changed; the caller does not need to save).</summary>
    public static async Task<bool> ReconcileAsync(LifeVerseDbContext db, Guid avatarId, CancellationToken ct)
    {
        var appearance = await db.AvatarAppearances.SingleOrDefaultAsync(a => a.AvatarId == avatarId, ct); if (appearance is null) return false;
        var worn = BodyLayerRules.ReadWorn(appearance.BodyLayersJson); if (worn.Count == 0) return false;
        var user = await db.Avatars.AsNoTracking().Where(a => a.Id == avatarId).Select(a => a.UserId).SingleAsync(ct);
        var (kept, _) = await KeepAsync(db, user, worn, ct); if (kept.Count == worn.Count) return false;
        appearance.BodyLayersJson = BodyLayerRules.WriteWorn(kept); appearance.UpdatedAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(ct); return true;
    }

    /// <summary>The layers the person wears now, in order (each with its item and name).</summary>
    public static async Task<IReadOnlyList<BodyLayer>> WornAsync(LifeVerseDbContext db, Guid user, CancellationToken ct)
    {
        var avatar = await db.Avatars.AsNoTracking().Where(a => a.UserId == user).Select(a => a.Id).SingleOrDefaultAsync(ct); if (avatar == Guid.Empty) return [];
        await ReconcileAsync(db, avatar, ct);
        return BodyLayerRules.ReadWorn(await db.AvatarAppearances.AsNoTracking().Where(a => a.AvatarId == avatar).Select(a => a.BodyLayersJson).SingleOrDefaultAsync(ct));
    }

    /// <summary>
    /// Puts a layer item on (at the end, or at <paramref name="position"/> among the worn ones; wearing one already worn moves it). Its JSON and pictures are checked again:
    /// the pictures must be the wearer's or the maker's of the layer.
    /// </summary>
    public static Task<InventoryOutcome> WearAsync(LifeVerseDbContext db, AssetStorageService storage, Guid user, Guid itemId, int? position, DateTimeOffset now, CancellationToken ct) =>
        InventoryOrganizer.LockedAsync(db, user, ct, async () =>
        {
            var avatar = await AvatarOfAsync(db, user, ct); if (avatar?.Appearance is null) return InventoryOutcome.Fail("not_found");
            var read = await TextItems.ReadAsync(db, storage, user, itemId, ct); if (!read.Ok) return read;
            var view = (TextItemView)read.Data!; if (BodyLayerRules.KindOfCategory(view.Category) is not { } kind) return InventoryOutcome.Fail("not_a_layer");
            if (BodyLayerRules.Check(view.Text, kind) is { } bad) return InventoryOutcome.Fail(bad);
            var maker = await db.Assets.AsNoTracking().Where(a => a.Id == view.AssetId).Select(a => a.CreatorUserId).SingleAsync(ct);
            var layer = BodyLayerRules.Read(view.Text)! with { ItemId = itemId, Name = view.Name };
            if (await AvatarSkin.CheckAssetsAsync(db, user, BodyLayerRules.Assets([layer]), ct, maker) is { } picture) return InventoryOutcome.Fail(picture);
            var worn = BodyLayerRules.ReadWorn(avatar.Appearance.BodyLayersJson).Where(l => l.ItemId != itemId).ToList();
            if (worn.Count >= BodyLayerRules.MaxWorn) return InventoryOutcome.Fail("too_many_layers");
            worn.Insert(Math.Clamp(position ?? worn.Count, 0, worn.Count), layer);
            avatar.Appearance.BodyLayersJson = BodyLayerRules.WriteWorn(worn); avatar.Appearance.UpdatedAt = now; avatar.UpdatedAt = now;
            await db.SaveChangesAsync(ct); return InventoryOutcome.Done(worn);
        });

    /// <summary>Takes a layer off (nothing happens when it was not worn).</summary>
    public static Task<InventoryOutcome> TakeOffAsync(LifeVerseDbContext db, Guid user, Guid itemId, DateTimeOffset now, CancellationToken ct) =>
        InventoryOrganizer.LockedAsync(db, user, ct, async () =>
        {
            var avatar = await AvatarOfAsync(db, user, ct); if (avatar?.Appearance is null) return InventoryOutcome.Fail("not_found");
            var worn = BodyLayerRules.ReadWorn(avatar.Appearance.BodyLayersJson).ToList(); var left = worn.Where(l => l.ItemId != itemId).ToList();
            if (left.Count != worn.Count) { avatar.Appearance.BodyLayersJson = BodyLayerRules.WriteWorn(left); avatar.Appearance.UpdatedAt = now; avatar.UpdatedAt = now; await db.SaveChangesAsync(ct); }
            return InventoryOutcome.Done(left);
        });

    /// <summary>A worn layer whose item was just saved takes the new content (the caller saves). Nothing when it is not worn.</summary>
    public static async Task RefreshAsync(LifeVerseDbContext db, Guid user, Guid itemId, string name, string text, DateTimeOffset now, CancellationToken ct)
    {
        var appearance = await db.AvatarAppearances.Where(a => a.Avatar.UserId == user).SingleOrDefaultAsync(ct); if (appearance is null) return;
        var worn = BodyLayerRules.ReadWorn(appearance.BodyLayersJson).ToList(); var at = worn.FindIndex(l => l.ItemId == itemId); if (at < 0 || BodyLayerRules.Read(text) is not { } fresh) return;
        worn[at] = fresh with { ItemId = itemId, Name = name }; appearance.BodyLayersJson = BodyLayerRules.WriteWorn(worn); appearance.UpdatedAt = now;
    }

    private static object Views(IEnumerable<BodyLayer> layers) => layers.Select(l => new { itemId = l.ItemId, name = l.Name, kind = l.Kind, uv = l.Uv, regions = l.Regions.Keys.ToArray(), hides = l.Regions.Where(r => r.Value.Hide).Select(r => r.Key).ToArray() }).ToList();

    public static IEndpointRouteBuilder MapBodyLayerEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/avatar/layers").RequireAuthorization().WithTags("Users");
        group.MapGet("", async (HttpContext context, LifeVerseDbContext db, CancellationToken ct) =>
            !InventoryLinks.Who(context, out var user) ? Results.Unauthorized() : Results.Ok(new { layers = Views(await WornAsync(db, user, ct)), max = BodyLayerRules.MaxWorn }));
        group.MapPost("/{itemId:guid}", async (Guid itemId, BodyLayerWearRequest? request, HttpContext context, LifeVerseDbContext db, AssetStorageService storage, TimeProvider clock, CancellationToken ct) =>
        {
            if (!InventoryLinks.Who(context, out var user)) return Results.Unauthorized();
            var outcome = await WearAsync(db, storage, user, itemId, request?.Position, clock.GetUtcNow(), ct);
            return outcome.Ok ? Results.Ok(new { layers = Views((List<BodyLayer>)outcome.Data!) }) : outcome.Error is "not_found" ? Results.NotFound(new { error = outcome.Error }) : Results.BadRequest(new { error = outcome.Error });
        });
        group.MapDelete("/{itemId:guid}", async (Guid itemId, HttpContext context, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (!InventoryLinks.Who(context, out var user)) return Results.Unauthorized();
            var outcome = await TakeOffAsync(db, user, itemId, clock.GetUtcNow(), ct);
            return outcome.Ok ? Results.Ok(new { layers = Views((List<BodyLayer>)outcome.Data!) }) : Results.NotFound(new { error = outcome.Error });
        });
        return endpoints;
    }
}
