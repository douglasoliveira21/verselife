using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LifeVerse.Api.Data;

namespace LifeVerse.Api.Modules.Economy;

/// <summary>The gateway did not answer, or answered with an error: nothing was charged or read, and the caller says so (502 for an order, 503 for a webhook, which Mercado Pago sends again).</summary>
public sealed class PaymentProviderException(string message) : Exception(message);

/// <summary>
/// Mercado Pago, with Checkout Pro through the Orders API (phase 8; the Preferences API is being retired). An order of coins becomes a Mercado Pago order
/// (<c>POST /v1/orders</c>, type online, processing_mode manual) whose page (<c>checkout_url</c>) the game opens in the browser: the person pays there, by Pix or card,
/// and no card or bank detail ever reaches LifeVerse. The order's id is the Mercado Pago order's <c>external_reference</c> and the order's reference here.
/// A webhook (topic order) only names a Mercado Pago order: its <c>x-signature</c> is checked with the application's secret (HMAC-SHA256 over
/// <c>id:{data.id};request-id:{x-request-id};ts:{ts};</c>, lowercase hex, as Mercado Pago's own .NET SDK does), then the order is asked of Mercado Pago
/// (<c>GET /v1/orders/{id}</c>) and only what Mercado Pago answers counts: processed is paid, refunded or charged_back is a refund, failed, canceled or expired is a
/// failure, anything else is waited for.
/// Settings (Economy:Payments:MercadoPago): AccessToken (the production one: the Orders API takes no test credentials; tests use test users),
/// WebhookSecret, AcceptTestPayments (an order Mercado Pago marks as a test one, live_mode false or an id starting with ORDTST, credits coins only when true),
/// ApiBase (https://api.mercadopago.com). The webhook URL is set in Mercado Pago's panel (Webhooks, event Order): /api/v1/economy/payment-webhooks/mercadopago.
/// </summary>
public sealed class MercadoPagoProvider(HttpMessageHandler? handler = null) : IPaymentProvider
{
    private readonly HttpClient _http = new(handler ?? new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) { Timeout = TimeSpan.FromSeconds(15) };
    private IConfiguration? _configuration;

    public string Name => "mercadopago";

    /// <summary>The settings this provider uses (given by the webhook and by the order endpoint; the static registry cannot take them in its constructor).</summary>
    public MercadoPagoProvider Use(IConfiguration configuration) { _configuration = configuration; return this; }

    private string Setting(string name) => _configuration?[$"Economy:Payments:MercadoPago:{name}"] ?? string.Empty;
    private Uri Api(string path) => new(new Uri((string.IsNullOrWhiteSpace(Setting("ApiBase")) ? "https://api.mercadopago.com" : Setting("ApiBase")).TrimEnd('/') + "/"), path);

    // ---- the order ------------------------------------------------------------------------------------------------------------------------------------

