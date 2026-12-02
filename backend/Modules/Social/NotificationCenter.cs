using System.IdentityModel.Tokens.Jwt;
using LifeVerse.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Social;

/// <summary>One line of the notification center, whichever store it came from.</summary>
public sealed record CenterItem(string Source, Guid Id, string Category, string Kind, string Title, string Body, DateTimeOffset At, bool Read, Guid? GroupId, string? GroupName, IReadOnlyList<string> Actions);

public sealed record CenterReadRequest(CenterRef[]? Items, bool All = false, string? Category = null);
public sealed record CenterDeleteRequest(CenterRef[]? Items, bool All = false, string? Category = null);
public sealed record UnreadCounts(int Grupos, int Convites, int Amigos, int Mensagens, int Sistema) { public int Total => Grupos + Convites + Amigos + Mensagens + Sistema; }
public sealed record CenterRef(string Source, Guid Id);

/// <summary>
/// The one place where a person reads everything the game has to tell them: group notices (announcements, events), the invitations waiting for an answer and what the real estate wrote (sales, rentals, gifts, hosting).
/// It reads the existing stores instead of keeping a copy, so nothing is told twice and the old windows keep working. Categories: <c>grupos</c>, <c>convites</c> (group invites and friend requests, answered right there), <c>amigos</c> (a friend accepted or declined; kept for who was offline), <c>mensagens</c> (private conversations with something unread) and <c>sistema</c>.
/// An invitation counts as unread while it waits; it leaves the list by being answered (accepting or declining), not by being read.
/// </summary>
public static class NotificationCenter
{
    public static readonly string[] Categories = ["grupos", "convites", "amigos", "mensagens", "sistema"];
    public const int MaxPage = 50;

