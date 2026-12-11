using System.Net.Http.Json;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using LifeVerse.Api.Modules.Platform;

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
        handler.SslOptions.RemoteCertificateValidationCallback = (_, server, _, errors) => server is X509Certificate2 s && ServerIsOurs(s, authority, errors);
        _http = new HttpClient(handler) { BaseAddress = new Uri(url.TrimEnd('/') + "/"), Timeout = TimeSpan.FromSeconds(10) };
    }

    /// <summary>A certificate from a file path (<c>{key}</c>) or from the file in base 64 (<c>{key}Base64</c>, for an environment variable).</summary>
    private static X509Certificate2? Load(IConfiguration section, string key, string? password, bool withKey)
    {
        byte[]? bytes = section[key] is { Length: > 0 } path ? File.ReadAllBytes(path) : section[key + "Base64"] is { Length: > 0 } text ? Convert.FromBase64String(text.Trim()) : null;
        return bytes is null ? null : withKey ? X509CertificateLoader.LoadPkcs12(bytes, password) : X509CertificateLoader.LoadCertificate(bytes);
    }

    /// <summary>The Core's certificate must be issued by our own authority (the public CAs of the machine are not trusted for this); the host name must match it.</summary>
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
            return new CoreResult(503, JsonSerializer.SerializeToElement(new { error = "unreachable" }));
        }
    }

    /// <summary>GET /api/v1/admin/economy/core: whether the Core is configured, answers with our certificate, and its books close.</summary>
    internal static async Task<IResult> StatusAsync(HttpContext c, FinancialCoreClient core, CancellationToken ct)
    {
        if (!AdminEndpoints.Admin(c, out _, AdminRoles.EconomyReaders)) return Results.Forbid();
        if (!core.Configured) return Results.Ok(new { configured = false });
        var who = await core.WhoAmIAsync(ct); if (!who.Ok) return Results.Ok(new { configured = true, reachable = false, error = who.Error });
        var books = await core.ReconcileAsync(ct);
        return Results.Ok(new { configured = true, reachable = true, caller = who.Body.GetProperty("caller").GetString(), reconciliation = books.Body });
    }
}

/// <summary>When the gateway is configured, checks once after the API starts that the Core answers with our certificate and that its books close, and says so in the log (event=financial_core_ok / financial_core_unreachable / financial_core_unbalanced).</summary>
public sealed class FinancialCoreProbe(FinancialCoreClient core, ILogger<FinancialCoreProbe> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!core.Configured) return;
        try { await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); } catch (OperationCanceledException) { return; }
        var who = await core.WhoAmIAsync(stoppingToken);
        if (!who.Ok) { logger.LogWarning("event=financial_core_unreachable status={Status} error={Error}", who.Status, who.Error); return; }
        var books = await core.ReconcileAsync(stoppingToken);
        var ok = books.Ok && books.Body.TryGetProperty("ok", out var balanced) && balanced.GetBoolean();
        if (ok) logger.LogInformation("event=financial_core_ok caller={Caller}", who.Body.GetProperty("caller").GetString());
        else logger.LogWarning("event=financial_core_unbalanced status={Status}", books.Status);
    }
}
