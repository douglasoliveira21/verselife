using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LifeVerse.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Economy;

/// <summary>
/// Phase 7a of the Financial Core: the API still owns the money, and its ledger is copied to the Core without stopping the economy.
/// <list type="number">
/// <item>The first time, a picture: what every account of the API's ledger adds up to, over every transaction made until a few seconds before, goes to the Core
/// as one opening movement per account (from the Core's opening account). Replaying the old history one by one would not do: before phase 1 some paths moved
/// money without entries, and the opening entries that make up for them were written later, so an old purchase would leave someone below zero in the Core.</item>
/// <item>Then every transaction made after the picture, in order, as it is.</item>
/// </list>
/// A comparison of the two books, account by account, shows whether they agree.
/// <list type="bullet">
/// <item>Each transaction is sent once with its own id as the key; a copy sent again (after a restart, a lost answer) is written once by the Core.</item>
/// <item>Transactions are copied in the order they were made, and only after a few seconds, so one that commits late is not overtaken by one that depends on it.</item>
/// <item>A copy the Core refuses (it would leave an account below zero, it does not balance, an account it does not know) is kept as refused, with the reason,
/// and shows in the log and on the panel; the copy goes on with the next ones and tries the refused one again a minute later. Going on matters: the order of
/// the copy is the order in which transactions began, and two of them can finish the other way round (one waited for the other's lock), so a debit can come
/// before the credit it needed. Once the credit is copied, the debit goes through on its next try.</item>
/// <item>A path that already moves its money in the Core (phase 7b) writes its transaction as "native": the copy never sends it again.</item>
/// </list>
/// Nothing here changes a balance of the API or anything a player sees. It is turned on with FinancialCore:Mirror:Enabled.
/// </summary>
public static class FinancialCoreMirror
{
    public const string Mirrored = "mirrored", Empty = "empty", Failed = "failed", Snapshot = "snapshot", SnapshotPending = "snapshot_pending", Native = "native";
    /// <summary>How long a refused copy waits before it is tried again.</summary>
    public static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(1);

    /// <summary>Which account of the Core an account of the API's ledger is. Null when it has no place there (the copy stops on it).</summary>
    public static FinancialCoreClient.Account? CoreAccountOf(LedgerAccount a) => a switch
    {
        { AccountType: Ledger.UserAccount, UserId: { } user, GroupId: null } => new("user", user),
        { AccountType: "group_treasury", GroupId: { } group, UserId: null } => new("group", group),
        { AccountType: Ledger.Issuance or Ledger.Burn or Ledger.Opening, UserId: null, GroupId: null } => new(a.AccountType, Guid.Empty),
        // the platform's other accounts (land_hold, land_escrow, platform_revenue, fees): each one is its own escrow account in the Core, named after its type
        { UserId: null, GroupId: null } => new("escrow", NameGuid("api:" + a.AccountType)),
        _ => null,
    };

    /// <summary>A fixed id made from a name (the same name always gives the same id).</summary>
    internal static Guid NameGuid(string name) { var hash = SHA256.HashData(Encoding.UTF8.GetBytes(name)); return new Guid(hash.AsSpan(0, 16)); }

