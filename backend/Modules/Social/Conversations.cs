using System.IdentityModel.Tokens.Jwt;
using LifeVerse.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Social;

public sealed record ConversationSettingsRequest(bool? Pinned, bool? Archived, bool? Muted);
public sealed record EditMessageRequest(string Content);

/// <summary>
/// Private conversations as a person lives them: the list (pinned first, with what is unread), the messages of one conversation with replies, edits and delivery and read
/// marks, searching, "delete for me" (the other person keeps the message), and archiving, pinning and silencing. Sending itself stays where it was (<c>SocialEndpoints.SendMessageAsync</c>).
/// </summary>
public static class Conversations
{
    public const int EditMinutes = 15, MaxPinned = 5, MaxContent = 2000, ListLimit = 200;

    public static string CleanContent(string? text) => new string((text ?? string.Empty).Trim().Where(c => !char.IsControl(c)).Take(MaxContent).ToArray());

    private static IQueryable<SocialMessage> Between(LifeVerseDbContext db, Guid me, Guid other) =>
        db.SocialMessages.Where(x => x.Channel == "private" && x.DeletedAt == null && ((x.SenderUserId == me && x.RecipientUserId == other) || (x.SenderUserId == other && x.RecipientUserId == me)));

    private static IQueryable<SocialMessage> Visible(LifeVerseDbContext db, IQueryable<SocialMessage> q, Guid me) => q.Where(x => !db.MessageHides.Any(h => h.UserId == me && h.MessageId == x.Id));

    public sealed record UnreadConversation(Guid UserId, string Name, int Unread, DateTimeOffset LastAt, string Preview);

    /// <summary>The conversations with something unread, for the notification center: not archived, not silenced and not with someone blocked either way.</summary>
    public static async Task<List<UnreadConversation>> UnreadSummaryAsync(LifeVerseDbContext db, Guid me, CancellationToken ct)
    {
        var rows = await Visible(db, db.SocialMessages.AsNoTracking().Where(x => x.Channel == "private" && x.DeletedAt == null && x.RecipientUserId == me && x.ReadAt == null), me)
            .GroupBy(x => x.SenderUserId).Select(g => new { Other = g.Key, Unread = g.Count(), Last = g.Max(x => x.CreatedAt), LastText = g.OrderByDescending(x => x.CreatedAt).Select(x => x.Content).FirstOrDefault() }).OrderByDescending(x => x.Last).Take(ListLimit).ToListAsync(ct);
        var others = rows.Select(r => r.Other).ToList();
        var quiet = await db.ConversationSettings.AsNoTracking().Where(s => s.OwnerUserId == me && others.Contains(s.OtherUserId) && (s.Archived || s.Muted)).Select(s => s.OtherUserId).ToListAsync(ct);
        var apart = await db.UserBlocks.AsNoTracking().Where(b => (b.UserId == me && others.Contains(b.BlockedUserId)) || (b.BlockedUserId == me && others.Contains(b.UserId))).Select(b => b.UserId == me ? b.BlockedUserId : b.UserId).ToListAsync(ct);
        var people = await db.Users.AsNoTracking().Where(u => others.Contains(u.Id) && u.DeletedAt == null).Select(u => new { u.Id, u.Username, DisplayName = u.Avatar == null ? null : u.Avatar.DisplayName }).ToDictionaryAsync(u => u.Id, ct);
        var result = new List<UnreadConversation>();
        foreach (var row in rows)
        {
            if (quiet.Contains(row.Other) || apart.Contains(row.Other) || !people.TryGetValue(row.Other, out var person)) continue;
            var last = row.LastText ?? string.Empty;
            result.Add(new UnreadConversation(row.Other, person.DisplayName ?? person.Username, row.Unread, row.Last, last.Length > 80 ? last[..80] + "…" : last));
        }
        return result;
    }

