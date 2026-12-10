using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text.Json;
using LifeVerse.Api.Data;
using LifeVerse.Shared.Avatar;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Users;

public sealed record LookNameRequest(string Name);
public sealed record LookImportRequest(string Code, string? Name);

/// <summary>
/// What a saved look holds: the whole appearance except the name of the avatar and the camera preferences, which belong to the person. Looks saved now also
/// hold which custom body was worn and the animation overrides (<see cref="LookSnapshot.WithBodyAndAnimations"/>); older looks do not, and putting them on leaves the body and animations as they are.
/// </summary>
public sealed record LookSnapshot(string BaseModel, string SkinColor, string HairColor, string HairStyle, string EyeColor, string BeardStyle,
    string BodySettingsJson, string FaceSettingsJson, string OutfitsJson, string AttachmentsJson, IReadOnlyList<EquippedItemRequest> EquippedItems,
    bool WithBodyAndAnimations = false, Guid? CustomModelId = null, string? AnimationOverridesJson = null, bool WithAttachments = false, IReadOnlyList<LookAttachment>? BodyAttachments = null, string? SkinSettingsJson = null, string? BodyLayersJson = null);

public sealed record LookSummary(Guid Id, string Name, DateTimeOffset UpdatedAt, string? ShareCode, string SkinColor, string HairColor, string HairStyle, IReadOnlyList<EquippedItemRequest> EquippedItems, bool Full = false, bool CustomBody = false, int AnimationOverrides = 0, int BodyAttachments = 0);

public sealed record LookResult(bool Ok, string? Error = null, object? Data = null);

