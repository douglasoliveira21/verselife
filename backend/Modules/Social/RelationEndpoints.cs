using System.IdentityModel.Tokens.Jwt;
using LifeVerse.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Social;

/// <summary>
/// The relation between the person and one other person, as the menu of the right button needs it (friend or not, a request waiting, who blocked whom, silenced, followed), and
/// the two relations that live only here: "Silenciar" (their voice and chat lines are not heard, on every device; they are not told) and "Seguir" (the avatar walks after them when
/// both are on the same island). Nobody silences or follows themself, and nobody follows somebody on either side of a block: a follow across a block is never listed.
/// </summary>
public static class RelationEndpoints
{
    public const int MaxMutes = 1000, MaxFollows = 200;

    public sealed record RelationView(Guid UserId, string Friendship, bool BlockedByMe, bool BlockedMe, bool Muted, bool Following, bool FollowsMe, bool Favorite = false, bool CanGoTo = false);

    public static RouteGroupBuilder MapRelationEndpoints(this RouteGroupBuilder social)
    {
        social.MapGet("/relation/{userId:guid}", async (Guid userId, HttpContext c, LifeVerseDbContext db, CancellationToken ct) => !Me(c, out var me) ? Results.Unauthorized() : Results.Ok(await RelationAsync(db, me, userId, ct)));
        social.MapGet("/mutes", async (HttpContext c, LifeVerseDbContext db, CancellationToken ct) => !Me(c, out var me) ? Results.Unauthorized() : Results.Ok(await db.UserMutes.AsNoTracking().Where(m => m.UserId == me).OrderBy(m => m.CreatedAt).Select(m => m.MutedUserId).ToListAsync(ct)));
        social.MapPost("/mutes/{userId:guid}", (Guid userId, HttpContext c, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct) => MuteAsync(c, db, userId, true, clock.GetUtcNow(), ct));
        social.MapDelete("/mutes/{userId:guid}", (Guid userId, HttpContext c, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct) => MuteAsync(c, db, userId, false, clock.GetUtcNow(), ct));
        social.MapGet("/follows", async (HttpContext c, LifeVerseDbContext db, CancellationToken ct) => !Me(c, out var me) ? Results.Unauthorized() : Results.Ok(await FollowingAsync(db, me, ct)));
        social.MapPost("/follows/{userId:guid}", (Guid userId, HttpContext c, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct) => FollowAsync(c, db, userId, true, clock.GetUtcNow(), ct));
        social.MapDelete("/follows/{userId:guid}", (Guid userId, HttpContext c, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct) => FollowAsync(c, db, userId, false, clock.GetUtcNow(), ct));
        return social;
    }

    private static bool Me(HttpContext context, out Guid id) => Guid.TryParse(context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out id);

    private static Task<bool> AliveAsync(LifeVerseDbContext db, Guid user, CancellationToken ct) => db.Users.AsNoTracking().AnyAsync(u => u.Id == user && u.DeletedAt == null && u.Status == "active", ct);

    public static async Task<RelationView> RelationAsync(LifeVerseDbContext db, Guid me, Guid other, CancellationToken ct)
    {
        var blocks = await db.UserBlocks.AsNoTracking().Where(b => (b.UserId == me && b.BlockedUserId == other) || (b.UserId == other && b.BlockedUserId == me)).Select(b => b.UserId).ToListAsync(ct);
        var link = await db.Friendships.AsNoTracking().Where(f => (f.UserId == me && f.FriendUserId == other) || (f.UserId == other && f.FriendUserId == me)).OrderByDescending(f => f.Status == "accepted").FirstOrDefaultAsync(ct);
        var friendship = link is null ? "none" : link.Status == "accepted" ? "friend" : link.UserId == me ? "pending_out" : "pending_in";
        var blocked = blocks.Count > 0;
        var follows = await db.UserFollows.AsNoTracking().Where(f => (f.UserId == me && f.FollowedUserId == other) || (f.UserId == other && f.FollowedUserId == me)).Select(f => f.UserId).ToListAsync(ct);
        var isFriend = !blocked && friendship == "friend";
        return new RelationView(other, blocked ? "none" : friendship, blocks.Contains(me), blocks.Contains(other), await db.UserMutes.AsNoTracking().AnyAsync(m => m.UserId == me && m.MutedUserId == other, ct),
            !blocked && follows.Contains(me), !blocked && follows.Contains(other),
            isFriend && await db.FriendSettings.AsNoTracking().AnyAsync(s => s.OwnerUserId == me && s.FriendUserId == other && s.Favorite, ct),
            isFriend && (await FriendBook.TeleportTargetAsync(db, me, other, ct)).Place is not null); // the friend lets this person go there and is somewhere to go to
    }

