using System.Text.Json;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Platform;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Economy;

public sealed record WalletBlockRequest(bool Blocked, string Reason);
public sealed record SuspiciousWallet(Guid UserId, string Username, List<string> Reasons);
public sealed record WalletLimitRequest(long? DailyLimit, string Reason);
public sealed record WalletAdjustRequest(long Amount, string Reason, string IdempotencyKey);
public sealed record ApprovalDecisionRequest(string Reason);

/// <summary>The limits of the administrators' adjustments (Financial Core, phase 3): from <see cref="ApprovalThreshold"/> up, in either direction, a second person with the financial role approves; nobody issues more than <see cref="DailyIssueLimit"/> in 24 hours, approved or not.</summary>
public sealed record AdjustLimits(long ApprovalThreshold, long DailyIssueLimit)
{
    public static AdjustLimits From(IConfiguration? configuration) => new(
        Math.Max(1, configuration?.GetValue<long?>("Finance:ApprovalThreshold") ?? 10_000),
        Math.Max(0, configuration?.GetValue<long?>("Finance:DailyIssueLimit") ?? 100_000));
}

/// <summary>The administration of the economy ("Economia VerseCoin"): the numbers of the circulation, a look at one wallet, blocking it, and adjustments that always carry a reason and leave a ledger entry and an audit record. Nothing here changes a balance silently.</summary>
public static class EconomyAdmin
{
    public static IEndpointRouteBuilder MapEconomyAdmin(this IEndpointRouteBuilder endpoints)
    {
        var admin = endpoints.MapGroup("/api/v1/admin/economy").WithTags("Economy administration").RequireAuthorization();
        admin.MapGet("/summary", SummaryAsync); admin.MapGet("/wallets/{userId:guid}", WalletAsync);
        admin.MapPost("/wallets/{userId:guid}/limit", LimitAsync); admin.MapGet("/suspicious", SuspiciousAsync); admin.MapPost("/wallets/{userId:guid}/block", BlockAsync); admin.MapPost("/wallets/{userId:guid}/adjust", AdjustAsync); admin.MapReconciliation();
        admin.MapGet("/core", FinancialCoreClient.StatusAsync); admin.MapGet("/approvals", ApprovalsAsync); admin.MapPost("/approvals/{id:guid}/approve", ApproveAsync); admin.MapPost("/approvals/{id:guid}/reject", RejectAsync);
        return endpoints;
    }

    internal static async Task<object> SummaryDataAsync(LifeVerseDbContext db, DateTimeOffset now, CancellationToken ct)
    {
        var since = now.AddHours(-24);
        var inCirculation = await db.Wallets.SumAsync(x => (long?)x.AvailableCoins, ct) ?? 0;
        var issued = await db.LedgerTransactions.Where(x => x.Type == "coin_purchase" && x.Status == "completed").SumAsync(x => (long?)x.Amount, ct) ?? 0;
        var takenBack = await db.LedgerTransactions.Where(x => x.Type == "coin_refund" && x.Status == "completed").SumAsync(x => (long?)x.Amount, ct) ?? 0;
        var adjusted = await db.LedgerTransactions.Where(x => x.Type == "admin_adjustment" && x.Status == "completed").SumAsync(x => (long?)x.Amount, ct) ?? 0;
        return new
        {
            coinsInWallets = inCirculation, wallets = await db.Wallets.CountAsync(ct), blockedWallets = await db.Wallets.CountAsync(x => x.IsBlocked, ct),
            coinsSoldTotal = issued, coinsRefundedTotal = takenBack, adminAdjustmentsTotal = adjusted,
            transactionsLast24h = await db.LedgerTransactions.CountAsync(x => x.CreatedAt >= since && x.Type != Ledger.Opening, ct), volumeLast24h = await db.LedgerTransactions.Where(x => x.CreatedAt >= since && x.Type != Ledger.Opening).SumAsync(x => (long?)x.Amount, ct) ?? 0,
            pendingCoinOrders = await db.CoinOrders.CountAsync(x => x.Status == "pending", ct), ordersInReview = await db.CoinOrders.CountAsync(x => x.Status == "chargeback_review", ct),
            revenueCentsTotal = await db.CoinOrders.Where(x => x.Status == "paid").SumAsync(x => (long?)x.PriceCents, ct) ?? 0
        };
    }

