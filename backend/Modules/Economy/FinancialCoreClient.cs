using System.Net.Http.Json;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Platform;
using Microsoft.EntityFrameworkCore;

namespace LifeVerse.Api.Modules.Economy;

/// <summary>
/// The gateway of the API to the LifeVerse Financial Core (docs/financeiro/FASE-5.md): every call goes over mutual TLS, with the API's own client
/// certificate (its name, "lifeverse-api", is who the Core writes in its ledger and audit), and the Core's certificate must come from the same authority.
/// <para>
/// Off unless FinancialCore:Url is set. In phase 5 the API only checks that the Core answers and that its books close
/// (<c>GET /api/v1/admin/economy/core</c>); the money paths keep using the API's own database until the cut-over of phase 7, when they call these methods.
/// </para>
/// </summary>
public sealed class FinancialCoreClient
{
    private readonly HttpClient? _http;
    public bool Configured => _http is not null;

    /// <summary>A refusal or failure of the Core: the HTTP status and its error code (insufficient_funds, wallet_blocked, try_again, unreachable…).</summary>
    public sealed record CoreResult(int Status, JsonElement Body)
    {
        public bool Ok => Status == 200;
        public string? Detail => Body.ValueKind == JsonValueKind.Object && Body.TryGetProperty("detail", out var d) ? d.GetString() : null;
        public string? Error => Body.ValueKind == JsonValueKind.Object && Body.TryGetProperty("error", out var e) ? e.GetString() : null;
    }

