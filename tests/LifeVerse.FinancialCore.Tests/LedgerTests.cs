using System.Text.Json;
using LifeVerse.FinancialCore.Data;
using LifeVerse.FinancialCore.Ledger;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace LifeVerse.FinancialCore.Tests;

public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute() { if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LIFEVERSE_TEST_PG"))) Skip = "set LIFEVERSE_TEST_PG to run the Financial Core tests against a real PostgreSQL"; }
}

/// <summary>A throw-away database with the Core's migrations, for one test.</summary>
public sealed class CoreDatabase : IAsyncDisposable
{
    public sealed class Clock(DateTimeOffset now) : TimeProvider { public DateTimeOffset Now { get; set; } = now; public override DateTimeOffset GetUtcNow() => Now; }

    public string Name { get; } = "lifeverse_fin_" + Guid.NewGuid().ToString("N")[..12];
    public string Connection { get; private set; } = "";
    public Clock Time { get; } = new(new DateTimeOffset(2026, 12, 10, 15, 0, 0, TimeSpan.Zero));
    public CoreOptions Options { get; } = new();

    public static async Task<CoreDatabase> CreateAsync()
    {
        var db = new CoreDatabase(); var admin = Environment.GetEnvironmentVariable("LIFEVERSE_TEST_PG")!;
        await using (var connection = new NpgsqlConnection(admin)) { await connection.OpenAsync(); await using var command = new NpgsqlCommand($"CREATE DATABASE \"{db.Name}\"", connection); await command.ExecuteNonQueryAsync(); }
        db.Connection = new NpgsqlConnectionStringBuilder(admin) { Database = db.Name, Pooling = true, MaxPoolSize = 40 }.ConnectionString;
        await using var context = db.Context(); await context.Database.MigrateAsync();
        return db;
    }

    public FinancialDb Context() => new(new DbContextOptionsBuilder<FinancialDb>().UseNpgsql(Connection).Options);
    public LedgerService Ledger(FinancialDb context) => new(context, Options, Time);

    public async ValueTask DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        await using var connection = new NpgsqlConnection(Environment.GetEnvironmentVariable("LIFEVERSE_TEST_PG")!); await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{Name}\" WITH (FORCE)", connection); await command.ExecuteNonQueryAsync();
    }
}

/// <summary>The ledger of the Core on a real PostgreSQL: money moves only with balanced entries, never twice for one key, never below zero, never by changing what was written.</summary>
public sealed class LedgerTests
{
    private const string Api = "lifeverse-api";
    private static readonly Guid Ana = Guid.NewGuid(), Bia = Guid.NewGuid(), Caio = Guid.NewGuid();
    private static AccountRef User(Guid id) => new(AccountTypes.User, id);
    private static readonly AccountRef Treasury = new(AccountTypes.Treasury, Guid.Empty);

    private static async Task<CoreAnswer> Issue(CoreDatabase d, Guid to, long amount, string? key = null)
    { await using var c = d.Context(); return await d.Ledger(c).IssueAsync(Api, new SupplyRequest(key ?? Guid.NewGuid().ToString(), User(to), amount, "compra de VerseCoin"), "", default); }

    private static async Task<CoreAnswer> Send(CoreDatabase d, Guid from, Guid to, long amount, string? key = null, string kind = "user_transfer")
    { await using var c = d.Context(); return await d.Ledger(c).TransferAsync(Api, new TransferRequest(key ?? Guid.NewGuid().ToString(), User(from), [new Leg(User(to), amount)], kind), "", default); }

    private static async Task<long> Balance(CoreDatabase d, AccountRef account) { await using var c = d.Context(); return (await d.Ledger(c).BalanceAsync(account, default)).Balance; }
    private static string Error(CoreAnswer a) => a.Body.GetProperty("error").GetString()!;
    private static Guid Tx(CoreAnswer a) => a.Body.GetProperty("transactionId").GetGuid();

    private static async Task AssertReconciled(CoreDatabase d)
    {
        await using var c = d.Context(); var report = JsonSerializer.SerializeToElement(await d.Ledger(c).ReconcileAsync(default));
        Assert.True(report.GetProperty("ok").GetBoolean(), report.GetRawText());
    }