    public async Task<string> CreateChargeAsync(CoinOrder order, CancellationToken ct)
    {
        var token = Setting("AccessToken"); if (string.IsNullOrWhiteSpace(token)) throw new PaymentProviderException("mercadopago_not_configured");
        if (string.IsNullOrWhiteSpace(order.PayerEmail)) throw new PaymentProviderException("mercadopago_no_payer_email"); // Checkout Pro asks for the buyer's e-mail on every order
        var reference = order.Id.ToString("N");
        var amount = (order.PriceCents / 100m).ToString("0.00", CultureInfo.InvariantCulture);
        var minutes = Math.Max(30, (int)Math.Ceiling((order.ExpiresAt - order.CreatedAt).TotalMinutes));
        var body = new
        {
            type = "online",
            processing_mode = "manual",
            capture_mode = "automatic_async",
            external_reference = reference,
            total_amount = amount,
            description = $"{EconomyEndpoints.Coins(order.Coins)} (LifeVerse)",
            expiration_time = $"PT{minutes}M",
            payer = new { email = order.PayerEmail },
            items = new[] { new { title = $"{EconomyEndpoints.Coins(order.Coins)} (LifeVerse)", quantity = 1, unit_price = amount } },
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, Api("v1/orders")) { Content = JsonContent(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("X-Idempotency-Key", "lifeverse-order-" + reference); // the same order never makes two at Mercado Pago
        using var root = await SendAsync(request, ct);
        if (!root.RootElement.TryGetProperty("checkout_url", out var page) || page.ValueKind != JsonValueKind.String || page.GetString() is not { Length: > 0 } url || !url.StartsWith("https://", StringComparison.Ordinal))
            throw new PaymentProviderException("mercadopago_no_checkout");
        order.CheckoutUrl = url.Length > 512 ? throw new PaymentProviderException("mercadopago_checkout_too_long") : url;
        return reference;
    }

    // ---- the webhook ----------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Mercado Pago's webhook carries no amount or status to trust: those come from asking for the payment, never from the body.</summary>
    public bool Verify(string body, string? signature, IConfiguration configuration) => false;
    public WebhookEvent? Parse(string body) => null;

    public async Task<WebhookRead> ReadWebhookAsync(HttpRequest request, string body, IConfiguration configuration, CancellationToken ct)
    {
        Use(configuration);
        string? bodyId = null, type = null;
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body); var r = doc.RootElement;
            if (r.ValueKind == JsonValueKind.Object)
            {
                type = r.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
                if (r.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.Object && d.TryGetProperty("id", out var i)) bodyId = i.ValueKind == JsonValueKind.String ? i.GetString() : i.GetRawText();
            }
        }
        catch (JsonException) { }
        var queryId = request.Query["data.id"].FirstOrDefault();
        var dataId = queryId ?? bodyId;
        string signature = request.Headers["x-signature"].FirstOrDefault() ?? "", requestId = request.Headers["x-request-id"].FirstOrDefault() ?? "", secret = Setting("WebhookSecret");
        // Mercado Pago's SDKs sign the id as received; parts of its documentation ask for an alphanumeric id in lowercase, so both are tried.
        var match = SignatureOk(signature, requestId, dataId, secret) ? "exact"
            : dataId is not null && dataId != dataId.ToLowerInvariant() && SignatureOk(signature, requestId, dataId.ToLowerInvariant(), secret) ? "lowercase_id"
            : null;
        var shape = $"id_from={(queryId is not null ? "query" : bodyId is not null ? "body" : "none")} request_id={(requestId.Length > 0 ? "yes" : "no")} secret={(string.IsNullOrWhiteSpace(secret) ? "missing" : "set")}";
        if (match is null) return new WebhookRead(false, null, Note: "signature_mismatch " + shape);
        type ??= request.Query["type"].FirstOrDefault() ?? request.Query["topic"].FirstOrDefault();
        if (type is not ("order" or "orders") || string.IsNullOrWhiteSpace(dataId) || dataId.Length > 64 || !dataId.All(char.IsAsciiLetterOrDigit)) return new WebhookRead(true, null, Ignore: true, Note: "signature=" + match); // only orders are acted on
        var evt = await OrderAsync(dataId, ct);
        return new WebhookRead(true, evt, Ignore: evt is null, Note: "signature=" + match);
    }

    /// <summary>The Mercado Pago order as Mercado Pago tells it now, as an event for <see cref="CoinPurchases.ApplyAsync"/>; null when there is nothing to do yet (or nothing of ours).</summary>
    private async Task<WebhookEvent?> OrderAsync(string orderId, CancellationToken ct)
    {
        var token = Setting("AccessToken"); if (string.IsNullOrWhiteSpace(token)) throw new PaymentProviderException("mercadopago_not_configured");
        using var request = new HttpRequestMessage(HttpMethod.Get, Api("v1/orders/" + orderId)); request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var root = await SendAsync(request, ct, notFoundIsNull: true);
        if (root is null) return null;
        var o = root.RootElement;
        string? Text(string name) => o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        var reference = Text("external_reference");
        if (reference is null || reference.Length != 32 || !Guid.TryParseExact(reference, "N", out _)) return null; // not an order of LifeVerse
        var test = o.TryGetProperty("live_mode", out var l) && l.ValueKind == JsonValueKind.False || (Text("id") ?? orderId).StartsWith("ORDTST", StringComparison.Ordinal);
        if (test && !string.Equals(Setting("AcceptTestPayments"), "true", StringComparison.OrdinalIgnoreCase)) return null; // a test order: never coins, unless the owner allowed it for a test
        var mapped = Text("status") switch { "processed" => "paid", "refunded" or "charged_back" => "refunded", "failed" or "canceled" or "cancelled" or "expired" => "failed", _ => null };
        if (mapped is null) return null; // created, action_required, processing: wait for the next notification
        var currency = Text("currency");
        var paid = Text("total_paid_amount") ?? Text("total_amount");
        var cents = (currency is null or "BRL") && decimal.TryParse(paid, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) ? (long)Math.Round(amount * 100m, MidpointRounding.AwayFromZero) : -1; // another currency never matches an order
        return new WebhookEvent(reference, mapped, cents);
    }

