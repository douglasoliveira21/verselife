using System.Security.Claims;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Economy;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>
/// Phase 2 of the Financial Core against a real PostgreSQL: the database refuses changing or deleting ledger rows and the audit, a transaction that does not close or moves coins without entries,
/// a negative balance and removing a person who has a wallet; and the API's own role (docs/financeiro/sql/fase2-papel-api.sql) works for the money paths but cannot touch the permanent rows or the locks.
/// Runs only when LIFEVERSE_TEST_PG is set.
/// </summary>
public sealed class LedgerLocksPostgresTests
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private sealed class Scratch : IAsyncDisposable
    {
        public readonly string Admin = Environment.GetEnvironmentVariable("LIFEVERSE_TEST_PG")!;
        public readonly string Name = "lifeverse_k_" + Guid.NewGuid().ToString("N")[..12];
        public readonly List<string> Roles = [];
        public string ConnectionString => new NpgsqlConnectionStringBuilder(Admin) { Database = Name }.ConnectionString;
        public LifeVerseDbContext Open(string? connection = null) => new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseNpgsql(connection ?? ConnectionString).Options);
        public static async Task<Scratch> CreateAsync()
        {
            var s = new Scratch();
            await using (var c = new NpgsqlConnection(s.Admin)) { await c.OpenAsync(); await new NpgsqlCommand($"CREATE DATABASE \"{s.Name}\"", c).ExecuteNonQueryAsync(); }
            await using var db = s.Open(); await db.Database.MigrateAsync();
            return s;
        }
        public async ValueTask DisposeAsync()
        {
            NpgsqlConnection.ClearAllPools();
            await using var c = new NpgsqlConnection(Admin); await c.OpenAsync();
            await new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{Name}\" WITH (FORCE)", c).ExecuteNonQueryAsync();
            foreach (var role in Roles) await new NpgsqlCommand($"DROP ROLE IF EXISTS \"{role}\"", c).ExecuteNonQueryAsync();
        }
    }

    private static HttpContext As(Guid user) { var context = new DefaultHttpContext(); context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub, user.ToString())], "test")); return context; }
    private static int Status(IResult r) => r is IStatusCodeHttpResult { StatusCode: { } code } ? code : 200;

    /// <summary>Two people, the first with 1 000 coins issued through the ledger and one transfer of 300 to the second.</summary>
    private static async Task<(Guid Ana, Guid Bia)> SeedAsync(Scratch s, string? connection = null)
    {
        Guid ana = Guid.NewGuid(), bia = Guid.NewGuid(), boss = Guid.NewGuid();
        await using (var db = s.Open())
        {
            foreach (var (id, n) in new[] { (ana, "ana"), (bia, "bia"), (boss, "boss") }) db.Users.Add(new User { Id = id, Username = n + id.ToString("N")[..6], NormalizedUsername = (n + id.ToString("N")[..6]).ToUpperInvariant(), Email = $"{id:N}@t.l", NormalizedEmail = $"{id:N}@T.L", PasswordHash = "x", CreatedAt = Now, UpdatedAt = Now });
            await db.SaveChangesAsync();
            Assert.Equal(200, Status(await EconomyAdmin.AdjustAsAsync(boss, ana, new WalletAdjustRequest(1000, "saldo inicial", "seed-" + ana.ToString("N")[..10]), null, db, new Clock(Now), default)));
        }
        await using (var db = s.Open(connection))
            Assert.Equal(200, Status(await EconomyEndpoints.TransferAsync(new TransferRequest(bia, 300, "transfer-" + ana.ToString("N")[..10]), As(ana), db, new ConfigurationBuilder().Build(), new Clock(Now), default)));
        return (ana, bia);
    }

    private static async Task<PostgresException> RefusedAsync(string connection, string sql)
    {
        await using var c = new NpgsqlConnection(connection); await c.OpenAsync();
        return await Assert.ThrowsAsync<PostgresException>(async () => { await using var tx = await c.BeginTransactionAsync(); await new NpgsqlCommand(sql, c, tx).ExecuteNonQueryAsync(); await tx.CommitAsync(); });
    }

    [PostgresFact]
    public async Task TheDatabaseRefusesWhatMustNeverHappenToMoney()
    {
        await using var s = await Scratch.CreateAsync();
        var (ana, _) = await SeedAsync(s);
        var cs = s.ConnectionString;

        // permanent rows, even for the owner
        foreach (var sql in new[] { "UPDATE economy.transactions SET amount = amount + 1", "DELETE FROM economy.transactions", "TRUNCATE economy.transactions CASCADE",
                                    "UPDATE economy.ledger_entries SET credit = credit + 1", "DELETE FROM economy.ledger_entries", "TRUNCATE economy.ledger_entries",
                                    "INSERT INTO platform.admin_audits (id, admin_user_id, action, target_type, metadata_json, created_at) VALUES (gen_random_uuid(), '" + ana + "', 'x', 'x', '{}', now()); DELETE FROM platform.admin_audits" })
            Assert.Equal("23000", (await RefusedAsync(cs, sql)).SqlState);

        // a transaction must close, and one that moves coins must have entries (checked at commit)
        var account = await ScalarAsync<Guid>(cs, $"SELECT id FROM economy.accounts WHERE user_id = '{ana}' AND account_type = 'user'");
        Assert.Equal("23514", (await RefusedAsync(cs, $$"""
            INSERT INTO economy.transactions (id, idempotency_key, type, status, amount, metadata_json, created_at) VALUES ('00000000-0000-0000-0000-0000000000a1', 'bad-unbalanced', 'x', 'completed', 10, '{}', now());
            INSERT INTO economy.ledger_entries (id, transaction_id, account_id, debit, credit, created_at) VALUES (gen_random_uuid(), '00000000-0000-0000-0000-0000000000a1', '{{account}}', 0, 10, now());
            """)).SqlState);
        Assert.Equal("23514", (await RefusedAsync(cs, "INSERT INTO economy.transactions (id, idempotency_key, type, status, amount, metadata_json, created_at) VALUES (gen_random_uuid(), 'bad-no-entries', 'x', 'completed', 5, '{}', now())")).SqlState);

        // never below zero
        Assert.Equal("23514", (await RefusedAsync(cs, $"UPDATE economy.wallets SET available_coins = -1 WHERE user_id = '{ana}'")).SqlState);
        Assert.Equal(4L, await ScalarAsync<long>(cs, "SELECT count(*) FROM pg_constraint WHERE conname IN ('ck_wallets_not_negative','ck_group_treasuries_not_negative','ck_payment_holds_not_negative','ck_ledger_entries_not_negative') AND convalidated"));

        // removing a person never takes the coins with it
        Assert.Equal("23001", (await RefusedAsync(cs, $"DELETE FROM identity.users WHERE id = '{ana}'")).SqlState);

        // and nothing above left a trace: the books still close
        await using var db = s.Open(); var report = await Reconciliation.RunAsync(db, Now, default);
        Assert.True(report.Balanced); Assert.Equal((1000L, 0L), (report.Issued, report.Burned));
    }

    [PostgresFact]
    public async Task TheApiRoleMovesMoneyButCannotTouchThePermanentRowsOrTheLocks()
    {
        await using var s = await Scratch.CreateAsync();
        var role = "lv_api_" + Guid.NewGuid().ToString("N")[..10]; s.Roles.Add(role); var password = Guid.NewGuid().ToString("N");
        var script = ReadScript("fase2-papel-api.sql").Replace("lifeverse_api", role).Replace("TROQUE_ESTA_SENHA", password);
        await using (var c = new NpgsqlConnection(s.ConnectionString)) { await c.OpenAsync(); await using var r = await new NpgsqlCommand(script, c).ExecuteReaderAsync(); }
        var api = new NpgsqlConnectionStringBuilder(s.ConnectionString) { Username = role, Password = password }.ConnectionString;

        var (ana, bia) = await SeedAsync(s, api);                                                                                       // the transfer ran with the API's role
        await using (var db = s.Open(api)) Assert.Equal((700L, 300L), (await db.Wallets.Where(w => w.UserId == ana).Select(w => w.AvailableCoins).SingleAsync(), await db.Wallets.Where(w => w.UserId == bia).Select(w => w.AvailableCoins).SingleAsync()));

        foreach (var sql in new[] { "DELETE FROM economy.transactions", "UPDATE economy.ledger_entries SET debit = 0", "TRUNCATE economy.ledger_entries", "DELETE FROM platform.admin_audits",
                                    "DROP TRIGGER transactions_permanent ON economy.transactions", "ALTER TABLE economy.wallets DROP CONSTRAINT ck_wallets_not_negative", "DROP TABLE economy.wallets" })
            Assert.Equal("42501", (await RefusedAsync(api, sql)).SqlState);                                                             // permission denied / must be owner
    }

    private static string ReadScript(string name)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "docs", "financeiro", "sql", name);
            if (File.Exists(path)) return File.ReadAllText(path);
        }
        throw new FileNotFoundException(name);
    }

    private static async Task<T> ScalarAsync<T>(string connection, string sql)
    {
        await using var c = new NpgsqlConnection(connection); await c.OpenAsync();
        return (T)(await new NpgsqlCommand(sql, c).ExecuteScalarAsync())!;
    }
}
