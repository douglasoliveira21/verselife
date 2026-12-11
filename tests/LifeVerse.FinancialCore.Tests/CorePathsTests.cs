using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Sockets;
using System.Security.Claims;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Economy;
using LifeVerse.Api.Modules.Scripting;
using LifeVerse.Api.Modules.Worlds;
using LifeVerse.Api.Modules.Platform;
using LifeVerse.Api.Modules.Land;
using LifeVerse.Api.Modules.Groups;
using TransferRequest = LifeVerse.Api.Modules.Economy.TransferRequest;
using System.Text.Json;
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
    public async Task EveryPathThroughTheCoreMovesTheMoneyThereAndTheTwoBooksStillAgree()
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
                ["FinancialCore:Mirror:Enabled"] = "true", ["FinancialCore:Paths:Transfer"] = "core", ["FinancialCore:Paths:Adjust"] = "core", ["FinancialCore:Paths:Scripts"] = "core", ["FinancialCore:Paths:Market"] = "core", ["FinancialCore:Paths:Land"] = "core", ["FinancialCore:Paths:Groups"] = "core", ["FinancialCore:Paths:Coins"] = "core", ["FinancialCore:Reads:Balance"] = "core", ["IslandServer:SharedKey"] = IslandKey,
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
            Guid server, script, sold, praca;
            await using (var db = Open())
            {
                var island = new Island { Id = Guid.NewGuid(), OwnerUserId = Caio, Name = "Praça", Slug = "praca", IsPublic = true, Size = 400 }; db.Islands.Add(island); await db.SaveChangesAsync(); praca = island.Id;
                server = Guid.NewGuid(); db.ServerInstances.Add(new ServerInstance { Id = server, IslandId = island.Id, Hostname = "h", Port = 1, Status = "running", StartedAt = now, LastHeartbeatAt = now });
                var obj = new BuildObject { Id = Guid.NewGuid(), IslandId = island.Id, CreatorUserId = Caio, OwnerUserId = Caio, Name = "Caça-níquel", PrimitiveType = "cube" }; db.BuildObjects.Add(obj); await db.SaveChangesAsync(); sold = obj.Id;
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

            // paths 2 and 3, purchases: in the marketplace (Davi sells) and of an object in the world (Caio sells the machine); the buyer pays the seller and the platform's fee in one movement
            Guid product;
            await using (var db = Open())
            {
                var asset = new Asset { Id = Guid.NewGuid(), OwnerUserId = Davi, CreatorUserId = Davi, Name = "Cadeira", Category = "furniture", CreatedAt = now, UpdatedAt = now }; db.Assets.Add(asset);
                product = Guid.NewGuid(); db.MarketplaceProducts.Add(new MarketplaceProduct { Id = product, SellerUserId = Davi, AssetId = asset.Id, Name = "Cadeira", Description = "d", Category = "x", PriceCoins = 40, Status = "active", Version = 1, CreatedAt = now, UpdatedAt = now });
                await db.SaveChangesAsync();
            }
            async Task<(int, string?)> Buy(Guid buyer, string key) { await using var db = Open(); return await Result(await EconomyEndpoints.PurchaseAsync(product, new PurchaseRequest(key), As(buyer, services), db, clock, default)); }
            var (bia0, davi0) = (await Balance(Bia), await Balance(Davi)); var marketFee = EconomyFees.Of(40, EconomyFees.MarketplaceBps);
            Assert.Equal((200, (string?)null), await Buy(Bia, "market-buy-0001"));
            Assert.Equal((bia0.Api - 40, bia0.Core - 40), await Balance(Bia)); Assert.Equal((davi0.Api + 40 - marketFee, davi0.Core + 40 - marketFee), await Balance(Davi));
            Assert.Contains(lines.All, l => l.StartsWith("event=financial_core_moved path=Market kind=marketplace_purchase amount=40 core_transaction=", StringComparison.Ordinal));
            Assert.Equal((200, (string?)null), await Buy(Bia, "market-buy-0001")); Assert.Equal((bia0.Api - 40, bia0.Core - 40), await Balance(Bia)); // the same key: the same order, nothing charged again
            await using (var db = Open()) Assert.Equal(1, await db.InventoryItems.CountAsync(i => i.OwnerUserId == Bia && i.DisplayName == "Cadeira"));
            await AssertBooksAgree();

            async Task<(int Status, string? Code)> Build(Guid actor, string operation, string properties, Guid[]? ids = null, Guid? id = null)
            {
                await using var db = Open();
                var result = await BuildOperations.ApplyAsync(server, new ServerBuildOperationRequest(actor, operation, id, null, 0, ids, null, 0, 0, 0, null, null, JsonDocument.Parse(properties).RootElement.Clone()), db, null!, clock, default, services);
                var body = JsonSerializer.SerializeToElement((result as IValueHttpResult)?.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
                return ((result as IStatusCodeHttpResult)?.StatusCode ?? 200, body.ValueKind == JsonValueKind.Object && body.TryGetProperty("code", out var c) ? c.GetString() : null);
            }
            Assert.Equal(200, (await Build(Caio, "properties", "{\"saleType\":\"original\",\"salePrice\":100}", ids: [sold])).Status);
            var (ana0, caio0) = (await Balance(Ana), await Balance(Caio)); var objectFee = EconomyFees.Of(100, EconomyFees.ObjectSaleBps);
            Assert.Equal((409, "insufficient_balance"), await Build(Davi, "buy", "{\"idempotencyKey\":\"objbuy-key-0001\",\"expectedPrice\":100}", id: sold)); // Davi has not got 100: the API says no before the Core
            Assert.Equal((200, (string?)null), await Build(Ana, "buy", "{\"idempotencyKey\":\"objbuy-key-0002\",\"expectedPrice\":100}", id: sold));
            Assert.Equal((ana0.Api - 100, ana0.Core - 100), await Balance(Ana)); Assert.Equal((caio0.Api + 100 - objectFee, caio0.Core + 100 - objectFee), await Balance(Caio));
            Assert.Contains(lines.All, l => l.StartsWith("event=financial_core_moved path=Market kind=object_purchase amount=100 core_transaction=", StringComparison.Ordinal));
            await using (var db = Open())
            {
                Assert.Equal(Ana, await db.BuildObjects.Where(o => o.Id == sold).Select(o => o.OwnerUserId).SingleAsync());
                var bought = await db.LedgerTransactions.Where(t => t.Type == "marketplace_purchase" || t.Type == "object_purchase").Select(t => t.Id).ToListAsync();
                Assert.Equal(2, bought.Count); Assert.Equal(2, await db.CoreMirror.CountAsync(m => bought.Contains(m.TransactionId) && m.Status == FinancialCoreMirror.Native));
            }
            await AssertBooksAgree();

            // a purchase the API could not write after the Core made it is given back in the Core, and the same key can never bring it back as a free item
            var before = (await Balance(Bia), await Balance(Davi));
            var attempt = Guid.NewGuid(); var seller = new FinancialCoreClient.Account("user", Davi);
            var first = await FinancialCorePaths.PurchaseAsync(services, core, clock, "market:lost-0001", attempt, Bia, seller, 38, 2, "marketplace_purchase", default); Assert.Null(first.Error);
            await FinancialCorePaths.UndoPurchaseAsync(services, core, "market:lost-0001", Bia, seller, 38, 2, "marketplace_purchase");
            Assert.Equal(before, (await Balance(Bia), await Balance(Davi)));
            Assert.Contains(lines.All, l => l.StartsWith("event=financial_core_undone path=Market kind=marketplace_purchase leg=seller amount=38 core_transaction=", StringComparison.Ordinal));
            var again = await FinancialCorePaths.PurchaseAsync(services, core, clock, "market:lost-0001", Guid.NewGuid(), Bia, seller, 38, 2, "marketplace_purchase", default);
            Assert.Equal("idempotency_conflict", again.Error); Assert.Equal(before, (await Balance(Bia), await Balance(Davi)));

            // paths 9 to 11, land, islands and hosting: the context comes from the services (as in the app), so its saves find the Core; holds, payouts, deposits and the plan all move there first
            async Task<CommerceResult> Land(Func<LifeVerseDbContext, Task<CommerceResult>> operation) { using var scope = services.CreateScope(); return await operation(scope.ServiceProvider.GetRequiredService<LifeVerseDbContext>()); }
            var (bia1, caio1) = (await Balance(Bia), await Balance(Caio));
            Assert.True((await Land(db => IslandCommerce.OfferForSaleAsync(db, praca, Caio, new SaleOffer(300, null, "Praça", false), clock, default))).Ok);
            Assert.Equal("insufficient_balance", (await Land(db => IslandCommerce.BuyAsync(db, null, praca, Davi, "island-buy-0001", 300, clock, default))).Error); // the API's own check, before the Core
            var bought1 = await Land(db => IslandCommerce.BuyAsync(db, null, praca, Bia, "island-buy-0002", 300, clock, default)); Assert.True(bought1.Ok, bought1.Error);
            Assert.Equal((bia1.Api - 300, bia1.Core - 300), await Balance(Bia)); Assert.Equal((caio1.Api + 300, caio1.Core + 300), await Balance(Caio));
            Assert.Contains(lines.All, l => l.StartsWith("event=financial_core_moved path=Land kind=island_sale_hold amount=300 core_transaction=", StringComparison.Ordinal));
            Assert.Contains(lines.All, l => l.StartsWith("event=financial_core_moved path=Land kind=island_sale amount=300 core_transaction=", StringComparison.Ordinal));
            Assert.True((await Land(db => IslandCommerce.BuyAsync(db, null, praca, Bia, "island-buy-0002", 300, clock, default))).Ok); Assert.Equal((bia1.Api - 300, bia1.Core - 300), await Balance(Bia)); // the same key: done once
            await AssertBooksAgree();

            Assert.True((await Land(db => IslandCommerce.OfferForRentAsync(db, praca, Bia, new RentOffer(50, 10, 1, 6, 20, 2, false), clock, default))).Ok);
            var (bia2, davi2) = (await Balance(Bia), await Balance(Davi));
            var rented = await Land(db => IslandCommerce.RentAsync(db, praca, Davi, 1, "island-rent-0001", 50, clock, default)); Assert.True(rented.Ok, rented.Error);
            Assert.Equal((davi2.Api - 70, davi2.Core - 70), await Balance(Davi)); Assert.Equal((bia2.Api + 50, bia2.Core + 50), await Balance(Bia)); // the rent to the landlord, the deposit kept apart
            Guid lease; await using (var db = Open()) lease = await db.IslandLeases.Where(l => l.IslandId == praca && l.TenantUserId == Davi).Select(l => l.Id).SingleAsync();
            Assert.True((await Land(db => IslandCommerce.EndAsync(db, null, lease, Davi, clock, default))).Ok);
            Assert.Equal((davi2.Api - 50, davi2.Core - 50), await Balance(Davi)); // the deposit came back
            Assert.Contains(lines.All, l => l.StartsWith("event=financial_core_moved path=Land kind=island_deposit_refund amount=20 core_transaction=", StringComparison.Ordinal));
            await AssertBooksAgree();

            var plan = new IslandRentalPlan { Id = Guid.NewGuid(), Name = "Básico", PriceCoins = 100, DurationDays = 30, MaxSize = 256, MaxObjects = 5000, MaxPlayers = 30, IsActive = true };
            await using (var db = Open()) { db.IslandRentalPlans.Add(plan); await db.SaveChangesAsync(); }
            var bia3 = await Balance(Bia);
            var hosted = await Land(db => IslandHosting.SubscribeAsync(db, praca, Bia, plan.Id, "hosting-0001", clock, default)); Assert.True(hosted.Ok, hosted.Error);
            Assert.Equal((bia3.Api - 100, bia3.Core - 100), await Balance(Bia));
            Assert.Contains(lines.All, l => l.StartsWith("event=financial_core_moved path=Land kind=island_rental amount=100 core_transaction=", StringComparison.Ordinal));
            await using (var db = Open())
            {
                var land = await db.LedgerTransactions.Where(t => t.Type.StartsWith("island_")).Select(t => t.Id).ToListAsync();
                Assert.Equal(6, land.Count); Assert.Equal(6, await db.CoreMirror.CountAsync(m => land.Contains(m.TransactionId) && m.Status == FinancialCoreMirror.Native)); // sale hold and sale, rental hold and rental, the deposit back, the plan
                Assert.Equal(0, await db.PaymentHolds.CountAsync(h => h.Status == "held"));
            }
            await AssertBooksAgree();

            // path 12, a group's chest: Caio founds a group, puts coins in and takes some out; the chest is the group's own account in the Core
            async Task<GroupResult> Group(Func<LifeVerseDbContext, Task<GroupResult>> operation) { using var scope = services.CreateScope(); return await operation(scope.ServiceProvider.GetRequiredService<LifeVerseDbContext>()); }
            var founded = await Group(db => GroupService.CreateAsync(db, Caio, new GroupProfileRequest("Os Comerciantes", "", null, null, null, null, null, null, null), clock.GetUtcNow(), default)); Assert.True(founded.Ok, founded.Error);
            var group = JsonSerializer.SerializeToElement(founded.Data).GetProperty("id").GetGuid();
            async Task<long> CoreChest() => (await core.BalanceAsync(new("group", group), default)).Body.GetProperty("balance").GetInt64();
            var caio4 = await Balance(Caio);
            var given = await Group(db => GroupService.ContributeAsync(db, Caio, group, 100, "caixa", "chest-in-0001", clock.GetUtcNow(), null, default)); Assert.True(given.Ok, given.Error);
            Assert.Equal((caio4.Api - 100, caio4.Core - 100), await Balance(Caio)); Assert.Equal(100, await CoreChest());
            Assert.Contains(lines.All, l => l.StartsWith("event=financial_core_moved path=Groups kind=group_contribution amount=100 core_transaction=", StringComparison.Ordinal));
            Assert.True((await Group(db => GroupService.ContributeAsync(db, Caio, group, 100, "caixa", "chest-in-0001", clock.GetUtcNow(), null, default))).Ok); Assert.Equal(100, await CoreChest()); // the same key: once
            var taken = await Group(db => GroupService.WithdrawAsync(db, Caio, group, 30, null, "reembolso", "chest-out-0001", clock.GetUtcNow(), null, default)); Assert.True(taken.Ok, taken.Error);
            Assert.Equal((caio4.Api - 70, caio4.Core - 70), await Balance(Caio)); Assert.Equal(70, await CoreChest());
            Assert.Contains(lines.All, l => l.StartsWith("event=financial_core_moved path=Groups kind=group_withdrawal amount=30 core_transaction=", StringComparison.Ordinal));
            Assert.Equal("insufficient_funds", (await Group(db => GroupService.WithdrawAsync(db, Caio, group, 500, null, "reembolso", "chest-out-0002", clock.GetUtcNow(), null, default))).Error); // the API's own check of the chest
            await using (var db = Open())
            {
                var chest = await db.LedgerTransactions.Where(t => t.Type.StartsWith("group_")).Select(t => t.Id).ToListAsync();
                Assert.Equal(2, chest.Count); Assert.Equal(2, await db.CoreMirror.CountAsync(m => chest.Contains(m.TransactionId) && m.Status == FinancialCoreMirror.Native));
                Assert.Equal(70, await db.GroupTreasuries.Where(t => t.GroupId == group).Select(t => t.Balance).SingleAsync());
            }
            await AssertBooksAgree();

            // the reads: a balance comes from the Core; coins bought a moment ago by a path the API still owns are copied at once when the two numbers differ
            async Task<long> ApiCoins(Guid user) { await using var db = Open(); return await db.Wallets.Where(w => w.UserId == user).Select(w => w.AvailableCoins).SingleAsync(); }
            Assert.Equal(new FinancialCorePaths.BalanceRead(await ApiCoins(Bia), "core"), await FinancialCorePaths.BalanceAsync(services, Bia, await ApiCoins(Bia), default));
            await using (var db = Open())
            {
                var wallet = await db.Wallets.SingleAsync(w => w.UserId == Davi); wallet.AvailableCoins += 500; wallet.UpdatedAt = clock.GetUtcNow();
                var bought = new LedgerTransaction { Id = Guid.NewGuid(), IdempotencyKey = "coins-davi-1", Type = "coin_purchase", Status = "completed", Amount = 500, InitiatorUserId = Davi, CreatedAt = clock.GetUtcNow(), CompletedAt = clock.GetUtcNow() };
                db.LedgerTransactions.Add(bought); await LifeVerse.Api.Modules.Economy.Ledger.IssueAsync(db, bought, Davi, 500, clock.GetUtcNow(), default); await db.SaveChangesAsync();
            }
            var davi5 = await ApiCoins(Davi); Assert.NotEqual(davi5, (await Balance(Davi)).Core); // the Core has not been told yet
            Assert.Equal(new FinancialCorePaths.BalanceRead(davi5, "core"), await FinancialCorePaths.BalanceAsync(services, Davi, davi5, default)); // copied at once, then read from the Core
            Assert.Equal((davi5, davi5), await Balance(Davi));
            Assert.DoesNotContain(lines.All, l => l.StartsWith("event=financial_core_read_differs", StringComparison.Ordinal));
            var readsOff = new ServiceCollection().AddSingleton(core).AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings.Where(kv => kv.Key != "FinancialCore:Reads:Balance")).Build()).BuildServiceProvider();
            Assert.Equal(new FinancialCorePaths.BalanceRead(123, "api"), await FinancialCorePaths.BalanceAsync(readsOff, Davi, 123, default)); // the reads off: the API's number, the Core not asked
            await AssertBooksAgree();

            // paths 4 and 5, buying VerseCoin and its refund: the coins are created (an issuance) and destroyed (a burn) in the Core; a webhook sent again changes nothing
            var gateway = new TestPaymentProvider(); var pack = CoinPackages.Defaults.Single(p => p.Id == "intermediario");
            async Task<CoinOrder> NewOrder(Guid user, string key) { using var scope = services.CreateScope(); return (await CoinPurchases.CreateAsync(scope.ServiceProvider.GetRequiredService<LifeVerseDbContext>(), gateway, user, pack, "pix", key, clock.GetUtcNow(), default)).Order; }
            async Task<PaymentOutcome> Hook(CoinOrder order, string status) { using var scope = services.CreateScope(); return await CoinPurchases.ApplyAsync(scope.ServiceProvider.GetRequiredService<LifeVerseDbContext>(), gateway, new WebhookEvent(order.ProviderRef!, status, order.PriceCents), clock.GetUtcNow(), default); }
            var ana6 = await Balance(Ana); var order1 = await NewOrder(Ana, "order-ana-0001");
            Assert.Equal(PaymentOutcome.Credited, await Hook(order1, "paid"));
            Assert.Equal((ana6.Api + pack.TotalCoins, ana6.Core + pack.TotalCoins), await Balance(Ana));
            Assert.Contains(lines.All, l => l.StartsWith($"event=financial_core_moved path=Coins kind=coin_purchase amount={pack.TotalCoins} core_transaction=", StringComparison.Ordinal));
            Assert.Equal(PaymentOutcome.AlreadyApplied, await Hook(order1, "paid")); Assert.Equal((ana6.Api + pack.TotalCoins, ana6.Core + pack.TotalCoins), await Balance(Ana)); // the gateway sent it twice: once
            Assert.Equal(PaymentOutcome.Refunded, await Hook(order1, "refunded"));
            Assert.Equal((ana6.Api, ana6.Core), await Balance(Ana));
            Assert.Contains(lines.All, l => l.StartsWith($"event=financial_core_moved path=Coins kind=coin_refund amount={pack.TotalCoins} core_transaction=", StringComparison.Ordinal));
            // the Core created the coins but the API's answer was lost: the webhook comes again, the Core gives the same issuance back (no new coins) and the API writes it
            var davi6 = await Balance(Davi); var order2 = await NewOrder(Davi, "order-davi-0001");
            Assert.True((await core.IssueAsync($"api:coin-order:{order2.Id}", new("user", Davi), pack.TotalCoins, "coin_purchase api", Davi, null, default)).Ok);
            Assert.Equal(PaymentOutcome.Credited, await Hook(order2, "paid"));
            Assert.Equal((davi6.Api + pack.TotalCoins, davi6.Core + pack.TotalCoins), await Balance(Davi));
            await using (var db = Open())
            {
                var coins = await db.LedgerTransactions.Where(t => t.Type == "coin_purchase" && t.IdempotencyKey.StartsWith("coin-order:") || t.Type == "coin_refund").Select(t => t.Id).ToListAsync();
                Assert.Equal(3, coins.Count); Assert.Equal(3, await db.CoreMirror.CountAsync(m => coins.Contains(m.TransactionId) && m.Status == FinancialCoreMirror.Native));
            }
            await AssertBooksAgree();

            // the path turned off: the API's own ledger as before, and the copy brings it to the Core
            var off = new ConfigurationBuilder().AddInMemoryCollection(settings.Where(kv => kv.Key != "FinancialCore:Paths:Transfer")).Build();
            await using (var db = Open()) Assert.Equal((200, (string?)null), await Result(await EconomyEndpoints.TransferAsync(new TransferRequest(Bia, 50, "transfer-0005"), As(Ana, services), db, off, clock, default)));
            Assert.Equal((100L, 150L), await Balance(Ana)); // the Core has not been told yet
            await AssertBooksAgree(); Assert.Equal((100L, 100L), await Balance(Ana));

            // the Core out of reach: the transfer is refused and nothing moves in the API
            await app.StopAsync();
            Assert.Equal((503, "core_unavailable"), await Send(Ana, Bia, 10, "transfer-0006"));
            await using (var db = Open()) Assert.Equal(100, await db.Wallets.Where(w => w.UserId == Ana).Select(w => w.AvailableCoins).SingleAsync());
            Assert.Equal((503, "core_unavailable"), await Adjust(10, "adjust-0005"));
            Assert.Equal((503, "core_unavailable"), await Pay(10, "pay-request-0003"));
            Assert.Equal((503, "core_unavailable"), await Buy(Ana, "market-buy-0002"));
            await using (var db = Open()) Assert.Equal(0, await db.InventoryItems.CountAsync(i => i.OwnerUserId == Ana && i.DisplayName == "Cadeira")); // nothing delivered
            Assert.True((await Land(db => IslandCommerce.OfferForRentAsync(db, praca, Bia, new RentOffer(50, 10, 1, 6, 20, 2, false), clock, default))).Ok); // no money moves in an offer
            Assert.Equal(new FinancialCorePaths.BalanceRead(77, "api_fallback"), await FinancialCorePaths.BalanceAsync(services, Bia, 77, default)); // the Core out of reach: the API's number, marked
            Assert.Contains(lines.All, l => l == "event=financial_core_read_unavailable");
            var order3 = await NewOrder(Ana, "order-ana-0002");
            Assert.Equal(PaymentOutcome.TryLater, await Hook(order3, "paid")); // the gateway is asked to send it again
            await using (var db = Open()) Assert.Equal("pending", await db.CoinOrders.Where(o => o.Id == order3.Id).Select(o => o.Status).SingleAsync());
            var chestIn = await Group(db => GroupService.ContributeAsync(db, Caio, group, 10, "caixa", "chest-in-0002", clock.GetUtcNow(), null, default));
            Assert.Equal("core_unavailable", chestIn.Error); Assert.Equal(503, ((IStatusCodeHttpResult)GroupEndpoints.Answer(chestIn)).StatusCode);
            await using (var db = Open()) Assert.Equal(70, await db.GroupTreasuries.Where(t => t.GroupId == group).Select(t => t.Balance).SingleAsync());
            var renting = await Land(db => IslandCommerce.RentAsync(db, praca, Ana, 1, "island-rent-0002", 50, clock, default));
            Assert.Equal("core_unavailable", renting.Error); Assert.Equal(503, ((IStatusCodeHttpResult)LandEndpoints.Answer(renting)).StatusCode);
            await using (var db = Open()) { Assert.Equal(0, await db.PaymentHolds.CountAsync(h => h.PayerUserId == Ana)); Assert.Equal(0, await db.IslandLeases.CountAsync(l => l.TenantUserId == Ana)); } // nothing held, nothing rented
            Assert.Contains(lines.All, l => l == "event=financial_core_refused path=Adjust kind=issuance amount=10 error=unreachable");
            Assert.DoesNotContain(lines.All, l => l.Contains(Ana.ToString()) || l.Contains(Bia.ToString()) || l.Contains("ana") || l.Contains("bia")); // no person in the log
            await using (var db = Open()) Assert.Equal(660, await db.Wallets.Where(w => w.UserId == Bia).Select(w => w.AvailableCoins).SingleAsync());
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