/// <summary>Saved looks: several named appearances per avatar that can be saved, put on, duplicated, shared with a code and imported.</summary>
public static class AvatarLooks
{
    public const int MaxLooks = 20;
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static IEndpointRouteBuilder MapAvatarLookEndpoints(this RouteGroupBuilder group)
    {
        var looks = group.MapGroup("/avatar/looks");
        looks.MapGet("", async (HttpContext c, LifeVerseDbContext db, CancellationToken ct) => User(c) is { } user ? Results.Ok(await ListAsync(db, user, ct)) : Results.Unauthorized());
        looks.MapPost("", async (LookNameRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => await Run(c, user => SaveCurrentAsync(db, user, r.Name, t.GetUtcNow(), ct)));
        looks.MapPost("/import", async (LookImportRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => await Run(c, user => ImportAsync(db, user, r.Code, r.Name, t.GetUtcNow(), ct)));
        looks.MapPost("/{id:guid}/apply", async (Guid id, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => await Run(c, user => ApplyAsync(db, user, id, t.GetUtcNow(), ct)));
        looks.MapPost("/{id:guid}/duplicate", async (Guid id, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => await Run(c, user => DuplicateAsync(db, user, id, t.GetUtcNow(), ct)));
        looks.MapPut("/{id:guid}", async (Guid id, LookNameRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => await Run(c, user => RenameAsync(db, user, id, r.Name, t.GetUtcNow(), ct)));
        looks.MapPost("/{id:guid}/share", async (Guid id, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => await Run(c, user => ShareAsync(db, user, id, true, t.GetUtcNow(), ct)));
        looks.MapDelete("/{id:guid}/share", async (Guid id, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => await Run(c, user => ShareAsync(db, user, id, false, t.GetUtcNow(), ct)));
        looks.MapDelete("/{id:guid}", async (Guid id, HttpContext c, LifeVerseDbContext db, CancellationToken ct) => await Run(c, user => DeleteAsync(db, user, id, ct)));
        return group;
    }

    private static Guid? User(HttpContext context) => Guid.TryParse(context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var id) ? id : null;

    private static async Task<IResult> Run(HttpContext context, Func<Guid, Task<LookResult>> operation)
    {
        if (User(context) is not { } user) return Results.Unauthorized();
        var result = await operation(user);
        return result.Ok ? Results.Ok(result.Data ?? new { }) : result.Error switch
        {
            "not_found" => Results.NotFound(new { error = result.Error }),
            "bad_name" or "bad_code" or "look_invalid" => Results.BadRequest(new { error = result.Error }),
            _ => Results.Conflict(new { error = result.Error })
        };
    }

    private static async Task<Avatar?> AvatarOfAsync(LifeVerseDbContext db, Guid user, CancellationToken ct) =>
        await db.Avatars.Include(a => a.Appearance).Include(a => a.EquippedItems).SingleOrDefaultAsync(a => a.UserId == user, ct);

    private static string? CleanName(string? name)
    {
        var text = (name ?? string.Empty).Trim();
        return text.Length is < 1 or > 40 || text.Any(char.IsControl) ? null : text;
    }

    /// <summary>The current appearance of an avatar as a snapshot.</summary>
    public static LookSnapshot Snapshot(Avatar avatar)
    {
        var response = UserEndpoints.ToResponse(avatar);
        return new LookSnapshot(response.BaseModel, response.SkinColor, response.HairColor, response.HairStyle, response.EyeColor, response.BeardStyle,
            response.BodySettingsJson, response.FaceSettingsJson, response.OutfitsJson, response.AttachmentsJson, response.EquippedItems,
            WithBodyAndAnimations: true, CustomModelId: avatar.CustomModelId, AnimationOverridesJson: response.AnimationOverridesJson, SkinSettingsJson: response.SkinSettingsJson, BodyLayersJson: response.BodyLayersJson);
    }

    /// <summary>The request that would save a snapshot over an avatar, so the same validation as a normal save applies.</summary>
    public static SaveAvatarRequest ToRequest(Avatar avatar, LookSnapshot look) => new(avatar.DisplayName, look.BaseModel, look.SkinColor, look.HairColor, look.HairStyle,
        avatar.Appearance?.CameraSensitivity ?? .003f, avatar.Appearance?.InvertCameraY ?? false, look.EquippedItems, look.EyeColor, look.BeardStyle, look.BodySettingsJson, look.FaceSettingsJson, look.OutfitsJson, look.AttachmentsJson, look.SkinSettingsJson);

    private static LookSnapshot? Read(string json) { try { return JsonSerializer.Deserialize<LookSnapshot>(json, Options); } catch (JsonException) { return null; } }

    private static LookSummary Summary(AvatarLook look)
    {
        var snapshot = Read(look.SnapshotJson);
        return new LookSummary(look.Id, look.Name, look.UpdatedAt, look.ShareCode, snapshot?.SkinColor ?? "#C98F65", snapshot?.HairColor ?? "#2B1B14", snapshot?.HairStyle ?? "short", snapshot?.EquippedItems ?? [], snapshot?.WithBodyAndAnimations == true, snapshot?.CustomModelId is not null, snapshot is { WithBodyAndAnimations: true } full ? AvatarAnimations.ReadOverrides(full.AnimationOverridesJson).Count : 0, snapshot?.BodyAttachments?.Count ?? 0);
    }

    public static async Task<IReadOnlyList<LookSummary>> ListAsync(LifeVerseDbContext db, Guid user, CancellationToken ct)
    {
        var avatar = await db.Avatars.AsNoTracking().SingleOrDefaultAsync(a => a.UserId == user, ct); if (avatar is null) return [];
        return [.. (await db.AvatarLooks.AsNoTracking().Where(l => l.AvatarId == avatar.Id).OrderBy(l => l.Name).ToListAsync(ct)).Select(Summary)];
    }

    /// <summary>A name that is free for this avatar: the wanted one, or with " (2)", " (3)" added.</summary>
    private static async Task<string?> FreeNameAsync(LifeVerseDbContext db, Guid avatarId, string wanted, CancellationToken ct)
    {
        var taken = (await db.AvatarLooks.AsNoTracking().Where(l => l.AvatarId == avatarId).Select(l => l.Name).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!taken.Contains(wanted)) return wanted;
        for (var n = 2; n < 100; n++)
        {
            var suffix = $" ({n})"; var candidate = (wanted.Length + suffix.Length > 40 ? wanted[..(40 - suffix.Length)] : wanted) + suffix;
            if (!taken.Contains(candidate)) return candidate;
        }
        return null;
    }

    private static async Task<LookResult> SaveAsync(LifeVerseDbContext db, CancellationToken ct, object? data = null)
    {
        try { await db.SaveChangesAsync(ct); return new LookResult(true, null, data); }
        catch (Exception exception) when (exception is DbUpdateException or InvalidOperationException) { foreach (var entry in db.ChangeTracker.Entries().ToList()) entry.State = EntityState.Detached; return new LookResult(false, "conflict"); }
    }

    /// <summary>Saves what the avatar looks like now under a name; a name already in use is refused.</summary>
    public static async Task<LookResult> SaveCurrentAsync(LifeVerseDbContext db, Guid user, string? name, DateTimeOffset now, CancellationToken ct)
    {
        var clean = CleanName(name); if (clean is null) return new LookResult(false, "bad_name");
        var avatar = await AvatarOfAsync(db, user, ct); if (avatar is null) return new LookResult(false, "not_found");
        var existing = await db.AvatarLooks.Where(l => l.AvatarId == avatar.Id).ToListAsync(ct);
        if (existing.Any(l => string.Equals(l.Name, clean, StringComparison.OrdinalIgnoreCase))) return new LookResult(false, "name_taken");
        if (existing.Count >= MaxLooks) return new LookResult(false, "too_many_looks");
        var look = new AvatarLook { Id = Guid.NewGuid(), AvatarId = avatar.Id, Name = clean, SnapshotJson = JsonSerializer.Serialize(Snapshot(avatar) with { WithAttachments = true, BodyAttachments = await AvatarAttachments.SnapshotAsync(db, avatar.Id, ct) }, Options), CreatedAt = now, UpdatedAt = now };
        db.AvatarLooks.Add(look);
        return await SaveAsync(db, ct, Summary(look));
    }

    /// <summary>Puts a saved look on. The snapshot goes through the same validation as any appearance, so a look that no longer fits the rules is refused instead of applied.</summary>
    public static async Task<LookResult> ApplyAsync(LifeVerseDbContext db, Guid user, Guid id, DateTimeOffset now, CancellationToken ct)
    {
        var avatar = await AvatarOfAsync(db, user, ct); if (avatar is null) return new LookResult(false, "not_found");
        var look = await db.AvatarLooks.SingleOrDefaultAsync(l => l.Id == id && l.AvatarId == avatar.Id, ct); if (look is null) return new LookResult(false, "not_found");
        if (Read(look.SnapshotJson) is not { } snapshot) return new LookResult(false, "look_invalid");
        return await ApplySnapshotAsync(db, user, avatar, snapshot, now, ct);
    }

    /// <summary>
    /// "Adicionar" of an outfit, as in the Second Life viewer: the pieces and objects of the look are put on over what is worn now. A piece takes the place of the one in its slot;
    /// objects are added to the ones worn; the body, skin, shape, hair, eyes and animations stay as they are. It goes through the same checks and is saved at once, like "Vestir".
    /// </summary>
    public static async Task<LookResult> AddAsync(LifeVerseDbContext db, Guid user, Guid id, DateTimeOffset now, CancellationToken ct)
    {
        var avatar = await AvatarOfAsync(db, user, ct); if (avatar is null) return new LookResult(false, "not_found");
        var look = await db.AvatarLooks.AsNoTracking().SingleOrDefaultAsync(l => l.Id == id && l.AvatarId == avatar.Id, ct); if (look is null) return new LookResult(false, "not_found");
        if (Read(look.SnapshotJson) is not { } outfit) return new LookResult(false, "look_invalid");
        var current = Snapshot(avatar) with { WithAttachments = true, BodyAttachments = await AvatarAttachments.SnapshotAsync(db, avatar.Id, ct) };
        return await ApplySnapshotAsync(db, user, avatar, Merge(current, outfit), now, ct);
    }

    /// <summary>What is worn now with the pieces and objects of another look added: pieces replace the ones of their slot (never the hair or the eyes, which are part of the body), objects not worn yet are added.</summary>
    public static LookSnapshot Merge(LookSnapshot current, LookSnapshot added)
    {
        var slots = current.EquippedItems.ToDictionary(i => i.Slot, StringComparer.OrdinalIgnoreCase);
        foreach (var piece in added.EquippedItems.Where(i => i.Slot is not ("hair" or "eyes"))) slots[piece.Slot] = piece;
        var objects = (current.BodyAttachments ?? []).ToList(); var worn = objects.Select(o => o.InventoryItemId).ToHashSet();
        if (added.WithAttachments) objects.AddRange((added.BodyAttachments ?? []).Where(o => !worn.Contains(o.InventoryItemId)));
        var layers = BodyLayerRules.ReadWorn(current.BodyLayersJson).ToList(); var on = layers.Where(l => l.ItemId != null).Select(l => l.ItemId!.Value).ToHashSet();
        layers.AddRange(BodyLayerRules.ReadWorn(added.BodyLayersJson).Where(l => l.ItemId is { } id && !on.Contains(id)));   // the layers of the outfit go over the ones worn
        return current with { EquippedItems = [.. slots.Values], WithAttachments = true, BodyAttachments = objects, WithBodyAndAnimations = false, BodyLayersJson = BodyLayerRules.WriteWorn(layers) };
    }

    /// <summary>Saves what the avatar looks like now over a saved look (the "Atualizar" of an outfit), keeping its name and code.</summary>
    public static async Task<LookResult> OverwriteAsync(LifeVerseDbContext db, Guid user, Guid id, DateTimeOffset now, CancellationToken ct)
    {
        var avatar = await AvatarOfAsync(db, user, ct); if (avatar is null) return new LookResult(false, "not_found");
        var look = await db.AvatarLooks.SingleOrDefaultAsync(l => l.Id == id && l.AvatarId == avatar.Id, ct); if (look is null) return new LookResult(false, "not_found");
        look.SnapshotJson = JsonSerializer.Serialize(Snapshot(avatar) with { WithAttachments = true, BodyAttachments = await AvatarAttachments.SnapshotAsync(db, avatar.Id, ct) }, Options); look.UpdatedAt = now;
        return await SaveAsync(db, ct, Summary(look));
    }

    /// <summary>The snapshot a look holds (null when it cannot be read).</summary>
    public static LookSnapshot? SnapshotOf(AvatarLook look) => Read(look.SnapshotJson);

    /// <summary>Puts a snapshot on the avatar after the same checks as any appearance, and saves everything in one step: the avatar is never left half dressed.</summary>
    public static async Task<LookResult> ApplySnapshotAsync(LifeVerseDbContext db, Guid user, Avatar avatar, LookSnapshot snapshot, DateTimeOffset now, CancellationToken ct)
    {
        var request = ToRequest(avatar, snapshot); var skippedSkin = false;
        if (AvatarCatalog.Validate(request, await AvatarWearables.ResolverAsync(db, avatar.Id, ct)).Count > 0) return new LookResult(false, "look_invalid");
        // the pictures of the skin must still be the person's: a picture given away or deleted since leaves the skin plain (reported), not the look refused
        if (request.SkinSettingsJson is not null && await AvatarSkin.CheckPicturesAsync(db, user, request.SkinSettingsJson, ct) is not null) { request = request with { SkinSettingsJson = SkinRules.Write(SkinRules.Read(request.SkinSettingsJson) with { Regions = new Dictionary<string, SkinLayer>() }) }; skippedSkin = true; }

        // the body and the animations come back too, as far as they still exist: what was deleted since is left out and reported, not a reason to refuse the look
        var skipped = new List<string>(); if (skippedSkin) skipped.Add("skin_pictures"); var previousBody = avatar.CustomModelId; Dictionary<string, string>? overrides = null;
        if (snapshot.WithBodyAndAnimations)
        {
            Guid? body = null;
            if (snapshot.CustomModelId is { } wanted)
            {
                if (await db.AvatarModels.AsNoTracking().AnyAsync(m => m.Id == wanted && m.AvatarId == avatar.Id && m.DeletedAt == null, ct)) body = wanted; else skipped.Add("body");
            }
            avatar.CustomModelId = body;
            var (clean, dropped) = await AvatarAnimations.FilterOverridesAsync(db, avatar.Id, AvatarAnimations.ReadOverrides(snapshot.AnimationOverridesJson), ct);
            overrides = clean; skipped.AddRange(dropped.Select(state => "animation:" + state));
        }
        if (request.EquippedItems.Any(i => AvatarRules.IsCustom(i.ItemKey)) && (await AvatarWearables.CheckOutfitAsync(db, avatar, request.EquippedItems, ct)).Count > 0) { avatar.CustomModelId = previousBody; return new LookResult(false, "look_invalid"); }
        UserEndpoints.ApplyAvatar(db, avatar, request, now);
        if (overrides is not null && avatar.Appearance is not null) { avatar.Appearance.AnimationOverridesJson = AvatarAnimations.WriteOverrides(overrides); avatar.Appearance.UpdatedAt = now; }
        if (snapshot.BodyLayersJson is not null && avatar.Appearance is not null) { var (kept, dropped) = await BodyLayers.KeepAsync(db, user, BodyLayerRules.ReadWorn(snapshot.BodyLayersJson), ct); avatar.Appearance.BodyLayersJson = BodyLayerRules.WriteWorn(kept); avatar.Appearance.UpdatedAt = now; skipped.AddRange(dropped.Select(name => "layer:" + name)); }
        if (snapshot.WithAttachments) skipped.AddRange(await AvatarAttachments.RestoreAsync(db, avatar, snapshot.BodyAttachments ?? [], now, ct));
        if (snapshot.WithBodyAndAnimations) avatar.UpdatedAt = now;
        return await SaveAsync(db, ct, UserEndpoints.ToResponse(avatar, await AvatarModels.ActiveAsync(db, avatar, ct), await AvatarWearables.WornInfoAsync(db, avatar, ct), await AvatarAnimations.FilesInfoAsync(db, avatar, ct), LifeVerse.Api.Modules.Groups.GroupService.LabelOf(await LifeVerse.Api.Modules.Groups.GroupService.ActiveOfAsync(db, avatar.UserId, ct))) with { LookSkipped = skipped });
    }

    public static async Task<LookResult> DuplicateAsync(LifeVerseDbContext db, Guid user, Guid id, DateTimeOffset now, CancellationToken ct)
    {
        var avatar = await AvatarOfAsync(db, user, ct); if (avatar is null) return new LookResult(false, "not_found");
        var look = await db.AvatarLooks.AsNoTracking().SingleOrDefaultAsync(l => l.Id == id && l.AvatarId == avatar.Id, ct); if (look is null) return new LookResult(false, "not_found");
        if (await db.AvatarLooks.CountAsync(l => l.AvatarId == avatar.Id, ct) >= MaxLooks) return new LookResult(false, "too_many_looks");
        var name = await FreeNameAsync(db, avatar.Id, (look.Name.Length > 33 ? look.Name[..33] : look.Name) + " (cópia)", ct); if (name is null) return new LookResult(false, "name_taken");
        var copy = new AvatarLook { Id = Guid.NewGuid(), AvatarId = avatar.Id, Name = name, SnapshotJson = look.SnapshotJson, CreatedAt = now, UpdatedAt = now };
        db.AvatarLooks.Add(copy);
        return await SaveAsync(db, ct, Summary(copy));
    }

    public static async Task<LookResult> RenameAsync(LifeVerseDbContext db, Guid user, Guid id, string? name, DateTimeOffset now, CancellationToken ct)
    {
        var clean = CleanName(name); if (clean is null) return new LookResult(false, "bad_name");
        var avatar = await AvatarOfAsync(db, user, ct); if (avatar is null) return new LookResult(false, "not_found");
        var look = await db.AvatarLooks.SingleOrDefaultAsync(l => l.Id == id && l.AvatarId == avatar.Id, ct); if (look is null) return new LookResult(false, "not_found");
        if (await db.AvatarLooks.AnyAsync(l => l.AvatarId == avatar.Id && l.Id != id && l.Name.ToLower() == clean.ToLower(), ct)) return new LookResult(false, "name_taken");
        look.Name = clean; look.UpdatedAt = now;
        if (await db.InventoryFolders.FirstOrDefaultAsync(f => f.LookId == id && f.OwnerUserId == user && f.DeletedAt == null, ct) is { } outfit // the outfit folder keeps the look's name, when no folder beside it has it
            && !await db.InventoryFolders.AnyAsync(f => f.OwnerUserId == user && f.ParentId == outfit.ParentId && f.Id != outfit.Id && f.DeletedAt == null && f.Name.ToLower() == clean.ToLower(), ct)) { outfit.Name = clean; outfit.UpdatedAt = now; }
        return await SaveAsync(db, ct, Summary(look));
    }

    public static async Task<LookResult> DeleteAsync(LifeVerseDbContext db, Guid user, Guid id, CancellationToken ct)
    {
        var avatar = await db.Avatars.AsNoTracking().SingleOrDefaultAsync(a => a.UserId == user, ct); if (avatar is null) return new LookResult(false, "not_found");
        var look = await db.AvatarLooks.SingleOrDefaultAsync(l => l.Id == id && l.AvatarId == avatar.Id, ct); if (look is null) return new LookResult(false, "not_found");
        db.AvatarLooks.Remove(look);
        foreach (var outfit in await db.InventoryFolders.Where(f => f.LookId == id && f.OwnerUserId == user).ToListAsync(ct)) // its outfit folder goes to the bin with its links, as a folder of links
        {
            outfit.LookId = null;
            if (outfit.DeletedAt is not null) continue;
            var stamp = DateTimeOffset.UtcNow; outfit.DeletedAt = stamp; outfit.UpdatedAt = stamp;
            foreach (var link in await db.InventoryLinks.Where(l => l.FolderId == outfit.Id && l.DeletedAt == null).ToListAsync(ct)) { link.DeletedAt = stamp; link.DeletedWithFolderId = outfit.Id; }
        }
        return await SaveAsync(db, ct);
    }

    /// <summary>Turns sharing on (a short code anybody can import) or off (the code stops working).</summary>
    public static async Task<LookResult> ShareAsync(LifeVerseDbContext db, Guid user, Guid id, bool on, DateTimeOffset now, CancellationToken ct)
    {
        var avatar = await db.Avatars.AsNoTracking().SingleOrDefaultAsync(a => a.UserId == user, ct); if (avatar is null) return new LookResult(false, "not_found");
        var look = await db.AvatarLooks.SingleOrDefaultAsync(l => l.Id == id && l.AvatarId == avatar.Id, ct); if (look is null) return new LookResult(false, "not_found");
        if (on && look.ShareCode is null)
        {
            string code; do { code = NewCode(); } while (await db.AvatarLooks.AnyAsync(l => l.ShareCode == code, ct));
            look.ShareCode = code;
        }
        else if (!on) look.ShareCode = null;
        look.UpdatedAt = now;
        return await SaveAsync(db, ct, Summary(look));
    }

    private static string NewCode() => new([.. Enumerable.Range(0, 8).Select(_ => CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)])]);

    /// <summary>Copies a shared look into the looks of this avatar. The copy is validated like any look, so nothing the rules forbid can come in through a code.</summary>
    public static async Task<LookResult> ImportAsync(LifeVerseDbContext db, Guid user, string? code, string? name, DateTimeOffset now, CancellationToken ct)
    {
        var clean = (code ?? string.Empty).Trim().ToUpperInvariant();
        if (clean.Length != 8 || clean.Any(c => !CodeAlphabet.Contains(c))) return new LookResult(false, "bad_code");
        var avatar = await AvatarOfAsync(db, user, ct); if (avatar is null) return new LookResult(false, "not_found");
        var source = await db.AvatarLooks.AsNoTracking().SingleOrDefaultAsync(l => l.ShareCode == clean, ct); if (source is null) return new LookResult(false, "not_found");
        if (Read(source.SnapshotJson) is not { } snapshot || AvatarCatalog.Validate(ToRequest(avatar, snapshot)).Count > 0) return new LookResult(false, "look_invalid");
        if (await db.AvatarLooks.CountAsync(l => l.AvatarId == avatar.Id, ct) >= MaxLooks) return new LookResult(false, "too_many_looks");
        var wanted = CleanName(name) ?? source.Name;
        var free = await FreeNameAsync(db, avatar.Id, wanted, ct); if (free is null) return new LookResult(false, "name_taken");
        // the body and the animation files of the sender are theirs: they do not come in through a code, so the copy leaves the body and animations of whoever puts it on as they are
        var stripped = snapshot with { WithBodyAndAnimations = false, CustomModelId = null, AnimationOverridesJson = null, WithAttachments = false, BodyAttachments = null, SkinSettingsJson = null, BodyLayersJson = null }; // and so are the pictures of their skin and the layers they wear // the objects of the sender are theirs too
        var copy = new AvatarLook { Id = Guid.NewGuid(), AvatarId = avatar.Id, Name = free, SnapshotJson = JsonSerializer.Serialize(stripped, Options), CreatedAt = now, UpdatedAt = now };
        db.AvatarLooks.Add(copy);
        return await SaveAsync(db, ct, Summary(copy));
    }
}
