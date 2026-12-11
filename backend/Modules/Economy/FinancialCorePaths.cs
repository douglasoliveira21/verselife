using LifeVerse.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace LifeVerse.Api.Modules.Economy;

/// <summary>
/// Phase 7b: which money paths the Financial Core owns. Each path is moved on its own, with FinancialCore:Paths:{Path} = core; every other value
/// (or none) keeps the API's own ledger as before. A path moves to the Core only while the copy of phase 7a runs (FinancialCore:Mirror:Enabled),
/// because the balances the Core decides with are the API's balances copied there: without the copy, money that came in by another path would be missing.
/// </summary>
public static class FinancialCorePaths
{
    public const string Transfer = "Transfer", Adjust = "Adjust", Scripts = "Scripts", Market = "Market", Land = "Land", Groups = "Groups", Coins = "Coins";

    /// <summary>The platform's fee account of the API (treasury) as the Core knows it: the escrow account named after it, the same one the copy of phase 7a uses.</summary>
    public static FinancialCoreClient.Account Fees => new("escrow", FinancialCoreMirror.NameGuid("api:treasury"));

    public static bool UsesCore(IConfiguration configuration, FinancialCoreClient? core, string path) =>
        core is { Configured: true } && configuration.GetValue("FinancialCore:Mirror:Enabled", false)
        && string.Equals(configuration[$"FinancialCore:Paths:{path}"], "core", StringComparison.OrdinalIgnoreCase);

    public sealed record Moved(Guid? Transaction, IResult? Refusal);

    /// <summary>Whether balances are read from the Core (phase 7b, the reads): FinancialCore:Reads:Balance = core, only while the copy is on.</summary>
    public static bool ReadsFromCore(IConfiguration configuration, FinancialCoreClient? core) =>
        core is { Configured: true } && configuration.GetValue("FinancialCore:Mirror:Enabled", false)
        && string.Equals(configuration["FinancialCore:Reads:Balance"], "core", StringComparison.OrdinalIgnoreCase);

    /// <summary>A balance as shown: the coins and where they were read ("core"; "api" with the reads off; "api_fallback" when the Core could not be reached).</summary>
    public sealed record BalanceRead(long Coins, string Source);

    /// <summary>
    /// A person's balance, from the Core when the reads are on. When the Core and the API's wallet differ, what the API wrote and the copy has not taken yet
    /// (a purchase of coins a moment ago) is copied at once and the Core is read again; a difference that stays is written to the log as a warning, without the person,
    /// and the Core's number is shown (it is the authority). When the Core cannot be reached the API's number is shown, marked as such.
    /// </summary>
    public static async Task<BalanceRead> BalanceAsync(IServiceProvider? services, Guid user, long apiCoins, CancellationToken ct)
    {
        var core = services?.GetService<FinancialCoreClient>(); var configuration = services?.GetService<IConfiguration>();
        if (services is null || configuration is null || !ReadsFromCore(configuration, core)) return new(apiCoins, "api");
        var logger = services.GetService<ILoggerFactory>()?.CreateLogger(typeof(FinancialCorePaths).FullName!);
        async Task<long?> ReadAsync() { var answer = await core!.BalanceAsync(new("user", user), ct); return answer.Ok && answer.Body.TryGetProperty("balance", out var b) && b.TryGetInt64(out var v) ? v : null; }
        var coins = await ReadAsync();
        if (coins is null) { logger?.LogWarning("event=financial_core_read_unavailable"); return new(apiCoins, "api_fallback"); }
        if (coins != apiCoins)
        {
            await CatchUpAsync(services, core!, services.GetService<TimeProvider>() ?? TimeProvider.System, ct);
            coins = await ReadAsync() ?? coins;
            if (coins != apiCoins) logger?.LogWarning("event=financial_core_read_differs difference={Difference}", coins - apiCoins);
        }
        return new(coins.Value, "core");
    }