    /// <summary>Who the person follows, leaving out anybody on either side of a block (a block ends following, whoever blocked).</summary>
    public static async Task<List<Guid>> FollowingAsync(LifeVerseDbContext db, Guid me, CancellationToken ct)
    {
        var followed = await db.UserFollows.AsNoTracking().Where(f => f.UserId == me).OrderBy(f => f.CreatedAt).Select(f => f.FollowedUserId).ToListAsync(ct);
        var blocked = await db.UserBlocks.AsNoTracking().Where(b => (b.UserId == me && followed.Contains(b.BlockedUserId)) || (b.BlockedUserId == me && followed.Contains(b.UserId))).Select(b => b.UserId == me ? b.BlockedUserId : b.UserId).ToListAsync(ct);
        return followed.Where(f => !blocked.Contains(f)).ToList();
    }

    internal static async Task<IResult> MuteAsync(HttpContext c, LifeVerseDbContext db, Guid other, bool on, DateTimeOffset now, CancellationToken ct)
    {
        if (!Me(c, out var me)) return Results.Unauthorized(); if (me == other) return Results.BadRequest(new { code = "self" });
        var row = await db.UserMutes.SingleOrDefaultAsync(m => m.UserId == me && m.MutedUserId == other, ct);
        if (!on) { if (row is not null) { db.UserMutes.Remove(row); await db.SaveChangesAsync(ct); } return Results.Ok(await RelationAsync(db, me, other, ct)); }
        if (row is null)
        {
            if (!await AliveAsync(db, other, ct)) return Results.NotFound(new { code = "not_found" });
            if (await db.UserMutes.CountAsync(m => m.UserId == me, ct) >= MaxMutes) return Results.Conflict(new { code = "mute_limit" });
            db.UserMutes.Add(new UserMute { Id = Guid.NewGuid(), UserId = me, MutedUserId = other, CreatedAt = now });
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateException) { db.ChangeTracker.Clear(); } // the same mute twice at once: one row stays
        }
        return Results.Ok(await RelationAsync(db, me, other, ct));
    }

    internal static async Task<IResult> FollowAsync(HttpContext c, LifeVerseDbContext db, Guid other, bool on, DateTimeOffset now, CancellationToken ct)
    {
        if (!Me(c, out var me)) return Results.Unauthorized(); if (me == other) return Results.BadRequest(new { code = "self" });
        var row = await db.UserFollows.SingleOrDefaultAsync(f => f.UserId == me && f.FollowedUserId == other, ct);
        if (!on) { if (row is not null) { db.UserFollows.Remove(row); await db.SaveChangesAsync(ct); } return Results.Ok(await RelationAsync(db, me, other, ct)); }
        if (!await AliveAsync(db, other, ct)) return Results.NotFound(new { code = "not_found" });
        if (await db.UserBlocks.AnyAsync(b => (b.UserId == me && b.BlockedUserId == other) || (b.UserId == other && b.BlockedUserId == me), ct)) return Results.Json(new { code = "blocked" }, statusCode: StatusCodes.Status403Forbidden);
        if (row is null)
        {
            if (await db.UserFollows.CountAsync(f => f.UserId == me, ct) >= MaxFollows) return Results.Conflict(new { code = "follow_limit" });
            db.UserFollows.Add(new UserFollow { Id = Guid.NewGuid(), UserId = me, FollowedUserId = other, CreatedAt = now });
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateException) { db.ChangeTracker.Clear(); }
        }
        return Results.Ok(await RelationAsync(db, me, other, ct));
    }
}
