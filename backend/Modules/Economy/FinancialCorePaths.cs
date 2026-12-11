using LifeVerse.Api.Data;

namespace LifeVerse.Api.Modules.Economy;

/// <summary>
/// Phase 7b: which money paths the Financial Core owns. Each path is moved on its own, with FinancialCore:Paths:{Path} = core; every other value
/// (or none) keeps the API's own ledger as before. A path moves to the Core only while the copy of phase 7a runs (FinancialCore:Mirror:Enabled),
/// because the balances the Core decides with are the API's balances copied there: without the copy, money that came in by another path would be missing.
/// </summary>
public static class FinancialCorePaths
{
    public const string Transfer = "Transfer", Adjust = "Adjust", Scripts = "Scripts";

    public static bool UsesCore(IConfiguration configuration, FinancialCoreClient? core, string path) =>
        core is { Configured: true } && configuration.GetValue("FinancialCore:Mirror:Enabled", false)
        && string.Equals(configuration[$"FinancialCore:Paths:{path}"], "core", StringComparison.OrdinalIgnoreCase);

    public sealed record Moved(Guid? Transaction, IResult? Refusal);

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