    /// <summary>The conversations of a person: pinned first, then the most recent. Archived ones only when asked for.</summary>
    public static async Task<List<object>> ListAsync(LifeVerseDbContext db, Guid me, bool archived, CancellationToken ct)
    {
        var rows = await Visible(db, db.SocialMessages.AsNoTracking().Where(x => x.Channel == "private" && x.DeletedAt == null && (x.SenderUserId == me || x.RecipientUserId == me)), me)
            .GroupBy(x => x.SenderUserId == me ? x.RecipientUserId : x.SenderUserId)
            .Select(g => new
            {
                Other = g.Key, Last = g.Max(x => x.CreatedAt), Unread = g.Count(x => x.RecipientUserId == me && x.ReadAt == null),
                LastText = g.OrderByDescending(x => x.CreatedAt).Select(x => x.Content).FirstOrDefault(), LastFromMe = g.OrderByDescending(x => x.CreatedAt).Select(x => x.SenderUserId == me).FirstOrDefault(),
            })
            .OrderByDescending(x => x.Last).Take(ListLimit).ToListAsync(ct); // the last message comes with the group: no query per conversation
        var others = rows.Where(r => r.Other != null).Select(r => r.Other!.Value).ToList();
        var settings = await db.ConversationSettings.AsNoTracking().Where(s => s.OwnerUserId == me && others.Contains(s.OtherUserId)).ToDictionaryAsync(s => s.OtherUserId, ct);
        var people = await db.Users.AsNoTracking().Where(u => others.Contains(u.Id) && u.DeletedAt == null).Select(u => new { u.Id, u.Username, DisplayName = u.Avatar == null ? null : u.Avatar.DisplayName }).ToDictionaryAsync(u => u.Id, ct);
        var result = new List<(bool Pinned, DateTimeOffset Last, object Row)>();
        foreach (var row in rows)
        {
            if (row.Other is not { } other || !people.TryGetValue(other, out var person)) continue;
            var setting = settings.GetValueOrDefault(other); if ((setting?.Archived ?? false) != archived) continue;
            var text = row.LastText ?? string.Empty;
            result.Add((setting?.Pinned ?? false, row.Last, new
            {
                userId = other, username = person.Username, displayName = person.DisplayName ?? person.Username, unread = row.Unread, lastAt = row.Last, lastFromMe = row.LastFromMe,
                preview = text.Length > 80 ? text[..80] + "…" : text, pinned = setting?.Pinned ?? false, archived = setting?.Archived ?? false, muted = setting?.Muted ?? false,
            }));
        }
        return [.. result.OrderByDescending(r => r.Pinned).ThenByDescending(r => r.Last).Select(r => r.Row)];
    }

