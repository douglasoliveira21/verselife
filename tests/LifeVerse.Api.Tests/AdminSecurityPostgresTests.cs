using System.Security.Claims;
using System.Text.Json;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Economy;
using LifeVerse.Api.Modules.Platform;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>
/// Phase 3 of the Financial Core against a real PostgreSQL: the tables of the administrators and approvals from the migration, a large adjustment waiting and then approved by a second person,
/// two approvals of the same request at once doing it only once, the daily limit read from the ledger, and the audit records (insert-only since phase 2) with their address.
/// Runs only when LIFEVERSE_TEST_PG is set.
/// </summary>
[Collection("AdminEnvironment")]
public sealed class AdminSecurityPostgresTests
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider { public DateTimeOffset Now = now; public override DateTimeOffset GetUtcNow() => Now; }

    private sealed class Scratch : IAsyncDisposable
    {
        public readonly string Admin = Environment.GetEnvironmentVariable("LIFEVERSE_TEST_PG")!;
        public readonly string Name = "lifeverse_m_" + Guid.NewGuid().ToString("N")[..12];
        public LifeVerseDbContext Open() => new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseNpgsql(new NpgsqlConnectionStringBuilder(Admin) { Database = Name }.ConnectionString).Options);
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
        }
    }

    private static int Status(IResult r) => r is Microsoft.AspNetCore.Http.HttpResults.ForbidHttpResult ? 403 : r is IStatusCodeHttpResult { StatusCode: { } code } ? code : 200;

    [PostgresFact]
    public async Task ApprovalsLimitsAndTheSecondStepWorkOnTheRealDatabase()
    {
        await using var s = await Scratch.CreateAsync();
        var clock = new Clock(new DateTimeOffset(2026, 12, 10, 20, 0, 0, TimeSpan.Zero));
        Guid owner = Guid.NewGuid(), second = Guid.NewGuid(), ana = Guid.NewGuid();
        var oldIds = Environment.GetEnvironmentVariable("LIFEVERSE_ADMIN_USER_IDS"); var oldMfa = Environment.GetEnvironmentVariable("LIFEVERSE_ADMIN_MFA_TOKEN");
        Environment.SetEnvironmentVariable("LIFEVERSE_ADMIN_USER_IDS", $"{owner},{second}"); Environment.SetEnvironmentVariable("LIFEVERSE_ADMIN_MFA_TOKEN", "codigo-pg");
        try
        {
            await using (var db = s.Open())
            {
                foreach (var (id, n) in new[] { (owner, "dono"), (second, "segunda"), (ana, "ana") })
                    db.Users.Add(new User { Id = id, Username = n, NormalizedUsername = n.ToUpperInvariant(), Email = $"{n}@t.l", NormalizedEmail = $"{n}@T.L".ToUpperInvariant(), PasswordHash = "x", Status = "active", CreatedAt = clock.Now, UpdatedAt = clock.Now });
                await db.SaveChangesAsync();
            }
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:SigningKey"] = new string('p', 64), ["Finance:ApprovalThreshold"] = "10000", ["Finance:DailyIssueLimit"] = "40000" }).Build();
            var limits = AdjustLimits.From(configuration);

            // the second step on the real tables: the shared code, then the owner's own authenticator
            string secret;
            await using (var db = s.Open())
            {
                await using var services = new ServiceCollection().AddSingleton<IConfiguration>(configuration).AddSingleton<TimeProvider>(clock).AddSingleton(db).BuildServiceProvider();
                HttpContext Ctx(string mfa) { var c = new DefaultHttpContext { RequestServices = services, User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub, owner.ToString()), new Claim("sid", "s1")], "test")) }; c.Request.Headers["X-Admin-MFA"] = mfa; return c; }
                var verified = await AdminSecurity.VerifyAsync(Ctx("codigo-pg"), db, clock, default); Assert.Equal(200, Status(verified));
                var token = JsonSerializer.SerializeToElement(((IValueHttpResult)verified).Value, new JsonSerializerOptions(JsonSerializerDefaults.Web)).GetProperty("token").GetString()!;
                secret = JsonSerializer.SerializeToElement(((IValueHttpResult)await AdminSecurity.SetupAsync(Ctx(token), db, clock, default)).Value, new JsonSerializerOptions(JsonSerializerDefaults.Web)).GetProperty("secret").GetString()!;
                Assert.Equal(204, Status(await AdminSecurity.ConfirmAsync(new AdminCodeRequest(Totp.Code(Totp.FromBase32(secret)!, Totp.Step(clock.Now))), Ctx(token), db, clock, default)));
                Assert.Null(AdminSecurity.RolesOf(Ctx("codigo-pg"), owner));   // the shared code no longer opens it for the owner
            }

            // a large credit waits; two approvals sent at the same moment do it once
            Guid approval;
            await using (var db = s.Open())
            {
                var asked = await EconomyAdmin.RequestAdjustAsync(owner, ana, new WalletAdjustRequest(15_000, "compensação de evento", "pg-grande-0001"), limits, null, db, clock, default);
                Assert.Equal(202, Status(asked)); approval = (await db.AdminApprovals.AsNoTracking().SingleAsync()).Id;
            }
            var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
            {
                await using var db = s.Open();
                return Status(await EconomyAdmin.ApproveAsAsync(second, approval, new ApprovalDecisionRequest("conferido"), limits, null, db, clock, default));
            }));
            Assert.Equal(1, results.Count(x => x == 200)); Assert.All(results.Where(x => x != 200), x => Assert.Equal(409, x));

            await using (var db = s.Open())
            {
                Assert.Equal(15_000, (await db.Wallets.AsNoTracking().SingleAsync(x => x.UserId == ana)).AvailableCoins);
                Assert.Equal("executed", (await db.AdminApprovals.AsNoTracking().SingleAsync()).Status);
                Assert.Single(await db.LedgerTransactions.AsNoTracking().Where(x => x.Type == "admin_adjustment").ToListAsync());
                // the limit reads the ledger: 15 000 done + 9 000 now + 9 000 waiting > 40 000? no; one more 9 000 is
                Assert.Equal(200, Status(await EconomyAdmin.RequestAdjustAsync(owner, ana, new WalletAdjustRequest(9_000, "pequeno", "pg-pequeno-001"), limits, null, db, clock, default)));
                Assert.Equal(15_000 + 9_000, await EconomyAdmin.IssuedByAsync(db, owner, clock.Now, null, default));
                Assert.Equal(202, Status(await EconomyAdmin.RequestAdjustAsync(owner, ana, new WalletAdjustRequest(12_000, "grande", "pg-grande-0002"), limits, null, db, clock, default)));
                Assert.Equal(422, Status(await EconomyAdmin.RequestAdjustAsync(owner, ana, new WalletAdjustRequest(5_000, "passa do limite", "pg-pequeno-002"), limits, null, db, clock, default)));
                Assert.Equal(0, await EconomyAdmin.IssuedByAsync(db, second, clock.Now, null, default));
                var check = await Reconciliation.RunAsync(db, clock.Now, default); Assert.True(check.Balanced); Assert.Equal(24_000, check.Issued);
                var actions = await db.AdminAudits.AsNoTracking().Select(a => a.Action).ToListAsync();
                foreach (var expected in new[] { "admin_signed_in", "admin_mfa_setup_started", "admin_mfa_enabled", "wallet_adjust_requested", "wallet_adjust_approved", "wallet_adjust", "wallet_adjust_refused" }) Assert.Contains(expected, actions);
                Assert.True(await db.AdminMembers.AsNoTracking().AnyAsync(x => x.UserId == owner && x.TotpConfirmedAt != null && x.TotpSecret != null && x.TotpPending == null));
            }
        }
        finally { Environment.SetEnvironmentVariable("LIFEVERSE_ADMIN_USER_IDS", oldIds); Environment.SetEnvironmentVariable("LIFEVERSE_ADMIN_MFA_TOKEN", oldMfa); }
    }
}
