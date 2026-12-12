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
/// Mercado Pago (phase 8, Checkout Pro through the Orders API), against a stand-in for Mercado Pago's API (no network): the order becomes a Mercado Pago order whose page
/// the game opens, a webhook counts only when its x-signature is right, and the order's status and amount come from asking Mercado Pago, never from the webhook's body.
/// </summary>
public sealed class MercadoPagoProviderTests : IDisposable
{
    private const string Secret = "segredo-de-teste-do-webhook";
    private readonly LifeVerseDbContext _db = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options);
    private readonly FakeMercadoPago _api = new();
    private readonly DateTimeOffset _now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid _user = Guid.NewGuid();
    private static readonly CoinPackage Pack = CoinPackages.Defaults.Single(p => p.Id == "intermediario");

    public MercadoPagoProviderTests()
    {
        _db.Users.Add(new User { Id = _user, Username = "ana", NormalizedUsername = "ANA", Email = "ana@t.l", NormalizedEmail = "ANA@T.L", PasswordHash = "x", CreatedAt = _now.AddDays(-1), UpdatedAt = _now });
        _db.SaveChanges();
    }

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
    private static (HttpRequest Request, string Body) Delivery(string paymentId, string? signature, string type = "order")
    {
        var context = new DefaultHttpContext();
        context.Request.QueryString = new QueryString($"?data.id={paymentId}&type={type}");
        context.Request.Headers["x-request-id"] = "req-0001";
        if (signature is not null) context.Request.Headers["x-signature"] = signature;
        return (context.Request, JsonSerializer.Serialize(new { action = "order.processed", type, data = new { id = paymentId } }));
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
    public async Task AnOrderBecomesAMercadoPagoOrderWhosePageTheGameOpens()
    {
        var order = await Order(Provider());
        Assert.Equal(order.Id.ToString("N"), order.ProviderRef);
        Assert.Equal("https://www.mercadopago.com.br/checkout/v1/redirect?order_id=ORD01TESTE", order.CheckoutUrl);
        var sent = Assert.Single(_api.Requests, r => r.Path == "/v1/orders");
        Assert.Equal("Bearer APP_USR-token-de-teste", sent.Authorization);
        Assert.Equal("lifeverse-order-" + order.Id.ToString("N"), sent.IdempotencyKey);
        using var body = JsonDocument.Parse(sent.Body!); var root = body.RootElement; var item = root.GetProperty("items")[0];
        Assert.Equal(("online", "manual", "25.00"), (root.GetProperty("type").GetString(), root.GetProperty("processing_mode").GetString(), root.GetProperty("total_amount").GetString()));
        Assert.Equal(("25.00", 1), (item.GetProperty("unit_price").GetString(), item.GetProperty("quantity").GetInt32()));
        Assert.Equal(order.Id.ToString("N"), root.GetProperty("external_reference").GetString());
        Assert.Equal("ana@t.l", root.GetProperty("payer").GetProperty("email").GetString());
        Assert.Equal("PT30M", root.GetProperty("expiration_time").GetString());
        Assert.Null((await _db.CoinOrders.AsNoTracking().SingleAsync()).PayerEmail); // the e-mail is never stored
    }

    [Fact]
    public async Task WithoutTheBuyersEmailNoOrderIsMade()
    {
        var stranger = Guid.NewGuid(); // no account row, so no e-mail
        await Assert.ThrowsAsync<PaymentProviderException>(() => CoinPurchases.CreateAsync(_db, Provider(), stranger, Pack, "pix", "order-key-0009", _now, default));
        Assert.Empty(_api.Requests);
    }

    [Fact]
    public async Task WhatMercadoPagoRefusesIsNamedForTheLog()
    {
        _api.Refusal = "{\"errors\":[{\"code\":\"invalid_credentials\",\"message\":\"Não há suporte para credenciais de teste\",\"details\":[\"use test users\"]}]}";
        var failure = await Assert.ThrowsAsync<PaymentProviderException>(() => Order(Provider()));
        Assert.Equal("mercadopago_status_401 errors.code=invalid_credentials errors.message=Não há suporte para credenciais de teste detail=use test users", failure.Message);
        Assert.Equal(0, await _db.CoinOrders.CountAsync());
        Assert.Equal("unreadable_answer", MercadoPagoProvider.Reason("<html>"));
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
        _api.Payments["ORD111"] = new(order.Id.ToString("N"), "action_required", 25.00m, Live: true);
        Assert.Equal(PaymentOutcome.Ignored, await Notify(provider, "ORD111", settings)); // still pending: nothing yet
        _api.Payments["ORD111"] = _api.Payments["ORD111"] with { Status = "processed" };
        Assert.Equal(PaymentOutcome.Credited, await Notify(provider, "ORD111", settings));
        Assert.Equal(Pack.TotalCoins, await Balance());
        Assert.Equal(PaymentOutcome.AlreadyApplied, await Notify(provider, "ORD111", settings)); // Mercado Pago sends again: once
        Assert.Equal(Pack.TotalCoins, await Balance());
        _api.Payments["ORD111"] = _api.Payments["ORD111"] with { Status = "refunded" };
        Assert.Equal(PaymentOutcome.Refunded, await Notify(provider, "ORD111", settings));
        Assert.Equal(0, await Balance());
    }

    [Fact]
    public async Task AChargebackTakesTheCoinsBackToo()
    {
        var settings = Settings(); var provider = Provider(); var order = await Order(provider);
        _api.Payments["ORD222"] = new(order.Id.ToString("N"), "processed", 25.00m, Live: true);
        Assert.Equal(PaymentOutcome.Credited, await Notify(provider, "ORD222", settings));
        _api.Payments["ORD222"] = _api.Payments["ORD222"] with { Status = "charged_back" };
        Assert.Equal(PaymentOutcome.Refunded, await Notify(provider, "ORD222", settings));
        Assert.Equal(0, await Balance());
    }

    [Fact]
    public async Task OnlyWhatMercadoPagoSaysCountsNotTheWebhookBody()
    {
        var settings = Settings(); var provider = Provider(); var order = await Order(provider);
        _api.Payments["ORD333"] = new(order.Id.ToString("N"), "processed", 1.00m, Live: true); // paid less than the package costs
        Assert.Equal(PaymentOutcome.AmountMismatch, await Notify(provider, "ORD333", settings));
        Assert.Equal(0, await Balance());

        var other = await Order(provider, "order-key-0002");
        _api.Payments["ORD444"] = new(other.Id.ToString("N"), "processed", 25.00m, Live: true, Currency: "USD"); // another currency never matches
        Assert.Equal(PaymentOutcome.AmountMismatch, await Notify(provider, "ORD444", settings));

        _api.Payments["ORD555"] = new("not-ours", "processed", 25.00m, Live: true); // a payment that is not a LifeVerse order
        Assert.Equal(PaymentOutcome.Ignored, await Notify(provider, "ORD555", settings));
        Assert.Equal(PaymentOutcome.Ignored, await Notify(provider, "ORD999", settings)); // Mercado Pago does not know it
        Assert.Equal(0, await Balance());
    }

    [Fact]
    public async Task AnUnsignedOrBadlySignedWebhookIsRefusedBeforeMercadoPagoIsAsked()
    {
        var settings = Settings(); var provider = Provider(); var order = await Order(provider);
        _api.Payments["ORD666"] = new(order.Id.ToString("N"), "processed", 25.00m, Live: true);
        var before = _api.Requests.Count;
        foreach (var signature in new[] { null, Sign("ORD666", "req-0001", "1765454400", "segredo-errado"), Sign("ORD777", "req-0001", "1765454400") })
        {
            var (request, body) = Delivery("ORD666", signature);
            Assert.False((await provider.ReadWebhookAsync(request, body, settings, default)).Signed);
        }
        Assert.Equal(before, _api.Requests.Count);
        Assert.Equal(0, await Balance());
    }

    [Fact]
    public async Task AnOrderIdSignedInLowercaseIsAcceptedAndTheLogSaysHowItMatched()
    {
        var settings = Settings(); var provider = Provider(); var order = await Order(provider);
        _api.Payments["ORD01ABC"] = new(order.Id.ToString("N"), "processed", 25.00m, Live: true);
        var (request, body) = Delivery("ORD01ABC", Sign("ord01abc", "req-0001", "1765454400"));
        var read = await provider.ReadWebhookAsync(request, body, settings, default);
        Assert.True(read.Signed); Assert.Equal("signature=lowercase_id", read.Note);
        Assert.Equal(PaymentOutcome.Credited, await CoinPurchases.ApplyAsync(_db, provider, read.Event!, _now.AddMinutes(2), default));

        var (exactRequest, exactBody) = Delivery("ORD01ABC", Sign("ORD01ABC", "req-0001", "1765454400"));
        Assert.Equal("signature=exact", (await provider.ReadWebhookAsync(exactRequest, exactBody, settings, default)).Note);

        var (badRequest, badBody) = Delivery("ORD01ABC", Sign("ORD01ABC", "req-0001", "1765454400", "segredo-errado"));
        var bad = await provider.ReadWebhookAsync(badRequest, badBody, settings, default);
        Assert.False(bad.Signed);
        Assert.Equal("signature_mismatch id_from=query request_id=yes secret=set", bad.Note);
        Assert.DoesNotContain(Secret, bad.Note);
    }

    [Fact]
    public async Task OtherTopicsAreAnsweredAndLeftAlone()
    {
        var (request, body) = Delivery("ORD888", Sign("ORD888", "req-0001", "1765454400"), type: "payment");
        var read = await Provider().ReadWebhookAsync(request, body, Settings(), default);
        Assert.True(read.Signed); Assert.True(read.Ignore); Assert.Null(read.Event);
    }

    [Fact]
    public async Task ATestPaymentNeverGivesCoinsUnlessTheOwnerAllowedIt()
    {
        var provider = Provider(); var order = await Order(provider);
        _api.Payments["ORDTST121"] = new(order.Id.ToString("N"), "processed", 25.00m, Live: null); // Mercado Pago's test orders start with ORDTST
        Assert.Equal(PaymentOutcome.Ignored, await Notify(provider, "ORDTST121", Settings()));
        Assert.Equal(0, await Balance());
        var allowing = Provider(acceptTest: true);
        Assert.Equal(PaymentOutcome.Credited, await Notify(allowing, "ORDTST121", Settings(acceptTest: true)));
        Assert.Equal(Pack.TotalCoins, await Balance());
    }

    [Fact]
    public async Task WhenMercadoPagoCannotBeAskedTheWebhookIsSentAgainLater()
    {
        var settings = Settings(); var provider = Provider(); var order = await Order(provider);
        _api.Payments["ORD131"] = new(order.Id.ToString("N"), "processed", 25.00m, Live: true);
        _api.Down = true;
        var (request, body) = Delivery("ORD131", Sign("ORD131", "req-0001", "1765454400"));
        await Assert.ThrowsAsync<PaymentProviderException>(() => provider.ReadWebhookAsync(request, body, settings, default)); // the endpoint answers 503
        Assert.Equal("pending", (await _db.CoinOrders.SingleAsync()).Status);
    }

    private sealed record Payment(string Reference, string Status, decimal Amount, bool? Live, string Currency = "BRL");
    private sealed record Seen(string Path, string? Authorization, string? IdempotencyKey, string? Body);

    /// <summary>Answers like Mercado Pago's API: preferences are made, payments are read.</summary>
    private sealed class FakeMercadoPago : HttpMessageHandler
    {
        public readonly Dictionary<string, Payment> Payments = [];
        public readonly List<Seen> Requests = [];
        public bool Down;
        public string? Refusal;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (Down) throw new HttpRequestException("down");
            if (Refusal is not null) return new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent(Refusal, Encoding.UTF8, "application/json") };
            var path = request.RequestUri!.AbsolutePath;
            Requests.Add(new(path, request.Headers.Authorization?.ToString(), request.Headers.TryGetValues("X-Idempotency-Key", out var k) ? k.Single() : null, request.Content is null ? null : await request.Content.ReadAsStringAsync(ct)));
            if (request.Method == HttpMethod.Post && path == "/v1/orders")
                return Json(new { id = "ORD01TESTE", status = "created", checkout_url = "https://www.mercadopago.com.br/checkout/v1/redirect?order_id=ORD01TESTE" }, HttpStatusCode.Created);
            if (request.Method == HttpMethod.Get && path.StartsWith("/v1/orders/", StringComparison.Ordinal) && Payments.TryGetValue(path["/v1/orders/".Length..], out var p))
            {
                var amount = p.Amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
                object order = p.Live is { } live
                    ? new { id = path["/v1/orders/".Length..], status = p.Status, status_detail = "accredited", total_amount = amount, total_paid_amount = amount, currency = p.Currency, external_reference = p.Reference, live_mode = live }
                    : new { id = path["/v1/orders/".Length..], status = p.Status, status_detail = "accredited", total_amount = amount, total_paid_amount = amount, currency = p.Currency, external_reference = p.Reference };
                return Json(order);
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{\"message\":\"Order not found\"}") };
        }

        private static HttpResponseMessage Json(object value, HttpStatusCode status = HttpStatusCode.OK) => new(status) { Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json") };
    }
}