    /// <summary>
    /// One conversation, oldest to newest within the page; page 1 is the newest. <paramref name="query"/> keeps the messages that have the text. What the other person sent and had
    /// not received is marked delivered (they are looking at it now).
    /// </summary>
    public static async Task<object> MessagesAsync(LifeVerseDbContext db, Guid me, Guid other, string? query, int page, int pageSize, DateTimeOffset now, CancellationToken ct)
    {
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize <= 0 ? 50 : pageSize, 1, 100);
        var pending = await Between(db, me, other).Where(x => x.RecipientUserId == me && x.DeliveredAt == null).ToListAsync(ct); foreach (var m in pending) m.DeliveredAt = now; if (pending.Count > 0) await db.SaveChangesAsync(ct);
        var q = Visible(db, Between(db, me, other).AsNoTracking(), me); var text = (query ?? string.Empty).Trim().ToLowerInvariant(); if (text.Length > 0) q = q.Where(x => x.Content.ToLower().Contains(text));
        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(x => x.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize).OrderBy(x => x.CreatedAt).ToListAsync(ct);
        var replyIds = items.Where(x => x.ReplyToMessageId != null).Select(x => x.ReplyToMessageId!.Value).Distinct().ToList();
        var replies = await db.SocialMessages.AsNoTracking().Where(x => replyIds.Contains(x.Id)).Select(x => new { x.Id, x.Content, x.SenderUserId, x.DeletedAt }).ToDictionaryAsync(x => x.Id, ct);
        return new
        {
            page, pageSize, total, hasMore = (long)page * pageSize < total,
            items = items.Select(x => new
            {
                id = x.Id, senderUserId = x.SenderUserId, fromMe = x.SenderUserId == me, content = x.Content, createdAt = x.CreatedAt, editedAt = x.EditedAt, deliveredAt = x.DeliveredAt, readAt = x.ReadAt,
                canEdit = x.SenderUserId == me && now - x.CreatedAt <= TimeSpan.FromMinutes(EditMinutes),
                replyTo = x.ReplyToMessageId is { } r && replies.TryGetValue(r, out var original) && original.DeletedAt == null ? new { id = r, fromMe = original.SenderUserId == me, preview = original.Content.Length > 80 ? original.Content[..80] + "…" : original.Content } : null,
            }),
        };
    }

    /// <summary>Marks what the other person sent as read (and delivered); returns how many changed. The sender is told by the caller.</summary>
    public static async Task<int> MarkReadAsync(LifeVerseDbContext db, Guid me, Guid other, DateTimeOffset now, CancellationToken ct)
    {
        var unread = await Between(db, me, other).Where(x => x.RecipientUserId == me && x.ReadAt == null).ToListAsync(ct);
        foreach (var m in unread) { m.ReadAt = now; m.DeliveredAt ??= now; }
        if (unread.Count > 0) await db.SaveChangesAsync(ct); return unread.Count;
    }

    /// <summary>Pins, archives or silences a conversation. Null error when it went through.</summary>
    public static async Task<string?> SettingsAsync(LifeVerseDbContext db, Guid me, Guid other, ConversationSettingsRequest request, DateTimeOffset now, CancellationToken ct)
    {
        if (other == me || !await db.Users.AnyAsync(u => u.Id == other && u.DeletedAt == null, ct)) return "not_found";
        var row = await db.ConversationSettings.SingleOrDefaultAsync(s => s.OwnerUserId == me && s.OtherUserId == other, ct);
        if (request.Pinned == true && row?.Pinned != true && await db.ConversationSettings.CountAsync(s => s.OwnerUserId == me && s.Pinned, ct) >= MaxPinned) return "too_many_pinned";
        if (row is null) { row = new ConversationSetting { Id = Guid.NewGuid(), OwnerUserId = me, OtherUserId = other }; db.ConversationSettings.Add(row); }
        if (request.Pinned is { } pinned) row.Pinned = pinned; if (request.Archived is { } archived) row.Archived = archived; if (request.Muted is { } muted) row.Muted = muted;
        if (row.Archived) row.Pinned = false; // an archived conversation is not at the top
        row.UpdatedAt = now; await db.SaveChangesAsync(ct); return null;
    }

    /// <summary>A new message brings an archived conversation back to the list (unless it is silenced).</summary>
    public static async Task UnarchiveAsync(LifeVerseDbContext db, Guid owner, Guid other, DateTimeOffset now, CancellationToken ct)
    {
        var row = await db.ConversationSettings.SingleOrDefaultAsync(s => s.OwnerUserId == owner && s.OtherUserId == other && s.Archived && !s.Muted, ct);
        if (row is null) return; row.Archived = false; row.UpdatedAt = now; await db.SaveChangesAsync(ct);
    }

    /// <summary>Whether the person silenced the notices of this conversation (or of this friend).</summary>
    public static async Task<bool> SilencedAsync(LifeVerseDbContext db, Guid owner, Guid other, CancellationToken ct) =>
        await db.ConversationSettings.AnyAsync(s => s.OwnerUserId == owner && s.OtherUserId == other && s.Muted, ct) || await db.FriendSettings.AnyAsync(x => x.OwnerUserId == owner && x.FriendUserId == other && x.MuteNotifications, ct);

    /// <summary>"Excluir para mim": hides a message of one of one's private conversations from this person only.</summary>
    public static async Task<bool> HideAsync(LifeVerseDbContext db, Guid me, Guid messageId, DateTimeOffset now, CancellationToken ct)
    {
        if (!await db.SocialMessages.AnyAsync(x => x.Id == messageId && x.Channel == "private" && x.DeletedAt == null && (x.SenderUserId == me || x.RecipientUserId == me), ct)) return false;
        if (!await db.MessageHides.AnyAsync(h => h.UserId == me && h.MessageId == messageId, ct)) { db.MessageHides.Add(new MessageHide { Id = Guid.NewGuid(), UserId = me, MessageId = messageId, CreatedAt = now }); await db.SaveChangesAsync(ct); }
        return true;
    }

    /// <summary>The sender changes the text within a quarter of an hour. Returns the message, or the reason it cannot be.</summary>
    public static async Task<(SocialMessage? Message, string? Error)> EditAsync(LifeVerseDbContext db, Guid me, Guid messageId, string? content, DateTimeOffset now, CancellationToken ct)
    {
        var message = await db.SocialMessages.SingleOrDefaultAsync(x => x.Id == messageId && x.Channel == "private" && x.DeletedAt == null, ct); if (message is null || message.SenderUserId != me) return (null, "not_found");
        if (now - message.CreatedAt > TimeSpan.FromMinutes(EditMinutes)) return (null, "edit_window_closed");
        var text = CleanContent(content); if (text.Length == 0) return (null, "empty");
        if (text == message.Content) return (message, null);
        message.Content = text; message.EditedAt = now; await db.SaveChangesAsync(ct); return (message, null);
    }

    /// <summary>Null when the message answered is part of this conversation (visible to the sender), otherwise why not.</summary>
    public static async Task<bool> CanReplyToAsync(LifeVerseDbContext db, Guid me, Guid other, Guid replyTo, CancellationToken ct) =>
        await Visible(db, Between(db, me, other), me).AnyAsync(x => x.Id == replyTo, ct);

    // ---- routes ----------------------------------------------------------------------------------------------------------------------------

    public static IEndpointRouteBuilder MapConversationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var social = endpoints.MapGroup("/api/v1/social").WithTags("Conversations").RequireAuthorization().RequireRateLimiting("social");
        social.MapGet("/conversations", async (bool? archived, HttpContext c, LifeVerseDbContext db, CancellationToken ct) => !TryUser(c, out var me) ? Results.Unauthorized() : Results.Ok(await ListAsync(db, me, archived == true, ct)));
        social.MapGet("/conversations/{userId:guid}/messages", async (Guid userId, string? q, int? page, int? pageSize, HttpContext c, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct) =>
            !TryUser(c, out var me) ? Results.Unauthorized() : Results.Ok(await MessagesAsync(db, me, userId, q, page ?? 1, pageSize ?? 50, clock.GetUtcNow(), ct)));
        social.MapPost("/conversations/{userId:guid}/read", async (Guid userId, HttpContext c, LifeVerseDbContext db, NotificationHub hub, TimeProvider clock, CancellationToken ct) =>
        {
            if (!TryUser(c, out var me)) return Results.Unauthorized();
            var count = await MarkReadAsync(db, me, userId, clock.GetUtcNow(), ct); if (count > 0) await hub.NotifyAsync(userId, "messages_read", new { by = me, count }, ct); return Results.Ok(new { count });
        });
        social.MapPut("/conversations/{userId:guid}/settings", async (Guid userId, ConversationSettingsRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct) =>
            !TryUser(c, out var me) ? Results.Unauthorized() : await SettingsAsync(db, me, userId, r, clock.GetUtcNow(), ct) switch { null => Results.NoContent(), "not_found" => Results.NotFound(), var error => Results.Json(new { error }, statusCode: StatusCodes.Status409Conflict) });
        social.MapDelete("/messages/{messageId:guid}/mine", async (Guid messageId, HttpContext c, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct) =>
            !TryUser(c, out var me) ? Results.Unauthorized() : await HideAsync(db, me, messageId, clock.GetUtcNow(), ct) ? Results.NoContent() : Results.NotFound());
        social.MapPut("/messages/{messageId:guid}", async (Guid messageId, EditMessageRequest r, HttpContext c, LifeVerseDbContext db, NotificationHub hub, TimeProvider clock, CancellationToken ct) =>
        {
            if (!TryUser(c, out var me)) return Results.Unauthorized();
            var (message, error) = await EditAsync(db, me, messageId, r.Content, clock.GetUtcNow(), ct);
            if (message is null) return error == "not_found" ? Results.NotFound() : Results.Json(new { error }, statusCode: error == "empty" ? 400 : 409);
            if (message.RecipientUserId is { } to) await hub.NotifyAsync(to, "message_edited", new { message.Id, from = me, message.Content, message.EditedAt }, ct);
            return Results.Ok(new { message.Id, message.Content, message.EditedAt });
        });
        return endpoints;
    }

    private static bool TryUser(HttpContext context, out Guid id) => Guid.TryParse(context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out id);
}
