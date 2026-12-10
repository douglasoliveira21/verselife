using System.Security.Claims;
using System.Text.Json;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Platform;
using LifeVerse.Api.Modules.Scripting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>
/// Phase 4 of the Financial Core on a real PostgreSQL: an island registers with its own credential, the player's game asks for the proof of a script payment,
/// the island passes it on and the money moves once, in the ledger; without the proof (required) nothing moves. Runs only when LIFEVERSE_TEST_PG is set.
/// </summary>
public sealed class IslandCredentialsPostgresTests
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }

    [PostgresFact]
    public async Task AnIslandWithItsOwnCredentialPassesOnThePlayersProofAndTheMoneyMovesOnce()
    {
        var admin = Environment.GetEnvironmentVariable("LIFEVERSE_TEST_PG")!; var name = "lifeverse_i_" + Guid.NewGuid().ToString("N")[..12];
        var connection = new NpgsqlConnectionStringBuilder(admin) { Database = name }.ConnectionString;
        LifeVerseDbContext Open() => new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseNpgsql(connection).Options);
        await using (var c = new NpgsqlConnection(admin)) { await c.OpenAsync(); await new NpgsqlCommand($"CREATE DATABASE \"{name}\"", c).ExecuteNonQueryAsync(); }
        try
        {
            var now = DateTimeOffset.UtcNow; var clock = new Clock(now);
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["IslandServer:SharedKey"] = new string('i', 40), ["Jwt:SigningKey"] = new string('j', 48), ["Economy:ScriptPaymentGrantRequired"] = "true" }).Build();
            Guid owner = Guid.NewGuid(), payer = Guid.NewGuid(), island = Guid.NewGuid(), instance = Guid.NewGuid(), obj = Guid.NewGuid(), script = Guid.NewGuid();
            await using (var db = Open())
            {
                await db.Database.MigrateAsync();
                foreach (var (id, n) in new[] { (owner, "dono"), (payer, "pagador") }) db.Users.Add(new User { Id = id, Username = n, NormalizedUsername = n.ToUpperInvariant(), Email = $"{n}@t.l", NormalizedEmail = $"{n}@T.L".ToUpperInvariant(), PasswordHash = "x", Status = "active", CreatedAt = now, UpdatedAt = now });
                db.Islands.Add(new Island { Id = island, OwnerUserId = owner, Name = "Praça", Slug = "praca-" + island.ToString("N")[..6], IsPublic = true, Size = 256 });
                db.BuildObjects.Add(new BuildObject { Id = obj, IslandId = island, CreatorUserId = owner, OwnerUserId = owner, Name = "Máquina", PrimitiveType = "cube" });
                db.ObjectScripts.Add(new ObjectScript { Id = script, ObjectId = obj, OwnerUserId = owner, Name = "maquina", Source = "x", CreatedAt = now, UpdatedAt = now });
                await db.SaveChangesAsync();
                Assert.Equal(200, (await LifeVerse.Api.Modules.Economy.EconomyAdmin.AdjustAsAsync(owner, payer, new LifeVerse.Api.Modules.Economy.WalletAdjustRequest(300, "saldo inicial", "pg-fase4-saldo"), null, db, clock, default)) is IStatusCodeHttpResult { StatusCode: { } s } ? s : 200);
            }

            var credential = IslandCredentials.Issue(config, island, instance, now).Token;
            HttpContext IslandCall() { var c = new DefaultHttpContext { RequestServices = new ServiceCollection().AddSingleton<IConfiguration>(config).AddSingleton<TimeProvider>(clock).BuildServiceProvider() }; c.Request.Headers["X-LifeVerse-Service-Key"] = credential; return c; }
            await using (var db = Open())
                Assert.Equal(200, (await PlatformEndpoints.RegisterAsync(new RegisterServerRequest(instance, island, "ilha", 7777), IslandCall(), config, db, clock, default)) is IStatusCodeHttpResult { StatusCode: { } s } ? s : 200);

            var request = Guid.NewGuid();
            await using (var db = Open())
            {
                var refused = await ScriptingEndpoints.ScriptPaymentAsync(instance, new ScriptPaymentCall(script, payer, 100, request.ToString("N")), IslandCall(), config, db, clock, default);
                Assert.Equal(403, ((IStatusCodeHttpResult)refused).StatusCode);
            }
            string grant;
            await using (var db = Open())
            {
                var player = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub, payer.ToString())], "test")) };
                grant = JsonSerializer.SerializeToElement(((IValueHttpResult)await ScriptPaymentGrants.CreateAsync(new PaymentGrantRequest(island, script, 100, request.ToString()), player, config, db, clock, default)).Value).GetProperty("grant").GetString()!;
            }
            var paid = await Task.WhenAll(Enumerable.Range(0, 3).Select(async _ =>   // the island sends it again and again at once: it is paid once
            {
                await using var db = Open();
                return ((ScriptPaymentResult)((IValueHttpResult)await ScriptingEndpoints.ScriptPaymentAsync(instance, new ScriptPaymentCall(script, payer, 100, request.ToString("N"), grant), IslandCall(), config, db, clock, default)).Value!).Status;
            }));
            Assert.Contains("completed", paid);
            await using (var db = Open())
            {
                Assert.Equal(200, (await db.Wallets.AsNoTracking().SingleAsync(x => x.UserId == payer)).AvailableCoins);
                Assert.Equal(100, (await db.Wallets.AsNoTracking().SingleAsync(x => x.UserId == owner)).AvailableCoins);
                Assert.Single(await db.LedgerTransactions.AsNoTracking().Where(x => x.Type == "script_payment").ToListAsync());
                Assert.True((await LifeVerse.Api.Modules.Economy.Reconciliation.RunAsync(db, now, default)).Balanced);
            }
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var c = new NpgsqlConnection(admin); await c.OpenAsync(); await new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)", c).ExecuteNonQueryAsync();
        }
    }
}
