using System.Text.Json;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Assets;
using LifeVerse.Api.Modules.Inventory;
using LifeVerse.Api.Modules.Land;
using LifeVerse.Api.Modules.Platform;
using LifeVerse.Shared.Building;
using LifeVerse.Shared.Items;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Worlds;

/// <summary>
/// Between the world and the inventory, as in the menu of the right button: "Pegar" (the object leaves the world and goes to its owner's inventory), "Pegar cópia" (a copy goes to the
/// inventory and the original stays exactly where it is) and "Criar cópia" (a duplicate next to the original). Everything is decided here from the objects as they are stored, never
/// from what a client sends about them, so the rights cannot be bypassed: the client names objects, the server reads them. A click on one part of a linkset acts on the whole linkset,
/// all or nothing, and the copies keep its tree.
/// </summary>
public static partial class BuildOperations
{
    /// <summary>The objects named, plus every live member of the linksets they belong to; null when one of them does not exist (any more) on this island.</summary>
    internal static async Task<List<BuildObject>?> WithLinksetsAsync(LifeVerseDbContext db, Guid islandId, Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return null;
        var named = await db.BuildObjects.Where(x => ids.Contains(x.Id) && x.IslandId == islandId && x.DeletedAt == null).ToListAsync(ct); if (named.Count != ids.Length) return null;
        var groups = named.Where(o => o.GroupId is not null).Select(o => o.GroupId!.Value).Distinct().ToList(); if (groups.Count == 0) return named;
        var members = await db.BuildObjects.Where(x => x.IslandId == islandId && x.DeletedAt == null && x.GroupId != null && groups.Contains(x.GroupId!.Value) && !ids.Contains(x.Id)).ToListAsync(ct);
        return [.. named, .. members];
    }

    /// <summary>The name a construction is kept under: the one asked for, or that of the root of the (first) linkset, or of the only object.</summary>
    private static string PackageName(IReadOnlyList<BuildObject> objects, ServerBuildOperationRequest request)
    {
        if (request.Properties is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String && n.GetString() is { } asked && asked.Trim().Length is > 0 and <= 120) return asked.Trim();
        var root = objects.FirstOrDefault(o => o.ParentObjectId is null) ?? objects[0];
        return objects.Count == 1 ? root.Name : $"{root.Name} (+{objects.Count - 1})";
    }

    /// <summary>
    /// The objects as a construction keeps them, each with the Lua scripts that run in it (name, source, whether it runs, its limits), so a construction taken, copied, returned or
    /// bought works again when it is placed. Scripts that are only drafts of the editor are not part of the object; deleted ones are gone.
    /// </summary>
    internal static async Task<List<PackageSourceDto>> SourcesWithScriptsAsync(LifeVerseDbContext db, IReadOnlyCollection<BuildObject> objects, CancellationToken ct)
    {
        var ids = objects.Select(o => o.Id).ToList();
        var scripts = (await db.ObjectScripts.AsNoTracking().Where(s => ids.Contains(s.ObjectId)).OrderBy(s => s.CreatedAt).ToListAsync(ct))
            .GroupBy(s => s.ObjectId).ToDictionary(g => g.Key, g => g.Take(PackageDocument.MaxScriptsPerObject).Select(s => new PackageScriptDto(s.Name, s.Source, s.Status, s.InstructionBudget, s.MemoryLimitKb)).ToArray());
        return objects.Select(o => new PackageSourceDto(o.PrimitiveType, o.Name, o.Description, o.PositionX, o.PositionY, o.PositionZ, o.RotationX, o.RotationY, o.RotationZ, o.ScaleX, o.ScaleY, o.ScaleZ, o.MaterialJson, o.GeometryJson, o.PhysicsJson, o.ContentJson, o.GroupId, o.Id, o.ParentObjectId, o.PivotX, o.PivotY, o.PivotZ, scripts.GetValueOrDefault(o.Id))).ToList();
    }