    /// <summary>
    /// Moves the money in the Core. When the Core says there is not enough although the API's wallet has it, the Core is behind (money that came in
    /// by a path the Core does not own yet is copied a few seconds later): the copy is brought up to date at once and the Core is asked again, with the same key.
    /// A refusal is turned into the answer the game already knows for this path.
    /// </summary>
    public static async Task<Moved> TransferAsync(IServiceProvider services, FinancialCoreClient core, TimeProvider clock, string key, Guid from, Guid to, long amount, string kind, string? memo, CancellationToken ct)
    {
        var moved = await MoveAsync(services, core, clock, Transfer, key, from, to, amount, kind, from, memo, ct);
        if (moved.Error is null) return new(moved.Transaction, null);
        return new(null, moved.Error switch
        {
            "insufficient_funds" or "wallet_blocked" => Results.Conflict(new { error = "transfer_rejected" }),
            "transfer_limit" or "daily_limit" => Results.Conflict(new { error = "limit_exceeded" }),
            "try_again" => Results.Conflict(new { error = EconomyConcurrency.TryAgain }),
            "unreachable" or "not_configured" => Results.Json(new { error = "core_unavailable" }, statusCode: StatusCodes.Status503ServiceUnavailable),
            _ => Results.Conflict(new { error = "core_refused", code = moved.Error }),
        });
    }

    public sealed record CoreMove(Guid? Transaction, string? Error);

    /// <summary>
    /// Coins from one person to another in the Core, for any path that moves money between two wallets (a transfer, a script's payment or payout).
    /// Gives the Core's transaction, or the Core's reason for saying no ("unreachable" when it cannot be reached); each caller words the refusal its own way.
    /// </summary>
    public static async Task<CoreMove> MoveAsync(IServiceProvider services, FinancialCoreClient core, TimeProvider clock, string path, string key, Guid from, Guid to, long amount, string kind, Guid? actor, string? memo, CancellationToken ct)
    {
        FinancialCoreClient.Account payer = new("user", from); FinancialCoreClient.Leg[] legs = [new(new("user", to), amount)];
        var answer = await CallAsync(services, core, clock, () => core.TransferAsync(key, payer, legs, kind, actor, memo, ct), ct);
        Log(services, path, kind, amount, answer);
        return answer.Ok ? new(TransactionOf(answer), null) : new(null, answer.Error ?? $"status_{answer.Status}");
    }

    /// <summary>
    /// A purchase in the Core (phase 7b, paths 2 and 3): from the buyer to the seller (a person, or a group's chest) and the platform's fee, in one movement.
    /// Legs of zero are left out; nothing at all to move (a free product) is not sent.
    /// The memo carries the id of this attempt's API transaction: the Core answers the same key with the same movement only for the same attempt, so a purchase
    /// whose coins were given back (undone) can never be "replayed" into a free item, and one whose answer was lost is refused (idempotency_conflict) instead of charged twice.
    /// </summary>
    public static async Task<CoreMove> PurchaseAsync(IServiceProvider services, FinancialCoreClient core, TimeProvider clock, string key, Guid apiTransaction, Guid buyer, FinancialCoreClient.Account seller, long net, long fee, string kind, CancellationToken ct)
    {
        var legs = new List<FinancialCoreClient.Leg>(); if (net > 0) legs.Add(new(seller, net)); if (fee > 0) legs.Add(new(Fees, fee));
        if (legs.Count == 0) return new(null, null);
        FinancialCoreClient.Account payer = new("user", buyer);
        var answer = await CallAsync(services, core, clock, () => core.TransferAsync(key, payer, legs, kind, buyer, "api:" + apiTransaction.ToString("N"), ct), ct);
        Log(services, Market, kind, net + fee, answer);
        return answer.Ok ? new(TransactionOf(answer), null) : new(null, answer.Error ?? $"status_{answer.Status}");
    }

    /// <summary>
    /// The API could not write a purchase the Core had already made (somebody else bought the last unit a moment before, the database said no): each leg goes back
    /// to the buyer in the Core, with keys of its own, so the books stay equal. A failure here is written as an error: the two books differ until someone looks.
    /// </summary>
    public static async Task UndoPurchaseAsync(IServiceProvider services, FinancialCoreClient core, string key, Guid buyer, FinancialCoreClient.Account seller, long net, long fee, string kind)
    {
        var logger = services.GetService<ILoggerFactory>()?.CreateLogger(typeof(FinancialCorePaths).FullName!);
        foreach (var (from, amount, leg) in new[] { (seller, net, "seller"), (Fees, fee, "fee") })
        {
            if (amount <= 0) continue;
            var answer = await core.TransferAsync($"undo:{key}:{leg}", from, [new(new("user", buyer), amount)], kind + "_undo", buyer, "undo", CancellationToken.None);
            if (answer.Ok) logger?.LogWarning("event=financial_core_undone path={Path} kind={Kind} leg={Leg} amount={Amount} core_transaction={CoreTransaction}", Market, kind, leg, amount, TransactionOf(answer));
            else logger?.LogError("event=financial_core_undo_failed path={Path} kind={Kind} leg={Leg} amount={Amount} error={Error}", Market, kind, leg, amount, answer.Error ?? $"status_{answer.Status}");
        }
    }

