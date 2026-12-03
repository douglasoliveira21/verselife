using System.IdentityModel.Tokens.Jwt;
using System.Text.Json;
using System.Text.Json.Nodes;
using LifeVerse.Api.Data;
using LifeVerse.Shared.Building;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Assets;

public sealed record AssetCollisionRequest(JsonElement? Geometry);

/// <summary>
/// The collision shape of an imported model. The sender works it out from the model (the island server does not load models) and the owner of the asset stores it here; every object made
/// from the asset gets it merged into its physics settings when the island server reads its content, so models that were already in the world gain it too. The shape is checked on the way in
/// (finite numbers, a few solids, a bounded size) so nobody can hand the physics engine a malformed solid.
/// </summary>
public static class AssetCollision
{
    public static async Task<IResult> SetAsync(Guid assetId, AssetCollisionRequest request, HttpContext context, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (!Guid.TryParse(context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var user)) return Results.Unauthorized();
        var asset = await db.Assets.SingleOrDefaultAsync(x => x.Id == assetId && x.OwnerUserId == user && x.DeletedAt == null, ct);
        if (asset is null) return Results.NotFound();
        if (asset.Category is not ("models" or "objects")) return Results.ValidationProblem(new Dictionary<string, string[]> { ["geometry"] = ["Only models have a collision shape."] });
        string? json = null;
        if (request.Geometry is { ValueKind: not (JsonValueKind.Null or JsonValueKind.Undefined) } geometry)
        {
            json = geometry.GetRawText();
            if (CollisionGeometry.Validate(json) is { } why) return Results.ValidationProblem(new Dictionary<string, string[]> { ["geometry"] = [why] });
            json = CollisionGeometry.Read(json)!.ToJson();   // written again from what was understood, so only known keys are kept
        }
        asset.CollisionJson = json; asset.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { assetId, hasGeometry = json is not null, parts = json is null ? 0 : CollisionGeometry.Read(json)!.Parts.Count });
    }

    /// <summary>
    /// The request with the right collision shape: the one of its model's asset when it has one, none otherwise. A sender's own <c>geometry</c> is dropped (a client could hand the physics engine any solid it liked);
    /// when the object already exists and the model has no shape of its own, the shape it has stays.
    /// </summary>
    public static async Task<LifeVerse.Api.Modules.Worlds.BuildObjectRequest> EnforceAsync(LifeVerseDbContext db, LifeVerse.Api.Modules.Worlds.BuildObjectRequest o, CancellationToken ct, BuildObject? existing = null)
    {
        var physics = o.PhysicsJson ?? existing?.PhysicsJson; string? shape = null;
        if (AssetOf(o.PrimitiveType, o.GeometryJson ?? existing?.GeometryJson ?? "{}") is { } asset) shape = await db.Assets.AsNoTracking().Where(a => a.Id == asset && a.DeletedAt == null).Select(a => a.CollisionJson).FirstOrDefaultAsync(ct);
        var clean = Without(physics);
        var enforced = string.IsNullOrWhiteSpace(shape) ? clean : Merge(clean, shape);
        return enforced == o.PhysicsJson ? o : o with { PhysicsJson = enforced };
    }

    /// <summary>The objects as the players should see them: each model's collision shape (its hollow voxels too) merged in, so the game predicts the same walls the island enforces.</summary>
    public static async Task<List<LifeVerse.Api.Modules.Worlds.BuildObjectResponse>> WithShapesAsync(LifeVerseDbContext db, List<LifeVerse.Api.Modules.Worlds.BuildObjectResponse> objects, CancellationToken ct)
    {
        var ids = objects.Select(o => AssetOf(o.PrimitiveType, o.GeometryJson)).Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToList();
        if (ids.Count == 0) return objects;
        var shapes = await db.Assets.AsNoTracking().Where(a => ids.Contains(a.Id) && a.CollisionJson != null).ToDictionaryAsync(a => a.Id, a => a.CollisionJson, ct);
        if (shapes.Count == 0) return objects;
        return objects.Select(o => AssetOf(o.PrimitiveType, o.GeometryJson) is { } id && shapes.TryGetValue(id, out var shape) ? o with { PhysicsJson = Merge(o.PhysicsJson, shape) } : o).ToList();
    }

    /// <summary>The settings without a collision shape (and with their text left alone when there was none to take out).</summary>
    public static string? Without(string? physicsJson)
    {
        if (string.IsNullOrWhiteSpace(physicsJson) || !physicsJson.Contains("\"geometry\"", StringComparison.Ordinal)) return physicsJson;
        try { if (JsonNode.Parse(physicsJson) is JsonObject o && o.Remove("geometry")) return o.ToJsonString(); } catch (JsonException) { }
        return physicsJson;
    }

    /// <summary>The asset a "mesh" object shows, or null (its geometry JSON carries the id).</summary>
    public static Guid? AssetOf(string primitiveType, string geometryJson)
    {
        if (!primitiveType.Equals("mesh", StringComparison.OrdinalIgnoreCase)) return null;
        try { return JsonNode.Parse(geometryJson) is JsonObject o && o["assetId"] is JsonValue v && v.TryGetValue<string>(out var text) && Guid.TryParse(text, out var id) ? id : null; }
        catch (JsonException) { return null; }
    }

    /// <summary>The physics settings with the asset's collision shape in them, unless the object has a shape of its own (that one wins).</summary>
    public static string Merge(string? physicsJson, string? collisionJson)
    {
        if (string.IsNullOrWhiteSpace(collisionJson) || CollisionGeometry.FromPhysics(physicsJson) is not null) return physicsJson ?? "{}";
        var geometry = CollisionGeometry.Read(collisionJson); return geometry is null ? physicsJson ?? "{}" : geometry.WriteInto(physicsJson);
    }
}
