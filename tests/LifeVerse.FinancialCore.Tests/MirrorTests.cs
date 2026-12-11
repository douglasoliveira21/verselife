using System.Net;
using System.Net.Sockets;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Economy;
using LifeVerse.FinancialCore.Ledger;
using LifeVerse.FinancialCore.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;
using CoreAccount = LifeVerse.FinancialCore.Ledger.AccountRef;

namespace LifeVerse.FinancialCore.Tests;

/// <summary>
/// Phase 7a: the API still owns the money and its ledger is copied to the Core, transaction by transaction, as it is.
/// The copy must give the Core the same balances, never write a transaction twice, and stop (not skip) at one the Core cannot take.
/// </summary>
public sealed class MirrorTests
{
    private static readonly Guid Ana = Guid.Parse("a0000000-0000-0000-0000-00000000000a"), Bia = Guid.Parse("b0000000-0000-0000-0000-00000000000b");

    private static MirrorRequest Copy(string key, params MirrorEntry[] entries) => new(key, "marketplace_purchase", Guid.NewGuid(), DateTimeOffset.UnixEpoch, entries);
    private static MirrorEntry Debit(CoreAccount a, long amount) => new(a, amount, 0);
    private static MirrorEntry Credit(CoreAccount a, long amount) => new(a, 0, amount);
    private static CoreAccount User(Guid id) => new(AccountTypes.User, id);
    private static readonly CoreAccount Opening = new(AccountTypes.Opening, Guid.Empty), Fees = new(AccountTypes.Escrow, FinancialCoreMirror.NameGuid("api:platform_revenue"));

    private static async Task<long> Balance(CoreDatabase d, CoreAccount a) { await using var c = d.Context(); return (await d.Ledger(c).BalanceAsync(a, default)).Balance; }
    private static async Task<CoreAnswer> Mirror(CoreDatabase d, MirrorRequest r) { await using var c = d.Context(); return await d.Ledger(c).MirrorAsync("lifeverse-api", r, "test", default); }

