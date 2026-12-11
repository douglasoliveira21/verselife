using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Economy;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>
/// Mercado Pago (phase 8), against a stand-in for Mercado Pago's API (no network): the order becomes a Checkout Pro preference whose page the game opens, a webhook counts only
/// when its x-signature is right, and the payment's status and amount come from asking Mercado Pago, never from the webhook's body.
/// </summary>
public sealed class MercadoPagoProviderTests : IDisposable
{
    private const string Secret = "segredo-de-teste-do-webhook";
    private readonly LifeVerseDbContext _db = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options);
    private readonly FakeMercadoPago _api = new();
    private readonly DateTimeOffset _now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid _user = Guid.NewGuid();
    private static readonly CoinPackage Pack = CoinPackages.Defaults.Single(p => p.Id == "intermediario");

    public void Dispose() => _db.Dispose();

    private static IConfiguration Settings(bool acceptTest = false) => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["Economy:Payments:Provider"] = "mercadopago",
        ["Economy:Payments:MercadoPago:AccessToken"] = "APP_USR-token-de-teste",
        ["Economy:Payments:MercadoPago:WebhookSecret"] = Secret,
        ["Economy:Payments:MercadoPago:AcceptTestPayments"] = acceptTest ? "true" : "false",
        ["Economy:Payments:MercadoPago:ApiBase"] = "https://mp.example.test",
    }).Build();

    private MercadoPagoProvider Provider(bool acceptTest = false) => new MercadoPagoProvider(_api).Use(Settings(acceptTest));

    private static string Sign(string? dataId, string? requestId, string ts, string secret = Secret)
    {
        var manifest = (dataId is null ? "" : $"id:{dataId};") + (requestId is null ? "" : $"request-id:{requestId};") + $"ts:{ts};";
        return $"ts={ts},v1={Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(manifest))).ToLowerInvariant()}";
    }

    /// <summary>A webhook delivery as Mercado Pago sends it: the payment's id in the query and in the body, signed (or not).</summary>
    private static (HttpRequest Request, string Body) Delivery(string paymentId, string? signature, string type = "payment")
    {
        var context = new DefaultHttpContext();
        context.Request.QueryString = new QueryString($"?data.id={paymentId}&type={type}");
        context.Request.Headers["x-request-id"] = "req-0001";
        if (signature is not null) context.Request.Headers["x-signature"] = signature;
        return (context.Request, JsonSerializer.Serialize(new { action = "payment.updated", type, data = new { id = paymentId } }));
    }

    private async Task<CoinOrder> Order(MercadoPagoProvider provider, string key = "order-key-0001") => (await CoinPurchases.CreateAsync(_db, provider, _user, Pack, "pix", key, _now, default)).Order;

    private async Task<PaymentOutcome> Notify(MercadoPagoProvider provider, string paymentId, IConfiguration settings)
    {
        var (request, body) = Delivery(paymentId, Sign(paymentId, "req-0001", "1765454400"));
        var read = await provider.ReadWebhookAsync(request, body, settings, default);
        Assert.True(read.Signed);
        return read.Event is { } evt ? await CoinPurchases.ApplyAsync(_db, provider, evt, _now.AddMinutes(2), default) : PaymentOutcome.Ignored;
    }

    private async Task<long> Balance() => (await EconomyEndpoints.EnsureWallet(_db, _user, default)).AvailableCoins;

    [Fact]
    public void TheSignatureIsMercadoPagosHmacOverIdRequestAndTime()
    {
        Assert.True(MercadoPagoProvider.SignatureOk(Sign("123456", "req-1", "1700000000"), "req-1", "123456", Secret));
        Assert.True(MercadoPagoProvider.SignatureOk(" ts=1700000000 , v1=" + Sign("123456", null, "1700000000").Split("v1=")[1], null, "123456", Secret)); // no request id: its part is left out
        Assert.False(MercadoPagoProvider.SignatureOk(Sign("123456", "req-1", "1700000000"), "req-1", "654321", Secret)); // another payment
        Assert.False(MercadoPagoProvider.SignatureOk(Sign("123456", "req-1", "1700000000"), "req-2", "123456", Secret)); // another delivery
        Assert.False(MercadoPagoProvider.SignatureOk(Sign("123456", "req-1", "1700000000", "outro-segredo"), "req-1", "123456", Secret));
        Assert.False(MercadoPagoProvider.SignatureOk("ts=1700000000", "req-1", "123456", Secret));
        Assert.False(MercadoPagoProvider.SignatureOk(Sign("123456", "req-1", "1700000000"), "req-1", "123456", ""));  // no secret configured: nothing is accepted
        Assert.False(MercadoPagoProvider.SignatureOk(null, "req-1", "123456", Secret));
    }

    [Fact]
    public async Task AnOrderBecomesAPreferenceWhosePageTheGameOpens()
    {
        var order = await Order(Provider());
        Assert.Equal(order.Id.ToString("N"), order.ProviderRef);
        Assert.Equal("https://www.mercadopago.com.br/checkout/v1/redirect?pref_id=pref-1", order.CheckoutUrl);
        var sent = Assert.Single(_api.Requests, r => r.Path == "/checkout/preferences");
        Assert.Equal("Bearer APP_USR-token-de-teste", sent.Authorization);
        Assert.Equal("lifeverse-order-" + order.Id.ToString("N"), sent.IdempotencyKey);
        using var body = JsonDocument.Parse(sent.Body!); var item = body.RootElement.GetProperty("items")[0];
        Assert.Equal((25.00m, "BRL", 1), (item.GetProperty("unit_price").GetDecimal(), item.GetProperty("currency_id").GetString(), item.GetProperty("quantity").GetInt32()));
        Assert.Equal(order.Id.ToString("N"), body.RootElement.GetProperty("external_reference").GetString());
        Assert.True(body.RootElement.GetProperty("expires").GetBoolean());
    }

    [Fact]
    public async Task WhenMercadoPagoIsDownNoOrderIsKept()
    {
        _api.Down = true;
        await Assert.ThrowsAsync<PaymentProviderException>(() => Order(Provider()));
        Assert.Equal(0, await _db.CoinOrders.CountAsync());
    }

    [Fact]
    public async Task AnApprovedPaymentCreditsOnceAndARefundTakesTheCoinsBack()
    {
        var settings = Settings(); var provider = Provider(); var order = await Order(provider);
        _api.Payments["111"] = new(order.Id.ToString("N"), "pending", 25.00m, Live: true);
        Assert.Equal(PaymentOutcome.Ignored, await Notify(provider, "111", settings)); // still pending: nothing yet
        _api.Payments["111"] = _api.Payments["111"] with { Status = "approved" };
        Assert.Equal(PaymentOutcome.Credited, await Notify(provider, "111", settings));
        Assert.Equal(Pack.TotalCoins, await Balance());
        Assert.Equal(PaymentOutcome.AlreadyApplied, await Notify(provider, "111", settings)); // Mercado Pago sends again: once
        Assert.Equal(Pack.TotalCoins, await Balance());
        _api.Payments["111"] = _api.Payments["111"] with { Status = "refunded" };
        Assert.Equal(PaymentOutcome.Refunded, await Notify(provider, "111", settings));
        Assert.Equal(0, await Balance());
    }

    [Fact]
    public async Task AChargebackTakesTheCoinsBackToo()
    {
        var settings = Settings(); var provider = Provider(); var order = await Order(provider);
        _api.Payments["222"] = new(order.Id.ToString("N"), "approved", 25.00m, Live: true);
        Assert.Equal(PaymentOutcome.Credited, await Notify(provider, "222", settings));
        _api.Payments["222"] = _api.Payments["222"] with { Status = "charged_back" };
        Assert.Equal(PaymentOutcome.Refunded, await Notify(provider, "222", settings));
        Assert.Equal(0, await Balance());
    }

    [Fact]
    public async Task OnlyWhatMercadoPagoSaysCountsNotTheWebhookBody()
    {
        var settings = Settings(); var provider = Provider(); var order = await Order(provider);
        _api.Payments["333"] = new(order.Id.ToString("N"), "approved", 1.00m, Live: true); // paid less than the package costs
        Assert.Equal(PaymentOutcome.AmountMismatch, await Notify(provider, "333", settings));
        Assert.Equal(0, await Balance());

        var other = await Order(provider, "order-key-0002");
        _api.Payments["444"] = new(other.Id.ToString("N"), "approved", 25.00m, Live: true, Currency: "USD"); // another currency never matches
        Assert.Equal(PaymentOutcome.AmountMismatch, await Notify(provider, "444", settings));

        _api.Payments["555"] = new("not-ours", "approved", 25.00m, Live: true); // a payment that is not a LifeVerse order
        Assert.Equal(PaymentOutcome.Ignored, await Notify(provider, "555", settings));
        Assert.Equal(PaymentOutcome.Ignored, await Notify(provider, "999", settings)); // Mercado Pago does not know it
        Assert.Equal(0, await Balance());
    }

    [Fact]
    public async Task AnUnsignedOrBadlySignedWebhookIsRefusedBeforeMercadoPagoIsAsked()
    {
        var settings = Settings(); var provider = Provider(); var order = await Order(provider);
        _api.Payments["666"] = new(order.Id.ToString("N"), "approved", 25.00m, Live: true);
        var before = _api.Requests.Count;
        foreach (var signature in new[] { null, Sign("666", "req-0001", "1765454400", "segredo-errado"), Sign("777", "req-0001", "1765454400") })
        {
            var (request, body) = Delivery("666", signature);
            Assert.False((await provider.ReadWebhookAsync(request, body, settings, default)).Signed);
        }
        Assert.Equal(before, _api.Requests.Count);
        Assert.Equal(0, await Balance());
    }

    [Fact]
    public async Task OtherTopicsAreAnsweredAndLeftAlone()
    {
        var (request, body) = Delivery("888", Sign("888", "req-0001", "1765454400"), type: "merchant_order");
        var read = await Provider().ReadWebhookAsync(request, body, Settings(), default);
        Assert.True(read.Signed); Assert.True(read.Ignore); Assert.Null(read.Event);
    }

    [Fact]
    public async Task ATestPaymentNeverGivesCoinsUnlessTheOwnerAllowedIt()
    {
        var provider = Provider(); var order = await Order(provider);
        _api.Payments["121"] = new(order.Id.ToString("N"), "approved", 25.00m, Live: false);
        Assert.Equal(PaymentOutcome.Ignored, await Notify(provider, "121", Settings()));
        Assert.Equal(0, await Balance());
        var allowing = Provider(acceptTest: true);
        Assert.Equal(PaymentOutcome.Credited, await Notify(allowing, "121", Settings(acceptTest: true)));
        Assert.Equal(Pack.TotalCoins, await Balance());
    }

    [Fact]
    public async Task WhenMercadoPagoCannotBeAskedTheWebhookIsSentAgainLater()
    {
        var settings = Settings(); var provider = Provider(); var order = await Order(provider);
        _api.Payments["131"] = new(order.Id.ToString("N"), "approved", 25.00m, Live: true);
        _api.Down = true;
        var (request, body) = Delivery("131", Sign("131", "req-0001", "1765454400"));
        await Assert.ThrowsAsync<PaymentProviderException>(() => provider.ReadWebhookAsync(request, body, settings, default)); // the endpoint answers 503
        Assert.Equal("pending", (await _db.CoinOrders.SingleAsync()).Status);
    }

    private sealed record Payment(string Reference, string Status, decimal Amount, bool Live, string Currency = "BRL");
    private sealed record Seen(string Path, string? Authorization, string? IdempotencyKey, string? Body);

    /// <summary>Answers like Mercado Pago's API: preferences are made, payments are read.</summary>
    private sealed class FakeMercadoPago : HttpMessageHandler
    {
        public readonly Dictionary<string, Payment> Payments = [];
        public readonly List<Seen> Requests = [];
        public bool Down;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (Down) throw new HttpRequestException("down");
            var path = request.RequestUri!.AbsolutePath;
            Requests.Add(new(path, request.Headers.Authorization?.ToString(), request.Headers.TryGetValues("X-Idempotency-Key", out var k) ? k.Single() : null, request.Content is null ? null : await request.Content.ReadAsStringAsync(ct)));
            if (request.Method == HttpMethod.Post && path == "/checkout/preferences")
                return Json(new { id = "pref-1", init_point = "https://www.mercadopago.com.br/checkout/v1/redirect?pref_id=pref-1", sandbox_init_point = "https://sandbox.mercadopago.com.br/checkout/v1/redirect?pref_id=pref-1" });
            if (request.Method == HttpMethod.Get && path.StartsWith("/v1/payments/", StringComparison.Ordinal) && Payments.TryGetValue(path["/v1/payments/".Length..], out var p))
                return Json(new { id = long.Parse(path["/v1/payments/".Length..]), status = p.Status, status_detail = "accredited", transaction_amount = p.Amount, currency_id = p.Currency, external_reference = p.Reference, live_mode = p.Live });
            return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{\"message\":\"Payment not found\"}") };
        }

        private static HttpResponseMessage Json(object value) => new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json") };
    }
}
