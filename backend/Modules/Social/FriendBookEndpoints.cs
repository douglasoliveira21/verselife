using System.IdentityModel.Tokens.Jwt;
using LifeVerse.Api.Data;

namespace LifeVerse.Api.Modules.Social;

/// <summary>The routes of <see cref="FriendBook"/>: the detailed list, favourites, lists and permissions, taking back a request, and where a friend lets you go.</summary>
public static class FriendBookEndpoints
{
    public static IEndpointRouteBuilder MapFriendBookEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var social = endpoints.MapGroup("/api/v1/social/friends").WithTags("Friends").RequireAuthorization().RequireRateLimiting("social");
        social.MapGet("/detailed", async (HttpContext context, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct) =>
            !TryUser(context, out var me) ? Results.Unauthorized() : Results.Ok(await FriendBook.ListAsync(db, me, clock.GetUtcNow(), ct)));
        social.MapPut("/{userId:guid}/settings", async (Guid userId, FriendSettingsRequest request, HttpContext context, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (!TryUser(context, out var me)) return Results.Unauthorized();
            return await FriendBook.UpdateAsync(db, me, userId, request, clock.GetUtcNow(), ct) switch { null => Results.NoContent(), "not_found" => Results.NotFound(), var error => Results.BadRequest(new { error }) };
        });
        social.MapDelete("/requests/{userId:guid}", async (Guid userId, HttpContext context, LifeVerseDbContext db, CancellationToken ct) =>
            !TryUser(context, out var me) ? Results.Unauthorized() : await FriendBook.CancelRequestAsync(db, me, userId, ct) ? Results.NoContent() : Results.NotFound());
        social.MapGet("/{userId:guid}/teleport-target", async (Guid userId, HttpContext context, LifeVerseDbContext db, CancellationToken ct) =>
        {
            if (!TryUser(context, out var me)) return Results.Unauthorized();
            var (place, error) = await FriendBook.TeleportTargetAsync(db, me, userId, ct);
            return place is not null ? Results.Ok(place) : error == "not_found" ? Results.NotFound() : Results.Json(new { error }, statusCode: StatusCodes.Status403Forbidden);
        });
        return endpoints;
    }

    private static bool TryUser(HttpContext context, out Guid id) => Guid.TryParse(context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out id);
}