    [PostgresFact]
    public async Task IssuedCoinsMoveWithBalancedEntriesAndTheBooksClose()
    {
        await using var d = await CoreDatabase.CreateAsync();
        Assert.Equal(200, (await Issue(d, Ana, 1_000)).Status);
        var sent = await Send(d, Ana, Bia, 300); Assert.Equal(200, sent.Status); Assert.Equal(700, sent.Body.GetProperty("balance").GetInt64());
        Assert.Equal((700L, 300L), (await Balance(d, User(Ana)), await Balance(d, User(Bia))));
        await using (var c = d.Context())
        {
            var view = await d.Ledger(c).TransactionAsync(Tx(sent), default);
            Assert.NotNull(view); Assert.Equal(2, view.Entries.Count); Assert.Equal(view.Entries.Sum(e => e.Debit), view.Entries.Sum(e => e.Credit));
            Assert.Equal(2, (await d.Ledger(c).HistoryAsync(User(Ana), 10, null, default)).Count); // issuance and transfer
            Assert.Equal(2, await c.AuditLogs.CountAsync(a => a.Result == "ok"));
        }
        await AssertReconciled(d);
    }

    [PostgresFact]
    public async Task NotEnoughMoneyIsRefusedAndNothingIsWritten()
    {
        await using var d = await CoreDatabase.CreateAsync();
        await Issue(d, Ana, 50);
        var refused = await Send(d, Ana, Bia, 51); Assert.Equal((409, "insufficient_funds"), (refused.Status, Error(refused)));
        Assert.Equal((50L, 0L), (await Balance(d, User(Ana)), await Balance(d, User(Bia))));
        await using var c = d.Context();
        Assert.Equal(1, await c.Transactions.CountAsync()); Assert.Equal(1, await c.AuditLogs.CountAsync(a => a.Result == "insufficient_funds"));
        Assert.Equal(1, await c.IdempotencyKeys.CountAsync()); // only the issuance: a refusal does not use up the key
    }

    [PostgresFact]
    public async Task TheSameKeyNeverMovesMoneyTwiceAndCannotBeReusedForAnotherRequest()
    {
        await using var d = await CoreDatabase.CreateAsync();
        await Issue(d, Ana, 1_000);
        var first = await Send(d, Ana, Bia, 100, "pedido-42"); var again = await Send(d, Ana, Bia, 100, "pedido-42");
        Assert.Equal(Tx(first), Tx(again)); Assert.Equal(900, await Balance(d, User(Ana)));
        var other = await Send(d, Ana, Bia, 999, "pedido-42"); Assert.Equal((409, "idempotency_conflict"), (other.Status, Error(other)));
        Assert.Equal(400, (await Send(d, Ana, Bia, 1, "")).Status);
    }

