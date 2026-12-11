using LifeVerse.FinancialCore.Ledger;

namespace LifeVerse.FinancialCore;

/// <summary>
/// The routes of the Core (all under /v1, all behind mutual TLS). They are internal: only the API calls them, never the game or the panel.
/// Every route that moves money takes an idempotency key; the answer carries the transaction id the API keeps next to what it sold.
/// </summary>
public static class Endpoints
{
    public static void Map(WebApplication app)
    {
        var v1 = app.MapGroup("/v1");
        static string Caller(HttpContext c) => (string)c.Items[CoreHost.CallerKey]!;
        static string Remote(HttpContext c) => c.Connection.RemoteIpAddress?.ToString() ?? "";
        static IResult Answer(CoreAnswer a) => Results.Json(a.Body, statusCode: a.Status);
        static IResult Refused(CoreRefusal r) => Results.Json(new { error = r.Code }, statusCode: r.Status);

        v1.MapPost("/transfers", async (TransferRequest r, HttpContext c, LedgerService l, CancellationToken ct) => Answer(await l.TransferAsync(Caller(c), r, Remote(c), ct)));
        v1.MapPost("/holds", async (HoldRequest r, HttpContext c, LedgerService l, CancellationToken ct) => Answer(await l.HoldAsync(Caller(c), r, Remote(c), ct)));
        v1.MapGet("/holds/{id:guid}", async (Guid id, LedgerService l, CancellationToken ct) => await l.HoldViewAsync(id, ct) is { } h ? Results.Ok(h) : Results.NotFound(new { error = "hold_not_found" }));
        v1.MapPost("/holds/{id:guid}/capture", async (Guid id, CaptureRequest r, HttpContext c, LedgerService l, CancellationToken ct) => Answer(await l.CaptureAsync(Caller(c), id, r, Remote(c), ct)));
        v1.MapPost("/holds/{id:guid}/release", async (Guid id, ReleaseRequest r, HttpContext c, LedgerService l, CancellationToken ct) => Answer(await l.ReleaseAsync(Caller(c), id, r, Remote(c), ct)));
        v1.MapPost("/issuances", async (SupplyRequest r, HttpContext c, LedgerService l, CancellationToken ct) => Answer(await l.IssueAsync(Caller(c), r, Remote(c), ct)));
        v1.MapPost("/burns", async (SupplyRequest r, HttpContext c, LedgerService l, CancellationToken ct) => Answer(await l.BurnAsync(Caller(c), r, Remote(c), ct)));

        v1.MapGet("/accounts/{type}/{owner:guid}", async (string type, Guid owner, LedgerService l, CancellationToken ct) =>
            AccountTypes.All.Contains(type) ? Results.Ok(await l.BalanceAsync(new AccountRef(type, owner), ct)) : Results.BadRequest(new { error = "invalid_account" }));
        v1.MapGet("/accounts/{type}/{owner:guid}/transactions", async (string type, Guid owner, int? take, DateTimeOffset? before, LedgerService l, CancellationToken ct) =>
            AccountTypes.All.Contains(type) ? Results.Ok(await l.HistoryAsync(new AccountRef(type, owner), take ?? 50, before, ct)) : Results.BadRequest(new { error = "invalid_account" }));
        v1.MapGet("/transactions/{id:guid}", async (Guid id, LedgerService l, CancellationToken ct) => await l.TransactionAsync(id, ct) is { } t ? Results.Ok(t) : Results.NotFound(new { error = "not_found" }));

        v1.MapPost("/wallets/{user:guid}/block", async (Guid user, BlockRequest r, HttpContext c, LedgerService l, CancellationToken ct) =>
        { try { return Results.Ok(await l.BlockAsync(Caller(c), user, r, Remote(c), ct)); } catch (CoreRefusal e) { return Refused(e); } });
        v1.MapPost("/wallets/{user:guid}/limit", async (Guid user, LimitRequest r, HttpContext c, LedgerService l, CancellationToken ct) =>
        { try { return Results.Ok(await l.LimitAsync(Caller(c), user, r, Remote(c), ct)); } catch (CoreRefusal e) { return Refused(e); } });

        v1.MapPost("/mirror", async (MirrorRequest r, HttpContext c, LedgerService l, CancellationToken ct) => Answer(await l.MirrorAsync(Caller(c), r, Remote(c), ct)));
        v1.MapGet("/accounts", async (Guid? after, int? take, LedgerService l, CancellationToken ct) => Results.Ok(await l.AccountsAsync(after, take ?? 500, ct)));
        v1.MapGet("/reconciliation", async (LedgerService l, CancellationToken ct) => Results.Ok(await l.ReconcileAsync(ct)));
        v1.MapGet("/whoami", (HttpContext c) => Results.Ok(new { caller = Caller(c) }));
    }
}
