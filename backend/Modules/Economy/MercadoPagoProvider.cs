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
/// Mercado Pago, with Checkout Pro (phase 8). An order becomes a payment preference whose page (<c>init_point</c>) the game opens in the browser: the person pays there,
/// by Pix or card, and no card or bank detail ever reaches LifeVerse. The order's id is the preference's <c>external_reference</c> and the order's reference here.
/// A webhook only names a payment: its <c>x-signature</c> is checked with the application's secret (HMAC-SHA256 over <c>id:{data.id};request-id:{x-request-id};ts:{ts};</c>,
/// lowercase hex, as Mercado Pago's own .NET SDK does), then the payment is asked of Mercado Pago with the access token, and only what Mercado Pago answers counts:
/// approved is paid, refunded or charged_back is a refund, rejected or cancelled is a failure, anything else is waited for.
/// Settings (Economy:Payments:MercadoPago): AccessToken, WebhookSecret, AcceptTestPayments (a payment made with test credentials, live_mode false, credits coins only when true),
/// ApiBase (https://api.mercadopago.com). The webhook URL is set in Mercado Pago's panel (Suas integrações, Webhooks, event Pagamentos): /api/v1/economy/payment-webhooks/mercadopago.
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
        var reference = order.Id.ToString("N");
        var preference = new
        {
            items = new[] { new { id = order.PackageId, title = $"{EconomyEndpoints.Coins(order.Coins)} (LifeVerse)", quantity = 1, currency_id = "BRL", unit_price = order.PriceCents / 100m } },
            external_reference = reference,
            statement_descriptor = "LIFEVERSE",
            expires = true,
            expiration_date_to = order.ExpiresAt.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz", CultureInfo.InvariantCulture),
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, Api("checkout/preferences")) { Content = JsonContent(preference) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("X-Idempotency-Key", "lifeverse-order-" + reference); // the same order never makes two preferences
        using var root = await SendAsync(request, ct);
        if (!root.RootElement.TryGetProperty("init_point", out var page) || page.GetString() is not { Length: > 0 } url || !url.StartsWith("https://", StringComparison.Ordinal))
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
        var dataId = request.Query["data.id"].FirstOrDefault() ?? bodyId;
        if (!SignatureOk(request.Headers["x-signature"].FirstOrDefault(), request.Headers["x-request-id"].FirstOrDefault(), dataId, Setting("WebhookSecret"))) return new WebhookRead(false, null);
        type ??= request.Query["type"].FirstOrDefault() ?? request.Query["topic"].FirstOrDefault();
        if (type != "payment" || string.IsNullOrWhiteSpace(dataId) || !dataId.All(char.IsAsciiLetterOrDigit)) return new WebhookRead(true, null, Ignore: true); // only payments are acted on
        var evt = await PaymentAsync(dataId, ct);
        return new WebhookRead(true, evt, Ignore: evt is null);
    }

    /// <summary>The payment as Mercado Pago tells it now, as an event for <see cref="CoinPurchases.ApplyAsync"/>; null when there is nothing to do yet (or nothing of ours).</summary>
    private async Task<WebhookEvent?> PaymentAsync(string paymentId, CancellationToken ct)
    {
        var token = Setting("AccessToken"); if (string.IsNullOrWhiteSpace(token)) throw new PaymentProviderException("mercadopago_not_configured");
        using var request = new HttpRequestMessage(HttpMethod.Get, Api("v1/payments/" + paymentId)); request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var root = await SendAsync(request, ct, notFoundIsNull: true);
        if (root is null) return null;
        var p = root.RootElement;
        var reference = p.TryGetProperty("external_reference", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
        if (reference is null || reference.Length != 32 || !Guid.TryParseExact(reference, "N", out _)) return null; // not a payment of a LifeVerse order
        var live = !p.TryGetProperty("live_mode", out var l) || l.ValueKind != JsonValueKind.False;
        if (!live && !string.Equals(Setting("AcceptTestPayments"), "true", StringComparison.OrdinalIgnoreCase)) return null; // made with test credentials: never coins, unless the owner allowed it for a test
        var status = p.TryGetProperty("status", out var s) ? s.GetString() : null;
        var mapped = status switch { "approved" => "paid", "refunded" or "charged_back" => "refunded", "rejected" or "cancelled" => "failed", _ => null };
        if (mapped is null) return null; // pending, in_process, authorized, in_mediation: wait for the next notification
        var currency = p.TryGetProperty("currency_id", out var c) ? c.GetString() : null;
        var cents = p.TryGetProperty("transaction_amount", out var a) && a.TryGetDecimal(out var amount) && currency == "BRL" ? (long)Math.Round(amount * 100m, MidpointRounding.AwayFromZero) : -1; // another currency never matches an order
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
            if (!response.IsSuccessStatusCode) throw new PaymentProviderException($"mercadopago_status_{(int)response.StatusCode}");
            try { return JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct)); }
            catch (JsonException) { throw new PaymentProviderException("mercadopago_bad_answer"); }
        }
    }
}