    private static async Task<IResult> SummaryAsync(HttpContext c, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct) => !AdminEndpoints.Admin(c, out _, AdminRoles.EconomyReaders) ? Results.Forbid() : Results.Ok(await SummaryDataAsync(db, clock.GetUtcNow(), ct));

    private static async Task<IResult> WalletAsync(Guid userId, HttpContext c, LifeVerseDbContext db, CancellationToken ct)
    {
        if (!AdminEndpoints.Admin(c, out _, AdminRoles.EconomyReaders)) return Results.Forbid();
        var wallet = await db.Wallets.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == userId, ct); if (wallet is null) return Results.NotFound();
        var recent = await db.LedgerTransactions.AsNoTracking().Where(x => x.InitiatorUserId == userId || x.CounterpartyUserId == userId).OrderByDescending(x => x.CreatedAt).Take(50).ToListAsync(ct);
        var read = await FinancialCorePaths.BalanceAsync(c.RequestServices, userId, wallet.AvailableCoins, ct); // phase 7b: from the Core when the reads are on; the API's number next to it
        return Results.Ok(new { wallet.UserId, AvailableCoins = read.Coins, apiCoins = wallet.AvailableCoins, source = read.Source, wallet.IsBlocked, wallet.DailyTransferLimit, wallet.UpdatedAt, recent = recent.Select(x => new { x.Id, x.Type, x.Status, x.Amount, x.CreatedAt, direction = EconomyEndpoints.Direction(x, userId) }) });
    }

    private static async Task<IResult> LimitAsync(Guid userId, [FromBody] WalletLimitRequest request, HttpContext c, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (!AdminEndpoints.Admin(c, out var admin, AdminRoles.Finance)) return Results.Forbid();
        if (request.Reason is not { Length: >= 3 and <= 200 } || request.DailyLimit is < 0 or > EconomyEndpoints.MaxPriceCoins) return Results.BadRequest(new { error = "invalid_limit" });
        var wallet = await db.Wallets.SingleOrDefaultAsync(x => x.UserId == userId, ct); if (wallet is null) return Results.NotFound();
        wallet.DailyTransferLimit = request.DailyLimit; wallet.UpdatedAt = clock.GetUtcNow();
        await AdminEndpoints.Audit(db, admin, request.DailyLimit is null ? "wallet_limit_clear" : "wallet_limit_set", "wallet", wallet.Id, clock.GetUtcNow(), ct);
        await db.SaveChangesAsync(ct); return Results.Ok(new { wallet.DailyTransferLimit });
    }

    /// <summary>Wallets worth a look: sending much of the daily limit, or many transfers, in the last 24 hours, or receiving from many different people.</summary>
    internal static async Task<IReadOnlyList<SuspiciousWallet>> SuspiciousDataAsync(LifeVerseDbContext db, IConfiguration configuration, DateTimeOffset now, CancellationToken ct)
    {
        var since = now.AddHours(-24); var (_, daily) = EconomyLimits.For(configuration);
        var sent = await db.LedgerTransactions.AsNoTracking().Where(x => x.Type == "user_transfer" && x.CreatedAt >= since && x.InitiatorUserId != null).GroupBy(x => x.InitiatorUserId!.Value).Select(g => new { User = g.Key, Count = g.Count(), Total = g.Sum(x => x.Amount) }).ToListAsync(ct);
        var received = await db.LedgerTransactions.AsNoTracking().Where(x => x.Type == "user_transfer" && x.CreatedAt >= since && x.CounterpartyUserId != null).GroupBy(x => x.CounterpartyUserId!.Value).Select(g => new { User = g.Key, Senders = g.Select(x => x.InitiatorUserId).Distinct().Count(), Total = g.Sum(x => x.Amount) }).ToListAsync(ct);
        var flags = new Dictionary<Guid, List<string>>();
        void Flag(Guid user, string why) { if (!flags.TryGetValue(user, out var list)) flags[user] = list = []; list.Add(why); }
        foreach (var s in sent) { if (s.Total * 10 >= daily * 8) Flag(s.User, "sent_near_daily_limit"); if (s.Count >= SuspiciousTransferCount) Flag(s.User, "many_transfers_sent"); }
        foreach (var r in received) if (r.Senders >= SuspiciousSenders) Flag(r.User, "received_from_many_people");
        var names = await db.Users.AsNoTracking().Where(u => flags.Keys.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Username, ct);
        return [.. flags.Select(f => new SuspiciousWallet(f.Key, names.GetValueOrDefault(f.Key, "?"), f.Value)).OrderByDescending(x => x.Reasons.Count)];
    }
    public const int SuspiciousTransferCount = 30, SuspiciousSenders = 10;

    private static async Task<IResult> SuspiciousAsync(HttpContext c, LifeVerseDbContext db, IConfiguration configuration, TimeProvider clock, CancellationToken ct) => !AdminEndpoints.Admin(c, out _, AdminRoles.EconomyReaders) ? Results.Forbid() : Results.Ok(await SuspiciousDataAsync(db, configuration, clock.GetUtcNow(), ct));

    private static async Task<IResult> BlockAsync(Guid userId, [FromBody] WalletBlockRequest request, HttpContext c, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (!AdminEndpoints.Admin(c, out var admin, AdminRoles.Finance)) return Results.Forbid();
        if (request.Reason is not { Length: >= 3 and <= 200 }) return Results.BadRequest(new { error = "reason_required" });
        var wallet = await db.Wallets.SingleOrDefaultAsync(x => x.UserId == userId, ct); if (wallet is null) return Results.NotFound();
        wallet.IsBlocked = request.Blocked; wallet.UpdatedAt = clock.GetUtcNow();
        await AdminEndpoints.Audit(db, admin, request.Blocked ? "wallet_block" : "wallet_unblock", "wallet", wallet.Id, clock.GetUtcNow(), ct);
        await db.SaveChangesAsync(ct); return Results.Ok(new { wallet.IsBlocked });
    }

    private static async Task<IResult> AdjustAsync(Guid userId, [FromBody] WalletAdjustRequest request, HttpContext c, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (!AdminEndpoints.Admin(c, out var admin, AdminRoles.Finance)) return Results.Forbid();
        return await RequestAdjustAsync(admin, userId, request, AdjustLimits.From(c.RequestServices.GetService<IConfiguration>()), c.RequestServices, db, clock, ct);
    }

    private static bool Valid(WalletAdjustRequest r) => r.Amount != 0 && Math.Abs(r.Amount) <= EconomyEndpoints.MaxPriceCoins && r.Reason is { Length: >= 3 and <= 200 } && r.IdempotencyKey is { Length: >= 8 and <= 128 };

    /// <summary>
    /// An administrator asks for an adjustment: under the threshold it happens now; from the threshold up it waits for a second person with the financial role.
    /// A credit never takes what this administrator issued in the last 24 hours (done or waiting) past the daily limit.
    /// </summary>
    internal static async Task<IResult> RequestAdjustAsync(Guid admin, Guid userId, WalletAdjustRequest request, AdjustLimits limits, IServiceProvider? services, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (!Valid(request)) return Results.BadRequest(new { error = "invalid_adjustment" });
        var now = clock.GetUtcNow();
        if (await db.AdminApprovals.AsNoTracking().FirstOrDefaultAsync(x => x.IdempotencyKey == request.IdempotencyKey, ct) is { } asked)   // the same request sent again
            return Results.Json(new { status = asked.Status == "pending" ? "pending_approval" : asked.Status, approvalId = asked.Id }, statusCode: asked.Status == "pending" ? StatusCodes.Status202Accepted : StatusCodes.Status200OK);
        if (request.Amount > 0 && await IssuedByAsync(db, admin, now, null, ct) is var issued && issued + request.Amount > limits.DailyIssueLimit)
        {
            db.AdminAudits.Add(new AdminAudit { Id = Guid.NewGuid(), AdminUserId = admin, Action = "wallet_adjust_refused", TargetType = "user", TargetId = userId, MetadataJson = JsonSerializer.Serialize(new { amount = request.Amount, reason = request.Reason, result = "daily_issue_limit", issuedLast24h = issued, limit = limits.DailyIssueLimit }), CreatedAt = now });
            await db.SaveChangesAsync(ct);
            return Results.UnprocessableEntity(new { error = "daily_issue_limit", remaining = Math.Max(0, limits.DailyIssueLimit - issued) });
        }
        if (Math.Abs(request.Amount) < limits.ApprovalThreshold) return await AdjustAsAsync(admin, userId, request, services, db, clock, ct);
        if (!await db.Users.AnyAsync(x => x.Id == userId && x.DeletedAt == null, ct)) return Results.NotFound();
        var approval = new AdminApproval { Id = Guid.NewGuid(), Kind = "wallet_adjust", RequestedBy = admin, TargetUserId = userId, Amount = request.Amount, Reason = request.Reason.Trim(), IdempotencyKey = request.IdempotencyKey, Status = "pending", CreatedAt = now, ExpiresAt = now.AddHours(24) };
        db.AdminApprovals.Add(approval);
        db.AdminAudits.Add(new AdminAudit { Id = Guid.NewGuid(), AdminUserId = admin, Action = "wallet_adjust_requested", TargetType = "user", TargetId = userId, MetadataJson = JsonSerializer.Serialize(new { approvalId = approval.Id, amount = request.Amount, reason = approval.Reason, result = "pending_approval" }), CreatedAt = now });
        try { await db.SaveChangesAsync(ct); } catch (DbUpdateException) { return Results.Conflict(new { error = EconomyConcurrency.TryAgain }); }
        return Results.Json(new { status = "pending_approval", approvalId = approval.Id }, statusCode: StatusCodes.Status202Accepted);
    }

    /// <summary>What an administrator issued in the 24 hours before <paramref name="now"/>: credits done in their name plus their credits still waiting for approval (except <paramref name="leaving"/>).</summary>
    internal static async Task<long> IssuedByAsync(LifeVerseDbContext db, Guid admin, DateTimeOffset now, Guid? leaving, CancellationToken ct)
    {
        var since = now.AddHours(-24); var mine = admin.ToString();
        var done = (await db.LedgerTransactions.AsNoTracking().Where(x => x.Type == "admin_adjustment" && x.Amount > 0 && x.CreatedAt >= since).Select(x => new { x.Amount, x.MetadataJson }).ToListAsync(ct))
            .Where(x => { try { return JsonDocument.Parse(x.MetadataJson ?? "{}").RootElement.TryGetProperty("admin", out var who) && who.GetString() == mine; } catch (JsonException) { return false; } }).Sum(x => x.Amount);
        var waiting = await db.AdminApprovals.AsNoTracking().Where(x => x.RequestedBy == admin && x.Status == "pending" && x.Amount > 0 && x.ExpiresAt > now && x.Id != leaving).SumAsync(x => x.Amount, ct);
        return done + waiting;
    }

    private static async Task<IResult> ApprovalsAsync(HttpContext c, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (!AdminEndpoints.Admin(c, out var me, AdminRoles.EconomyReaders)) return Results.Forbid();
        var now = clock.GetUtcNow();
        var rows = await db.AdminApprovals.AsNoTracking().Where(x => x.Status == "pending").OrderBy(x => x.CreatedAt).Take(100).ToListAsync(ct);
        rows.AddRange(await db.AdminApprovals.AsNoTracking().Where(x => x.Status != "pending").OrderByDescending(x => x.DecidedAt).Take(30).ToListAsync(ct));
        var ids = rows.SelectMany(x => new[] { x.RequestedBy, x.TargetUserId, x.DecidedBy ?? Guid.Empty }).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Username, ct);
        return Results.Ok(rows.Select(x =>
        {
            var status = x.Status == "pending" && x.ExpiresAt <= now ? "expired" : x.Status;
            return new { x.Id, x.Kind, status, x.Amount, x.Reason, x.CreatedAt, x.ExpiresAt, x.DecidedAt, x.DecisionReason, requestedBy = names.GetValueOrDefault(x.RequestedBy), user = names.GetValueOrDefault(x.TargetUserId), x.TargetUserId, decidedBy = x.DecidedBy is { } d ? names.GetValueOrDefault(d) : null, mine = x.RequestedBy == me };
        }));
    }

    private static async Task<(AdminApproval? Approval, IResult? Refusal)> PendingAsync(Guid id, LifeVerseDbContext db, DateTimeOffset now, CancellationToken ct)
    {
        var approval = await db.AdminApprovals.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (approval is null) return (null, Results.NotFound());
        if (approval.Status == "pending" && approval.ExpiresAt <= now) { approval.Status = "expired"; approval.DecidedAt = now; try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { } }
        return approval.Status == "pending" ? (approval, null) : (null, Results.Conflict(new { error = "not_pending", status = approval.Status }));
    }

    /// <summary>A second person with the financial role approves: the adjustment happens now, in the name of who asked, and the approval closes in the same transaction.</summary>
    internal static async Task<IResult> ApproveAsync(Guid id, [FromBody] ApprovalDecisionRequest request, HttpContext c, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (!AdminEndpoints.Admin(c, out var me, AdminRoles.Finance)) return Results.Forbid();
        return await ApproveAsAsync(me, id, request, AdjustLimits.From(c.RequestServices.GetService<IConfiguration>()), c.RequestServices, db, clock, ct);
    }

    internal static async Task<IResult> ApproveAsAsync(Guid me, Guid id, ApprovalDecisionRequest request, AdjustLimits limits, IServiceProvider? services, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (request.Reason?.Trim() is not { Length: >= 3 and <= 200 }) return Results.BadRequest(new { error = "reason_required" });
        var now = clock.GetUtcNow(); var (approval, refusal) = await PendingAsync(id, db, now, ct); if (refusal is not null) return refusal;
        if (approval!.RequestedBy == me) return Results.Conflict(new { error = "same_person" });
        if (approval.Amount > 0 && await IssuedByAsync(db, approval.RequestedBy, now, approval.Id, ct) + approval.Amount > limits.DailyIssueLimit) return Results.UnprocessableEntity(new { error = "daily_issue_limit" });
        return await AdjustAsAsync(approval.RequestedBy, approval.TargetUserId, new WalletAdjustRequest(approval.Amount, approval.Reason, approval.IdempotencyKey), services, db, clock, ct, approval, me, request.Reason.Trim());
    }

    /// <summary>Somebody with the financial role (or who asked) says no: nothing happens to the wallet.</summary>
    internal static async Task<IResult> RejectAsync(Guid id, [FromBody] ApprovalDecisionRequest request, HttpContext c, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (!AdminEndpoints.Admin(c, out var me, AdminRoles.Finance)) return Results.Forbid();
        if (request.Reason?.Trim() is not { Length: >= 3 and <= 200 }) return Results.BadRequest(new { error = "reason_required" });
        var now = clock.GetUtcNow(); var (approval, refusal) = await PendingAsync(id, db, now, ct); if (refusal is not null) return refusal;
        approval!.Status = "rejected"; approval.DecidedBy = me; approval.DecidedAt = now; approval.DecisionReason = request.Reason.Trim();
        db.AdminAudits.Add(new AdminAudit { Id = Guid.NewGuid(), AdminUserId = me, Action = "wallet_adjust_rejected", TargetType = "user", TargetId = approval.TargetUserId, MetadataJson = JsonSerializer.Serialize(new { approvalId = approval.Id, amount = approval.Amount, requestedBy = approval.RequestedBy, reason = approval.DecisionReason, result = "rejected" }), CreatedAt = now });
        try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(new { error = EconomyConcurrency.TryAgain }); }
        return Results.Ok(new { status = "rejected" });
    }

    /// <summary>
    /// The adjustment itself, once the administrator is known (the route checks the list and the second factor first). When the Financial Core owns this path
    /// (FinancialCore:Paths:Adjust = core, phase 7b), the Core issues or burns the coins and decides; the API writes what it always wrote (transaction, entries,
    /// wallet, audit, approval, notice) and marks it native. The wallet is locked first, so once the Core has moved the coins nothing here turns the same request down.
    /// </summary>
    internal static async Task<IResult> AdjustAsAsync(Guid admin, Guid userId, WalletAdjustRequest request, IServiceProvider? services, LifeVerseDbContext db, TimeProvider clock, CancellationToken ct, AdminApproval? approval = null, Guid? approver = null, string? decision = null)
    {
        if (!Valid(request)) return Results.BadRequest(new { error = "invalid_adjustment" });
        var configuration = services?.GetService<IConfiguration>(); var core = services?.GetService<FinancialCoreClient>();
        var native = configuration is not null && FinancialCorePaths.UsesCore(configuration, core, FinancialCorePaths.Adjust);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (native && db.Database.IsRelational()) await EconomyEndpoints.LockWalletsAsync(db, [userId], ct);
        var key = $"admin-adjust:{request.IdempotencyKey}";
        if (await db.LedgerTransactions.AnyAsync(x => x.IdempotencyKey == key, ct))   // done before: an approval arriving late is told so, never a second time
            return approval is null ? Results.Ok(new { status = "already_processed" }) : Results.Conflict(new { error = "not_pending", status = "executed" });
        if (!await db.Users.AnyAsync(x => x.Id == userId && x.DeletedAt == null, ct)) return Results.NotFound();
        var wallet = await EconomyEndpoints.EnsureWallet(db, userId, ct);                      // somebody who never had coins has no wallet yet: it is made
        if (wallet.AvailableCoins + request.Amount < 0) return Results.Conflict(new { error = "would_be_negative" });
        Guid? coreTransaction = null;
        if (native)
        {
            var moved = await FinancialCorePaths.AdjustAsync(services!, core!, clock, key, userId, request.Amount, request.Reason, admin, approver, ct);
            if (moved.Refusal is { } refused) return refused;
            coreTransaction = moved.Transaction;
        }
        var now = clock.GetUtcNow(); wallet.AvailableCoins += request.Amount; wallet.UpdatedAt = now;
        var adjustment = new LedgerTransaction { Id = Guid.NewGuid(), IdempotencyKey = key, Type = "admin_adjustment", Status = "completed", Amount = request.Amount, InitiatorUserId = userId, MetadataJson = approval is null ? JsonSerializer.Serialize(new { admin, reason = request.Reason }) : JsonSerializer.Serialize(new { admin, reason = request.Reason, approvedBy = approver, approvalId = approval.Id }), CreatedAt = now, CompletedAt = now };
        db.LedgerTransactions.Add(adjustment); // a credit creates coins and a debit destroys them: never a balance changed without its entries
        if (request.Amount > 0) await Ledger.IssueAsync(db, adjustment, userId, request.Amount, now, ct); else await Ledger.BurnAsync(db, adjustment, userId, -request.Amount, now, ct);
        if (native) db.CoreMirror.Add(new CoreMirrorRecord { TransactionId = adjustment.Id, Status = FinancialCoreMirror.Native, CoreTransactionId = coreTransaction, Attempts = 1, UpdatedAt = now });
        db.AdminAudits.Add(new AdminAudit { Id = Guid.NewGuid(), AdminUserId = approver ?? admin, Action = approval is null ? "wallet_adjust" : "wallet_adjust_approved", TargetType = "wallet", TargetId = wallet.Id, MetadataJson = JsonSerializer.Serialize(new { userId, amount = request.Amount, reason = request.Reason, transactionId = adjustment.Id, requestedBy = admin, approvalId = approval?.Id, decision, result = "completed", balanceAfter = wallet.AvailableCoins }), CreatedAt = now });
        if (approval is not null) { approval.Status = "executed"; approval.DecidedBy = approver; approval.DecidedAt = now; approval.DecisionReason = decision; }
        if (request.Amount > 0) Land.PropertyNotices.Add(db, userId, "admin_credit", $"Crédito da administração: {EconomyEndpoints.Coins(request.Amount)}", $"A administração enviou {EconomyEndpoints.Coins(request.Amount)} para a sua carteira. Motivo: {request.Reason.Trim()}", $"admin-adjust:{request.IdempotencyKey}", now);
        if (!await EconomyConcurrency.CommitAsync(db, tx, ct)) return Results.Conflict(new { error = EconomyConcurrency.TryAgain }); await EconomyPush.WalletChangedAsync(services, db, ct, userId);
        return Results.Ok(new { status = "completed", balance = wallet.AvailableCoins });
    }
}
