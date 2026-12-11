using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Sockets;
using System.Security.Claims;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Economy;
using LifeVerse.Api.Modules.Scripting;
using LifeVerse.FinancialCore.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Xunit;

namespace LifeVerse.FinancialCore.Tests;

/// <summary>
/// Phase 7b: a money path the Core owns. The transfer between people goes through the Core (which decides) and is still written in the API's ledger and wallets
/// (which the game and the panel show), marked native so the copy never sends it twice. The two books must agree after anything: a refusal of either side,
/// many transfers at once, the Core out of reach.
/// </summary>
public sealed class CorePathsTests
{
    private const string IslandKey = "0123456789abcdef0123456789abcdef";
    private static readonly Guid Caio = Guid.Parse("c0000000-0000-0000-0000-0000000000c1"), Davi = Guid.Parse("d0000000-0000-0000-0000-0000000000d1"); // two people of the finance team
    private static readonly Guid Ana = Guid.Parse("a0000000-0000-0000-0000-0000000000a1"), Bia = Guid.Parse("b0000000-0000-0000-0000-0000000000b1");
    private static int FreePort() { var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); var p = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); return p; }
    private static HttpContext As(Guid user, IServiceProvider services) => new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, user.ToString())], "test")), RequestServices = services };

    private static async Task<(int Status, string? Error)> Result(IResult result)
    {
        var http = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider() }; http.Response.Body = new MemoryStream();
        await result.ExecuteAsync(http); http.Response.Body.Position = 0;
        var text = await new StreamReader(http.Response.Body).ReadToEndAsync();
        string? error = null; try { using var doc = System.Text.Json.JsonDocument.Parse(text); if (doc.RootElement.TryGetProperty("error", out var e)) error = e.GetString(); } catch (System.Text.Json.JsonException) { }
        return (http.Response.StatusCode, error);
    }

    [PostgresFact]
    public async Task TransfersAdjustmentsAndScriptPaymentsThroughTheCoreMoveTheMoneyThereAndTheTwoBooksStillAgree()
    {
        await using var d = await CoreDatabase.CreateAsync();
        var admin = Environment.GetEnvironmentVariable("LIFEVERSE_TEST_PG")!; var apiName = "lifeverse_p_" + Guid.NewGuid().ToString("N")[..12];
        await using (var connection = new NpgsqlConnection(admin)) { await connection.OpenAsync(); await using var command = new NpgsqlCommand($"CREATE DATABASE \"{apiName}\"", connection); await command.ExecuteNonQueryAsync(); }
        var apiConnection = new NpgsqlConnectionStringBuilder(admin) { Database = apiName, Pooling = true, MaxPoolSize = 40 }.ConnectionString;
        var dir = Path.Combine(Path.GetTempPath(), "lv-fin-" + Guid.NewGuid().ToString("N")); Certificates.Make(dir, "senha", ["localhost"], ["lifeverse-api"]);
        var port = FreePort();
        var app = CoreHost.Build([], b => b.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Financial"] = d.Connection, ["FinancialCore:Port"] = port.ToString(), ["FinancialCore:HealthPort"] = "0",
            ["FinancialCore:Tls:ClientAuthority"] = Path.Combine(dir, "ca.crt"), ["FinancialCore:Tls:ServerCertificate"] = Path.Combine(dir, "server.pfx"), ["FinancialCore:Tls:ServerCertificatePassword"] = "senha",
            ["FinancialCore:Ledger:MaxTransfer"] = "500", // the Core's own limit, lower than the API's: the Core decides
        }));
        await app.StartAsync();
        try
        {
            var settings = new Dictionary<string, string?>
            {
                ["FinancialCore:Url"] = $"https://localhost:{port}", ["FinancialCore:AuthorityBase64"] = File.ReadAllText(Path.Combine(dir, "ca.crt.base64.txt")),
                ["FinancialCore:ClientCertificateBase64"] = File.ReadAllText(Path.Combine(dir, "lifeverse-api.pfx.base64.txt")), ["FinancialCore:ClientCertificatePassword"] = "senha",
                ["FinancialCore:Mirror:Enabled"] = "true", ["FinancialCore:Paths:Transfer"] = "core", ["FinancialCore:Paths:Adjust"] = "core", ["FinancialCore:Paths:Scripts"] = "core", ["IslandServer:SharedKey"] = IslandKey,
            };
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
            var core = new FinancialCoreClient(configuration); var lines = new Lines();
            var services = new ServiceCollection().AddDbContext<LifeVerseDbContext>(o => o.UseNpgsql(apiConnection)).AddSingleton(core).AddSingleton<IConfiguration>(configuration).AddLogging(l => l.AddProvider(lines)).BuildServiceProvider();
            LifeVerseDbContext Open() => new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseNpgsql(apiConnection).Options);
            var clock = TimeProvider.System; var now = clock.GetUtcNow();
            await using (var db = Open())
            {
                await db.Database.MigrateAsync();
                foreach (var (id, n) in new[] { (Ana, "ana"), (Bia, "bia"), (Caio, "caio"), (Davi, "davi") })
                    db.Users.Add(new User { Id = id, Username = n, NormalizedUsername = n.ToUpperInvariant(), Email = $"{n}@t.l", NormalizedEmail = $"{n}@T.L".ToUpperInvariant(), PasswordHash = "x", Status = "active", CreatedAt = now, UpdatedAt = now });
                await db.SaveChangesAsync();
                // Ana buys 1000 VerseCoin a moment ago, by a path the API still owns: in her wallet and in the API's ledger, not yet in the Core
                var wallet = await EconomyEndpoints.EnsureWallet(db, Ana, default); wallet.AvailableCoins = 1_000; wallet.UpdatedAt = now;
                var purchase = new LedgerTransaction { Id = Guid.NewGuid(), IdempotencyKey = "coins-ana-1", Type = "coin_purchase", Status = "completed", Amount = 1_000, InitiatorUserId = Ana, CreatedAt = now, CompletedAt = now };
                db.LedgerTransactions.Add(purchase); await LifeVerse.Api.Modules.Economy.Ledger.IssueAsync(db, purchase, Ana, 1_000, now, default); await db.SaveChangesAsync();
            }
            async Task<(int, string?)> Send(Guid from, Guid to, long amount, string key)
            {
                await using var db = Open(); return await Result(await EconomyEndpoints.TransferAsync(new TransferRequest(to, amount, key, "obrigada"), As(from, services), db, configuration, clock, default));
            }
            async Task<(long Api, long Core)> Balance(Guid user)
            {
                await using var db = Open();
                var api = await db.Wallets.AsNoTracking().Where(w => w.UserId == user).Select(w => w.AvailableCoins).SingleOrDefaultAsync();
                return (api, (await core.BalanceAsync(new("user", user), default)).Body.GetProperty("balance").GetInt64());
            }
            async Task AssertBooksAgree()
            {
                await using var db = Open();
                var pass = await FinancialCoreMirror.PassAsync(db, core, clock.GetUtcNow(), TimeSpan.Zero, 500, default); Assert.Null(pass.Error);
                var compared = await FinancialCoreMirror.CompareAsync(db, core, default); Assert.True(compared.InSync, string.Join("; ", compared.Differences));
            }

            // the Core does not know Ana's coins yet: it says so, the copy is brought up to date at once, and the transfer goes through in the Core
            Assert.Equal((200, (string?)null), await Send(Ana, Bia, 300, "transfer-0001"));
            Assert.Equal((700L, 700L), await Balance(Ana)); Assert.Equal((300L, 300L), await Balance(Bia));
            await using (var db = Open())
            {
                var transfer = await db.LedgerTransactions.SingleAsync(t => t.IdempotencyKey == "transfer-0001");
                var row = await db.CoreMirror.SingleAsync(m => m.TransactionId == transfer.Id);
                Assert.Equal(FinancialCoreMirror.Native, row.Status); Assert.NotNull(row.CoreTransactionId);
                var inCore = await core.BalanceAsync(new("user", Bia), default); Assert.True(inCore.Ok);
                Assert.Equal(1, await db.PropertyNotices.CountAsync(n => n.UserId == Bia && n.Kind == "payment_received")); // what the API did around it is still done
            }
            await AssertBooksAgree(); // the copy does not send the native one again
            Assert.Contains(lines.All, l => l.StartsWith("event=financial_core_moved path=Transfer kind=user_transfer amount=300 core_transaction=", StringComparison.Ordinal)); // one line per movement, for a live check

            // the same key again: nothing moves anywhere
            Assert.Equal((200, (string?)null), await Send(Ana, Bia, 300, "transfer-0001"));
            Assert.Equal((700L, 700L), await Balance(Ana));

            // more than Ana has: refused by the API before the Core is asked
            Assert.Equal((409, "transfer_rejected"), await Send(Ana, Bia, 701, "transfer-0002"));
            // more than the Core allows in one transfer (its limit is 500, the API's is higher): the Core decides, nothing moves on either side
            Assert.Equal((409, "limit_exceeded"), await Send(Ana, Bia, 600, "transfer-0003"));
            Assert.Contains(lines.All, l => l.StartsWith("event=financial_core_refused path=Transfer kind=user_transfer amount=600 error=", StringComparison.Ordinal));
            Assert.Equal((700L, 700L), await Balance(Ana)); Assert.Equal((300L, 300L), await Balance(Bia));

            // ten transfers of 100 at once from 700: exactly seven go through, in both books
            var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(i => Send(Ana, Bia, 100, $"transfer-many-{i:D2}")));
            Assert.Equal(7, results.Count(r => r.Item1 == 200)); Assert.All(results.Where(r => r.Item1 != 200), r => Assert.Equal((409, "transfer_rejected"), r));
            Assert.Equal((0L, 0L), await Balance(Ana)); Assert.Equal((1_000L, 1_000L), await Balance(Bia));
            await AssertBooksAgree();

            // back the other way, and money that comes in by a path the API still owns is used at once
            Assert.Equal((200, (string?)null), await Send(Bia, Ana, 250, "transfer-0004"));
            Assert.Equal((250L, 250L), await Balance(Ana)); await AssertBooksAgree();

            // path 6, the administrator's adjustment: a credit is issued in the Core and a debit burned, in the name of who asked
            async Task<(int, string?)> Adjust(long amount, string key, AdjustLimits? limits = null)
            {
                await using var db = Open(); return await Result(await EconomyAdmin.RequestAdjustAsync(Caio, Bia, new WalletAdjustRequest(amount, "acerto de teste", key), limits ?? new AdjustLimits(10_000, 100_000), services, db, clock, default));
            }
            async Task<(Guid? Actor, Guid? Approver)> LastIssuance()
            {
                await using var connection = new NpgsqlConnection(d.Connection); await connection.OpenAsync();
                await using var command = new NpgsqlCommand("SELECT actor_user_id, approved_by_user_id FROM fin.issuances ORDER BY created_at DESC LIMIT 1", connection);
                await using var reader = await command.ExecuteReaderAsync(); Assert.True(await reader.ReadAsync());
                return (reader.IsDBNull(0) ? null : reader.GetGuid(0), reader.IsDBNull(1) ? null : reader.GetGuid(1));
            }
            Assert.Equal((200, (string?)null), await Adjust(100, "adjust-0001"));
            Assert.Equal((850L, 850L), await Balance(Bia)); Assert.Equal(((Guid?)Caio, (Guid?)null), await LastIssuance());
            Assert.Contains(lines.All, l => l.StartsWith("event=financial_core_moved path=Adjust kind=issuance amount=100 core_transaction=", StringComparison.Ordinal));
            await using (var db = Open())
            {
                var adjustment = await db.LedgerTransactions.SingleAsync(t => t.IdempotencyKey == "admin-adjust:adjust-0001");
                Assert.Equal(FinancialCoreMirror.Native, (await db.CoreMirror.SingleAsync(m => m.TransactionId == adjustment.Id)).Status);
                Assert.Equal(1, await db.PropertyNotices.CountAsync(n => n.UserId == Bia && n.Kind == "admin_credit"));
                Assert.Equal(1, await db.AdminAudits.CountAsync(a => a.Action == "wallet_adjust" && a.AdminUserId == Caio));
            }
            Assert.Equal((200, (string?)null), await Adjust(100, "adjust-0001")); Assert.Equal((850L, 850L), await Balance(Bia)); // the same key: nothing moves
            Assert.Equal((200, (string?)null), await Adjust(-50, "adjust-0002")); Assert.Equal((800L, 800L), await Balance(Bia));
            Assert.Contains(lines.All, l => l.StartsWith("event=financial_core_moved path=Adjust kind=burn amount=-50 core_transaction=", StringComparison.Ordinal));
            Assert.Equal((409, "would_be_negative"), await Adjust(-801, "adjust-0003")); Assert.Equal((800L, 800L), await Balance(Bia));
            // a big one waits for a second person; once Davi approves, the Core records who asked and who approved
            var big = new AdjustLimits(100, 100_000);
            Assert.Equal(202, (await Adjust(300, "adjust-0004", big)).Item1); Assert.Equal((800L, 800L), await Balance(Bia));
            Guid approval; await using (var db = Open()) approval = (await db.AdminApprovals.SingleAsync(a => a.IdempotencyKey == "adjust-0004")).Id;
            async Task<(int, string?)> Approve() { await using var db = Open(); return await Result(await EconomyAdmin.ApproveAsAsync(Davi, approval, new ApprovalDecisionRequest("conferido"), big, services, db, clock, default)); }
            Assert.Equal((200, (string?)null), await Approve());
            Assert.Equal((1_100L, 1_100L), await Balance(Bia)); Assert.Equal(((Guid?)Caio, (Guid?)Davi), await LastIssuance());
            Assert.Equal((409, "not_pending"), await Approve()); Assert.Equal((1_100L, 1_100L), await Balance(Bia));
            await AssertBooksAgree();

            // paths 7 and 8, scripts: Bia pays a script of an object of Caio's, and Caio's script pays Davi out of Caio's wallet (with Caio's authorization)
            Guid server, script;
            await using (var db = Open())
            {
                var island = new Island { Id = Guid.NewGuid(), OwnerUserId = Caio, Name = "Praça", Slug = "praca", IsPublic = true, Size = 400 }; db.Islands.Add(island); await db.SaveChangesAsync();
                server = Guid.NewGuid(); db.ServerInstances.Add(new ServerInstance { Id = server, IslandId = island.Id, Hostname = "h", Port = 1, Status = "running", StartedAt = now, LastHeartbeatAt = now });
                var obj = new BuildObject { Id = Guid.NewGuid(), IslandId = island.Id, CreatorUserId = Caio, OwnerUserId = Caio, Name = "Caça-níquel", PrimitiveType = "cube" }; db.BuildObjects.Add(obj); await db.SaveChangesAsync();
                script = Guid.NewGuid(); db.ObjectScripts.Add(new ObjectScript { Id = script, ObjectId = obj.Id, OwnerUserId = Caio, Name = "premio", Source = "x", CreatedAt = now, UpdatedAt = now });
                db.ScriptPayoutAuthorizations.Add(new ScriptPayoutAuthorization { Id = Guid.NewGuid(), ScriptId = script, OwnerUserId = Caio, MaxPerPayment = 80, MaxPerDay = 1_000, ExpiresAt = now.AddDays(1), CreatedAt = now }); await db.SaveChangesAsync();
            }
            HttpContext Island() { var http = new DefaultHttpContext { RequestServices = services }; http.Request.Headers["X-LifeVerse-Service-Key"] = IslandKey; return http; }
            async Task<(int, string?)> Pay(long amount, string request) { await using var db = Open(); return await ScriptResult(await ScriptingEndpoints.ScriptPaymentAsync(server, new ScriptPaymentCall(script, Bia, amount, request), Island(), configuration, db, clock, default)); }
            async Task<(int, string?)> PayOut(long amount, string request) { await using var db = Open(); return await ScriptResult(await ScriptingEndpoints.ScriptPayoutAsync(server, new ScriptPayoutCall(script, Davi, amount, request), Island(), configuration, db, clock, default)); }
            Assert.Equal((200, "completed"), await Pay(100, "pay-request-0001"));
            Assert.Equal((1_000L, 1_000L), await Balance(Bia)); Assert.Equal((100L, 100L), await Balance(Caio));
            Assert.Contains(lines.All, l => l.StartsWith("event=financial_core_moved path=Scripts kind=script_payment amount=100 core_transaction=", StringComparison.Ordinal));
            Assert.Equal((200, "already_processed"), await Pay(100, "pay-request-0001")); Assert.Equal((1_000L, 1_000L), await Balance(Bia)); // the island asked twice: once
            Assert.Equal((409, "insufficient_balance"), await Pay(5_000, "pay-request-0002")); Assert.Equal((1_000L, 1_000L), await Balance(Bia));
            Assert.Equal((200, "completed"), await PayOut(60, "payout-request-01"));
            Assert.Equal((40L, 40L), await Balance(Caio)); Assert.Equal((60L, 60L), await Balance(Davi));
            Assert.Contains(lines.All, l => l.StartsWith("event=financial_core_moved path=Scripts kind=script_payout amount=60 core_transaction=", StringComparison.Ordinal));
            Assert.Equal((409, "over_payment_limit"), await PayOut(90, "payout-request-02")); // Caio's authorization, still checked by the API
            Assert.Equal((409, "insufficient_balance"), await PayOut(50, "payout-request-03")); Assert.Equal((40L, 40L), await Balance(Caio));
            await using (var db = Open())
            {
                var paid = await db.LedgerTransactions.Where(t => t.Type == "script_payment" || t.Type == "script_payout").Select(t => t.Id).ToListAsync();
                Assert.Equal(2, paid.Count); Assert.Equal(2, await db.CoreMirror.CountAsync(m => paid.Contains(m.TransactionId) && m.Status == FinancialCoreMirror.Native));
                Assert.Equal(1, await db.PropertyNotices.CountAsync(n => n.UserId == Davi && n.Kind == "payment_received"));
            }
            await AssertBooksAgree();

            // the path turned off: the API's own ledger as before, and the copy brings it to the Core
            var off = new ConfigurationBuilder().AddInMemoryCollection(settings.Where(kv => kv.Key != "FinancialCore:Paths:Transfer")).Build();
            await using (var db = Open()) Assert.Equal((200, (string?)null), await Result(await EconomyEndpoints.TransferAsync(new TransferRequest(Bia, 50, "transfer-0005"), As(Ana, services), db, off, clock, default)));
            Assert.Equal((200L, 250L), await Balance(Ana)); // the Core has not been told yet
            await AssertBooksAgree(); Assert.Equal((200L, 200L), await Balance(Ana));

            // the Core out of reach: the transfer is refused and nothing moves in the API
            await app.StopAsync();
            Assert.Equal((503, "core_unavailable"), await Send(Ana, Bia, 10, "transfer-0006"));
            await using (var db = Open()) Assert.Equal(200, await db.Wallets.Where(w => w.UserId == Ana).Select(w => w.AvailableCoins).SingleAsync());
            Assert.Equal((503, "core_unavailable"), await Adjust(10, "adjust-0005"));
            Assert.Equal((503, "core_unavailable"), await Pay(10, "pay-request-0003"));
            Assert.Contains(lines.All, l => l == "event=financial_core_refused path=Adjust kind=issuance amount=10 error=unreachable");
            Assert.DoesNotContain(lines.All, l => l.Contains(Ana.ToString()) || l.Contains(Bia.ToString()) || l.Contains("ana") || l.Contains("bia")); // no person in the log
            await using (var db = Open()) Assert.Equal(1_050, await db.Wallets.Where(w => w.UserId == Bia).Select(w => w.AvailableCoins).SingleAsync());
        }
        finally
        {
            await app.DisposeAsync(); Directory.Delete(dir, true); NpgsqlConnection.ClearAllPools();
            await using var connection = new NpgsqlConnection(admin); await connection.OpenAsync(); await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{apiName}\" WITH (FORCE)", connection); await command.ExecuteNonQueryAsync();
        }
    }

    private static async Task<(int Status, string? Answer)> ScriptResult(IResult result)
    {
        var http = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider() }; http.Response.Body = new MemoryStream();
        await result.ExecuteAsync(http); http.Response.Body.Position = 0;
        using var doc = System.Text.Json.JsonDocument.Parse(await new StreamReader(http.Response.Body).ReadToEndAsync());
        var root = doc.RootElement; var error = root.TryGetProperty("error", out var e) && e.ValueKind == System.Text.Json.JsonValueKind.String ? e.GetString() : null;
        return (http.Response.StatusCode, error ?? (root.TryGetProperty("status", out var st) ? st.GetString() : null));
    }

    /// <summary>Keeps the lines of the money paths' log.</summary>
    private sealed class Lines : Microsoft.Extensions.Logging.ILoggerProvider, Microsoft.Extensions.Logging.ILogger
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<string> _lines = new();
        public string[] All => [.. _lines];
        public Microsoft.Extensions.Logging.ILogger CreateLogger(string category) => category.EndsWith(nameof(FinancialCorePaths), StringComparison.Ordinal) ? this : Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel level) => true;
        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel level, Microsoft.Extensions.Logging.EventId id, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => _lines.Enqueue(formatter(state, exception));
        public void Dispose() { }
    }

    [Fact]
    public void APathMovesToTheCoreOnlyWhenItIsAskedForAndTheCopyIsRunning()
    {
        static IConfiguration Config(params (string, string)[] values) => new ConfigurationBuilder().AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Item1, v.Item2))).Build();
        var unconfigured = new FinancialCoreClient(Config());
        Assert.False(FinancialCorePaths.UsesCore(Config(("FinancialCore:Paths:Transfer", "core"), ("FinancialCore:Mirror:Enabled", "true")), unconfigured, FinancialCorePaths.Transfer)); // no Core
        Assert.False(FinancialCorePaths.UsesCore(Config(("FinancialCore:Paths:Transfer", "core")), null, FinancialCorePaths.Transfer));
    }
}