    [PostgresFact]
    public async Task ACopiedMovementIsWrittenAsItIsOnceAndOnlyIfTheBooksAllowIt()
    {
        await using var d = await CoreDatabase.CreateAsync();

        // the opening entries of phase 1 (the opening account may go below zero), then a purchase with a fee: three lines in one transaction
        Assert.Equal(200, (await Mirror(d, Copy("api:1", Debit(Opening, 500), Credit(User(Ana), 500)))).Status);
        var sale = Copy("api:2", Debit(User(Ana), 100), Credit(User(Bia), 90), Credit(Fees, 10));
        var first = await Mirror(d, sale); Assert.Equal(200, first.Status);
        Assert.Equal((400L, 90L, 10L, -500L), (await Balance(d, User(Ana)), await Balance(d, User(Bia)), await Balance(d, Fees), await Balance(d, Opening)));

        // the same copy again (a lost answer, a restart): the same answer, nothing written twice; the same key with other lines is refused
        var again = await Mirror(d, sale); Assert.Equal(first.Body.GetProperty("transactionId").GetGuid(), again.Body.GetProperty("transactionId").GetGuid());
        Assert.Equal("idempotency_conflict", (await Mirror(d, sale with { Entries = [Debit(User(Ana), 100), Credit(User(Bia), 100)] })).Body.GetProperty("error").GetString());
        Assert.Equal(400, await Balance(d, User(Ana)));

        // what the books cannot take: below zero, unbalanced, both sides on one line, a hold account, a platform account with an owner
        Assert.Equal("insufficient_funds", (await Mirror(d, Copy("api:3", Debit(User(Bia), 91), Credit(User(Ana), 91)))).Body.GetProperty("error").GetString());
        Assert.Equal("unbalanced", (await Mirror(d, Copy("api:4", Debit(User(Ana), 10), Credit(User(Bia), 9)))).Body.GetProperty("error").GetString());
        Assert.Equal("invalid_entries", (await Mirror(d, Copy("api:5", new MirrorEntry(User(Ana), 5, 5), Credit(User(Bia), 0)))).Body.GetProperty("error").GetString());
        Assert.Equal("invalid_account", (await Mirror(d, Copy("api:6", Debit(User(Ana), 5), Credit(new CoreAccount(AccountTypes.Hold, Guid.Empty), 5)))).Body.GetProperty("error").GetString());
        Assert.Equal("invalid_account", (await Mirror(d, Copy("api:7", Debit(User(Ana), 5), Credit(new CoreAccount(AccountTypes.Issuance, Ana), 5)))).Body.GetProperty("error").GetString());
        Assert.Equal((400L, 90L), (await Balance(d, User(Ana)), await Balance(d, User(Bia))));

        // a refusal is not kept: the same key with a movement the books allow goes through
        Assert.Equal(200, (await Mirror(d, Copy("api:3", Debit(User(Bia), 90), Credit(User(Ana), 90)))).Status);

        // once the money moves to the Core for good, copies are refused
        d.Options.AcceptMirror = false;
        Assert.Equal("mirror_closed", (await Mirror(d, Copy("api:8", Debit(User(Ana), 1), Credit(User(Bia), 1)))).Body.GetProperty("error").GetString());
        d.Options.AcceptMirror = true;

        // the books of the Core still close, and the list of accounts comes in pages
        await using (var c = d.Context())
        {
            var books = System.Text.Json.JsonSerializer.SerializeToElement(await d.Ledger(c).ReconcileAsync(default), new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
            Assert.True(books.GetProperty("ok").GetBoolean());
            var page1 = await d.Ledger(c).AccountsAsync(null, 2, default); var page2 = await d.Ledger(c).AccountsAsync(page1[^1].Id, 2, default);
            Assert.Equal(2, page1.Count); Assert.Equal(2, page2.Count); Assert.Empty(page1.Select(a => a.Id).Intersect(page2.Select(a => a.Id)));
            Assert.Empty(await d.Ledger(c).AccountsAsync(page2[^1].Id, 2, default));
        }
    }

    // ---- the whole copy: the API's own database, the real Core on real ports, the API's gateway with its certificate --------------------------

    private static int FreePort() { var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); var p = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); return p; }

    private static async Task<(string Name, DbContextOptions<LifeVerseDbContext> Options)> ApiDatabaseAsync()
    {
        var admin = Environment.GetEnvironmentVariable("LIFEVERSE_TEST_PG")!; var name = "lifeverse_m_" + Guid.NewGuid().ToString("N")[..12];
        await using (var connection = new NpgsqlConnection(admin)) { await connection.OpenAsync(); await using var command = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", connection); await command.ExecuteNonQueryAsync(); }
        var options = new DbContextOptionsBuilder<LifeVerseDbContext>().UseNpgsql(new NpgsqlConnectionStringBuilder(admin) { Database = name }.ConnectionString).Options;
        await using var db = new LifeVerseDbContext(options); await db.Database.MigrateAsync(); return (name, options);
    }

    private static async Task DropAsync(string name)
    {
        NpgsqlConnection.ClearAllPools();
        await using var connection = new NpgsqlConnection(Environment.GetEnvironmentVariable("LIFEVERSE_TEST_PG")!); await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)", connection); await command.ExecuteNonQueryAsync();
    }

    /// <summary>A transaction of the API's ledger, written the way its paths write them: the transaction and its balanced entries.</summary>
    private static async Task<Guid> PostAsync(LifeVerseDbContext db, string type, DateTimeOffset at, params (LedgerAccount Account, long Debit, long Credit)[] lines)
    {
        var tx = new LedgerTransaction { Id = Guid.NewGuid(), IdempotencyKey = Guid.NewGuid().ToString("N"), Type = type, Status = "completed", Amount = lines.Sum(l => l.Debit), CreatedAt = at, CompletedAt = at };
        db.LedgerTransactions.Add(tx);
        foreach (var (account, debit, credit) in lines) db.LedgerEntries.Add(new LedgerEntry { Id = Guid.NewGuid(), TransactionId = tx.Id, AccountId = account.Id, Debit = debit, Credit = credit, CreatedAt = at });
        await db.SaveChangesAsync(); return tx.Id;
    }

    [PostgresFact]
    public async Task TheWholeLedgerOfTheApiIsCopiedInOrderAndTheTwoBooksAgree()
    {
        await using var d = await CoreDatabase.CreateAsync(); var (apiName, apiOptions) = await ApiDatabaseAsync();
        var dir = Path.Combine(Path.GetTempPath(), "lv-fin-" + Guid.NewGuid().ToString("N")); Certificates.Make(dir, "senha", ["localhost"], ["lifeverse-api"]);
        var port = FreePort();
        var app = CoreHost.Build([], b => b.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Financial"] = d.Connection, ["FinancialCore:Port"] = port.ToString(), ["FinancialCore:HealthPort"] = "0",
            ["FinancialCore:Tls:ClientAuthority"] = Path.Combine(dir, "ca.crt"), ["FinancialCore:Tls:ServerCertificate"] = Path.Combine(dir, "server.pfx"), ["FinancialCore:Tls:ServerCertificatePassword"] = "senha",
        }));
        await app.StartAsync();
        try
        {
            var core = new FinancialCoreClient(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["FinancialCore:Url"] = $"https://localhost:{port}", ["FinancialCore:AuthorityBase64"] = File.ReadAllText(Path.Combine(dir, "ca.crt.base64.txt")),
                ["FinancialCore:ClientCertificateBase64"] = File.ReadAllText(Path.Combine(dir, "lifeverse-api.pfx.base64.txt")), ["FinancialCore:ClientCertificatePassword"] = "senha",
            }).Build());
            var t0 = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero); var group = Guid.NewGuid();
            await using var db = new LifeVerseDbContext(apiOptions);
            foreach (var (id, n) in new[] { (Ana, "ana"), (Bia, "bia") })
                db.Users.Add(new User { Id = id, Username = n, NormalizedUsername = n.ToUpperInvariant(), Email = $"{n}@t.l", NormalizedEmail = $"{n}@T.L".ToUpperInvariant(), PasswordHash = "x", Status = "active", CreatedAt = t0, UpdatedAt = t0 });
            LedgerAccount Account(Guid? user, Guid? grp, string type) { var a = new LedgerAccount { Id = Guid.NewGuid(), UserId = user, GroupId = grp, AccountType = type, CreatedAt = t0 }; db.LedgerAccounts.Add(a); return a; }
            var ana = Account(Ana, null, "user"); var bia = Account(Bia, null, "user"); var chest = Account(null, group, "group_treasury");
            var opening = Account(null, null, "opening_balance"); var issuance = Account(null, null, "issuance"); var burn = Account(null, null, "burn");
            var landHold = Account(null, null, "land_hold"); var revenue = Account(null, null, "platform_revenue");
            await db.SaveChangesAsync();

            // the history, in the order it happened: an old purchase, the opening of phase 1, a VerseCoin purchase, a transfer, a land hold and its settlement with a fee,
            // a donation to a group chest, a refund (burn), and a transaction without entries
            await PostAsync(db, "marketplace_purchase", t0.AddDays(-1), (ana, 100, 0), (bia, 0, 100)); // paid with money that came in before phase 1 without entries:
            await PostAsync(db, "opening_balance", t0, (opening, 300, 0), (ana, 0, 300));                     // the opening of phase 1 makes up for it, but later
            await PostAsync(db, "coin_purchase", t0.AddMinutes(1), (issuance, 1_000, 0), (bia, 0, 1_000));
            await PostAsync(db, "user_transfer", t0.AddMinutes(2), (ana, 200, 0), (bia, 0, 200));
            await PostAsync(db, "land_hold", t0.AddMinutes(3), (bia, 500, 0), (landHold, 0, 500));
            await PostAsync(db, "land_purchase", t0.AddMinutes(4), (landHold, 500, 0), (ana, 0, 450), (revenue, 0, 50));
            await PostAsync(db, "group_donation", t0.AddMinutes(5), (ana, 100, 0), (chest, 0, 100));
            await PostAsync(db, "coin_refund", t0.AddMinutes(6), (bia, 300, 0), (burn, 0, 300));
            await PostAsync(db, "nothing_moved", t0.AddMinutes(7));
            var late = await PostAsync(db, "user_transfer", DateTimeOffset.UtcNow, (bia, 50, 0), (ana, 0, 50)); // just made: waits for the settle time

            // the first passes: the picture of every balance (the one made just now is left out), then nothing more to copy
            var now = DateTimeOffset.UtcNow; FinancialCoreMirror.PassResult pass;
            pass = await FinancialCoreMirror.PassAsync(db, core, now, TimeSpan.FromSeconds(30), 3, default);
            Assert.Null(pass.Error); Assert.Equal(6, pass.Snapshot); // ana, bia, the chest, burn, issuance, platform_revenue (land_hold is back at 0; opening is the other side)
            Assert.Equal(9, await db.CoreMirror.CountAsync(m => m.Status == FinancialCoreMirror.Snapshot)); // every transaction until the cut, the empty one too
            Assert.False(await db.CoreMirror.AnyAsync(m => m.TransactionId == late));
            pass = await FinancialCoreMirror.PassAsync(db, core, now, TimeSpan.FromSeconds(30), 3, default); Assert.Equal((0, 0, 0, (string?)null), (pass.Copied, pass.Empty, pass.Snapshot, pass.Error));

            var compared = await FinancialCoreMirror.CompareAsync(db, core, default);
            Assert.True(compared.Reachable); Assert.True(compared.InSync, string.Join("; ", compared.Differences));
            Assert.Equal(350, (await core.BalanceAsync(new("user", Ana), default)).Body.GetProperty("balance").GetInt64()); // −100 + 300 − 200 + 450 − 100
            Assert.Equal(500, (await core.BalanceAsync(new("user", Bia), default)).Body.GetProperty("balance").GetInt64()); // 100 + 1000 + 200 − 500 − 300
            Assert.Equal(50, (await core.BalanceAsync(new("escrow", FinancialCoreMirror.NameGuid("api:platform_revenue")), default)).Body.GetProperty("balance").GetInt64());
            Assert.Equal(100, (await core.BalanceAsync(new("group", group), default)).Body.GetProperty("balance").GetInt64());
            Assert.True((await core.ReconcileAsync(default)).Body.GetProperty("ok").GetBoolean());

            // the late one, on its own, once its settle time is over; then nothing more
            pass = await FinancialCoreMirror.PassAsync(db, core, DateTimeOffset.UtcNow.AddMinutes(1), TimeSpan.FromSeconds(30), 50, default); Assert.Equal(1, pass.Copied);
            Assert.Equal(0, (await FinancialCoreMirror.PassAsync(db, core, DateTimeOffset.UtcNow.AddMinutes(1), TimeSpan.FromSeconds(30), 50, default)).Copied);
            Assert.Equal((400L, 450L), ((await core.BalanceAsync(new("user", Ana), default)).Body.GetProperty("balance").GetInt64(), (await core.BalanceAsync(new("user", Bia), default)).Body.GetProperty("balance").GetInt64()));

            // a restart in the middle of the picture: it is sent again and written once
            await db.Database.ExecuteSqlRawAsync("UPDATE economy.core_mirror SET status = 'snapshot_pending' WHERE status = 'snapshot'");
            pass = await FinancialCoreMirror.PassAsync(db, core, DateTimeOffset.UtcNow.AddMinutes(1), TimeSpan.FromSeconds(30), 50, default); Assert.Null(pass.Error); Assert.Equal(6, pass.Snapshot);
            Assert.True((await FinancialCoreMirror.CompareAsync(db, core, default)).InSync);
            Assert.Equal(400, (await core.BalanceAsync(new("user", Ana), default)).Body.GetProperty("balance").GetInt64());

            // two transactions that finished the other way round from how they began: Bia's payment (begun first) needed the coins she bought a moment later.
            // The payment is refused, the purchase goes on, and the payment goes through on its next try
            var debit = await PostAsync(db, "user_transfer", t0.AddMinutes(8), (bia, 600, 0), (ana, 0, 600));
            var credit = await PostAsync(db, "coin_purchase", t0.AddMinutes(8).AddSeconds(30), (issuance, 200, 0), (bia, 0, 200));
            var soon = DateTimeOffset.UtcNow.AddMinutes(1);
            pass = await FinancialCoreMirror.PassAsync(db, core, soon, TimeSpan.FromSeconds(30), 50, default);
            Assert.Equal((1, debit.ToString(), "insufficient_funds"), (pass.Copied, pass.StoppedAt, pass.Error));
            Assert.Equal(FinancialCoreMirror.Mirrored, (await db.CoreMirror.SingleAsync(m => m.TransactionId == credit)).Status);
            pass = await FinancialCoreMirror.PassAsync(db, core, soon, TimeSpan.FromSeconds(30), 50, default); Assert.Equal((0, (string?)null), (pass.Copied, pass.StoppedAt)); // not before a minute
            pass = await FinancialCoreMirror.PassAsync(db, core, soon.AddMinutes(2), TimeSpan.FromSeconds(30), 50, default); Assert.Equal((1, (string?)null), (pass.Copied, pass.StoppedAt));
            Assert.True((await FinancialCoreMirror.CompareAsync(db, core, default)).InSync);
            Assert.Equal((1_000L, 50L), ((await core.BalanceAsync(new("user", Ana), default)).Body.GetProperty("balance").GetInt64(), (await core.BalanceAsync(new("user", Bia), default)).Body.GetProperty("balance").GetInt64()));

            // a transaction the Core cannot take at all (Bia never had that much): it stays refused, says why, and the ones after it are still copied
            var bad = await PostAsync(db, "user_transfer", t0.AddMinutes(10), (bia, 10_000, 0), (ana, 0, 10_000));
            var after = await PostAsync(db, "user_transfer", t0.AddMinutes(11), (ana, 1, 0), (bia, 0, 1));
            pass = await FinancialCoreMirror.PassAsync(db, core, soon.AddMinutes(4), TimeSpan.FromSeconds(30), 50, default);
            Assert.Equal((1, bad.ToString(), "insufficient_funds"), (pass.Copied, pass.StoppedAt, pass.Error));
            Assert.Equal(FinancialCoreMirror.Failed, (await db.CoreMirror.SingleAsync(m => m.TransactionId == bad)).Status);
            Assert.Equal(FinancialCoreMirror.Mirrored, (await db.CoreMirror.SingleAsync(m => m.TransactionId == after)).Status);
            Assert.True((await FinancialCoreMirror.CompareAsync(db, core, default)).InSync); // only what was copied is compared

            // a difference between the books shows: a movement the API counts as copied that the Core never got
            var lost = await PostAsync(db, "land_fee", t0.AddMinutes(9), (ana, 7, 0), (revenue, 0, 7));
            db.CoreMirror.Add(new CoreMirrorRecord { TransactionId = lost, Status = FinancialCoreMirror.Mirrored, Attempts = 1, UpdatedAt = t0 }); await db.SaveChangesAsync();
            var diverged = await FinancialCoreMirror.CompareAsync(db, core, default);
            Assert.False(diverged.InSync); Assert.Contains(diverged.Differences, x => x.Type == "escrow" && x.Api == 57 && x.Core == 50);

            // the Core out of reach: the pass says so and records nothing
            await app.StopAsync();
            pass = await FinancialCoreMirror.PassAsync(db, core, soon.AddMinutes(8), TimeSpan.FromSeconds(30), 50, default); // the refused one is due again
            Assert.True(pass.Unreachable); Assert.Equal(1, (await db.CoreMirror.SingleAsync(m => m.TransactionId == bad)).Attempts);
            Assert.False((await FinancialCoreMirror.CompareAsync(db, core, default)).Reachable);
        }
        finally { await app.DisposeAsync(); Directory.Delete(dir, true); await DropAsync(apiName); }
    }

    [Fact]
    public void EveryAccountOfTheApiHasItsPlaceInTheCore()
    {
        var user = Guid.NewGuid(); var group = Guid.NewGuid();
        Assert.Equal(new FinancialCoreClient.Account("user", user), FinancialCoreMirror.CoreAccountOf(new LedgerAccount { UserId = user, AccountType = "user" }));
        Assert.Equal(new FinancialCoreClient.Account("group", group), FinancialCoreMirror.CoreAccountOf(new LedgerAccount { GroupId = group, AccountType = "group_treasury" }));
        foreach (var t in new[] { "issuance", "burn", "opening_balance" }) Assert.Equal(new FinancialCoreClient.Account(t, Guid.Empty), FinancialCoreMirror.CoreAccountOf(new LedgerAccount { AccountType = t }));
        var hold = FinancialCoreMirror.CoreAccountOf(new LedgerAccount { AccountType = "land_hold" }); var escrow = FinancialCoreMirror.CoreAccountOf(new LedgerAccount { AccountType = "land_escrow" });
        Assert.Equal("escrow", hold!.Type); Assert.NotEqual(Guid.Empty, hold.Owner); Assert.NotEqual(hold.Owner, escrow!.Owner); // each platform account its own escrow
        Assert.Equal(hold, FinancialCoreMirror.CoreAccountOf(new LedgerAccount { AccountType = "land_hold" })); // always the same one
        Assert.Null(FinancialCoreMirror.CoreAccountOf(new LedgerAccount { UserId = user, AccountType = "land_hold" })); // a person's account of an unknown kind: the copy stops on it
        Assert.Equal("marketplace_purchase", FinancialCoreMirror.KindOf("marketplace_purchase")); Assert.Equal("api", FinancialCoreMirror.KindOf("--"));
    }
}