    /// <summary>
    /// Sets up again the scripts a placed construction carries, in the objects just made from it, owned by whoever placed it. Each must still be a valid script within the limits (a
    /// construction saved by a client is not trusted), and the land must accept scripts. Their limits never exceed those of a script written on the spot.
    /// </summary>
    internal static string? AddPackageScripts(LifeVerseDbContext db, Guid owner, IReadOnlyList<BuildObject> made, PackageDto package, DateTimeOffset now)
    {
        for (var i = 0; i < made.Count && i < package.Objects.Length; i++)
            foreach (var script in package.Objects[i].Scripts ?? [])
            {
                var compiled = LifeVerse.Scripting.ScriptCompiler.Compile(script.Source); if (!compiled.Valid) return $"{made[i].Name}: o script \"{script.Name}\" não é válido.";
                db.ObjectScripts.Add(new ObjectScript
                {
                    Id = Guid.NewGuid(), ObjectId = made[i].Id, OwnerUserId = owner, Name = script.Name.Trim(), Source = script.Source, Version = 1, Status = script.Status == "quarantined" ? "quarantined" : "active", // a script put in quarantine stays there: taking and placing the object never clears it
                    InstructionBudget = Math.Clamp(script.InstructionBudget, 1, 10000), MemoryLimitKb = Math.Clamp(script.MemoryLimitKb, 16, 256), CreatedAt = now, UpdatedAt = now,
                });
            }
        return null;
    }

    // ---- take ------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// "Pegar": the owner takes their own objects (whole linksets) into their inventory, as one construction; the objects leave the world. Only one's own objects can be taken
    /// (somebody else's are bought, or sent back to their owner by whoever manages the land). A protected object must be unprotected first.
    /// </summary>
    private static async Task<IResult> TakeAsync(ServerBuildOperationRequest request, Island island, Guid actor, bool isAdmin, List<ParcelFacts> parcels, LifeVerseDbContext db, AssetStorageService storage, DateTimeOffset now, CancellationToken ct)
    {
        var ids = (request.ObjectIds ?? (request.ObjectId is { } one ? [one] : [])).Distinct().ToArray();
        if (ids.Length == 0 || ids.Length > BuildPackageLimits.MaxReturnAtOnce) return Refuse(400, "invalid_operation");
        var objects = await WithLinksetsAsync(db, island.Id, ids, ct); if (objects is null) return Refuse(404, "not_found");
        if (objects.Count > BuildPackageLimits.MaxReturnAtOnce) return Refuse(409, "too_many_objects");
        if (objects.FirstOrDefault(o => o.OwnerUserId != actor) is { } other) return Refuse(403, "not_owner", $"{other.Name}: não é seu.");
        if (objects.FirstOrDefault(o => o.EditLocked) is { } locked) return Refuse(403, "object_protected", $"{locked.Name} está protegido contra edição.");
        var taking = request with { ObjectIds = objects.Select(o => o.Id).ToArray(), ObjectId = null };
        return await ReturnAsync(taking, island, actor, isAdmin, parcels, db, storage, now, ct, PackageName(objects, request));
    }