    /// <summary>The application's services behind a database context made by dependency injection (null for one made by hand).</summary>
    public static IServiceProvider? ServicesOf(LifeVerseDbContext db)
    {
        try { return db.GetService<IDbContextOptions>().FindExtension<Microsoft.EntityFrameworkCore.Infrastructure.CoreOptionsExtension>()?.ApplicationServiceProvider; }
        catch (InvalidOperationException) { return null; }
    }

    private sealed record Done(string Key, FinancialCoreClient.Account From, List<(FinancialCoreClient.Account To, long Amount)> Legs, string Kind, Guid? Actor);

    /// <summary>
    /// Saves the context, with the Core first when <paramref name="path"/> is on (phase 7b): every ledger transaction about to be written moves the same money in the Core
    /// (from its one debited account to its credited ones, with the platform's accounts as the copy of 7a names them), is marked native, and only then is the API's save made.
    /// When the Core says no, nothing is saved and its error is returned (the caller answers it). When the save fails after the Core moved, every movement is given back in
    /// the Core and the save's exception goes on to the caller as before. Each movement carries the id of its API transaction, so the same key can only ever repeat the same
    /// attempt. With the path off it is a plain save.
    /// With <paramref name="repeatable"/> (the purchase of coins, whose gateway sends the same webhook until it is answered) nothing is given back and the movement does
    /// not carry the attempt: the next delivery asks the Core for exactly the same movement, gets the one already made, and the API writes it then.
    /// </summary>
    public static async Task<string?> SaveWithCoreAsync(LifeVerseDbContext db, string path, CancellationToken ct, bool repeatable = false)
    {
        var services = ServicesOf(db); var core = services?.GetService<FinancialCoreClient>(); var configuration = services?.GetService<IConfiguration>();
        if (services is null || configuration is null || !UsesCore(configuration, core, path)) { await db.SaveChangesAsync(ct); return null; }
        var clock = services.GetService<TimeProvider>() ?? TimeProvider.System;
        var added = db.ChangeTracker.Entries<LedgerTransaction>().Where(e => e.State == EntityState.Added).Select(e => e.Entity).ToList();
        var done = new List<Done>();
        foreach (var transaction in added)
        {
            var entries = db.ChangeTracker.Entries<LedgerEntry>().Where(e => e.State == EntityState.Added && e.Entity.TransactionId == transaction.Id).Select(e => e.Entity).ToList();
            var debits = entries.Where(e => e.Debit > 0).ToList(); var credits = entries.Where(e => e.Credit > 0).ToList();
            if (debits.Count == 0 && credits.Count == 0) continue; // nothing moves
            FinancialCoreClient.Account? from = debits.Count == 1 && debits[0].Credit == 0 ? await CoreAccountAsync(db, debits[0].AccountId, ct) : null;
            var legs = new List<(FinancialCoreClient.Account To, long Amount)>();
            foreach (var credit in credits) { if (await CoreAccountAsync(db, credit.AccountId, ct) is { } to) legs.Add((to, credit.Credit)); else { legs.Clear(); break; } }
            if (from is null || legs.Count == 0 || legs.Count > 8 || legs.Count != credits.Count) { if (!repeatable) await UndoAllAsync(services, core!, path, done); return "core_refused"; } // a shape the Core does not move: nothing is written
            var key = "api:" + transaction.IdempotencyKey; if (key.Length > 200) key = "api:" + FinancialCoreMirror.NameGuid(transaction.IdempotencyKey).ToString("N");
            var kind = FinancialCoreMirror.KindOf(transaction.Type); var sent = legs.Select(l => new FinancialCoreClient.Leg(l.To, l.Amount)).ToList();
            var memo = repeatable ? "api" : "api:" + transaction.Id.ToString("N");
            // coins created (a purchase of VerseCoin: from the issuance account) or destroyed (a refund: to the burn account) are an issuance or a burn in the Core, never a transfer
            Func<Task<FinancialCoreClient.CoreResult>> call =
                from.Type == Ledger.Issuance && legs.Count == 1 ? () => core!.IssueAsync(key, legs[0].To, legs[0].Amount, kind + " " + memo, transaction.InitiatorUserId, null, ct)
                : legs.Count == 1 && legs[0].To.Type == Ledger.Burn ? () => core!.BurnAsync(key, from, legs[0].Amount, kind + " " + memo, transaction.InitiatorUserId, null, ct)
                : () => core!.TransferAsync(key, from, sent, kind, transaction.InitiatorUserId, memo, ct);
            var answer = await CallAsync(services, core!, clock, call, ct);
            Log(services, path, kind, legs.Sum(l => l.Amount), answer);
            if (!answer.Ok) { if (!repeatable) await UndoAllAsync(services, core!, path, done); return answer.Error ?? $"status_{answer.Status}"; }
            done.Add(new(key, from, legs, kind, transaction.InitiatorUserId));
            db.CoreMirror.Add(new CoreMirrorRecord { TransactionId = transaction.Id, Status = FinancialCoreMirror.Native, CoreTransactionId = TransactionOf(answer), Attempts = 1, UpdatedAt = clock.GetUtcNow() });
        }
        try { await db.SaveChangesAsync(ct); return null; }
        catch { if (!repeatable) await UndoAllAsync(services, core!, path, done); throw; }
    }