    /// <summary>Mercado Pago's signature: <c>ts=…,v1=…</c>; v1 is HMAC-SHA256 (lowercase hex) of <c>id:{data.id};request-id:{x-request-id};ts:{ts};</c> with the webhook secret; a missing id or request id leaves its part out.</summary>
    public static bool SignatureOk(string? header, string? requestId, string? dataId, string secret)
    {
        if (string.IsNullOrWhiteSpace(secret) || string.IsNullOrWhiteSpace(header)) return false;
        string? ts = null, v1 = null;
        foreach (var part in header.Split(','))
        {
            var at = part.IndexOf('='); if (at <= 0) continue;
            var key = part[..at].Trim().ToLowerInvariant(); var value = part[(at + 1)..].Trim();
            if (key == "ts") ts = value; else if (key == "v1") v1 = value;
        }
        if (ts is null || v1 is null || !long.TryParse(ts, NumberStyles.None, CultureInfo.InvariantCulture, out _)) return false;
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(dataId)) parts.Add("id:" + dataId.Trim());
        if (!string.IsNullOrWhiteSpace(requestId)) parts.Add("request-id:" + requestId.Trim());
        parts.Add("ts:" + ts);
        var expected = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(string.Join(";", parts) + ";"))).ToLowerInvariant();
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(v1));
    }

    // ---- talking to Mercado Pago ----------------------------------------------------------------------------------------------------------------------

    /// <summary>What Mercado Pago said was wrong (its error codes and message), for the log: short, and only the fields that name the problem.</summary>
    public static string Reason(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body); var r = doc.RootElement; var parts = new List<string>();
            foreach (var name in new[] { "error", "code", "message" }) if (r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String) parts.Add($"{name}={v.GetString()}");
            if (r.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array)
                foreach (var e in errors.EnumerateArray().Take(3))
                {
                    if (e.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.String) parts.Add($"errors.code={c.GetString()}");
                    if (e.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String) parts.Add($"errors.message={m.GetString()}");
                    if (e.TryGetProperty("details", out var d) && d.ValueKind == JsonValueKind.Array) foreach (var x in d.EnumerateArray().Take(3)) if (x.ValueKind == JsonValueKind.String) parts.Add($"detail={x.GetString()}");
                }
            var text = string.Join(" ", parts).ReplaceLineEndings(" ");
            return text.Length > 400 ? text[..400] : text;
        }
        catch (JsonException) { return "unreadable_answer"; }
    }

    private static StringContent JsonContent(object value) => new(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json");

    private async Task<JsonDocument> SendAsync(HttpRequestMessage request, CancellationToken ct) => (await SendAsync(request, ct, notFoundIsNull: false))!;

    private async Task<JsonDocument?> SendAsync(HttpRequestMessage request, CancellationToken ct, bool notFoundIsNull)
    {
        HttpResponseMessage response;
        try { response = await _http.SendAsync(request, ct); }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested) { throw new PaymentProviderException("mercadopago_unreachable"); }
        using (response)
        {
            if (notFoundIsNull && response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
            if (!response.IsSuccessStatusCode) throw new PaymentProviderException($"mercadopago_status_{(int)response.StatusCode} {Reason(await response.Content.ReadAsStringAsync(ct))}".TrimEnd());
            try { return JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct)); }
            catch (JsonException) { throw new PaymentProviderException("mercadopago_bad_answer"); }
        }
    }
}
