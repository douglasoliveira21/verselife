using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Economy;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>
/// Phase 1 against a real PostgreSQL: the reconciliation query runs there, and docs/financeiro/sql/fase1-abertura.sql closes the history from before (wallets, a group chest and a land hold that changed without entries),
/// only inserts, is safe to run twice, and leaves the books balanced for everything that comes after. Runs only when LIFEVERSE_TEST_PG is set.
/// </summary>
public sealed class LedgerOpeningPostgresTests
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private static string Script()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "docs", "financeiro", "sql", "fase1-abertura.sql");
            if (File.Exists(path)) return File.ReadAllText(path);
        }
        throw new FileNotFoundException("docs/financeiro/sql/fase1-abertura.sql");
    }

    [PostgresFact]
    public async Task TheOpeningScriptClosesTheOldHistoryOnce()
    {
        var admin = Environment.GetEnvironmentVariable("LIFEVERSE_TEST_PG")!;
        var name = "lifeverse_l_" + Guid.NewGuid().ToString("N")[..12];
        var connection = new NpgsqlConnectionStringBuilder(admin) { Database = name }.ConnectionString;
        await using (var c = new NpgsqlConnection(admin)) { await c.OpenAsync(); await new NpgsqlCommand($"CREATE DATABASE \"{name}\"", c).ExecuteNonQueryAsync(); }
        try
        {
            LifeVerseDbContext Open() => new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseNpgsql(connection).Options);
            Guid ana = Guid.NewGuid(), bia = Guid.NewGuid(), cleo = Guid.NewGuid(), group = Guid.NewGuid();
            await using (var db = Open())
            {
                await db.Database.MigrateAsync();
                foreach (var (id, n) in new[] { (ana, "ana"), (bia, "bia"), (cleo, "cleo") }) db.Users.Add(new User { Id = id, Username = n, NormalizedUsername = n.ToUpperInvariant(), Email = $"{n}@t.l", NormalizedEmail = $"{n}@T.L", PasswordHash = "x", CreatedAt = Now, UpdatedAt = Now });
                await db.SaveChangesAsync();
                // the history from before: balances that changed without entries (cleo has none at all)
                db.Wallets.AddRange(new Wallet { Id = Guid.NewGuid(), UserId = ana, AvailableCoins = 1000, CreatedAt = Now, UpdatedAt = Now }, new Wallet { Id = Guid.NewGuid(), UserId = bia, AvailableCoins = 250, CreatedAt = Now, UpdatedAt = Now }, new Wallet { Id = Guid.NewGuid(), UserId = cleo, AvailableCoins = 0, CreatedAt = Now, UpdatedAt = Now });
                db.SocialGroups.Add(new SocialGroup { Id = group, Name = "Vila", OwnerUserId = ana, CreatedAt = Now, UpdatedAt = Now });
                await db.SaveChangesAsync();
                db.GroupTreasuries.Add(new GroupTreasury { GroupId = group, Balance = 80, UpdatedAt = Now });
                db.PaymentHolds.Add(new PaymentHold { Id = Guid.NewGuid(), Key = "hold-old-0001", Purpose = "land_sale", PayerUserId = bia, Amount = 60, TargetId = Guid.NewGuid(), Status = "held", CreatedAt = Now });
                await db.SaveChangesAsync();
            }

            await using (var db = Open())
            {
                var before = await Reconciliation.RunAsync(db, Now, default);                                                     // the query itself runs on PostgreSQL
                Assert.False(before.Balanced); Assert.Equal((2, 1), (before.WalletsDivergent, before.ChestsDivergent)); Assert.Equal((60L, 0L), (before.HeldInHolds, before.HoldAccountBalance));
            }

            async Task<long> Run() { await using var c = new NpgsqlConnection(connection); await c.OpenAsync(); await using var cmd = new NpgsqlCommand(Script(), c); await using var r = await cmd.ExecuteReaderAsync(); Assert.True(await r.ReadAsync()); return r.GetInt64(0); }
            Assert.Equal(4L, await Run());                                                                                          // ana, bia, the chest and the hold

            await using (var db = Open())
            {
                var after = await Reconciliation.RunAsync(db, Now, default);
                Assert.True(after.Balanced); Assert.Equal((0, 0, 0), (after.WalletsDivergent, after.ChestsDivergent, after.UnbalancedTransactions)); Assert.Equal(1390L, after.Opening); Assert.Equal(1390L, after.InCirculation);
                Assert.Equal((1000L, 250L, 0L), (await Balance(db, ana), await Balance(db, bia), await Balance(db, cleo)));      // no balance was touched
                Assert.Empty(await db.LedgerTransactions.Where(t => t.Type == Ledger.Opening && (t.InitiatorUserId != null || t.CounterpartyUserId != null)).ToListAsync()); // out of the players' history
            }
            Assert.Equal(0L, await Run());                                                                                          // a second run writes nothing

            await using (var db = Open())                                                                                         // and what comes after keeps the books by itself
            {
                var transfer = await EconomyEndpoints.TransferAsync(new TransferRequest(bia, 300, "transfer-after-01"), As(ana), db, new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), new Clock(Now), default);
                Assert.Equal(200, (transfer as Microsoft.AspNetCore.Http.IStatusCodeHttpResult)?.StatusCode ?? 200);
            }
            await using (var db = Open()) { var r = await Reconciliation.RunAsync(db, Now, default); Assert.True(r.Balanced); Assert.Equal((700L, 550L), (await Balance(db, ana), await Balance(db, bia))); }
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var c = new NpgsqlConnection(admin); await c.OpenAsync(); await new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)", c).ExecuteNonQueryAsync();
        }
    }

    private static Task<long> Balance(LifeVerseDbContext db, Guid user) => db.Wallets.AsNoTracking().Where(w => w.UserId == user).Select(w => w.AvailableCoins).SingleAsync();
    private static HttpContext As(Guid user) { var context = new DefaultHttpContext(); context.User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity([new System.Security.Claims.Claim(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub, user.ToString())], "test")); return context; }
}
