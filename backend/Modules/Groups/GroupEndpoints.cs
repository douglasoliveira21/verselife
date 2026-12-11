using System.IdentityModel.Tokens.Jwt;
using LifeVerse.Api.Modules.Assets;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Social;
using LifeVerse.Shared.Groups;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Groups;

public sealed record JoinRequest(string? Message, long? ConfirmFee = null);
public sealed record InviteRequest(Guid? UserId, string? Username, string? Message = null, Guid? RoleId = null);
public sealed record ReasonRequest(string? Reason);
public sealed record BanRequest(string? Reason, int? Days);
public sealed record MuteRequest(int Minutes, string? Reason);
public sealed record AssignRoleRequest(Guid RoleId);
public sealed record ConfirmRequest(Guid? UserId, string? Confirm);

/// <summary>The HTTP face of <see cref="GroupService"/>: who is asking comes from the token, everything else is checked by the service.</summary>
public static class GroupEndpoints
{
    public static IEndpointRouteBuilder MapGroupEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var g = endpoints.MapGroup("/api/v1/groups").WithTags("Groups").RequireAuthorization();
        g.MapGet("/permissions", () => Results.Ok(GroupPermissions.All.Select(p => new { key = p.Key, label = p.Label, help = p.Help })));
        g.MapGet("/mine", Run(async (c, db, me, now, hub) => GroupResult.Done(await GroupService.MineAsync(db, me, now, c.RequestAborted))));
        g.MapGet("/search", async (string? q, int? page, string? category, string? language, string? policy, bool? free, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Results.Ok(await GroupService.SearchAsync(db, me, q, page ?? 0, t.GetUtcNow(), ct, category, language, policy, free == true)));
        g.MapPost("", async (GroupProfileRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.CreateAsync(db, me, r, t.GetUtcNow(), ct), created: true));
        // A group card is allowed to display the selected inventory image to people
        // who can see the group. The file itself never comes from a caller supplied URL.
        g.MapGet("/{groupId:guid}/image", GroupImageAsync);
        g.MapGet("/{groupId:guid}", async (Guid groupId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.ViewAsync(db, me, groupId, t.GetUtcNow(), ct)));
        g.MapPut("/{groupId:guid}", async (Guid groupId, GroupProfileRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.UpdateProfileAsync(db, me, groupId, r, t.GetUtcNow(), ct)));

        // coming in
        g.MapPost("/{groupId:guid}/join", async (Guid groupId, JoinRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, NotificationHub hub, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.JoinAsync(db, me, groupId, r.Message, t.GetUtcNow(), Push(hub, ct), ct, r.ConfirmFee)));
        g.MapDelete("/{groupId:guid}/join", async (Guid groupId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.CancelRequestAsync(db, me, groupId, t.GetUtcNow(), ct)));
        g.MapGet("/{groupId:guid}/requests", async (Guid groupId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.RequestsAsync(db, me, groupId, t.GetUtcNow(), ct)));
        g.MapPost("/{groupId:guid}/requests/{requestId:guid}/approve", async (Guid groupId, Guid requestId, HttpContext c, LifeVerseDbContext db, TimeProvider t, NotificationHub hub, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.DecideRequestAsync(db, me, groupId, requestId, true, t.GetUtcNow(), Push(hub, ct), ct)));
        g.MapPost("/{groupId:guid}/requests/{requestId:guid}/deny", async (Guid groupId, Guid requestId, HttpContext c, LifeVerseDbContext db, TimeProvider t, NotificationHub hub, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.DecideRequestAsync(db, me, groupId, requestId, false, t.GetUtcNow(), Push(hub, ct), ct)));
        g.MapPost("/{groupId:guid}/invites", async (Guid groupId, InviteRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, NotificationHub hub, CancellationToken ct) =>
        {
            if (!Who(c, out var me)) return Results.Unauthorized();
            var target = r.UserId;
            if (target is null && !string.IsNullOrWhiteSpace(r.Username)) { var name = r.Username.Trim().ToLowerInvariant(); target = await db.Users.AsNoTracking().Where(u => u.NormalizedUsername == name.ToUpperInvariant() && u.DeletedAt == null).Select(u => (Guid?)u.Id).FirstOrDefaultAsync(ct); }
            return target is null ? Results.NotFound(new { error = "not_found" }) : Answer(await GroupService.InviteAsync(db, me, groupId, target.Value, t.GetUtcNow(), Push(hub, ct), ct, r.Message, r.RoleId));
        });

        // members and moderation
        g.MapGet("/{groupId:guid}/members", async (Guid groupId, string? q, Guid? roleId, int? page, int? pageSize, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.MembersAsync(db, me, groupId, t.GetUtcNow(), ct, q, roleId, page ?? 0, pageSize ?? 0)));
        g.MapPost("/{groupId:guid}/members/{userId:guid}/kick", async (Guid groupId, Guid userId, ReasonRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, NotificationHub hub, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.KickAsync(db, me, groupId, userId, r.Reason, t.GetUtcNow(), Push(hub, ct), ct)));
        g.MapPost("/{groupId:guid}/members/{userId:guid}/ban", async (Guid groupId, Guid userId, BanRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, NotificationHub hub, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.BanAsync(db, me, groupId, userId, r.Reason, r.Days, t.GetUtcNow(), Push(hub, ct), ct)));
        g.MapPost("/{groupId:guid}/members/{userId:guid}/mute", async (Guid groupId, Guid userId, MuteRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.MuteAsync(db, me, groupId, userId, r.Minutes, r.Reason, t.GetUtcNow(), ct)));
        g.MapPut("/{groupId:guid}/members/{userId:guid}/role", async (Guid groupId, Guid userId, AssignRoleRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, NotificationHub hub, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.SetRoleAsync(db, me, groupId, userId, r.RoleId, t.GetUtcNow(), Push(hub, ct), ct)));
        g.MapGet("/{groupId:guid}/bans", async (Guid groupId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.BansAsync(db, me, groupId, t.GetUtcNow(), ct)));
        g.MapDelete("/{groupId:guid}/bans/{userId:guid}", async (Guid groupId, Guid userId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.UnbanAsync(db, me, groupId, userId, t.GetUtcNow(), ct)));

        // cargos
        g.MapGet("/{groupId:guid}/roles", async (Guid groupId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.RolesAsync(db, me, groupId, t.GetUtcNow(), ct)));
        g.MapPost("/{groupId:guid}/roles", async (Guid groupId, RoleRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.CreateRoleAsync(db, me, groupId, r, t.GetUtcNow(), ct), created: true));
        g.MapPut("/{groupId:guid}/roles/{roleId:guid}", async (Guid groupId, Guid roleId, RoleRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.UpdateRoleAsync(db, me, groupId, roleId, r, t.GetUtcNow(), ct)));
        g.MapDelete("/{groupId:guid}/roles/{roleId:guid}", async (Guid groupId, Guid roleId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.DeleteRoleAsync(db, me, groupId, roleId, t.GetUtcNow(), ct)));

        // history, leaving, leadership, the end
        g.MapGet("/{groupId:guid}/audit", async (Guid groupId, DateTimeOffset? before, int? take, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.AuditAsync(db, me, groupId, before, take ?? 50, t.GetUtcNow(), ct)));
        g.MapPost("/{groupId:guid}/leave", async (Guid groupId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.LeaveAsync(db, me, groupId, t.GetUtcNow(), ct)));
        g.MapPost("/{groupId:guid}/transfer", async (Guid groupId, ConfirmRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, NotificationHub hub, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : r.UserId is null ? Results.BadRequest(new { error = "bad_target" }) : Answer(await GroupService.TransferLeadershipAsync(db, me, groupId, r.UserId.Value, r.Confirm, t.GetUtcNow(), Push(hub, ct), ct)));
        g.MapPost("/{groupId:guid}/dissolve", async (Guid groupId, ConfirmRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, NotificationHub hub, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.DissolveAsync(db, me, groupId, r.Confirm, t.GetUtcNow(), Push(hub, ct), ct)));

        // chat of the group
        g.MapGet("/{groupId:guid}/chat", async (Guid groupId, DateTimeOffset? before, int? take, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.ChatAsync(db, me, groupId, before, take ?? 50, t.GetUtcNow(), ct)));
        g.MapPost("/{groupId:guid}/chat", async (Guid groupId, ChatRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, NotificationHub hub, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.SendChatAsync(db, me, groupId, r.Content, r.ClientMessageId, t.GetUtcNow(), Push(hub, ct), ct)));
        g.MapGet("/{groupId:guid}/chat-info", async (Guid groupId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.ChatInfoAsync(db, me, groupId, t.GetUtcNow(), ct)));
        g.MapPut("/{groupId:guid}/chat-settings", async (Guid groupId, ChatSettingsRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, NotificationHub hub, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.SetChatModeAsync(db, me, groupId, r.Mode, r.Minutes, t.GetUtcNow(), (u, type, d) => hub.NotifyAsync(u, type, d, ct), ct)));
        g.MapPost("/{groupId:guid}/chat/{messageId:guid}/pin", async (Guid groupId, Guid messageId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.PinChatMessageAsync(db, me, groupId, messageId, true, t.GetUtcNow(), ct)));
        g.MapDelete("/{groupId:guid}/chat/{messageId:guid}/pin", async (Guid groupId, Guid messageId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.PinChatMessageAsync(db, me, groupId, messageId, false, t.GetUtcNow(), ct)));
        g.MapGet("/{groupId:guid}/online", async (Guid groupId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.OnlineAsync(db, me, groupId, t.GetUtcNow(), ct)));
        g.MapDelete("/{groupId:guid}/chat/{messageId:guid}", async (Guid groupId, Guid messageId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.DeleteChatMessageAsync(db, me, groupId, messageId, t.GetUtcNow(), ct)));

        // announcements
        g.MapGet("/{groupId:guid}/announcements", async (Guid groupId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.AnnouncementsAsync(db, me, groupId, t.GetUtcNow(), ct)));
        g.MapPost("/{groupId:guid}/announcements", async (Guid groupId, AnnouncementRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, NotificationHub hub, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.PostAnnouncementAsync(db, me, groupId, r, t.GetUtcNow(), Push(hub, ct), ct), created: true));
        g.MapPut("/{groupId:guid}/announcements/{announcementId:guid}", async (Guid groupId, Guid announcementId, AnnouncementRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.UpdateAnnouncementAsync(db, me, groupId, announcementId, r, t.GetUtcNow(), ct)));
        g.MapDelete("/{groupId:guid}/announcements/{announcementId:guid}", async (Guid groupId, Guid announcementId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.DeleteAnnouncementAsync(db, me, groupId, announcementId, t.GetUtcNow(), ct)));

        // events only for members
        g.MapGet("/{groupId:guid}/events", async (Guid groupId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.EventsAsync(db, me, groupId, t.GetUtcNow(), ct)));
        g.MapPost("/{groupId:guid}/events", async (Guid groupId, GroupEventRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, NotificationHub hub, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.CreateEventAsync(db, me, groupId, r, t.GetUtcNow(), Push(hub, ct), ct), created: true));
        g.MapPost("/{groupId:guid}/events/{eventId:guid}/join", async (Guid groupId, Guid eventId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.JoinEventAsync(db, me, groupId, eventId, t.GetUtcNow(), ct)));
        g.MapDelete("/{groupId:guid}/events/{eventId:guid}/join", async (Guid groupId, Guid eventId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.LeaveEventAsync(db, me, groupId, eventId, t.GetUtcNow(), ct)));
        g.MapDelete("/{groupId:guid}/events/{eventId:guid}", async (Guid groupId, Guid eventId, HttpContext c, LifeVerseDbContext db, TimeProvider t, NotificationHub hub, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.CancelEventAsync(db, me, groupId, eventId, t.GetUtcNow(), Push(hub, ct), ct)));

        // land of the group
        g.MapGet("/{groupId:guid}/lands", async (Guid groupId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.LandsAsync(db, me, groupId, t.GetUtcNow(), ct)));
        g.MapGet("/{groupId:guid}/lands/available", async (Guid groupId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.OfferableLandAsync(db, me, groupId, t.GetUtcNow(), ct)));
        g.MapPost("/{groupId:guid}/lands", async (Guid groupId, LandTargetRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, NotificationHub hub, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.DonateLandAsync(db, me, groupId, r.ParcelId, t.GetUtcNow(), Push(hub, ct), ct)));
        g.MapPost("/{groupId:guid}/lands/{parcelId:guid}/release", async (Guid groupId, Guid parcelId, ReleaseLandRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, NotificationHub hub, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.ReleaseLandAsync(db, me, groupId, parcelId, r.UserId, t.GetUtcNow(), Push(hub, ct), ct)));

        // the chest, products and shops of the group
        g.MapGet("/{groupId:guid}/treasury", async (Guid groupId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.TreasuryAsync(db, me, groupId, t.GetUtcNow(), ct)));
        g.MapGet("/{groupId:guid}/treasury/ledger", async (Guid groupId, DateTimeOffset? before, int? take, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.LedgerAsync(db, me, groupId, before, take ?? 50, t.GetUtcNow(), ct)));
        g.MapPost("/{groupId:guid}/treasury/contribute", async (Guid groupId, ContributeRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, NotificationHub hub, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.ContributeAsync(db, me, groupId, r.Amount, r.Note, r.IdempotencyKey, t.GetUtcNow(), Push(hub, ct), ct)));
        g.MapPost("/{groupId:guid}/treasury/withdraw", async (Guid groupId, WithdrawRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, NotificationHub hub, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.WithdrawAsync(db, me, groupId, r.Amount, r.UserId, r.Reason, r.IdempotencyKey, t.GetUtcNow(), Push(hub, ct), ct)));
        g.MapPut("/{groupId:guid}/treasury/frozen", async (Guid groupId, FrozenRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.SetFrozenAsync(db, me, groupId, r.Frozen, t.GetUtcNow(), ct)));
        g.MapGet("/{groupId:guid}/products", async (Guid groupId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.ProductsAsync(db, me, groupId, t.GetUtcNow(), ct)));
        g.MapPost("/{groupId:guid}/products", async (Guid groupId, GroupProductRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.PublishProductAsync(db, me, groupId, r, t.GetUtcNow(), ct), created: true));
        g.MapPut("/{groupId:guid}/products/{productId:guid}", async (Guid groupId, Guid productId, GroupProductRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.UpdateProductAsync(db, me, groupId, productId, r, t.GetUtcNow(), ct)));
        g.MapDelete("/{groupId:guid}/products/{productId:guid}", async (Guid groupId, Guid productId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.RemoveProductAsync(db, me, groupId, productId, t.GetUtcNow(), ct)));
        g.MapGet("/{groupId:guid}/stores", async (Guid groupId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.StoresAsync(db, me, groupId, t.GetUtcNow(), ct)));
        g.MapPost("/{groupId:guid}/stores", async (Guid groupId, GroupStoreRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.CreateStoreAsync(db, me, groupId, r, t.GetUtcNow(), ct), created: true));
        g.MapDelete("/{groupId:guid}/stores/{storeId:guid}", async (Guid groupId, Guid storeId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.RemoveStoreAsync(db, me, groupId, storeId, t.GetUtcNow(), ct)));

        // the group worn beside the name, and the title of a cargo
        g.MapGet("/active", async (HttpContext c, LifeVerseDbContext db, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Results.Ok(await GroupService.ActiveOfAsync(db, me, ct)));
        g.MapDelete("/active", async (HttpContext c, LifeVerseDbContext db, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.DeactivateAsync(db, me, ct)));
        g.MapPost("/{groupId:guid}/activate", async (Guid groupId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.ActivateAsync(db, me, groupId, t.GetUtcNow(), ct)));
        g.MapPut("/{groupId:guid}/roles/{roleId:guid}/title", async (Guid groupId, Guid roleId, RoleTitleRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.SetRoleTitleAsync(db, me, groupId, roleId, r.Title, t.GetUtcNow(), ct)));

        // proposals and votes
        g.MapGet("/{groupId:guid}/proposals", async (Guid groupId, string? status, int? skip, int? take, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.ProposalsAsync(db, me, groupId, status, skip ?? 0, take ?? 20, t.GetUtcNow(), ct)));
        g.MapPost("/{groupId:guid}/proposals", async (Guid groupId, ProposalRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, NotificationHub hub, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.CreateProposalAsync(db, me, groupId, r, t.GetUtcNow(), Push(hub, ct), ct), created: true));
        g.MapGet("/{groupId:guid}/proposals/{proposalId:guid}", async (Guid groupId, Guid proposalId, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.ProposalAsync(db, me, groupId, proposalId, t.GetUtcNow(), ct)));
        g.MapPost("/{groupId:guid}/proposals/{proposalId:guid}/vote", async (Guid groupId, Guid proposalId, VoteRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, NotificationHub hub, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.VoteAsync(db, me, groupId, proposalId, r.Option, t.GetUtcNow(), Push(hub, ct), ct)));
        g.MapPost("/{groupId:guid}/proposals/{proposalId:guid}/close", async (Guid groupId, Guid proposalId, HttpContext c, LifeVerseDbContext db, TimeProvider t, NotificationHub hub, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.EndProposalAsync(db, me, groupId, proposalId, false, t.GetUtcNow(), Push(hub, ct), ct)));
        g.MapDelete("/{groupId:guid}/proposals/{proposalId:guid}", async (Guid groupId, Guid proposalId, HttpContext c, LifeVerseDbContext db, TimeProvider t, NotificationHub hub, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.EndProposalAsync(db, me, groupId, proposalId, true, t.GetUtcNow(), Push(hub, ct), ct)));

        // notifications
        g.MapGet("/notifications", async (bool? unread, int? take, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.NotificationsAsync(db, me, unread == true, take ?? 50, t.GetUtcNow(), ct)));
        g.MapPost("/notifications/read", async (ReadRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.MarkNotificationsReadAsync(db, me, r.Ids, r.GroupId, t.GetUtcNow(), ct)));
        g.MapPut("/{groupId:guid}/favorite", async (Guid groupId, FavoriteRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.SetFavoriteAsync(db, me, groupId, r.Favorite, t.GetUtcNow(), ct)));
        g.MapPut("/{groupId:guid}/notification-settings", async (Guid groupId, MutedRequest r, HttpContext c, LifeVerseDbContext db, TimeProvider t, CancellationToken ct) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await GroupService.SetNotificationsMutedAsync(db, me, groupId, r.Muted, t.GetUtcNow(), ct)));
        return endpoints;
    }

    private static async Task<IResult> GroupImageAsync(Guid groupId, HttpContext context, LifeVerseDbContext db, AssetStorageService storage, CancellationToken ct)
    {
        if (!Who(context, out var user)) return Results.Unauthorized();
        var group = await db.SocialGroups.AsNoTracking().SingleOrDefaultAsync(x => x.Id == groupId && x.DeletedAt == null, ct);
        if (group is null || !GroupService.TryImageAssetId(group.ImageUrl, out var assetId)) return Results.NotFound();
        var member = await db.GroupMembers.AsNoTracking().AnyAsync(x => x.GroupId == groupId && x.UserId == user, ct);
        if (group.Privacy != "public" && !member) return Results.Forbid();
        var version = await (from asset in db.Assets.AsNoTracking()
                             join itemVersion in db.AssetVersions.AsNoTracking() on new { AssetId = asset.Id, Version = asset.CurrentVersion } equals new { itemVersion.AssetId, itemVersion.Version }
                             where asset.Id == assetId && asset.DeletedAt == null
                             select itemVersion).SingleOrDefaultAsync(ct);
        if (version is null || version.MimeType is not ("image/png" or "image/jpeg" or "image/webp")) return Results.NotFound();
        var stream = await storage.OpenReadAsync(version.StorageKey, ct);
        return stream is null ? Results.NotFound() : Results.File(stream, version.MimeType);
    }


    private static Delegate Run(Func<HttpContext, LifeVerseDbContext, Guid, DateTimeOffset, NotificationHub, Task<GroupResult>> operation) =>
        async (HttpContext c, LifeVerseDbContext db, TimeProvider t, NotificationHub hub) => !Who(c, out var me) ? Results.Unauthorized() : Answer(await operation(c, db, me, t.GetUtcNow(), hub));

    private static GroupNotifier Push(NotificationHub hub, CancellationToken ct) => (user, type, data) => hub.NotifyAsync(user, type, data, ct);

    public static bool Who(HttpContext context, out Guid user) => Guid.TryParse(context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out user);

    /// <summary>The answer of the service as an HTTP answer: not found, forbidden, refused for a reason of the request (400), refused for the state of the group (409), too fast (429).</summary>
    public static IResult Answer(GroupResult result, bool created = false) => result.Ok ? created ? Results.Created(string.Empty, result.Data) : Results.Ok(result.Data ?? new { }) : result.Error switch
    {
        "not_found" => Results.NotFound(new { error = result.Error }),
        "invites_closed" => Results.Json(new { error = result.Error, message = "Essa pessoa não aceita convites de grupo de você (privacidade)." }, statusCode: 403),
        "forbidden" or "outranked" or "cannot_grant" or "muted" or "blocked" or "friend_permission" or "chat_locked" or "chat_staff_only" => Results.Json(new { error = result.Error }, statusCode: 403),
        "rate_limited" => Results.Json(new { error = result.Error }, statusCode: 429),
        "core_unavailable" => Results.Json(new { error = result.Error }, statusCode: 503), // phase 7b: the Financial Core is out of reach, nothing moved
        var e when e is not null && (e.StartsWith("bad_", StringComparison.Ordinal) || e is "confirmation_needed") => Results.BadRequest(new { error = e }),
        _ => Results.Conflict(new { error = result.Error, detail = result.Data })
    };
}
