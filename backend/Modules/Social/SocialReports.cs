using LifeVerse.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Social;

/// <summary>What a report is checked against before it is kept: the reporter must be able to see what they report, the same thing is not reported twice, and nobody floods the review.</summary>
public static class SocialReports
{
    public static readonly string[] Categories = ["spam", "harassment", "hate", "sexual", "scam", "threat", "other"];
    public const int MaxPerDay = 20, MinReason = 3, MaxReason = 1000;

    /// <summary>Keeps a report, or says why not. The result is the report (new or the one already open) or the error code.</summary>
    public static async Task<(SocialReport? Report, string? Error, bool Duplicate)> FileAsync(LifeVerseDbContext db, Guid me, ReportRequest request, DateTimeOffset now, CancellationToken ct)
    {
        var reason = (request.Reason ?? string.Empty).Trim(); if (reason.Length < MinReason || reason.Length > MaxReason) return (null, "bad_reason", false);
        var category = string.IsNullOrWhiteSpace(request.Category) ? "other" : request.Category.Trim().ToLowerInvariant(); if (!Categories.Contains(category)) return (null, "bad_category", false);
        if (request.ReportedUserId is null && request.MessageId is null && request.IslandId is null) return (null, "nothing_reported", false);
        var reported = request.ReportedUserId; string snapshot = string.Empty;
        if (request.MessageId is { } messageId)
        {
            var message = await db.SocialMessages.AsNoTracking().SingleOrDefaultAsync(x => x.Id == messageId && x.DeletedAt == null, ct);
            if (message is null || !await CanSeeAsync(db, me, message, ct)) return (null, "not_found", false); // what one cannot see cannot be reported (and its existence is not confirmed)
            if (message.SenderUserId == me) return (null, "self", false);
            reported ??= message.SenderUserId; if (reported != message.SenderUserId) return (null, "bad_target", false);
            snapshot = message.Content.Length > 2000 ? message.Content[..2000] : message.Content;
        }
        if (reported is { } person && (person == me || !await db.Users.AnyAsync(u => u.Id == person && u.DeletedAt == null, ct))) return (null, person == me ? "self" : "not_found", false);
        var open = await db.SocialReports.AsNoTracking().Where(r => r.ReporterUserId == me && r.Status == "open" && r.MessageId == request.MessageId && r.ReportedUserId == reported && r.IslandId == request.IslandId && (request.MessageId != null || r.CreatedAt > now.AddDays(-1))).FirstOrDefaultAsync(ct);
        if (open is not null) return (open, null, true); // the same thing is not reported twice; the review already has it
        if (await db.SocialReports.CountAsync(r => r.ReporterUserId == me && r.CreatedAt > now.AddDays(-1), ct) >= MaxPerDay) return (null, "too_many_reports", false);
        var report = new SocialReport { Id = Guid.NewGuid(), ReporterUserId = me, ReportedUserId = reported, MessageId = request.MessageId, IslandId = request.IslandId, Reason = reason, Status = "open", Category = category, MessageSnapshot = snapshot, CreatedAt = now };
        db.SocialReports.Add(report); await db.SaveChangesAsync(ct); return (report, null, false);
    }

    /// <summary>A private message is seen by its two people; a group message by the members of the group; the rest (island and global chat) by anybody.</summary>
    private static async Task<bool> CanSeeAsync(LifeVerseDbContext db, Guid me, SocialMessage message, CancellationToken ct) => message.Channel switch
    {
        "private" => message.SenderUserId == me || message.RecipientUserId == me,
        "group" => message.GroupId is { } group && await db.GroupMembers.AnyAsync(m => m.GroupId == group && m.UserId == me, ct),
        _ => true,
    };
}

/// <summary>The social notices kept for a person (written where the live channel said something once).</summary>
public static class SocialNotices
{
    public const int KeepPerPerson = 200;

    /// <summary>Adds a notice; the oldest ones beyond the limit go. The caller saves.</summary>
    public static async Task AddAsync(LifeVerseDbContext db, Guid user, string type, string title, string body, Guid? from, DateTimeOffset now, CancellationToken ct)
    {
        db.SocialNotices.Add(new SocialNotice { Id = Guid.NewGuid(), UserId = user, Type = type, Title = title.Length > 120 ? title[..120] : title, Body = body.Length > 300 ? body[..300] : body, FromUserId = from, CreatedAt = now });
        var surplus = await db.SocialNotices.Where(n => n.UserId == user).OrderByDescending(n => n.CreatedAt).Skip(KeepPerPerson - 1).ToListAsync(ct);
        if (surplus.Count > 0) db.SocialNotices.RemoveRange(surplus);
    }
}