    private static async Task<FinancialCoreClient.Account?> CoreAccountAsync(LifeVerseDbContext db, Guid id, CancellationToken ct)
    {
        var account = db.LedgerAccounts.Local.FirstOrDefault(a => a.Id == id) ?? await db.LedgerAccounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id, ct);
        return account is null ? null : FinancialCoreMirror.CoreAccountOf(account);
    }

    /// <summary>Gives back, newest first, what the Core moved for a save that did not happen. A failure is written as an error: the books differ until someone looks.</summary>
    private static async Task UndoAllAsync(IServiceProvider services, FinancialCoreClient core, string path, List<Done> done)
    {
        var logger = services.GetService<ILoggerFactory>()?.CreateLogger(typeof(FinancialCorePaths).FullName!);
        foreach (var move in Enumerable.Reverse(done))
            for (var i = 0; i < move.Legs.Count; i++)
            {
                var (to, amount) = move.Legs[i];
                var undoKey = $"undo:{move.Key}:{i}";
                var answer = move.From.Type == Ledger.Issuance ? await core.BurnAsync(undoKey, to, amount, move.Kind + " undo", move.Actor, null, CancellationToken.None) // coins created for nothing are destroyed again
                    : to.Type == Ledger.Burn ? await core.IssueAsync(undoKey, move.From, amount, move.Kind + " undo", move.Actor, null, CancellationToken.None) // coins destroyed for nothing come back
                    : await core.TransferAsync(undoKey, to, [new(move.From, amount)], move.Kind + "_undo", move.Actor, "undo", CancellationToken.None);
                if (answer.Ok) logger?.LogWarning("event=financial_core_undone path={Path} kind={Kind} leg={Leg} amount={Amount} core_transaction={CoreTransaction}", path, move.Kind, i, amount, TransactionOf(answer));
                else logger?.LogError("event=financial_core_undo_failed path={Path} kind={Kind} leg={Leg} amount={Amount} error={Error}", path, move.Kind, i, amount, answer.Error ?? $"status_{answer.Status}");
            }
    }

    /// <summary>A movement of land, islands or hosting the Core turned down, as the shop's own codes.</summary>
    public static string LandRefusal(string error) => error switch
    {
        "insufficient_funds" => "insufficient_balance",
        "wallet_blocked" => "wallet_blocked",
        "unreachable" or "not_configured" => "core_unavailable",
        "try_again" or "idempotency_conflict" => "conflict",
        _ => "core_refused",
    };

    /// <summary>A movement of a group's chest the Core turned down, as the groups' own codes (a chest short of coins keeps its old code).</summary>
    public static string GroupRefusal(string error) => error switch
    {
        "insufficient_funds" => "insufficient_funds",
        "wallet_blocked" => "wallet_blocked",
        "unreachable" or "not_configured" => "core_unavailable",
        "try_again" or "idempotency_conflict" => "conflict",
        _ => "core_refused",
    };

    /// <summary>A script's payment or payout the Core turned down, as the island already understands it (the script hears only "rejected" and the reason).</summary>
    public static (int Status, string Error) ScriptRefusal(string error) => error switch
    {
        "insufficient_funds" => (StatusCodes.Status409Conflict, "insufficient_balance"),
        "wallet_blocked" => (StatusCodes.Status409Conflict, "wallet_blocked"),
        "transfer_limit" or "daily_limit" => (StatusCodes.Status409Conflict, "over_core_limit"),
        "try_again" => (StatusCodes.Status409Conflict, EconomyConcurrency.TryAgain),
        "unreachable" or "not_configured" => (StatusCodes.Status503ServiceUnavailable, "core_unavailable"),
        _ => (StatusCodes.Status409Conflict, "core_refused"),
    };

    /// <summary>
    /// An administrative credit or debit (phase 7b, path 6): a credit is issued in the Core (new coins, to the person), a debit is burned (from the person).
    /// Who asked and who approved go with it, so the Core's own record of issuance and burn names them. Refusals turn into the answers the panel knows.
    /// </summary>
    public static async Task<Moved> AdjustAsync(IServiceProvider services, FinancialCoreClient core, TimeProvider clock, string key, Guid user, long amount, string reason, Guid admin, Guid? approver, CancellationToken ct)
    {
        FinancialCoreClient.Account account = new("user", user); var text = reason.Trim();
        var answer = await CallAsync(services, core, clock, () => amount > 0
            ? core.IssueAsync(key, account, amount, text, admin, approver, ct)
            : core.BurnAsync(key, account, -amount, text, admin, approver, ct), ct);
        Log(services, Adjust, amount > 0 ? "issuance" : "burn", amount, answer);
        if (answer.Ok) return new(TransactionOf(answer), null);
        return new(null, answer.Error switch
        {
            "insufficient_funds" => Results.Conflict(new { error = "would_be_negative" }),
            "try_again" => Results.Conflict(new { error = EconomyConcurrency.TryAgain }),
            "unreachable" or "not_configured" => Results.Json(new { error = "core_unavailable" }, statusCode: StatusCodes.Status503ServiceUnavailable),
            _ => Results.Conflict(new { error = "core_refused", code = answer.Error }),
        });
    }

    /// <summary>Asks the Core; when it says there is not enough although the API's wallet has it, the Core is behind: the copy is brought up to date at once and the Core is asked again, with the same key.</summary>
    private static async Task<FinancialCoreClient.CoreResult> CallAsync(IServiceProvider services, FinancialCoreClient core, TimeProvider clock, Func<Task<FinancialCoreClient.CoreResult>> call, CancellationToken ct)
    {
        var answer = await call();
        if (answer.Error == "insufficient_funds" && await CatchUpAsync(services, core, clock, ct)) answer = await call();
        return answer;
    }

    /// <summary>
    /// One line per movement the Core made or turned down, so a live test can be confirmed from the log alone:
    /// event=financial_core_moved path=Transfer kind=user_transfer amount=10 core_transaction=…, or event=financial_core_refused … error=insufficient_funds.
    /// No names and no person ids: the Core's transaction id leads to everything else for whoever may look.
    /// </summary>
    private static void Log(IServiceProvider services, string path, string kind, long amount, FinancialCoreClient.CoreResult answer)
    {
        var logger = services.GetService<ILoggerFactory>()?.CreateLogger(typeof(FinancialCorePaths).FullName!); if (logger is null) return;
        if (answer.Ok) logger.LogInformation("event=financial_core_moved path={Path} kind={Kind} amount={Amount} core_transaction={CoreTransaction}", path, kind, amount, TransactionOf(answer));
        else logger.LogWarning("event=financial_core_refused path={Path} kind={Kind} amount={Amount} error={Error}", path, kind, amount, answer.Error ?? $"status_{answer.Status}");
    }

    private static Guid? TransactionOf(FinancialCoreClient.CoreResult answer) => answer.Body.TryGetProperty("transactionId", out var t) && t.TryGetGuid(out var id) ? id : null;

    /// <summary>Copies to the Core, now, everything the API wrote that is not there yet (no waiting time). True when it got to the end.</summary>
    internal static async Task<bool> CatchUpAsync(IServiceProvider services, FinancialCoreClient core, TimeProvider clock, CancellationToken ct)
    {
        using var scope = services.GetRequiredService<IServiceScopeFactory>().CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LifeVerseDbContext>();
        for (var round = 0; round < 20; round++)
        {
            var pass = await FinancialCoreMirror.PassAsync(db, core, clock.GetUtcNow(), TimeSpan.Zero, 500, ct);
            if (pass.Unreachable) return false;
            if (pass.Snapshot == 0 && pass.Copied + pass.Empty < 500) return true;
        }
        return false;
    }
}