    public FinancialCoreClient(IConfiguration configuration)
    {
        var url = configuration["FinancialCore:Url"]; if (string.IsNullOrWhiteSpace(url)) return;
        var section = configuration.GetSection("FinancialCore");
        var authority = Load(section, "Authority", null, false) ?? throw new InvalidOperationException("FinancialCore:Authority (ca.crt) or AuthorityBase64 is required with FinancialCore:Url.");
        var certificate = Load(section, "ClientCertificate", section["ClientCertificatePassword"], true) ?? throw new InvalidOperationException("FinancialCore:ClientCertificate (lifeverse-api.pfx) or ClientCertificateBase64 is required with FinancialCore:Url.");
        var handler = new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) };
        handler.SslOptions.ClientCertificates = [certificate];
        handler.SslOptions.RemoteCertificateValidationCallback = (_, server, _, errors) =>
        {
            var ours = server is X509Certificate2 s && ServerIsOurs(s, authority, errors);
            // why a refused Core certificate was refused, for the log (the certificate's names, never a secret)
            _tlsProblem = ours ? null : server is not X509Certificate2 seen ? "no_server_certificate"
                : (errors & System.Net.Security.SslPolicyErrors.RemoteCertificateNameMismatch) != 0 ? $"name_mismatch: the Core's certificate is for '{NamesOf(seen)}', the address is '{new Uri(url).Host}'"
                : "not_our_authority: the Core's certificate was not issued by FinancialCore:Authority";
            return ours;
        };
        _http = new HttpClient(handler) { BaseAddress = new Uri(url.TrimEnd('/') + "/"), Timeout = TimeSpan.FromSeconds(10) };
    }

    /// <summary>A certificate from a file path (<c>{key}</c>) or from the file in base 64 (<c>{key}Base64</c>, for an environment variable).</summary>
    private static X509Certificate2? Load(IConfiguration section, string key, string? password, bool withKey)
    {
        byte[]? bytes = section[key] is { Length: > 0 } path ? File.ReadAllBytes(path) : section[key + "Base64"] is { Length: > 0 } text ? Convert.FromBase64String(text.Trim()) : null;
        return bytes is null ? null : withKey ? X509CertificateLoader.LoadPkcs12(bytes, password) : X509CertificateLoader.LoadCertificate(bytes);
    }

    /// <summary>The Core's certificate must be issued by our own authority (the public CAs of the machine are not trusted for this); the host name must match it.</summary>
    private volatile string? _tlsProblem;

    private static string NamesOf(X509Certificate2 certificate) =>
        certificate.Extensions.FirstOrDefault(e => e.Oid?.Value == "2.5.29.17")?.Format(false) ?? certificate.GetNameInfo(X509NameType.SimpleName, false);

    internal static bool ServerIsOurs(X509Certificate2 server, X509Certificate2 authority, System.Net.Security.SslPolicyErrors errors)
    {
        if ((errors & System.Net.Security.SslPolicyErrors.RemoteCertificateNameMismatch) != 0) return false;
        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust; chain.ChainPolicy.CustomTrustStore.Add(authority); chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        return chain.Build(server) && chain.ChainElements[^1].Certificate.Thumbprint == authority.Thumbprint;
    }

    public sealed record Account(string Type, Guid Owner);
    public sealed record Leg(Account To, long Amount);

    public Task<CoreResult> TransferAsync(string key, Account from, IReadOnlyList<Leg> to, string kind, Guid? actor, string? memo, CancellationToken ct) => PostAsync("v1/transfers", new { idempotencyKey = key, from, to, kind, actorUserId = actor, memo }, ct);
    public Task<CoreResult> HoldAsync(string key, Account from, long amount, string purpose, string? reference, int? minutes, Guid? actor, CancellationToken ct) => PostAsync("v1/holds", new { idempotencyKey = key, from, amount, purpose, reference, minutes, actorUserId = actor }, ct);
    public Task<CoreResult> CaptureAsync(Guid hold, string key, IReadOnlyList<Leg> to, Guid? actor, CancellationToken ct) => PostAsync($"v1/holds/{hold}/capture", new { idempotencyKey = key, to, actorUserId = actor }, ct);
    public Task<CoreResult> ReleaseAsync(Guid hold, string key, Guid? actor, string? reason, CancellationToken ct) => PostAsync($"v1/holds/{hold}/release", new { idempotencyKey = key, actorUserId = actor, reason }, ct);
    public Task<CoreResult> IssueAsync(string key, Account to, long amount, string reason, Guid? actor, Guid? approvedBy, CancellationToken ct) => PostAsync("v1/issuances", new { idempotencyKey = key, account = to, amount, reason, actorUserId = actor, approvedByUserId = approvedBy }, ct);
    public Task<CoreResult> BurnAsync(string key, Account from, long amount, string reason, Guid? actor, Guid? approvedBy, CancellationToken ct) => PostAsync("v1/burns", new { idempotencyKey = key, account = from, amount, reason, actorUserId = actor, approvedByUserId = approvedBy }, ct);
    public Task<CoreResult> BlockAsync(Guid user, bool blocked, string reason, Guid? actor, CancellationToken ct) => PostAsync($"v1/wallets/{user}/block", new { blocked, reason, actorUserId = actor }, ct);
    public Task<CoreResult> LimitAsync(Guid user, long? dailyLimit, string reason, Guid? actor, CancellationToken ct) => PostAsync($"v1/wallets/{user}/limit", new { dailyLimit, reason, actorUserId = actor }, ct);
    public Task<CoreResult> BalanceAsync(Account account, CancellationToken ct) => GetAsync($"v1/accounts/{account.Type}/{account.Owner}", ct);
    public Task<CoreResult> WhoAmIAsync(CancellationToken ct) => GetAsync("v1/whoami", ct);
    public Task<CoreResult> ReconcileAsync(CancellationToken ct) => GetAsync("v1/reconciliation", ct);
    public sealed record MirrorEntry(Account Account, long Debit, long Credit);
    /// <summary>A movement the API already made, copied as it is (phase 7a). The key names it for good ("api:" + the transaction id): a copy sent again is written once.</summary>
    public Task<CoreResult> MirrorAsync(string key, string kind, Guid externalId, DateTimeOffset occurredAt, IReadOnlyList<MirrorEntry> entries, CancellationToken ct) =>
        PostAsync("v1/mirror", new { idempotencyKey = key, kind, externalId, occurredAt, entries }, ct);
    /// <summary>A page of the Core's accounts with their balances, ordered by the Core's ids.</summary>
    public Task<CoreResult> AccountsAsync(Guid? after, int take, CancellationToken ct) => GetAsync($"v1/accounts?take={take}" + (after is { } a ? $"&after={a}" : ""), ct);

    private async Task<CoreResult> PostAsync(string path, object body, CancellationToken ct) => await SendAsync(() => _http!.PostAsJsonAsync(path, body, ct), ct);
    private async Task<CoreResult> GetAsync(string path, CancellationToken ct) => await SendAsync(() => _http!.GetAsync(path, ct), ct);

    /// <summary>The Core's answer, or 503 "unreachable" when it cannot be reached (a movement whose answer was lost is sent again with the same key: the Core answers what it did).</summary>
    private async Task<CoreResult> SendAsync(Func<Task<HttpResponseMessage>> send, CancellationToken ct)
    {
        if (_http is null) return new CoreResult(503, JsonSerializer.SerializeToElement(new { error = "not_configured" }));
        try
        {
            using var response = await send(); var text = await response.Content.ReadAsStringAsync(ct);
            JsonElement body; try { using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text); body = doc.RootElement.Clone(); } catch (JsonException) { body = JsonSerializer.SerializeToElement(new { error = "invalid_answer" }); }
            return new CoreResult((int)response.StatusCode, body);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            var detail = _tlsProblem ?? (exception is TaskCanceledException ? "timeout" : Innermost(exception));
            return new CoreResult(503, JsonSerializer.SerializeToElement(new { error = "unreachable", detail }));
        }
    }

    private static string Innermost(Exception exception) { var e = exception; while (e.InnerException is not null) e = e.InnerException; return $"{e.GetType().Name}: {e.Message}"; }

    /// <summary>GET /api/v1/admin/economy/core: whether the Core is configured, answers with our certificate, and its books close.</summary>
    internal static async Task<IResult> StatusAsync(HttpContext c, FinancialCoreClient core, FinancialCoreMirrorStatus mirror, LifeVerseDbContext db, CancellationToken ct)
    {
        if (!AdminEndpoints.Admin(c, out _, AdminRoles.EconomyReaders)) return Results.Forbid();
        if (!core.Configured) return Results.Ok(new { configured = false });
        var who = await core.WhoAmIAsync(ct); if (!who.Ok) return Results.Ok(new { configured = true, reachable = false, error = who.Error, detail = who.Detail });
        var books = await core.ReconcileAsync(ct);
        var copied = await db.CoreMirror.CountAsync(m => m.Status == FinancialCoreMirror.Mirrored || m.Status == FinancialCoreMirror.Snapshot, ct);
        var inPicture = await db.CoreMirror.CountAsync(m => m.Status == FinancialCoreMirror.Snapshot, ct);
        var failed = await db.CoreMirror.AsNoTracking().Where(m => m.Status == FinancialCoreMirror.Failed).OrderBy(m => m.UpdatedAt).Take(10).Select(m => new { m.TransactionId, m.Error, m.Attempts, m.UpdatedAt }).ToListAsync(ct);
        var total = await db.LedgerTransactions.CountAsync(ct);
        return Results.Ok(new
        {
            configured = true, reachable = true, caller = who.Body.GetProperty("caller").GetString(), reconciliation = books.Body,
            mirror = new { enabled = mirror.Enabled, transactions = total, copied, inPicture, failed, lastPassAt = mirror.LastPassAt, lastPass = mirror.LastPass, comparedAt = mirror.ComparedAt, comparison = mirror.LastComparison },
        });
    }
}

