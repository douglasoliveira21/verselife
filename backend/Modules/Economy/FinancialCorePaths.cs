using LifeVerse.Api.Data;

namespace LifeVerse.Api.Modules.Economy;

/// <summary>
/// Phase 7b: which money paths the Financial Core owns. Each path is moved on its own, with FinancialCore:Paths:{Path} = core; every other value
/// (or none) keeps the API's own ledger as before. A path moves to the Core only while the copy of phase 7a runs (FinancialCore:Mirror:Enabled),
/// because the balances the Core decides with are the API's balances copied there: without the copy, money that came in by another path would be missing.
/// </summary>
public static class FinancialCorePaths
{
    public const string Transfer = "Transfer", Adjust = "Adjust";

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
        FinancialCoreClient.Account payer = new("user", from); FinancialCoreClient.Leg[] legs = [new(new("user", to), amount)];
        var answer = await CallAsync(services, core, clock, () => core.TransferAsync(key, payer, legs, kind, from, memo, ct), ct);
        Log(services, Transfer, kind, amount, answer);
        if (answer.Ok) return new(TransactionOf(answer), null);
        return new(null, answer.Error switch
        {
            "insufficient_funds" or "wallet_blocked" => Results.Conflict(new { error = "transfer_rejected" }),
            "transfer_limit" or "daily_limit" => Results.Conflict(new { error = "limit_exceeded" }),
            "try_again" => Results.Conflict(new { error = EconomyConcurrency.TryAgain }),
            "unreachable" or "not_configured" => Results.Json(new { error = "core_unavailable" }, statusCode: StatusCodes.Status503ServiceUnavailable),
            _ => Results.Conflict(new { error = "core_refused", code = answer.Error }),
        });
    }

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