    // ---- take a copy -------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// "Pegar cópia": a copy of the objects (whole linksets) goes to the actor's inventory as one construction; the world does not change at all. The owner may when the object can be
    /// copied. Anybody else may only when the owner marked it "qualquer um pode copiar" and it can be copied and passed on; they get the rights the owner set for the next owner.
    /// </summary>
    private static async Task<IResult> TakeCopyAsync(ServerBuildOperationRequest request, Island island, Guid actor, LifeVerseDbContext db, AssetStorageService storage, DateTimeOffset now, CancellationToken ct)
    {
        var ids = (request.ObjectIds ?? (request.ObjectId is { } one ? [one] : [])).Distinct().ToArray();
        if (ids.Length == 0 || ids.Length > BuildPackageLimits.MaxReturnAtOnce) return Refuse(400, "invalid_operation");
        var objects = await WithLinksetsAsync(db, island.Id, ids, ct); if (objects is null) return Refuse(404, "not_found");
        if (objects.Count > BuildPackageLimits.MaxReturnAtOnce) return Refuse(409, "too_many_objects");

        var rights = new List<ItemPermissions>(); var owners = objects.Select(o => o.OwnerUserId).Distinct().ToList();
        foreach (var o in objects)
        {
            var effective = await ObjectRights.EffectiveAsync(db, o, ct);
            if (!ItemRights.IsCopyable(effective.Owner)) return Refuse(403, "no_copy", $"{o.Name}: não pode ser copiado.");
            if (o.OwnerUserId == actor) { rights.Add(effective); continue; }
            if (!BuildSharing.Flag(o.PermissionsJson, "anyoneCopy")) return Refuse(403, "copy_not_allowed", $"{o.Name}: o dono não permite cópias.");
            if (!ItemRights.Has(effective.Owner, Right.Transfer)) return Refuse(403, "no_transfer", $"{o.Name}: não pode ser passado adiante.");
            rights.Add(new ItemPermissions(effective.Owner, ItemRights.None, effective.NextOwner).ForNextOwner());
        }
        var others = owners.Where(o => o != actor).ToList();
        if (others.Count > 0 && await db.UserBlocks.AnyAsync(b => (b.UserId == actor && others.Contains(b.BlockedUserId)) || (others.Contains(b.UserId) && b.BlockedUserId == actor), ct)) return Refuse(403, "blocked");

        var composed = ItemPermissions.Compose(rights); var arrives = new ItemPermissions(composed.Owner, ItemRights.None, composed.NextOwner);
        var name = PackageName(objects, request);
        var made = await BuildPackageStore.SaveAsync(db, storage, actor, PackageDocument.Create(name, await SourcesWithScriptsAsync(db, objects, ct)), now, ct, arrives, others.Count == 0 ? "take_copy" : "copied");
        if (others.Count > 0) ItemRightsService.RecordOwner(db, made, actor, others[0], "copy", now);
        foreach (var o in objects)
            db.BuildOperations.Add(new BuildOperation { Id = Guid.NewGuid(), IslandId = island.Id, ObjectId = o.Id, ActorUserId = actor, Operation = "take_copy", PayloadJson = JsonSerializer.Serialize(new { itemId = made.Id }), Revision = o.Revision, CreatedAt = now });
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { operation = "take_copy", actorUserId = actor, objectIds = objects.Select(o => o.Id).ToArray(), itemId = made.Id, name, copied = objects.Count, rights = ItemRights.Letters(made.OwnerRights) });
    }

    // ---- duplicate in the world --------------------------------------------------------------------------------------------------------

    /// <summary>
    /// "Criar cópia": a duplicate of one's own objects (whole linksets) next to them, moved by the offset asked for (at most 64 m; one metre to the side when none). The object
    /// must be copyable; the copies go through the same checks as new objects (where one may build, scripts, limits) and keep what the originals are: their creator, rights,
    /// settings, the linkset tree and the scripts that run in them. All or nothing.
    /// </summary>
    private static async Task<IResult> DuplicateAsync(ServerBuildOperationRequest request, Island island, Guid actor, bool isAdmin, bool hasBuild, List<ParcelFacts> parcels, LifeVerseDbContext db, DateTimeOffset now, CancellationToken ct)
    {
        var ids = (request.ObjectIds ?? (request.ObjectId is { } one ? [one] : [])).Distinct().ToArray();
        if (ids.Length == 0 || ids.Length > LinksetRules.MaxMembers) return Refuse(400, "invalid_operation");
        var (dx, dy, dz) = request.OriginX == 0 && request.OriginY == 0 && request.OriginZ == 0 ? (1f, 0f, 0f) : (request.OriginX, request.OriginY, request.OriginZ);
        if (new[] { dx, dy, dz }.Any(v => !float.IsFinite(v) || Math.Abs(v) > 64f)) return Refuse(400, "invalid_operation");
        var objects = await WithLinksetsAsync(db, island.Id, ids, ct); if (objects is null) return Refuse(404, "not_found");
        if (objects.Count > LinksetRules.MaxMembers) return Refuse(409, "too_many_objects");
        if (objects.FirstOrDefault(o => o.OwnerUserId != actor) is { } other) return Refuse(403, "not_owner", $"{other.Name}: não é seu.");
        foreach (var o in objects) if (!ItemRights.IsCopyable((await ObjectRights.EffectiveAsync(db, o, ct)).Owner)) return Refuse(403, "no_copy", $"{o.Name}: não pode ser copiado.");

        var created = new List<(BuildObject Copy, BuildObject From)>(); var groups = new Dictionary<Guid, Guid>(); var cumulative = 0; var perParcel = new Dictionary<Guid, int>(); var usage = new Dictionary<Guid, (int Objects, int Cost)>();
        foreach (var o in objects)
        {
            float x = o.PositionX + dx, y = o.PositionY + dy, z = o.PositionZ + dz;
            var parcel = BuildRules.ParcelAt(parcels, x, z);
            if (BuildRules.CanBuildAt(parcel, actor, isAdmin, hasBuild) is { } denied) return Refuse(403, denied);
            if (BuildCost.HasScripts(o.ContentJson) && BuildRules.CanPutScripts(parcel, actor, isAdmin) is { } noScripts) return Refuse(403, noScripts);
            if (BuildCost.HasMedia(o.MaterialJson) && BuildRules.CanPutMedia(parcel, actor, isAdmin) is { } noMedia) return Refuse(403, noMedia);
            var parts = ObjectRights.PartsOf(o.PrimitiveType, o.GeometryJson, o.MaterialJson, o.ContentJson);
            if (await ObjectRights.ValidateSinglesAsync(db, actor, parts, null, null, ct) is { } inUse) return Refuse(409, inUse); // a thing that cannot be copied is already in the original
            cumulative += o.Cost; if (await LimitAsync(db, island, parcel, cumulative, null, ct) is { } limit) return Refuse(409, limit);
            if (parcel is not null)
            {
                if (!usage.TryGetValue(parcel.Id, out var used)) usage[parcel.Id] = used = await LandService.UsageAsync(db, island.Id, parcel, Guid.Empty, ct);
                perParcel[parcel.Id] = perParcel.GetValueOrDefault(parcel.Id) + 1; if (used.Objects + perParcel[parcel.Id] > parcel.MaxObjects) return Refuse(409, "parcel_object_limit");
            }
            var copy = new BuildObject
            {
                Id = Guid.NewGuid(), IslandId = island.Id, CreatorUserId = o.CreatorUserId, OwnerUserId = actor, Name = o.Name, Description = o.Description, PrimitiveType = o.PrimitiveType,
                PositionX = x, PositionY = y, PositionZ = z, RotationX = o.RotationX, RotationY = o.RotationY, RotationZ = o.RotationZ, ScaleX = o.ScaleX, ScaleY = o.ScaleY, ScaleZ = o.ScaleZ,
                MaterialJson = o.MaterialJson, GeometryJson = o.GeometryJson, PhysicsJson = o.PhysicsJson, PermissionsJson = o.PermissionsJson, ContentJson = o.ContentJson, ClickAction = o.ClickAction,
                OwnerHistoryJson = $"[{{\"userId\":\"{actor}\",\"at\":\"{now:O}\"}}]", OwnerRights = o.OwnerRights, NextOwnerRights = o.NextOwnerRights, PivotX = o.PivotX, PivotY = o.PivotY, PivotZ = o.PivotZ,
                Cost = o.Cost, CreatedAt = now, UpdatedAt = now,
                GroupId = o.GroupId is { } g ? (groups.TryGetValue(g, out var ng) ? ng : groups[g] = Guid.NewGuid()) : null, // each linkset copied becomes a linkset of its own
            };
            created.Add((copy, o));
        }
        if (await db.BuildObjects.CountAsync(x => x.IslandId == island.Id && x.DeletedAt == null, ct) + created.Count > BuildCost.Limit(island.ResourceLimitsJson, "objects", 5000)) return Refuse(409, "object_quota");
        var newId = created.ToDictionary(c => c.From.Id, c => c.Copy.Id);
        foreach (var (copy, from) in created) copy.ParentObjectId = from.ParentObjectId is { } parent && newId.TryGetValue(parent, out var np) ? np : null; // the tree is kept, inside the copy

        var scripts = await db.ObjectScripts.AsNoTracking().Where(s => newId.Keys.Contains(s.ObjectId)).ToListAsync(ct);
        foreach (var (copy, from) in created)
        {
            ObjectAnimation.Stamp(copy, "{}", now); TemporaryObjects.Refresh(copy, now);
            db.BuildObjects.Add(copy);
            db.BuildOperations.Add(new BuildOperation { Id = Guid.NewGuid(), IslandId = island.Id, ObjectId = copy.Id, ActorUserId = actor, Operation = "create", PayloadJson = JsonSerializer.Serialize(new { duplicateOf = from.Id }), Revision = copy.Revision, CreatedAt = now });
        }
        foreach (var s in scripts)
            db.ObjectScripts.Add(new ObjectScript { Id = Guid.NewGuid(), ObjectId = newId[s.ObjectId], OwnerUserId = actor, Name = s.Name, Source = s.Source, Version = 1, Status = s.Status, InstructionBudget = s.InstructionBudget, MemoryLimitKb = s.MemoryLimitKb, CreatedAt = now, UpdatedAt = now });
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { operation = "duplicate", actorUserId = actor, sourceIds = objects.Select(o => o.Id).ToArray(), objects = created.Select(c => BuildEndpoints.ToResponse(c.Copy)).ToArray(), scripts = scripts.Count });
    }
}
