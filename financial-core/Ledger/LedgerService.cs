using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LifeVerse.FinancialCore.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.FinancialCore.Ledger;

public sealed class CoreOptions
{
    public long MaxTransfer { get; set; } = 1_000_000;
    public long DailyTransfer { get; set; } = 5_000_000;
    /// <summary>The kinds of transfer that count against a person's limits (what one person sends to another).</summary>
    public string[] LimitedKinds { get; set; } = ["user_transfer"];
    public int DefaultHoldMinutes { get; set; } = 15;
    public int MaxHoldMinutes { get; set; } = 7 * 24 * 60;
    public long MaxAmount { get; set; } = 1_000_000_000;
    /// <summary>Whether copies of the API's movements are accepted (phase 7a, the API still owns the money). Turned off once the money moves to the Core for good.</summary>
    public bool AcceptMirror { get; set; } = true;
}

/// <summary>What a call answered: the status and the body (the same one again when the same idempotency key comes back).</summary>
public sealed record CoreAnswer(int Status, JsonElement Body);

/// <summary>
/// The ledger of the Financial Core. Every operation runs in one database transaction that:
/// <list type="number">
/// <item>looks up the idempotency key: the same key with the same request answers what it answered before, the same key with another request is refused;</item>
/// <item>locks every account it touches, always in the order of their ids (two operations never wait on each other in a circle);</item>
/// <item>checks the rules (balance, block, limits) on the locked rows, writes the transaction and its entries, and moves the balances;</item>
/// <item>stores the answer under the key and writes the audit line.</item>
/// </list>
/// A refusal changes nothing and is only written to the audit. The database itself also refuses a negative balance, an entry that is both debit and credit,
/// a transaction whose entries do not balance, and any change or deletion of what was written (see the first migration).
/// </summary>
public sealed class LedgerService(FinancialDb db, CoreOptions options, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // ---- the operations -------------------------------------------------------------------------------------------------------------

    /// <summary>Moves money from one account to one or more accounts (a sale with a fee is one transfer with two legs).</summary>
    public Task<CoreAnswer> TransferAsync(string source, TransferRequest r, string remote, CancellationToken ct) =>
        RunAsync(source, "transfer", r.IdempotencyKey, r, r.To.Sum(l => l.Amount), r.ActorUserId, remote, async now =>
        {
            Kind(r.Kind); Movable(r.From); if (r.To.Count is < 1 or > 8) throw Bad("invalid_legs");
            foreach (var leg in r.To) { Movable(leg.To); Positive(leg.Amount); if (leg.To == r.From) throw Bad("same_account"); }
            var total = Checked(r.To.Sum(l => l.Amount));
            var accounts = await LockAsync([r.From, .. r.To.Select(l => l.To)], now, ct); var from = accounts[r.From];
            if (from.Blocked) throw new CoreRefusal(409, "wallet_blocked");
            if (from.Type == AccountTypes.User && options.LimitedKinds.Contains(r.Kind)) await LimitsAsync(from, r.Kind, total, now, ct);
            var tx = NewTransaction(source, r.IdempotencyKey, r.Kind, total, r.ActorUserId, r.Memo, r.MetadataJson, now);
            foreach (var leg in r.To) Post(tx, from, accounts[leg.To], leg.Amount, now);
            return new { transactionId = tx.Id, amount = total, balance = from.Balance };
        }, ct);

    /// <summary>Sets money of an account apart for a purchase: it leaves the account now and is captured or released later (or released when it expires).</summary>
    public Task<CoreAnswer> HoldAsync(string source, HoldRequest r, string remote, CancellationToken ct) =>
        RunAsync(source, "hold", r.IdempotencyKey, r, r.Amount, r.ActorUserId, remote, async now =>
        {
            Movable(r.From); Positive(r.Amount); Text(r.Purpose, 64, "invalid_purpose");
            var minutes = r.Minutes ?? options.DefaultHoldMinutes; if (minutes < 1 || minutes > options.MaxHoldMinutes) throw Bad("invalid_expiry");
            var holdAccount = new AccountRef(AccountTypes.Hold, Guid.Empty);
            var accounts = await LockAsync([r.From, holdAccount], now, ct); var from = accounts[r.From];
            if (from.Blocked) throw new CoreRefusal(409, "wallet_blocked");
            var tx = NewTransaction(source, r.IdempotencyKey, "hold", r.Amount, r.ActorUserId, r.Purpose, null, now);
            Post(tx, from, accounts[holdAccount], r.Amount, now);
            var hold = new Hold { Id = Guid.NewGuid(), AccountId = from.Id, Amount = r.Amount, Status = "active", Purpose = r.Purpose, Reference = r.Reference ?? string.Empty, ReserveTransactionId = tx.Id, Source = source, ExpiresAt = now.AddMinutes(minutes), CreatedAt = now };
            db.Holds.Add(hold);
            return new { holdId = hold.Id, transactionId = tx.Id, expiresAt = hold.ExpiresAt, balance = from.Balance };
        }, ct);

    /// <summary>Pays an active hold to its receivers; what the legs do not take goes back to the account it came from.</summary>
    public Task<CoreAnswer> CaptureAsync(string source, Guid holdId, CaptureRequest r, string remote, CancellationToken ct) =>
        RunAsync(source, "capture", r.IdempotencyKey, new { holdId, r }, r.To.Sum(l => l.Amount), r.ActorUserId, remote, async now =>
        {
            if (r.To.Count is < 1 or > 8) throw Bad("invalid_legs"); foreach (var leg in r.To) { Movable(leg.To); Positive(leg.Amount); }
            var hold = await ActiveHoldAsync(holdId, now, ct); var total = Checked(r.To.Sum(l => l.Amount));
            if (total > hold.Amount) throw new CoreRefusal(409, "capture_exceeds_hold");
            var owner = await db.Accounts.AsNoTracking().SingleAsync(a => a.Id == hold.AccountId, ct); var ownerRef = new AccountRef(owner.Type, owner.OwnerId);
            var holdAccount = new AccountRef(AccountTypes.Hold, Guid.Empty);
            var accounts = await LockAsync([holdAccount, ownerRef, .. r.To.Select(l => l.To)], now, ct);
            var tx = NewTransaction(source, r.IdempotencyKey, "capture", hold.Amount, r.ActorUserId, r.Memo ?? hold.Purpose, JsonSerializer.Serialize(new { holdId }), now);
            foreach (var leg in r.To) Post(tx, accounts[holdAccount], accounts[leg.To], leg.Amount, now);
            Post(tx, accounts[holdAccount], accounts[ownerRef], hold.Amount - total, now);
            Close(hold, "captured", tx.Id, now);
            return new { holdId, transactionId = tx.Id, captured = total, returned = hold.Amount - total };
        }, ct);

    /// <summary>Gives an active hold back to the account it came from.</summary>
    public Task<CoreAnswer> ReleaseAsync(string source, Guid holdId, ReleaseRequest r, string remote, CancellationToken ct) =>
        RunAsync(source, "release", r.IdempotencyKey, new { holdId, r }, 0, r.ActorUserId, remote, async now =>
        {
            var hold = await ActiveHoldAsync(holdId, now, ct); var tx = await ReturnHoldAsync(hold, source, r.IdempotencyKey, "release", r.ActorUserId, r.Reason, "released", now, ct);
            return new { holdId, transactionId = tx.Id, returned = hold.Amount };
        }, ct);

    /// <summary>Creates coins into an account (a VerseCoin purchase, an administrative credit): from the issuance account, with the reason and who approved it.</summary>
    public Task<CoreAnswer> IssueAsync(string source, SupplyRequest r, string remote, CancellationToken ct) =>
        RunAsync(source, "issuance", r.IdempotencyKey, r, r.Amount, r.ActorUserId, remote, async now =>
        {
            Movable(r.Account); Positive(r.Amount); Text(r.Reason, 500, "invalid_reason");
            var issuance = new AccountRef(AccountTypes.Issuance, Guid.Empty); var accounts = await LockAsync([issuance, r.Account], now, ct);
            var tx = NewTransaction(source, r.IdempotencyKey, "issuance", r.Amount, r.ActorUserId, r.Reason, null, now);
            Post(tx, accounts[issuance], accounts[r.Account], r.Amount, now);
            db.Issuances.Add(new Issuance { Id = Guid.NewGuid(), TransactionId = tx.Id, AccountId = accounts[r.Account].Id, Amount = r.Amount, Reason = r.Reason, ActorUserId = r.ActorUserId, ApprovedByUserId = r.ApprovedByUserId, CreatedAt = now });
            return new { transactionId = tx.Id, balance = accounts[r.Account].Balance };
        }, ct);

    /// <summary>Destroys coins of an account (a refund, an administrative debit): to the burn account. A blocked wallet can still be debited this way.</summary>
    public Task<CoreAnswer> BurnAsync(string source, SupplyRequest r, string remote, CancellationToken ct) =>
        RunAsync(source, "burn", r.IdempotencyKey, r, r.Amount, r.ActorUserId, remote, async now =>
        {
            Movable(r.Account); Positive(r.Amount); Text(r.Reason, 500, "invalid_reason");
            var burn = new AccountRef(AccountTypes.Burn, Guid.Empty); var accounts = await LockAsync([r.Account, burn], now, ct);
            var tx = NewTransaction(source, r.IdempotencyKey, "burn", r.Amount, r.ActorUserId, r.Reason, null, now);
            Post(tx, accounts[r.Account], accounts[burn], r.Amount, now);
            db.Burns.Add(new Burn { Id = Guid.NewGuid(), TransactionId = tx.Id, AccountId = accounts[r.Account].Id, Amount = r.Amount, Reason = r.Reason, ActorUserId = r.ActorUserId, ApprovedByUserId = r.ApprovedByUserId, CreatedAt = now });
            return new { transactionId = tx.Id, balance = accounts[r.Account].Balance };
        }, ct);

    /// <summary>
    /// Writes a movement the API already made in its own ledger, as it is: same accounts, same debits and credits (phase 7a, the API still owns the money).
    /// The API's rules (balance, block, limits) were already applied there; here only what the books themselves need is checked: every line one-sided and positive,
    /// debits equal to credits, real accounts, and no account but issuance and opening going below zero. A copy that breaks one of them is refused and
    /// the API stops copying until it is understood, so a difference between the two books shows instead of being carried on.
    /// </summary>
    public Task<CoreAnswer> MirrorAsync(string source, MirrorRequest r, string remote, CancellationToken ct) =>
        RunAsync(source, "mirror", r.IdempotencyKey, r, r.Entries?.Sum(e => e.Debit) ?? 0, null, remote, async now =>
        {
            if (!options.AcceptMirror) throw new CoreRefusal(409, "mirror_closed");
            Kind(r.Kind); if (r.Entries is null || r.Entries.Count is < 2 or > 64) throw Bad("invalid_entries");
            foreach (var e in r.Entries)
            {
                Mirrored(e.Account);
                if (e.Debit < 0 || e.Credit < 0 || (e.Debit > 0) == (e.Credit > 0)) throw Bad("invalid_entries"); Positive(e.Debit + e.Credit);
            }
            var debits = Checked(r.Entries.Sum(e => e.Debit)); if (debits != r.Entries.Sum(e => e.Credit)) throw Bad("unbalanced");
            var accounts = await LockAsync(r.Entries.Select(e => e.Account), now, ct);
            var tx = NewTransaction(source, r.IdempotencyKey, r.Kind, debits, null, "mirror", JsonSerializer.Serialize(new { externalId = r.ExternalId, occurredAt = r.OccurredAt }), now);
            foreach (var (account, net) in r.Entries.GroupBy(e => e.Account).Select(g => (accounts[g.Key], g.Sum(e => e.Credit) - g.Sum(e => e.Debit))))
            {
                if (account.Balance + net < 0 && !AccountTypes.MayGoNegative(account.Type)) throw new CoreRefusal(409, "insufficient_funds");
                account.Balance = account.Balance + net; account.UpdatedAt = now;
            }
            foreach (var e in r.Entries)
                db.Entries.Add(new LedgerEntry { Id = Guid.NewGuid(), TransactionId = tx.Id, AccountId = accounts[e.Account].Id, Debit = e.Debit, Credit = e.Credit, CreatedAt = now });
            return new { transactionId = tx.Id, amount = debits };
        }, ct);

    /// <summary>Every account with its balance, in pages ordered by id (for the comparison with the API's books).</summary>
    public async Task<List<AccountBalance>> AccountsAsync(Guid? after, int take, CancellationToken ct) =>
        await db.Accounts.AsNoTracking().Where(a => after == null || a.Id.CompareTo(after.Value) > 0).OrderBy(a => a.Id).Take(Math.Clamp(take, 1, 1000))
            .Select(a => new AccountBalance(a.Id, a.Type, a.OwnerId, a.Balance)).ToListAsync(ct);

    /// <summary>Blocks or unblocks a wallet (a blocked wallet cannot send, hold or pay), with the reason kept in the history.</summary>
    public async Task<BalanceView> BlockAsync(string source, Guid user, BlockRequest r, string remote, CancellationToken ct)
    {
        Text(r.Reason, 500, "invalid_reason"); var now = clock.GetUtcNow();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var account = (await LockAsync([new AccountRef(AccountTypes.User, user)], now, ct)).Values.Single();
        account.Blocked = r.Blocked; account.BlockedReason = r.Blocked ? r.Reason : null; account.UpdatedAt = now;
        db.LimitChanges.Add(new LimitChange { Id = Guid.NewGuid(), AccountId = account.Id, Change = r.Blocked ? "block" : "unblock", Reason = r.Reason, ActorUserId = r.ActorUserId, Source = source, CreatedAt = now });
        db.AuditLogs.Add(Audit(source, r.Blocked ? "block" : "unblock", "", 0, r.ActorUserId, null, "ok", remote, now));
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return View(account);
    }

    /// <summary>Sets a wallet's own daily limit (null = back to the default), with the reason kept in the history.</summary>
    public async Task<BalanceView> LimitAsync(string source, Guid user, LimitRequest r, string remote, CancellationToken ct)
    {
        Text(r.Reason, 500, "invalid_reason"); if (r.DailyLimit is < 0 || r.DailyLimit > options.MaxAmount) throw Bad("invalid_limit"); var now = clock.GetUtcNow();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var account = (await LockAsync([new AccountRef(AccountTypes.User, user)], now, ct)).Values.Single();
        account.DailyTransferLimit = r.DailyLimit; account.UpdatedAt = now;
        db.LimitChanges.Add(new LimitChange { Id = Guid.NewGuid(), AccountId = account.Id, Change = "daily_limit", Value = r.DailyLimit, Reason = r.Reason, ActorUserId = r.ActorUserId, Source = source, CreatedAt = now });
        db.AuditLogs.Add(Audit(source, "limit", "", r.DailyLimit ?? 0, r.ActorUserId, null, "ok", remote, now));
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return View(account);
    }

    /// <summary>Releases the holds whose time ran out (the background worker calls this every minute). Each one in its own transaction.</summary>
    public async Task<int> ExpireHoldsAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow(); var released = 0;
        var due = await db.Holds.AsNoTracking().Where(h => h.Status == "active" && h.ExpiresAt <= now).OrderBy(h => h.ExpiresAt).Select(h => h.Id).Take(200).ToListAsync(ct);
        foreach (var id in due)
        {
            db.ChangeTracker.Clear();
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            var hold = await db.Holds.FromSqlInterpolated($"SELECT * FROM fin.holds WHERE id = {id} FOR UPDATE").SingleAsync(ct);
            if (hold.Status != "active") { await tx.RollbackAsync(ct); continue; }
            var t = await ReturnHoldAsync(hold, "core", "expire:" + id, "release", null, "expired", "expired", now, ct);
            db.AuditLogs.Add(Audit("core", "expire", "expire:" + id, hold.Amount, null, t.Id, "ok", "", now));
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); released++;
        }
        return released;
    }

    // ---- reading ---------------------------------------------------------------------------------------------------------------------

    public async Task<BalanceView> BalanceAsync(AccountRef account, CancellationToken ct)
    {
        var row = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(a => a.Type == account.Type && a.OwnerId == account.Owner, ct);
        return row is null ? new BalanceView(account.Type, account.Owner, 0, false, null) : View(row);
    }

    public async Task<List<TransactionView>> HistoryAsync(AccountRef account, int take, DateTimeOffset? before, CancellationToken ct)
    {
        var row = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(a => a.Type == account.Type && a.OwnerId == account.Owner, ct); if (row is null) return [];
        var ids = await db.Entries.AsNoTracking().Where(e => e.AccountId == row.Id && (before == null || e.CreatedAt < before)).OrderByDescending(e => e.CreatedAt).Select(e => e.TransactionId).Distinct().Take(Math.Clamp(take, 1, 200)).ToListAsync(ct);
        return await ViewsAsync(ids, ct);
    }

    public async Task<TransactionView?> TransactionAsync(Guid id, CancellationToken ct) => (await ViewsAsync([id], ct)).SingleOrDefault();

    public async Task<HoldView?> HoldViewAsync(Guid id, CancellationToken ct) =>
        await db.Holds.AsNoTracking().Where(h => h.Id == id).Select(h => new HoldView(h.Id, h.Status, h.Amount, h.Purpose, h.Reference, h.ExpiresAt, h.ReserveTransactionId, h.CloseTransactionId)).SingleOrDefaultAsync(ct);

    /// <summary>
    /// Every account whose balance is not the sum of its entries, every transaction whose entries do not balance, and the money in circulation
    /// (issued minus burned, which must equal what all user, group, treasury, escrow and hold accounts have).
    /// </summary>
    public async Task<object> ReconcileAsync(CancellationToken ct)
    {
        var sums = await db.Entries.AsNoTracking().GroupBy(e => e.AccountId).Select(g => new { g.Key, Net = g.Sum(e => e.Credit) - g.Sum(e => e.Debit) }).ToDictionaryAsync(g => g.Key, g => g.Net, ct);
        var accounts = await db.Accounts.AsNoTracking().ToListAsync(ct);
        var mismatched = accounts.Where(a => a.Balance != sums.GetValueOrDefault(a.Id)).Select(a => new { a.Type, owner = a.OwnerId, balance = a.Balance, entries = sums.GetValueOrDefault(a.Id) }).ToList();
        var unbalanced = await db.Entries.AsNoTracking().GroupBy(e => e.TransactionId).Where(g => g.Sum(e => e.Debit) != g.Sum(e => e.Credit)).Select(g => g.Key).Take(100).ToListAsync(ct);
        long Of(string type) => accounts.Where(a => a.Type == type).Sum(a => a.Balance);
        var issued = -Of(AccountTypes.Issuance); var burned = Of(AccountTypes.Burn); var opening = -Of(AccountTypes.Opening);
        var held = Of(AccountTypes.User) + Of(AccountTypes.Group) + Of(AccountTypes.Treasury) + Of(AccountTypes.Escrow) + Of(AccountTypes.Hold);
        return new { ok = mismatched.Count == 0 && unbalanced.Count == 0 && issued + opening - burned == held, accounts = accounts.Count, mismatched, unbalancedTransactions = unbalanced, issued, burned, opening, inCirculation = held };
    }

    // ---- the frame every operation runs in -----------------------------------------------------------------------------------------

    private async Task<CoreAnswer> RunAsync(string source, string operation, string key, object request, long amount, Guid? actor, string remote, Func<DateTimeOffset, Task<object>> work, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > 200) return Refused(400, "invalid_idempotency_key");
        var hash = Hash(operation, request); var now = clock.GetUtcNow();
        for (var attempt = 0; attempt < 3; attempt++)
        {
            db.ChangeTracker.Clear();
            if (await ReplayAsync(source, key, hash, ct) is { } replay) return replay;
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            try
            {
                var body = JsonSerializer.SerializeToElement(await work(now), Json);
                var transactionId = body.TryGetProperty("transactionId", out var t) && t.TryGetGuid(out var g) ? g : (Guid?)null;
                db.IdempotencyKeys.Add(new IdempotencyKey { Source = source, Key = key, Operation = operation, RequestHash = hash, Status = 200, ResponseJson = body.GetRawText(), CreatedAt = now });
                db.AuditLogs.Add(Audit(source, operation, key, amount, actor, transactionId, "ok", remote, now));
                await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
                return new CoreAnswer(200, body);
            }
            catch (CoreRefusal refusal)
            {
                await tx.RollbackAsync(CancellationToken.None); await AuditRefusalAsync(source, operation, key, amount, actor, refusal.Code, remote, now);
                return Refused(refusal.Status, refusal.Code);
            }
            catch (Exception exception) when (IsRace(exception))
            {
                await tx.RollbackAsync(CancellationToken.None); // another call with the same key, or a lost race on a row: look again (the key may now hold the answer)
            }
        }
        await AuditRefusalAsync(source, operation, key, amount, actor, "try_again", remote, now);
        return Refused(409, "try_again");
    }

    private async Task<CoreAnswer?> ReplayAsync(string source, string key, string hash, CancellationToken ct)
    {
        var done = await db.IdempotencyKeys.AsNoTracking().SingleOrDefaultAsync(k => k.Source == source && k.Key == key, ct);
        if (done is null) return null;
        if (done.RequestHash != hash) return Refused(409, "idempotency_conflict"); // the same key for another request: never a second movement, never the other answer
        using var doc = JsonDocument.Parse(done.ResponseJson); return new CoreAnswer(done.Status, doc.RootElement.Clone());
    }

    private async Task AuditRefusalAsync(string source, string operation, string key, long amount, Guid? actor, string code, string remote, DateTimeOffset now)
    {
        db.ChangeTracker.Clear(); db.AuditLogs.Add(Audit(source, operation, key, amount, actor, null, code, remote, now));
        try { await db.SaveChangesAsync(CancellationToken.None); } catch (DbUpdateException) { } // the refusal stands even if its audit line cannot be written
    }

    internal static bool IsRace(Exception exception)
    {
        for (var e = exception; e is not null; e = e.InnerException)
            if (e is DbUpdateConcurrencyException || e is Npgsql.PostgresException { SqlState: "23505" or "40001" or "40P01" }) return true;
        return false;
    }

    /// <summary>The fingerprint of a request: the operation and its JSON (the same request always gives the same hash).</summary>
    internal static string Hash(string operation, object request) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(operation + "\n" + JsonSerializer.Serialize(request, Json)))).ToLowerInvariant();

    private static CoreAnswer Refused(int status, string code) => new(status, JsonSerializer.SerializeToElement(new { error = code }, Json));

    // ---- the pieces --------------------------------------------------------------------------------------------------------------

    /// <summary>Creates the accounts that do not exist yet and locks all of them, in the order of their ids.</summary>
    private async Task<Dictionary<AccountRef, Account>> LockAsync(IEnumerable<AccountRef> refs, DateTimeOffset now, CancellationToken ct)
    {
        var wanted = refs.Distinct().ToList();
        foreach (var r in wanted)
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO fin.accounts (id, type, owner_id, balance, blocked, created_at, updated_at) VALUES ({Guid.NewGuid()}, {r.Type}, {r.Owner}, 0, false, {now}, {now}) ON CONFLICT (type, owner_id) DO NOTHING", ct);
        var types = wanted.Select(r => r.Type).Distinct().ToArray(); var owners = wanted.Select(r => r.Owner).Distinct().ToArray();
        var rows = await db.Accounts.FromSqlInterpolated($"SELECT * FROM fin.accounts WHERE type = ANY({types}) AND owner_id = ANY({owners}) ORDER BY id FOR UPDATE").ToListAsync(ct);
        return wanted.ToDictionary(r => r, r => rows.Single(a => a.Type == r.Type && a.OwnerId == r.Owner));
    }

    private async Task LimitsAsync(Account payer, string kind, long amount, DateTimeOffset now, CancellationToken ct)
    {
        if (amount > options.MaxTransfer) throw new CoreRefusal(409, "transfer_limit");
        var start = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero); var kinds = options.LimitedKinds;
        var sent = await (from e in db.Entries join t in db.Transactions on e.TransactionId equals t.Id where e.AccountId == payer.Id && e.Debit > 0 && kinds.Contains(t.Kind) && t.CreatedAt >= start select (long?)e.Debit).SumAsync(ct) ?? 0;
        if (sent + amount > (payer.DailyTransferLimit ?? options.DailyTransfer)) throw new CoreRefusal(409, "daily_limit");
    }

    private LedgerTransaction NewTransaction(string source, string key, string kind, long amount, Guid? actor, string? memo, string? metadata, DateTimeOffset now)
    {
        if (metadata is not null) { try { using var _ = JsonDocument.Parse(metadata); } catch (JsonException) { throw Bad("invalid_metadata"); } if (metadata.Length > 4000) throw Bad("invalid_metadata"); }
        var tx = new LedgerTransaction { Id = Guid.NewGuid(), Kind = kind, Amount = amount, Source = source, IdempotencyKey = key, ActorUserId = actor, Memo = (memo ?? "").Length > 500 ? memo![..500] : memo ?? "", MetadataJson = metadata ?? "{}", CreatedAt = now };
        db.Transactions.Add(tx); return tx;
    }

    /// <summary>One movement: a debit of <paramref name="from"/> and a credit of <paramref name="to"/>, and both balances moved. Nothing when the amount is 0.</summary>
    private void Post(LedgerTransaction tx, Account from, Account to, long amount, DateTimeOffset now)
    {
        if (amount == 0) return;
        if (from.Balance - amount < 0 && !AccountTypes.MayGoNegative(from.Type)) throw new CoreRefusal(409, "insufficient_funds");
        from.Balance -= amount; to.Balance = Checked(to.Balance + amount); from.UpdatedAt = now; to.UpdatedAt = now;
        db.Entries.Add(new LedgerEntry { Id = Guid.NewGuid(), TransactionId = tx.Id, AccountId = from.Id, Debit = amount, CreatedAt = now });
        db.Entries.Add(new LedgerEntry { Id = Guid.NewGuid(), TransactionId = tx.Id, AccountId = to.Id, Credit = amount, CreatedAt = now });
    }

    private async Task<Hold> ActiveHoldAsync(Guid id, DateTimeOffset now, CancellationToken ct)
    {
        var hold = await db.Holds.FromSqlInterpolated($"SELECT * FROM fin.holds WHERE id = {id} FOR UPDATE").SingleOrDefaultAsync(ct) ?? throw new CoreRefusal(404, "hold_not_found");
        if (hold.Status != "active") throw new CoreRefusal(409, "hold_" + hold.Status);
        if (hold.ExpiresAt <= now) throw new CoreRefusal(409, "hold_expired");
        return hold;
    }

    private async Task<LedgerTransaction> ReturnHoldAsync(Hold hold, string source, string key, string kind, Guid? actor, string? memo, string status, DateTimeOffset now, CancellationToken ct)
    {
        var owner = await db.Accounts.AsNoTracking().SingleAsync(a => a.Id == hold.AccountId, ct); var ownerRef = new AccountRef(owner.Type, owner.OwnerId); var holdAccount = new AccountRef(AccountTypes.Hold, Guid.Empty);
        var accounts = await LockAsync([holdAccount, ownerRef], now, ct);
        var tx = NewTransaction(source, key, kind, hold.Amount, actor, memo ?? hold.Purpose, JsonSerializer.Serialize(new { holdId = hold.Id }), now);
        Post(tx, accounts[holdAccount], accounts[ownerRef], hold.Amount, now); Close(hold, status, tx.Id, now);
        return tx;
    }

    private static void Close(Hold hold, string status, Guid transaction, DateTimeOffset now) { hold.Status = status; hold.CloseTransactionId = transaction; hold.ClosedAt = now; }

    private async Task<List<TransactionView>> ViewsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        var txs = await db.Transactions.AsNoTracking().Where(t => ids.Contains(t.Id)).ToListAsync(ct);
        var entries = await (from e in db.Entries.AsNoTracking() join a in db.Accounts.AsNoTracking() on e.AccountId equals a.Id where ids.Contains(e.TransactionId) select new { e.TransactionId, a.Type, a.OwnerId, e.Debit, e.Credit }).ToListAsync(ct);
        return [.. txs.OrderByDescending(t => t.CreatedAt).Select(t => new TransactionView(t.Id, t.Kind, t.Amount, t.Memo, t.ActorUserId, t.CreatedAt, [.. entries.Where(e => e.TransactionId == t.Id).Select(e => new EntryView(e.Type, e.OwnerId, e.Debit, e.Credit))]))];
    }

    private static BalanceView View(Account a) => new(a.Type, a.OwnerId, a.Balance, a.Blocked, a.DailyTransferLimit);
    private static AuditLog Audit(string source, string operation, string key, long amount, Guid? actor, Guid? transaction, string result, string remote, DateTimeOffset now) =>
        new() { Id = Guid.NewGuid(), Source = source, Operation = operation, IdempotencyKey = key.Length > 200 ? key[..200] : key, Amount = amount, ActorUserId = actor, TransactionId = transaction, Result = result, RemoteAddress = remote.Length > 64 ? remote[..64] : remote, CreatedAt = now };

    private static CoreRefusal Bad(string code) => new(400, code);
    private void Positive(long amount) { if (amount <= 0 || amount > options.MaxAmount) throw Bad("invalid_amount"); }
    private long Checked(long amount) => amount < 0 || amount > options.MaxAmount * 8 ? throw Bad("invalid_amount") : amount;
    private static void Kind(string kind) { if (string.IsNullOrWhiteSpace(kind) || kind.Length > 40 || !kind.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_')) throw Bad("invalid_kind"); }
    private static void Text(string? text, int max, string code) { if (string.IsNullOrWhiteSpace(text) || text.Length > max) throw Bad(code); }
    /// <summary>What a copied movement may touch: any account but the holds' (those move only by a hold, a capture or a release of the Core itself).</summary>
    private static void Mirrored(AccountRef account)
    {
        if (account is null || !AccountTypes.All.Contains(account.Type) || account.Type == AccountTypes.Hold) throw Bad("invalid_account");
        if (AccountTypes.IsPlatform(account.Type) != (account.Owner == Guid.Empty)) throw Bad("invalid_account");
    }

    private static void Movable(AccountRef account)
    {
        if (account is null || !AccountTypes.Movable.Contains(account.Type)) throw Bad("invalid_account");
        if (AccountTypes.IsPlatform(account.Type) != (account.Owner == Guid.Empty)) throw Bad("invalid_account"); // a person's or group's account has an owner, the platform's has none
    }
}