    public static IEndpointRouteBuilder MapNotificationCenterEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/notifications/center").WithTags("Notifications").RequireAuthorization();
        group.MapGet("", async (string? category, bool? unread, string? q, int? skip, int? take, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) =>
            !TryUser(c, out var me) ? Results.Unauthorized() : Answer(await ListAsync(db, me, category, unread == true, q, skip ?? 0, take ?? 20, t.GetUtcNow(), ct)));
        group.MapPost("/delete", async (CenterDeleteRequest r, HttpContext c, LifeVerseDbContext db, CancellationToken ct) =>
            !TryUser(c, out var me) ? Results.Unauthorized() : Answer(await DeleteAsync(db, me, r, ct)));
        group.MapPost("/read", async (CenterReadRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) =>
            !TryUser(c, out var me) ? Results.Unauthorized() : Answer(await MarkReadAsync(db, me, r, t.GetUtcNow(), ct)));
        return endpoints;
    }

    private static bool TryUser(HttpContext c, out Guid user) => Guid.TryParse(c.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out user);
    private static IResult Answer(CommerceResultLike r) => r.Ok ? Results.Ok(r.Data) : Results.BadRequest(new { error = r.Error });

    /// <summary>The counters that sit on the bell: unread per category and in all.</summary>
    public static async Task<UnreadCounts> UnreadAllAsync(LifeVerseDbContext db, Guid me, CancellationToken ct)
    {
        var grupos = await db.GroupNotifications.AsNoTracking().CountAsync(n => n.UserId == me && n.ReadAt == null, ct);
        var convites = await db.GroupInvites.AsNoTracking().CountAsync(i => i.InvitedUserId == me && i.Status == "pending", ct) + await PendingFriendRequestsAsync(db, me, ct);
        var amigos = await db.SocialNotices.AsNoTracking().CountAsync(n => n.UserId == me && n.ReadAt == null, ct);
        var mensagens = (await Conversations.UnreadSummaryAsync(db, me, ct)).Count;
        var sistema = await db.PropertyNotices.AsNoTracking().CountAsync(n => n.UserId == me && n.ReadAt == null, ct);
        return new UnreadCounts(grupos, convites, amigos, mensagens, sistema);
    }

    /// <summary>The older tuple of the three first counters (kept for what still reads it).</summary>
    public static async Task<(int Grupos, int Convites, int Sistema)> UnreadAsync(LifeVerseDbContext db, Guid me, CancellationToken ct) { var all = await UnreadAllAsync(db, me, ct); return (all.Grupos, all.Convites, all.Sistema); }

    private static Task<int> PendingFriendRequestsAsync(LifeVerseDbContext db, Guid me, CancellationToken ct) =>
        db.Friendships.AsNoTracking().CountAsync(f => f.FriendUserId == me && f.Status == "pending" && !db.UserBlocks.Any(b => (b.UserId == me && b.BlockedUserId == f.UserId) || (b.UserId == f.UserId && b.BlockedUserId == me)), ct);

    public static async Task<CommerceResultLike> ListAsync(LifeVerseDbContext db, Guid me, string? category, bool unreadOnly, string? search, int skip, int take, DateTimeOffset now, CancellationToken ct)
    {
        category = string.IsNullOrWhiteSpace(category) || category == "todas" ? null : category.Trim().ToLowerInvariant();
        if (category is not null && !Categories.Contains(category)) return CommerceResultLike.Fail("bad_category");
        skip = Math.Max(0, skip); take = Math.Clamp(take, 1, MaxPage); var want = skip + take; search = search?.Trim();
        var items = new List<CenterItem>();

        if (category is null or "grupos")
        {
            var query = db.GroupNotifications.AsNoTracking().Where(n => n.UserId == me);
            if (unreadOnly) query = query.Where(n => n.ReadAt == null);
            if (!string.IsNullOrEmpty(search)) query = query.Where(n => n.Title.ToLower().Contains(search.ToLower()) || n.Body.ToLower().Contains(search.ToLower()));
            var rows = await query.OrderByDescending(n => n.CreatedAt).Take(want).ToListAsync(ct);
            var names = await GroupNamesAsync(db, rows.Select(n => n.GroupId), ct);
            items.AddRange(rows.Select(n => new CenterItem("group", n.Id, "grupos", n.Type, n.Title, n.Body, n.CreatedAt, n.ReadAt != null, n.GroupId, names.GetValueOrDefault(n.GroupId), [])));
        }
        if (category is null or "convites")
        {
            var rows = await db.GroupInvites.AsNoTracking().Where(i => i.InvitedUserId == me && i.Status == "pending").OrderByDescending(i => i.CreatedAt).Take(want).ToListAsync(ct);
            var names = await GroupNamesAsync(db, rows.Select(i => i.GroupId), ct);
            var inviters = rows.Select(i => i.InvitedByUserId).Distinct().ToList();
            var who = await db.Users.AsNoTracking().Where(u => inviters.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Username, ct);
            foreach (var i in rows)
            {
                var name = names.GetValueOrDefault(i.GroupId) ?? "grupo"; var from = who.GetValueOrDefault(i.InvitedByUserId, "alguém");
                if (!string.IsNullOrEmpty(search) && !name.Contains(search, StringComparison.OrdinalIgnoreCase) && !from.Contains(search, StringComparison.OrdinalIgnoreCase)) continue;
                items.Add(new CenterItem("invite", i.Id, "convites", "group_invite", "Convite para o grupo", $"{name} · convidado por {from}" + (i.Message.Length > 0 ? $" — “{i.Message}”" : ""), i.CreatedAt, false, i.GroupId, name, ["accept", "decline"]));
            }
        }
        if (category is null or "convites")
        {
            var asked = await db.Friendships.AsNoTracking().Where(f => f.FriendUserId == me && f.Status == "pending" && !db.UserBlocks.Any(b => (b.UserId == me && b.BlockedUserId == f.UserId) || (b.UserId == f.UserId && b.BlockedUserId == me))).OrderByDescending(f => f.CreatedAt).Take(want).ToListAsync(ct);
            var askers = asked.Select(f => f.UserId).ToList(); var askerNames = await db.Users.AsNoTracking().Where(u => askers.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Username, ct);
            foreach (var f in asked)
            {
                var from = askerNames.GetValueOrDefault(f.UserId, "alguém"); if (!string.IsNullOrEmpty(search) && !from.Contains(search, StringComparison.OrdinalIgnoreCase)) continue;
                items.Add(new CenterItem("friend", f.UserId, "convites", "friend_request", "Pedido de amizade", $"{from} quer ser seu amigo", f.CreatedAt, false, null, null, ["accept", "decline"])); // the id is the person who asked: that is what answering needs
            }
        }
        if (category is null or "amigos")
        {
            var query = db.SocialNotices.AsNoTracking().Where(n => n.UserId == me);
            if (unreadOnly) query = query.Where(n => n.ReadAt == null);
            if (!string.IsNullOrEmpty(search)) query = query.Where(n => n.Title.ToLower().Contains(search.ToLower()) || n.Body.ToLower().Contains(search.ToLower()));
            var rows = await query.OrderByDescending(n => n.CreatedAt).Take(want).ToListAsync(ct);
            items.AddRange(rows.Select(n => new CenterItem("notice", n.Id, "amigos", n.Type, n.Title, n.Body, n.CreatedAt, n.ReadAt != null, null, null, [])));
        }
        if (category is null or "mensagens")
        {
            foreach (var u in await Conversations.UnreadSummaryAsync(db, me, ct))
            {
                if (!string.IsNullOrEmpty(search) && !u.Name.Contains(search, StringComparison.OrdinalIgnoreCase) && !u.Preview.Contains(search, StringComparison.OrdinalIgnoreCase)) continue;
                items.Add(new CenterItem("conversation", u.UserId, "mensagens", "message", u.Unread == 1 ? $"Mensagem de {u.Name}" : $"{u.Unread} mensagens de {u.Name}", u.Preview, u.LastAt, false, null, null, []));
            }
        }
        if (category is null or "sistema")
        {
            var query = db.PropertyNotices.AsNoTracking().Where(n => n.UserId == me);
            if (unreadOnly) query = query.Where(n => n.ReadAt == null);
            if (!string.IsNullOrEmpty(search)) query = query.Where(n => n.Title.ToLower().Contains(search.ToLower()) || n.Body.ToLower().Contains(search.ToLower()));
            var rows = await query.OrderByDescending(n => n.CreatedAt).Take(want).ToListAsync(ct);
            items.AddRange(rows.Select(n => new CenterItem("property", n.Id, "sistema", n.Kind, n.Title, n.Body, n.CreatedAt, n.ReadAt != null, null, null, [])));
        }

        var page = items.OrderByDescending(i => i.At).Skip(skip).Take(take).ToList();
        var unread = await UnreadAllAsync(db, me, ct);
        return CommerceResultLike.Done(new { unread = unread.Total, unreadByCategory = Counts(unread), skip, take, hasMore = items.Count > skip + take, items = page });
    }

    private static object Counts(UnreadCounts u) => new { grupos = u.Grupos, convites = u.Convites, amigos = u.Amigos, mensagens = u.Mensagens, sistema = u.Sistema };

    private static async Task<Dictionary<Guid, string>> GroupNamesAsync(LifeVerseDbContext db, IEnumerable<Guid> ids, CancellationToken ct)
    {
        var list = ids.Distinct().ToList(); if (list.Count == 0) return [];
        return await db.SocialGroups.AsNoTracking().Where(g => list.Contains(g.Id)).ToDictionaryAsync(g => g.Id, g => g.Name, ct);
    }

    /// <summary>Marks notifications as read: the ones named, or everything (of one category when given). Invitations are not touched: they leave by being answered.</summary>
    public static async Task<CommerceResultLike> MarkReadAsync(LifeVerseDbContext db, Guid me, CenterReadRequest request, DateTimeOffset now, CancellationToken ct)
    {
        var category = string.IsNullOrWhiteSpace(request.Category) || request.Category == "todas" ? null : request.Category.Trim().ToLowerInvariant();
        if (category is not null && !Categories.Contains(category)) return CommerceResultLike.Fail("bad_category");
        var marked = 0;
        var groupIds = request.All ? null : request.Items?.Where(r => r.Source == "group").Select(r => r.Id).ToList() ?? [];
        var propertyIds = request.All ? null : request.Items?.Where(r => r.Source == "property").Select(r => r.Id).ToList() ?? [];
        var noticeIds = request.All ? null : request.Items?.Where(r => r.Source == "notice").Select(r => r.Id).ToList() ?? [];
        var conversationIds = request.All ? null : request.Items?.Where(r => r.Source == "conversation").Select(r => r.Id).ToList() ?? [];
        if (category is null or "grupos")
            foreach (var n in await db.GroupNotifications.Where(n => n.UserId == me && n.ReadAt == null && (groupIds == null || groupIds.Contains(n.Id))).ToListAsync(ct)) { n.ReadAt = now; marked++; }
        if (category is null or "sistema")
            foreach (var n in await db.PropertyNotices.Where(n => n.UserId == me && n.ReadAt == null && (propertyIds == null || propertyIds.Contains(n.Id))).ToListAsync(ct)) { n.ReadAt = now; marked++; }
        if (category is null or "amigos")
            foreach (var n in await db.SocialNotices.Where(n => n.UserId == me && n.ReadAt == null && (noticeIds == null || noticeIds.Contains(n.Id))).ToListAsync(ct)) { n.ReadAt = now; marked++; }
        await db.SaveChangesAsync(ct);
        if (category is null or "mensagens")
            foreach (var u in await Conversations.UnreadSummaryAsync(db, me, ct)) if (conversationIds == null || conversationIds.Contains(u.UserId)) marked += await Conversations.MarkReadAsync(db, me, u.UserId, now, ct);
        var unread = await UnreadAllAsync(db, me, ct);
        return CommerceResultLike.Done(new { marked, unread = unread.Total, unreadByCategory = Counts(unread) });
    }

    /// <summary>Deletes notifications of one's own: the ones named, or all of one category. What waits for an answer (invitations) and the messages themselves are not deleted here.</summary>
    public static async Task<CommerceResultLike> DeleteAsync(LifeVerseDbContext db, Guid me, CenterDeleteRequest request, CancellationToken ct)
    {
        var category = string.IsNullOrWhiteSpace(request.Category) || request.Category == "todas" ? null : request.Category.Trim().ToLowerInvariant();
        if (category is not null && !Categories.Contains(category)) return CommerceResultLike.Fail("bad_category");
        if (!request.All && (request.Items is null || request.Items.Length == 0)) return CommerceResultLike.Fail("nothing_to_delete");
        List<Guid>? Ids(string source) => request.All ? null : request.Items!.Where(r => r.Source == source).Select(r => r.Id).ToList();
        var groupIds = Ids("group"); var propertyIds = Ids("property"); var noticeIds = Ids("notice"); var deleted = 0;
        if (category is null or "grupos") { var rows = await db.GroupNotifications.Where(n => n.UserId == me && (groupIds == null || groupIds.Contains(n.Id))).ToListAsync(ct); db.GroupNotifications.RemoveRange(rows); deleted += rows.Count; }
        if (category is null or "sistema") { var rows = await db.PropertyNotices.Where(n => n.UserId == me && (propertyIds == null || propertyIds.Contains(n.Id))).ToListAsync(ct); db.PropertyNotices.RemoveRange(rows); deleted += rows.Count; }
        if (category is null or "amigos") { var rows = await db.SocialNotices.Where(n => n.UserId == me && (noticeIds == null || noticeIds.Contains(n.Id))).ToListAsync(ct); db.SocialNotices.RemoveRange(rows); deleted += rows.Count; }
        await db.SaveChangesAsync(ct);
        var unread = await UnreadAllAsync(db, me, ct);
        return CommerceResultLike.Done(new { deleted, unread = unread.Total, unreadByCategory = Counts(unread) });
    }
}

/// <summary>A result with data or an error code (the notification center has no money to protect, so it needs nothing heavier).</summary>
public sealed record CommerceResultLike(bool Ok, object? Data, string? Error)
{
    public static CommerceResultLike Done(object? data) => new(true, data, null);
    public static CommerceResultLike Fail(string error) => new(false, null, error);
}
