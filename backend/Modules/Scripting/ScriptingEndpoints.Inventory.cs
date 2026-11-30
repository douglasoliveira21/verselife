using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Assets;
using LifeVerse.Api.Modules.Inventory;

namespace LifeVerse.Api.Modules.Scripting;

public sealed record ScriptFromInventoryRequest(Guid ItemId);

/// <summary>A script of the inventory dropped on an object (as in Second Life): the object gets a script of its own with that code, through the same checks as a script written in the editor.</summary>
public static partial class ScriptingEndpoints
{
    internal static async Task<IResult> FromInventoryAsync(Guid islandId, Guid objectId, ScriptFromInventoryRequest request, HttpContext context, LifeVerseDbContext db, AssetStorageService storage, LuaRuntimeOptions options, TimeProvider clock, CancellationToken ct)
    {
        if (!TryUser(context, out var user)) return Results.Unauthorized();
        var (name, source, error) = await TextItems.ScriptForObjectAsync(db, storage, user, request.ItemId, ct);
        if (error is not null) return error switch
        {
            "not_found" => Results.NotFound(new { error }),
            "no_copy" or "no_modify" => Results.Json(new { error }, statusCode: StatusCodes.Status403Forbidden),
            _ => Results.Problem(statusCode: 502, title: "The stored script could not be read.")
        };
        return await CreateAsync(islandId, objectId, new ObjectScriptRequest(name!, source!), context, db, options, clock, ct);
    }
}