/// <summary>When the gateway is configured, checks after the API starts, and then every 5 minutes, that the Core answers with our certificate and that its books close; it writes to the log the first result and every change (event=financial_core_ok / financial_core_unreachable with the reason / financial_core_unbalanced).</summary>
public sealed class FinancialCoreProbe(FinancialCoreClient core, ILogger<FinancialCoreProbe> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!core.Configured) return;
        string? last = null;
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                var now = await CheckAsync(stoppingToken);
                if (now.Event != last) { if (now.Event == "financial_core_ok") logger.LogInformation("event={Event} {Detail}", now.Event, now.Detail); else logger.LogWarning("event={Event} {Detail}", now.Event, now.Detail); last = now.Event; }
                await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    private async Task<(string Event, string Detail)> CheckAsync(CancellationToken ct)
    {
        var who = await core.WhoAmIAsync(ct);
        if (!who.Ok) return ("financial_core_unreachable", $"status={who.Status} error={who.Error} detail={who.Detail}");
        var caller = who.Body.TryGetProperty("caller", out var c) ? c.GetString() : null;
        var books = await core.ReconcileAsync(ct);
        var ok = books.Ok && books.Body.TryGetProperty("ok", out var balanced) && balanced.GetBoolean();
        return ok ? ("financial_core_ok", $"caller={caller}") : ("financial_core_unbalanced", $"status={books.Status}");
    }
}
