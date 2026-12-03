using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Worlds;
using LifeVerse.Shared.Building;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Platform;

/// <summary>Where a body came to rest on the island: its position and its three angles (the same numbers an object keeps).</summary>
public sealed record PhysicsRestEntry(Guid Id, float X, float Y, float Z, float Rx, float Ry, float Rz);
public sealed record PhysicsRestBatch(PhysicsRestEntry[] Bodies);

/// <summary>
/// The island server tells where the physical objects came to rest (a ball that rolled, a box somebody pushed) so the island keeps them there after it restarts. Only the server simulates, so this is
/// the one door through which a simulated pose becomes the object's saved position; it never moves anything that is not a body, is protected against editing, or is out of the island.
/// </summary>
public static class PhysicsRestEndpoints
{
    public const int MaxBodies = 200;
    private const float MaxCoordinate = 100_000;

    public static IEndpointRouteBuilder MapPhysicsRestEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPut("/api/v1/platform/servers/{instanceId:guid}/physics-rest", SaveAsync).WithTags("Platform");
        return endpoints;
    }

    private static async Task<IResult> SaveAsync(Guid instanceId, PhysicsRestBatch batch, HttpContext context, IConfiguration config, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (!PlatformEndpoints.HasValidServiceKey(context, config)) return Results.Unauthorized();
        var server = await db.ServerInstances.AsNoTracking().SingleOrDefaultAsync(x => x.Id == instanceId && x.StoppedAt == null, ct);
        if (server is null) return Results.NotFound();
        return await ApplyAsync(server.IslandId, batch, db, clock, ct);
    }

    /// <summary>Puts the objects where the bodies rested. The answer lists the objects as they are now (new revision) and the ones refused, so the island can drop what it will not get.</summary>
    public static async Task<IResult> ApplyAsync(Guid islandId, PhysicsRestBatch? batch, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (batch?.Bodies is null || batch.Bodies.Length > MaxBodies) return Results.BadRequest();
        if (batch.Bodies.Any(b => !Sane(b))) return Results.BadRequest();
        var ids = batch.Bodies.Select(b => b.Id).Distinct().ToList();
        var items = await db.BuildObjects.Where(x => ids.Contains(x.Id) && x.IslandId == islandId && x.DeletedAt == null).ToListAsync(ct);
        var groups = items.Where(x => x.GroupId != null).Select(x => x.GroupId!.Value).Distinct().ToList();
        var roots = new Dictionary<Guid, string>();
        if (groups.Count > 0)
            foreach (var root in await db.BuildObjects.AsNoTracking().Where(x => x.IslandId == islandId && x.DeletedAt == null && x.GroupId != null && groups.Contains(x.GroupId.Value) && x.ParentObjectId == null).Select(x => new { x.GroupId, x.PhysicsJson }).ToListAsync(ct))
                roots.TryAdd(root.GroupId!.Value, root.PhysicsJson);
        var now = clock.GetUtcNow(); var saved = new List<BuildObject>(); var refused = new List<Guid>();
        foreach (var entry in batch.Bodies.GroupBy(b => b.Id).Select(g => g.Last()))
        {
            var item = items.FirstOrDefault(x => x.Id == entry.Id);
            if (item is null || item.EditLocked || !MayMove(item, roots)) { refused.Add(entry.Id); continue; }
            item.PositionX = entry.X; item.PositionY = entry.Y; item.PositionZ = entry.Z; item.RotationX = entry.Rx; item.RotationY = entry.Ry; item.RotationZ = entry.Rz;
            item.Revision++; item.UpdatedAt = now; saved.Add(item);
        }
        if (saved.Count > 0) await db.SaveChangesAsync(ct);
        return Results.Ok(new { saved = saved.Count, refused, objects = saved.Select(BuildEndpoints.ToResponse).ToArray() });
    }

    /// <summary>A body moves by itself only when it is physical (not kinematic); a part of a link set rides along when the root is one.</summary>
    private static bool MayMove(BuildObject item, Dictionary<Guid, string> roots)
    {
        static bool Body(string? physics) { var settings = PhysicsRules.Read(physics); return settings.Physical && !settings.Kinematic; }
        if (item.GroupId is { } group && roots.TryGetValue(group, out var rootPhysics) && item.ParentObjectId != null) return Body(rootPhysics);
        return Body(item.PhysicsJson);
    }

    private static bool Sane(PhysicsRestEntry b) => new[] { b.X, b.Y, b.Z }.All(v => float.IsFinite(v) && Math.Abs(v) <= MaxCoordinate) && new[] { b.Rx, b.Ry, b.Rz }.All(v => float.IsFinite(v) && Math.Abs(v) <= 3600);
}