    [PostgresFact]
    public async Task ManyPaymentsAtOnceNeverSpendMoreThanTheBalance()
    {
        await using var d = await CoreDatabase.CreateAsync();
        await Issue(d, Ana, 100);
        var results = await Task.WhenAll(Enumerable.Range(0, 25).Select(i => Send(d, Ana, i % 2 == 0 ? Bia : Caio, 10)));
        Assert.Equal(10, results.Count(r => r.Status == 200)); Assert.All(results.Where(r => r.Status != 200), r => Assert.True(Error(r) is "insufficient_funds" or "try_again", Error(r)));
        Assert.Equal(0, await Balance(d, User(Ana))); Assert.Equal(100, await Balance(d, User(Bia)) + await Balance(d, User(Caio)));

        // the same key sent many times at once: one movement
        await Issue(d, Bia, 1_000);
        var same = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Send(d, Bia, Caio, 7, "mesmo-pedido")));
        Assert.All(same.Where(r => r.Status == 200), r => Assert.Equal(Tx(same.First(x => x.Status == 200)), Tx(r)));
        await using (var c = d.Context()) Assert.Equal(1, await c.Transactions.CountAsync(t => t.IdempotencyKey == "mesmo-pedido"));
        await AssertReconciled(d);
    }

    [PostgresFact]
    public async Task LimitsAndBlocksAreKeptByTheCore()
    {
        await using var d = await CoreDatabase.CreateAsync(); d.Options.MaxTransfer = 500; d.Options.DailyTransfer = 800;
        await Issue(d, Ana, 5_000);
        Assert.Equal("transfer_limit", Error(await Send(d, Ana, Bia, 501)));
        Assert.Equal(200, (await Send(d, Ana, Bia, 500)).Status); Assert.Equal(200, (await Send(d, Ana, Bia, 300)).Status);
        Assert.Equal("daily_limit", Error(await Send(d, Ana, Bia, 1)));
        Assert.Equal(200, (await Send(d, Ana, Bia, 400, kind: "purchase")).Status); // only what people send each other counts
        d.Time.Now = d.Time.Now.AddDays(1); Assert.Equal(200, (await Send(d, Ana, Bia, 100)).Status); // a new day

        await using (var c = d.Context()) await d.Ledger(c).LimitAsync(Api, Ana, new LimitRequest(50, "pedido do jogador"), "", default);
        Assert.Equal("daily_limit", Error(await Send(d, Ana, Bia, 1)));
        await using (var c = d.Context()) await d.Ledger(c).BlockAsync(Api, Bia, new BlockRequest(true, "fraude em análise"), "", default);
        Assert.Equal("wallet_blocked", Error(await Send(d, Bia, Ana, 1, kind: "purchase")));
        await using (var c = d.Context())
        {
            Assert.Equal(200, (await d.Ledger(c).BurnAsync(Api, new SupplyRequest("estorno-1", User(Bia), 100, "estorno"), "", default)).Status); // a blocked wallet can still be debited by the administration
            Assert.Equal(["daily_limit", "block"], await c.LimitChanges.OrderBy(x => x.CreatedAt).Select(x => x.Change).ToListAsync());
        }
        await AssertReconciled(d);
    }

    [PostgresFact]
    public async Task AHoldIsCapturedToTheSellerAndTheFeeOrReleasedButNeverBoth()
    {
        await using var d = await CoreDatabase.CreateAsync();
        await Issue(d, Ana, 1_000);
        Guid holdId;
        await using (var c = d.Context())
        {
            var hold = await d.Ledger(c).HoldAsync(Api, new HoldRequest("compra-1", User(Ana), 200, "marketplace", "produto-9"), "", default);
            Assert.Equal(200, hold.Status); holdId = hold.Body.GetProperty("holdId").GetGuid(); Assert.Equal(800, hold.Body.GetProperty("balance").GetInt64());
        }
        Assert.Equal(200, await Balance(d, new AccountRef(AccountTypes.Hold, Guid.Empty)));
        await using (var c = d.Context())
        {
            var captured = await d.Ledger(c).CaptureAsync(Api, holdId, new CaptureRequest("compra-1-ok", [new Leg(User(Bia), 180), new Leg(Treasury, 10)]), "", default);
            Assert.Equal(200, captured.Status); Assert.Equal(10, captured.Body.GetProperty("returned").GetInt64()); // what the legs do not take goes back
        }
        Assert.Equal((810L, 180L, 10L, 0L), (await Balance(d, User(Ana)), await Balance(d, User(Bia)), await Balance(d, Treasury), await Balance(d, new AccountRef(AccountTypes.Hold, Guid.Empty))));
        await using (var c = d.Context())
        {
            Assert.Equal("hold_captured", Error(await d.Ledger(c).ReleaseAsync(Api, holdId, new ReleaseRequest("compra-1-volta"), "", default)));
            Assert.Equal("hold_captured", Error(await d.Ledger(c).CaptureAsync(Api, holdId, new CaptureRequest("compra-1-de-novo", [new Leg(User(Bia), 1)]), "", default)));
            var big = await d.Ledger(c).HoldAsync(Api, new HoldRequest("compra-2", User(Ana), 100, "parcel"), "", default); var bigId = big.Body.GetProperty("holdId").GetGuid();
            Assert.Equal("capture_exceeds_hold", Error(await d.Ledger(c).CaptureAsync(Api, bigId, new CaptureRequest("compra-2-ok", [new Leg(User(Bia), 101)]), "", default)));
            Assert.Equal(200, (await d.Ledger(c).ReleaseAsync(Api, bigId, new ReleaseRequest("compra-2-volta", Reason: "terreno indisponível"), "", default)).Status);
        }
        Assert.Equal(810, await Balance(d, User(Ana)));
        await AssertReconciled(d);
    }

    [PostgresFact]
    public async Task AHoldThatRunsOutOfTimeGoesBack()
    {
        await using var d = await CoreDatabase.CreateAsync();
        await Issue(d, Ana, 500);
        Guid holdId; await using (var c = d.Context()) holdId = (await d.Ledger(c).HoldAsync(Api, new HoldRequest("h", User(Ana), 300, "island", Minutes: 5), "", default)).Body.GetProperty("holdId").GetGuid();
        d.Time.Now = d.Time.Now.AddMinutes(6);
        await using (var c = d.Context()) Assert.Equal("hold_expired", Error(await d.Ledger(c).CaptureAsync(Api, holdId, new CaptureRequest("h-ok", [new Leg(User(Bia), 300)]), "", default)));
        await using (var c = d.Context()) Assert.Equal(1, await d.Ledger(c).ExpireHoldsAsync(default));
        await using (var c = d.Context()) Assert.Equal(0, await d.Ledger(c).ExpireHoldsAsync(default));
        Assert.Equal(500, await Balance(d, User(Ana)));
        await using (var c = d.Context()) Assert.Equal("expired", (await d.Ledger(c).HoldViewAsync(holdId, default))!.Status);
        await AssertReconciled(d);
    }

    [PostgresFact]
    public async Task IssuedMinusBurnedIsTheMoneyInCirculation()
    {
        await using var d = await CoreDatabase.CreateAsync();
        await Issue(d, Ana, 1_000); await Issue(d, Bia, 250); await Send(d, Ana, Caio, 100);
        await using (var c = d.Context()) await d.Ledger(c).BurnAsync(Api, new SupplyRequest("burn-1", User(Ana), 40, "ajuste"), "", default);
        await using (var c = d.Context())
        {
            var report = JsonSerializer.SerializeToElement(await d.Ledger(c).ReconcileAsync(default));
            Assert.True(report.GetProperty("ok").GetBoolean()); Assert.Equal((1_250L, 40L, 1_210L), (report.GetProperty("issued").GetInt64(), report.GetProperty("burned").GetInt64(), report.GetProperty("inCirculation").GetInt64()));
            Assert.Equal(1, await c.Burns.CountAsync()); Assert.Equal(2, await c.Issuances.CountAsync());
            Assert.Equal("insufficient_funds", Error(await d.Ledger(c).BurnAsync(Api, new SupplyRequest("burn-2", User(Caio), 101, "ajuste"), "", default)));
        }
    }

    [PostgresFact]
    public async Task OnlyRealAccountsCanBeMoved()
    {
        await using var d = await CoreDatabase.CreateAsync(); await Issue(d, Ana, 100);
        await using var c = d.Context(); var l = d.Ledger(c);
        Assert.Equal("invalid_account", Error(await l.TransferAsync(Api, new TransferRequest("k1", new AccountRef(AccountTypes.Issuance, Guid.Empty), [new Leg(User(Ana), 5)], "user_transfer"), "", default))); // coins are created only by an issuance
        Assert.Equal("invalid_account", Error(await l.TransferAsync(Api, new TransferRequest("k2", User(Ana), [new Leg(new AccountRef(AccountTypes.Hold, Guid.Empty), 5)], "user_transfer"), "", default)));
        Assert.Equal("invalid_account", Error(await l.TransferAsync(Api, new TransferRequest("k3", User(Guid.Empty), [new Leg(User(Ana), 5)], "user_transfer"), "", default)));
        Assert.Equal("same_account", Error(await l.TransferAsync(Api, new TransferRequest("k4", User(Ana), [new Leg(User(Ana), 5)], "user_transfer"), "", default)));
        Assert.Equal("invalid_amount", Error(await l.TransferAsync(Api, new TransferRequest("k5", User(Ana), [new Leg(User(Bia), -5)], "user_transfer"), "", default)));
        Assert.Equal("invalid_kind", Error(await l.TransferAsync(Api, new TransferRequest("k6", User(Ana), [new Leg(User(Bia), 5)], "DROP TABLE"), "", default)));
    }

    [PostgresFact]
    public async Task TheServiceAccountOfTheSqlScriptCanMoveMoneyButCannotRewriteTheBooks()
    {
        await using var d = await CoreDatabase.CreateAsync(); var role = "financial_app_" + Guid.NewGuid().ToString("N")[..8]; var password = Guid.NewGuid().ToString("N");
        var grants = $@"CREATE ROLE {role} LOGIN PASSWORD '{password}'; GRANT USAGE ON SCHEMA fin TO {role}; GRANT SELECT, INSERT ON ALL TABLES IN SCHEMA fin TO {role};
                GRANT UPDATE (balance, blocked, blocked_reason, daily_transfer_limit, updated_at) ON fin.accounts TO {role}; GRANT UPDATE (status, close_transaction_id, closed_at) ON fin.holds TO {role};"; // as in docs/financeiro/sql/fase5-core-banco.sql (the role name is ours, made above)
        await using (var c = d.Context()) await c.Database.ExecuteSqlRawAsync(grants);
        try
        {
            var app = new NpgsqlConnectionStringBuilder(d.Connection) { Username = role, Password = password }.ConnectionString;
            await using var c = new FinancialDb(new DbContextOptionsBuilder<FinancialDb>().UseNpgsql(app).Options); var l = d.Ledger(c);
            Assert.Equal(200, (await l.IssueAsync(Api, new SupplyRequest("a1", User(Ana), 100, "compra"), "", default)).Status);
            Assert.Equal(200, (await l.TransferAsync(Api, new TransferRequest("a2", User(Ana), [new Leg(User(Bia), 30)], "user_transfer"), "", default)).Status);
            var hold = await l.HoldAsync(Api, new HoldRequest("a3", User(Ana), 20, "marketplace"), "", default); Assert.Equal(200, hold.Status);
            Assert.Equal(200, (await l.CaptureAsync(Api, hold.Body.GetProperty("holdId").GetGuid(), new CaptureRequest("a4", [new Leg(User(Bia), 20)]), "", default)).Status);
            await l.BlockAsync(Api, Bia, new BlockRequest(true, "teste"), "", default); await l.LimitAsync(Api, Ana, new LimitRequest(10, "teste"), "", default);
            async Task<string?> Fails(string sql) { try { await c.Database.ExecuteSqlRawAsync(sql); return null; } catch (PostgresException e) { return e.SqlState; } }
            Assert.Equal("42501", await Fails("DELETE FROM fin.accounts"));              // no right to delete
            Assert.Equal("42501", await Fails("UPDATE fin.accounts SET type = 'treasury'")); // only the balance columns
            Assert.Equal("42501", await Fails("TRUNCATE fin.entries"));
            Assert.Equal("42501", await Fails("DROP TABLE fin.entries"));                // not the owner
        }
        finally { NpgsqlConnection.ClearAllPools(); await using var c = d.Context(); var drop = $"DROP OWNED BY {role}; DROP ROLE {role};"; await c.Database.ExecuteSqlRawAsync(drop); }
        await AssertReconciled(d);
    }

    [PostgresFact]
    public async Task TheDatabaseRefusesToChangeOrDeleteWhatWasWrittenOrToUnbalanceTheBooks()
    {
        await using var d = await CoreDatabase.CreateAsync(); await Issue(d, Ana, 100);
        await using var c = d.Context();
        async Task<string?> Fails(FormattableString sql) { try { await c.Database.ExecuteSqlInterpolatedAsync(sql); return null; } catch (PostgresException e) { return e.SqlState; } }
        Assert.Equal("P0001", await Fails($"UPDATE fin.entries SET credit = credit + 1"));
        Assert.Equal("P0001", await Fails($"DELETE FROM fin.transactions"));
        Assert.Equal("P0001", await Fails($"UPDATE fin.audit_logs SET result = 'ok'"));
        Assert.Equal("P0001", await Fails($"TRUNCATE fin.entries CASCADE"));
        Assert.Equal("23514", await Fails($"UPDATE fin.accounts SET balance = -1 WHERE type = 'user'")); // a wallet never goes below zero
        var account = await c.Accounts.Where(a => a.Type == "user").Select(a => a.Id).SingleAsync(); var tx = Guid.NewGuid();
        Assert.Equal("P0002", await Fails($"BEGIN; INSERT INTO fin.transactions (id, kind, amount, source, idempotency_key, memo, metadata_json, created_at) VALUES ({tx}, 'x', 5, 'teste', 'k', '', '{{}}', now()); INSERT INTO fin.entries (id, transaction_id, account_id, debit, credit, created_at) VALUES ({Guid.NewGuid()}, {tx}, {account}, 0, 5, now()); COMMIT;"));
    }
}
