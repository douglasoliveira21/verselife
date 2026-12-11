using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using LifeVerse.FinancialCore.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace LifeVerse.FinancialCore.Tests;

/// <summary>The real Core on real ports: only a client certificate of its own authority, with an allowed name, gets in.</summary>
public sealed class MutualTlsTests
{
    private static int FreePort() { var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); var p = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); return p; }

    private static HttpClient Client(int port, X509Certificate2? certificate, X509Certificate2 authority)
    {
        var handler = new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, server, _, _) => server is not null && server.Issuer == authority.Subject };
        if (certificate is not null) { handler.ClientCertificateOptions = ClientCertificateOption.Manual; handler.ClientCertificates.Add(certificate); }
        return new HttpClient(handler) { BaseAddress = new Uri($"https://localhost:{port}"), Timeout = TimeSpan.FromSeconds(20) };
    }

    [Fact]
    public void ACertificateIsAcceptedOnlyFromOurAuthority()
    {
        var ours = Path.Combine(Path.GetTempPath(), "lv-fin-" + Guid.NewGuid().ToString("N")); var theirs = ours + "-x";
        try
        {
            Certificates.Make(ours, "senha", ["localhost"], ["lifeverse-api"]); Certificates.Make(theirs, "senha", ["localhost"], ["lifeverse-api"]);
            var authority = X509CertificateLoader.LoadCertificateFromFile(Path.Combine(ours, "ca.crt"));
            using var good = X509CertificateLoader.LoadPkcs12FromFile(Path.Combine(ours, "lifeverse-api.pfx"), "senha"); using var forged = X509CertificateLoader.LoadPkcs12FromFile(Path.Combine(theirs, "lifeverse-api.pfx"), "senha");
            using var server = X509CertificateLoader.LoadPkcs12FromFile(Path.Combine(ours, "server.pfx"), "senha");
            Assert.True(Certificates.IssuedBy(good, authority)); Assert.Equal("lifeverse-api", Certificates.NameOf(good));
            Assert.False(Certificates.IssuedBy(forged, authority)); // the same name from another authority
            Assert.False(Certificates.IssuedBy(server, authority)); // a server certificate is not for clients
        }
        finally { foreach (var dir in new[] { ours, theirs }) if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task TheCoreAnswersAtItsInternalEasypanelNameWithAnUnderscore()
    {
        // Easypanel reaches a service at "<project>_<service>": the server certificate made for that name must pass the host-name check
        var dir = Path.Combine(Path.GetTempPath(), "lv-fin-" + Guid.NewGuid().ToString("N")); const string host = "lifeverse_financial-core";
        Certificates.Make(dir, "senha", ["financial-core", host], ["lifeverse-api"]);
        var port = FreePort();
        var app = CoreHost.Build([], b => b.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Financial"] = "Host=localhost;Database=unused", ["FinancialCore:Port"] = port.ToString(), ["FinancialCore:HealthPort"] = "0",
            ["FinancialCore:Tls:ClientAuthority"] = Path.Combine(dir, "ca.crt"), ["FinancialCore:Tls:ServerCertificate"] = Path.Combine(dir, "server.pfx"), ["FinancialCore:Tls:ServerCertificatePassword"] = "senha",
        }));
        await app.StartAsync();
        try
        {
            var authority = X509CertificateLoader.LoadCertificateFromFile(Path.Combine(dir, "ca.crt")); System.Net.Security.SslPolicyErrors seen = default;
            var handler = new SocketsHttpHandler { ConnectCallback = async (_, ct) => { var socket = new Socket(SocketType.Stream, ProtocolType.Tcp); await socket.ConnectAsync(IPAddress.Loopback, port, ct); return new NetworkStream(socket, true); } };
            handler.SslOptions.ClientCertificates = [X509CertificateLoader.LoadPkcs12FromFile(Path.Combine(dir, "lifeverse-api.pfx"), "senha")];
            handler.SslOptions.RemoteCertificateValidationCallback = (_, server, _, errors) => { seen = errors; return server is X509Certificate2 s && LifeVerse.Api.Modules.Economy.FinancialCoreClient.ServerIsOurs(s, authority, errors); };
            using var client = new HttpClient(handler) { BaseAddress = new Uri($"https://{host}:{port}") };
            Assert.Equal("lifeverse-api", (await client.GetFromJsonAsync<JsonElement>("/v1/whoami")).GetProperty("caller").GetString());
            Assert.Equal(System.Net.Security.SslPolicyErrors.None, seen & System.Net.Security.SslPolicyErrors.RemoteCertificateNameMismatch);
        }
        finally { await app.StopAsync(); await app.DisposeAsync(); Directory.Delete(dir, true); }
    }

    [PostgresFact]
    public async Task OnlyTheApiWithItsCertificateCanTalkToTheCore()
    {
        await using var d = await CoreDatabase.CreateAsync();
        var dir = Path.Combine(Path.GetTempPath(), "lv-fin-" + Guid.NewGuid().ToString("N")); var other = dir + "-x";
        Certificates.Make(dir, "senha", ["localhost"], ["lifeverse-api", "intruso"]); Certificates.Make(other, "senha", ["localhost"], ["lifeverse-api"]);
        var port = FreePort(); var health = FreePort();
        var app = CoreHost.Build([], b => b.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Financial"] = d.Connection, ["FinancialCore:Port"] = port.ToString(), ["FinancialCore:HealthPort"] = health.ToString(),
            ["FinancialCore:Tls:ClientAuthority"] = Path.Combine(dir, "ca.crt"), ["FinancialCore:Tls:ServerCertificate"] = Path.Combine(dir, "server.pfx"), ["FinancialCore:Tls:ServerCertificatePassword"] = "senha",
            ["FinancialCore:AllowedClients"] = "lifeverse-api",
        }));
        await app.StartAsync();
        try
        {
            var authority = X509CertificateLoader.LoadCertificateFromFile(Path.Combine(dir, "ca.crt"));
            using var api = Client(port, X509CertificateLoader.LoadPkcs12FromFile(Path.Combine(dir, "lifeverse-api.pfx"), "senha"), authority);
            Assert.Equal("lifeverse-api", (await api.GetFromJsonAsync<JsonElement>("/v1/whoami")).GetProperty("caller").GetString());

            // a movement through the wire, then the same key again
            var user = Guid.NewGuid();
            var issued = await api.PostAsJsonAsync("/v1/issuances", new { idempotencyKey = "tls-1", account = new { type = "user", owner = user }, amount = 70, reason = "teste" });
            Assert.Equal(HttpStatusCode.OK, issued.StatusCode);
            var again = await api.PostAsJsonAsync("/v1/issuances", new { idempotencyKey = "tls-1", account = new { type = "user", owner = user }, amount = 70, reason = "teste" });
            Assert.Equal((await issued.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("transactionId").GetGuid(), (await again.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("transactionId").GetGuid());
            Assert.Equal(70, (await api.GetFromJsonAsync<JsonElement>($"/v1/accounts/user/{user}")).GetProperty("balance").GetInt64());
            var poor = await api.PostAsJsonAsync("/v1/transfers", new { idempotencyKey = "tls-2", from = new { type = "user", owner = user }, to = new[] { new { to = new { type = "user", owner = Guid.NewGuid() }, amount = 71 } }, kind = "user_transfer" });
            Assert.Equal(HttpStatusCode.Conflict, poor.StatusCode); Assert.Equal("insufficient_funds", (await poor.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());

            // no certificate, a certificate of another authority, a certificate of ours with a name that is not allowed: no connection at all
            foreach (var stranger in new[] { null, X509CertificateLoader.LoadPkcs12FromFile(Path.Combine(other, "lifeverse-api.pfx"), "senha"), X509CertificateLoader.LoadPkcs12FromFile(Path.Combine(dir, "intruso.pfx"), "senha") })
            {
                using var client = Client(port, stranger, authority);
                await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync("/v1/whoami"));
            }

            // the API's own gateway, configured as in production: it gets in, moves money and reads the Core's refusals
            var gateway = new LifeVerse.Api.Modules.Economy.FinancialCoreClient(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["FinancialCore:Url"] = $"https://localhost:{port}", ["FinancialCore:AuthorityBase64"] = File.ReadAllText(Path.Combine(dir, "ca.crt.base64.txt")),
                ["FinancialCore:ClientCertificateBase64"] = File.ReadAllText(Path.Combine(dir, "lifeverse-api.pfx.base64.txt")), ["FinancialCore:ClientCertificatePassword"] = "senha", // as pasted into the panel's environment
            }).Build());
            Assert.Equal("lifeverse-api", (await gateway.WhoAmIAsync(default)).Body.GetProperty("caller").GetString());
            var payer = new LifeVerse.Api.Modules.Economy.FinancialCoreClient.Account("user", user);
            var paid = await gateway.TransferAsync("gw-1", payer, [new(new("user", Guid.NewGuid()), 20)], "user_transfer", user, "teste", default);
            Assert.True(paid.Ok, paid.Body.GetRawText()); Assert.Equal(50, (await gateway.BalanceAsync(payer, default)).Body.GetProperty("balance").GetInt64());
            Assert.Equal("insufficient_funds", (await gateway.TransferAsync("gw-2", payer, [new(new("user", Guid.NewGuid()), 51)], "user_transfer", user, null, default)).Error);
            Assert.True((await gateway.ReconcileAsync(default)).Body.GetProperty("ok").GetBoolean());
            // a gateway that trusts another authority refuses to talk to this Core; one without configuration says so
            var wrong = new LifeVerse.Api.Modules.Economy.FinancialCoreClient(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["FinancialCore:Url"] = $"https://localhost:{port}", ["FinancialCore:Authority"] = Path.Combine(other, "ca.crt"),
                ["FinancialCore:ClientCertificate"] = Path.Combine(dir, "lifeverse-api.pfx"), ["FinancialCore:ClientCertificatePassword"] = "senha",
            }).Build());
            Assert.Equal((503, "unreachable"), ((await wrong.WhoAmIAsync(default)).Status, (await wrong.WhoAmIAsync(default)).Error));
            Assert.StartsWith("not_our_authority", (await wrong.WhoAmIAsync(default)).Detail);
            Assert.Equal("not_configured", (await new LifeVerse.Api.Modules.Economy.FinancialCoreClient(new ConfigurationBuilder().Build()).WhoAmIAsync(default)).Error);

            // the plain port answers only the health check
            using var plain = new HttpClient { BaseAddress = new Uri($"http://localhost:{health}") };
            Assert.Equal("Healthy", await plain.GetStringAsync("/health"));
            Assert.Equal(HttpStatusCode.NotFound, (await plain.GetAsync("/v1/whoami")).StatusCode);
        }
        finally { await app.StopAsync(); await app.DisposeAsync(); foreach (var x in new[] { dir, other }) if (Directory.Exists(x)) Directory.Delete(x, true); }
    }
}