    /// <summary>The kind the Core keeps: the API's type, in the letters the Core accepts.</summary>
    internal static string KindOf(string type)
    {
        var kind = new string(type.ToLowerInvariant().Where(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_').ToArray());
        return kind.Length == 0 ? "api" : kind.Length > 40 ? kind[..40] : kind;
    }

    public sealed record PassResult(int Copied, int Empty, string? StoppedAt, string? Error, bool Unreachable, int Snapshot = 0);

    /// <summary>
    /// One pass. The first one takes the picture (and a picture cut short by a restart is finished first); the others copy the oldest transactions
    /// not copied yet (and older than <paramref name="settle"/>), in order, and the refused ones again once <see cref="RetryAfter"/> has passed,
    /// until the Core cannot be reached. The result names the first refusal of the pass.
    /// </summary>
    public static async Task<PassResult> PassAsync(LifeVerseDbContext db, FinancialCoreClient core, DateTimeOffset now, TimeSpan settle, int batch, CancellationToken ct)
    {
        var cutoff = now - settle; var retry = now - RetryAfter; var copied = 0; var empty = 0; string? firstStop = null, firstError = null;
        if (!await db.CoreMirror.AnyAsync(ct))
        {
            // the transactions the picture covers, marked before anything is sent: a restart in the middle sends the same picture again (the Core writes it once)
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO economy.core_mirror (transaction_id, status, attempts, updated_at) SELECT id, {SnapshotPending}, 0, {now} FROM economy.transactions WHERE created_at <= {cutoff} ON CONFLICT DO NOTHING", ct);
            if (!await db.CoreMirror.AnyAsync(ct)) return new(0, 0, null, null, false);
        }
        if (await db.CoreMirror.AnyAsync(m => m.Status == SnapshotPending, ct)) return await SnapshotAsync(db, core, now, ct);
        var pending = await db.LedgerTransactions.AsNoTracking()
            .Where(t => t.CreatedAt <= cutoff && !db.CoreMirror.Any(m => m.TransactionId == t.Id && (m.Status != Failed || m.UpdatedAt > retry))) // in the picture, copied, native or empty: never again
            .OrderBy(t => t.CreatedAt).ThenBy(t => t.Id).Take(batch).Select(t => new { t.Id, t.Type, t.CreatedAt }).ToListAsync(ct);
        if (pending.Count == 0) return new(0, 0, null, null, false);
        var ids = pending.Select(t => t.Id).ToList();
        var lines = await (from e in db.LedgerEntries.AsNoTracking() join a in db.LedgerAccounts.AsNoTracking() on e.AccountId equals a.Id where ids.Contains(e.TransactionId) select new { e.Id, e.TransactionId, e.Debit, e.Credit, Account = a }).ToListAsync(ct);
        foreach (var t in pending)
        {
            var mine = lines.Where(l => l.TransactionId == t.Id && (l.Debit > 0 || l.Credit > 0)).OrderBy(l => l.Id).ToList();
            if (mine.Count == 0) { await RecordAsync(db, t.Id, Empty, null, null, now, ct); empty++; continue; }
            List<FinancialCoreClient.MirrorEntry>? entries = [];
            foreach (var l in mine)
            {
                if (CoreAccountOf(l.Account) is not { } account) { entries = null; break; }
                entries.Add(new(account, l.Debit, l.Credit));
            }
            if (entries is null) { await RecordAsync(db, t.Id, Failed, null, "unmapped_account", now, ct); (firstStop, firstError) = (firstStop ?? t.Id.ToString(), firstError ?? "unmapped_account"); continue; }
            var answer = await core.MirrorAsync("api:" + t.Id, KindOf(t.Type), t.Id, t.CreatedAt, entries, ct);
            if (answer.Error is "unreachable" or "not_configured") return new(copied, empty, t.Id.ToString(), answer.Detail ?? answer.Error, true);
            if (!answer.Ok)
            {
                var error = answer.Error ?? $"status_{answer.Status}";
                await RecordAsync(db, t.Id, Failed, null, error, now, ct); (firstStop, firstError) = (firstStop ?? t.Id.ToString(), firstError ?? error); continue;
            }
            var coreTx = answer.Body.TryGetProperty("transactionId", out var id) && id.TryGetGuid(out var g) ? g : (Guid?)null;
            await RecordAsync(db, t.Id, Mirrored, coreTx, null, now, ct); copied++;
        }
        return new(copied, empty, firstStop, firstError, false);
    }

    /// <summary>Sends the picture: for every account, what the transactions marked for it add up to, as one movement from (or to) the Core's opening account.</summary>
    private static async Task<PassResult> SnapshotAsync(LifeVerseDbContext db, FinancialCoreClient core, DateTimeOffset now, CancellationToken ct)
    {
        var sums = await (from e in db.LedgerEntries.AsNoTracking()
                          join m in db.CoreMirror.AsNoTracking() on e.TransactionId equals m.TransactionId
                          where m.Status == SnapshotPending
                          group e by e.AccountId into g
                          select new { AccountId = g.Key, Net = g.Sum(x => x.Credit) - g.Sum(x => x.Debit) }).ToListAsync(ct);
        var ids = sums.Select(s => s.AccountId).ToList();
        var accounts = await db.LedgerAccounts.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
        var balances = new Dictionary<FinancialCoreClient.Account, long>();
        foreach (var s in sums)
        {
            if (CoreAccountOf(accounts[s.AccountId]) is not { } account) return new(0, 0, "snapshot:" + s.AccountId, "unmapped_account", false);
            balances[account] = balances.GetValueOrDefault(account) + s.Net;
        }
        var opening = new FinancialCoreClient.Account(Ledger.Opening, Guid.Empty); var sent = 0;
        foreach (var (account, net) in balances.Where(b => b.Value != 0 && b.Key != opening).OrderBy(b => b.Key.Type, StringComparer.Ordinal).ThenBy(b => b.Key.Owner))
        {
            // the same account always gets the same key: a picture sent again is written once, and a different picture for it is refused (idempotency_conflict)
            var key = $"snapshot:{account.Type}:{account.Owner}";
            IReadOnlyList<FinancialCoreClient.MirrorEntry> entries = net > 0 ? [new(opening, net, 0), new(account, 0, net)] : [new(account, -net, 0), new(opening, 0, -net)];
            var answer = await core.MirrorAsync(key, "opening_snapshot", NameGuid(key), DateTimeOffset.UnixEpoch, entries, ct);
            if (answer.Error is "unreachable" or "not_configured") return new(0, 0, key, answer.Detail ?? answer.Error, true, sent);
            if (!answer.Ok) return new(0, 0, key, answer.Error ?? $"status_{answer.Status}", false, sent);
            sent++;
        }
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE economy.core_mirror SET status = {Snapshot}, attempts = attempts + 1, updated_at = {now} WHERE status = {SnapshotPending}", ct);
        return new(0, 0, null, null, false, Math.Max(sent, 1));
    }

    private static async Task RecordAsync(LifeVerseDbContext db, Guid transaction, string status, Guid? coreTransaction, string? error, DateTimeOffset now, CancellationToken ct)
    {
        var row = await db.CoreMirror.SingleOrDefaultAsync(m => m.TransactionId == transaction, ct);
        if (row is null) { row = new CoreMirrorRecord { TransactionId = transaction, Status = status }; db.CoreMirror.Add(row); }
        row.Status = status; row.CoreTransactionId = coreTransaction; row.Error = error is null ? null : error.Length > 64 ? error[..64] : error; row.Attempts++; row.UpdatedAt = now;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException exception) when (EconomyConcurrency.IsRace(exception)) { } // another pass (the worker and a catch-up at once) wrote it first: the Core took it once either way
        finally { db.ChangeTracker.Clear(); }
    }

    public sealed record Difference(string Type, Guid Owner, long Api, long Core);
    public sealed record Comparison(bool Reachable, bool InSync, int Accounts, long ApiTotal, long CoreTotal, IReadOnlyList<Difference> Differences);

    /// <summary>
    /// The two books side by side: for every account, what the API's entries already copied add up to, against the Core's balance.
    /// Only what was copied (in the picture or one by one) counts on the API's side, so a comparison while the copy is still going is exact too. Accounts at zero on both sides are left out.
    /// </summary>
    public static async Task<Comparison> CompareAsync(LifeVerseDbContext db, FinancialCoreClient core, CancellationToken ct)
    {
        var api = new Dictionary<(string, Guid), long>();
        var sums = await (from e in db.LedgerEntries.AsNoTracking()
                          join m in db.CoreMirror.AsNoTracking() on e.TransactionId equals m.TransactionId
                          where m.Status == Mirrored || m.Status == Snapshot || m.Status == Native
                          group e by e.AccountId into g
                          select new { AccountId = g.Key, Net = g.Sum(x => x.Credit) - g.Sum(x => x.Debit) }).ToListAsync(ct);
        var ids = sums.Select(s => s.AccountId).ToList();
        var accounts = await db.LedgerAccounts.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
        foreach (var s in sums)
            if (accounts.TryGetValue(s.AccountId, out var a) && CoreAccountOf(a) is { } c) api[(c.Type, c.Owner)] = api.GetValueOrDefault((c.Type, c.Owner)) + s.Net;

        var coreBalances = new Dictionary<(string, Guid), long>(); Guid? after = null;
        while (true)
        {
            var page = await core.AccountsAsync(after, 1000, ct);
            if (!page.Ok || page.Body.ValueKind != JsonValueKind.Array) return new(false, false, 0, 0, 0, []);
            var rows = page.Body.EnumerateArray().ToList(); if (rows.Count == 0) break;
            foreach (var r in rows) coreBalances[(r.GetProperty("type").GetString()!, r.GetProperty("owner").GetGuid())] = r.GetProperty("balance").GetInt64();
            after = rows[^1].GetProperty("id").GetGuid(); if (rows.Count < 1000) break;
        }

        var differences = api.Keys.Union(coreBalances.Keys)
            .Select(k => new Difference(k.Item1, k.Item2, api.GetValueOrDefault(k), coreBalances.GetValueOrDefault(k)))
            .Where(d => d.Api != d.Core).OrderBy(d => d.Type).ThenBy(d => d.Owner).ToList();
        return new(true, differences.Count == 0, api.Keys.Union(coreBalances.Keys).Count(), api.Values.Sum(), coreBalances.Values.Sum(), differences.Take(50).ToList());
    }
}

/// <summary>What the copy last did, for the panel (GET /api/v1/admin/economy/core).</summary>
public sealed class FinancialCoreMirrorStatus
{
    public volatile bool Enabled;
    public DateTimeOffset? LastPassAt { get; set; }
    public FinancialCoreMirror.PassResult? LastPass { get; set; }
    public DateTimeOffset? ComparedAt { get; set; }
    public FinancialCoreMirror.Comparison? LastComparison { get; set; }
}

/// <summary>
/// Copies the ledger to the Core every few seconds and compares the two books every few minutes, when FinancialCore:Mirror:Enabled is true and the Core is configured.
/// It writes to the log only when the state changes: event=financial_core_mirror state=copying | in_sync | diverged | refused | unreachable.
/// </summary>
public sealed class FinancialCoreMirrorWorker(IServiceScopeFactory scopes, FinancialCoreClient core, FinancialCoreMirrorStatus status, IConfiguration configuration, TimeProvider clock, ILogger<FinancialCoreMirrorWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!core.Configured || !configuration.GetValue("FinancialCore:Mirror:Enabled", false)) return;
        status.Enabled = true;
        var every = TimeSpan.FromSeconds(Math.Clamp(configuration.GetValue("FinancialCore:Mirror:IntervalSeconds", 10), 1, 3600));
        var settle = TimeSpan.FromSeconds(Math.Clamp(configuration.GetValue("FinancialCore:Mirror:SettleSeconds", 30), 0, 3600));
        var compareEvery = TimeSpan.FromMinutes(Math.Clamp(configuration.GetValue("FinancialCore:Mirror:CompareMinutes", 5), 1, 1440));
        var batch = Math.Clamp(configuration.GetValue("FinancialCore:Mirror:Batch", 200), 1, 1000);
        string? last = null; DateTimeOffset nextCompare = DateTimeOffset.MinValue;
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = scopes.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<LifeVerseDbContext>(); var now = clock.GetUtcNow();
                    var pass = await FinancialCoreMirror.PassAsync(db, core, now, settle, batch, stoppingToken);
                    status.LastPass = pass; status.LastPassAt = now;
                    string state, detail;
                    if (pass.Unreachable) (state, detail) = ("unreachable", $"detail={pass.Error}");
                    else if (pass.StoppedAt?.StartsWith("snapshot:", StringComparison.Ordinal) == true) (state, detail) = ("refused", $"first={pass.StoppedAt} error={pass.Error}"); // the picture itself was refused: nothing else is copied until it goes through
                    else if (pass.Snapshot > 0 || pass.Copied + pass.Empty == batch) (state, detail) = ("copying", pass.Snapshot > 0 ? $"snapshot_accounts={pass.Snapshot}" : "");
                    else
                    {
                        if (now >= nextCompare || last is "copying" or null)
                        {
                            status.LastComparison = await FinancialCoreMirror.CompareAsync(db, core, stoppingToken); status.ComparedAt = now; nextCompare = now + compareEvery;
                        }
                        var c = status.LastComparison;
                        // a refused copy stays refused until it goes through on a later try: the state says so the whole time, not only on the passes that retry it
                        var refused = await db.CoreMirror.AsNoTracking().Where(m => m.Status == FinancialCoreMirror.Failed).OrderBy(m => m.UpdatedAt).Select(m => new { m.TransactionId, m.Error }).FirstOrDefaultAsync(stoppingToken);
                        var refusedCount = refused is null ? 0 : await db.CoreMirror.CountAsync(m => m.Status == FinancialCoreMirror.Failed, stoppingToken);
                        (state, detail) = c is null || !c.Reachable ? ("unreachable", "")
                            : !c.InSync ? ("diverged", $"differences={c.Differences.Count} first={c.Differences[0].Type}:{c.Differences[0].Owner} api={c.Differences[0].Api} core={c.Differences[0].Core}")
                            : refused is not null ? ("refused", $"count={refusedCount} first={refused.TransactionId} error={refused.Error}")
                            : ("in_sync", $"accounts={c.Accounts}");
                    }
                    if (state != last)
                    {
                        if (state is "in_sync" or "copying") logger.LogInformation("event=financial_core_mirror state={State} {Detail}", state, detail);
                        else logger.LogWarning("event=financial_core_mirror state={State} {Detail}", state, detail);
                        last = state;
                    }
                    if (state == "copying") continue; // more to copy: go on at once
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    if (last != "error") { logger.LogError(exception, "event=financial_core_mirror state=error"); last = "error"; }
                }
                await Task.Delay(every, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }
}
