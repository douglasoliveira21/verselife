using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Economy;
using LifeVerse.Api.Modules.Platform;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>Financial Core, phase 3: an authenticator per administrator, roles, the approval of large adjustments, the daily limit and the address in every audit record.</summary>
[Collection("AdminEnvironment")]
public sealed class AdminSecurityTests : IDisposable
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider { public DateTimeOffset Now = now; public override DateTimeOffset GetUtcNow() => Now; }

    private const string Shared = "codigo-unico-de-teste";
    private readonly LifeVerseDbContext _db = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options);
    private readonly Clock _clock = new(new DateTimeOffset(2026, 12, 10, 20, 0, 0, TimeSpan.Zero));
    private readonly Guid _owner = Guid.NewGuid(), _second = Guid.NewGuid(), _outsider = Guid.NewGuid(), _ana = Guid.NewGuid();
    private readonly string? _oldIds = Environment.GetEnvironmentVariable("LIFEVERSE_ADMIN_USER_IDS"), _oldMfa = Environment.GetEnvironmentVariable("LIFEVERSE_ADMIN_MFA_TOKEN");
    private readonly ServiceProvider _services;
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public AdminSecurityTests()
    {
        Environment.SetEnvironmentVariable("LIFEVERSE_ADMIN_USER_IDS", $"{_owner},{_second}"); Environment.SetEnvironmentVariable("LIFEVERSE_ADMIN_MFA_TOKEN", Shared);
        foreach (var (id, name) in new[] { (_owner, "dono"), (_second, "segunda"), (_outsider, "fora"), (_ana, "ana") })
            _db.Users.Add(new User { Id = id, Username = name, NormalizedUsername = name.ToUpperInvariant(), Email = $"{name}@t.l", NormalizedEmail = $"{name}@T.L".ToUpperInvariant(), PasswordHash = "x", Status = "active", CreatedAt = _clock.Now });
        _db.SaveChanges();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:SigningKey"] = new string('s', 64), ["Finance:ApprovalThreshold"] = "10000", ["Finance:DailyIssueLimit"] = "25000" }).Build();
        _services = new ServiceCollection().AddSingleton<IConfiguration>(configuration).AddSingleton<TimeProvider>(_clock).AddSingleton(_db).BuildServiceProvider();
    }

    public void Dispose() { Environment.SetEnvironmentVariable("LIFEVERSE_ADMIN_USER_IDS", _oldIds); Environment.SetEnvironmentVariable("LIFEVERSE_ADMIN_MFA_TOKEN", _oldMfa); _services.Dispose(); _db.Dispose(); }

    private HttpContext Ctx(Guid user, string mfa, string sid = "sessao-1")
    {
        var c = new DefaultHttpContext { RequestServices = _services, User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, user.ToString()), new Claim("sid", sid)], "test")) };
        c.Request.Headers["X-Admin-MFA"] = mfa; return c;
    }
    private static int Status(IResult r) => r is ForbidHttpResult ? 403 : r is IStatusCodeHttpResult { StatusCode: { } code } ? code : r is IValueHttpResult ? 200 : 0;
    private static JsonElement Body(IResult r) => JsonSerializer.SerializeToElement((r as IValueHttpResult)!.Value, Web);

    private async Task<string> SignInAsync(Guid user, string code, string sid = "sessao-1")
    {
        var answer = await AdminSecurity.VerifyAsync(Ctx(user, code, sid), _db, _clock, default); Assert.Equal(200, Status(answer));
        return Body(answer).GetProperty("token").GetString()!;
    }

    private async Task<string> SecretAsync(Guid user, string token)
    {
        var setup = await AdminSecurity.SetupAsync(Ctx(user, token), _db, _clock, default); Assert.Equal(200, Status(setup));
        return Body(setup).GetProperty("secret").GetString()!;
    }

    private string CodeAt(string secret, DateTimeOffset when) => Totp.Code(Totp.FromBase32(secret)!, Totp.Step(when));

    [Theory]   // the reference values of RFC 6238 (SHA-1, key "12345678901234567890"), last 6 digits
    [InlineData(59, "287082")] [InlineData(1111111109, "081804")] [InlineData(1234567890, "005924")] [InlineData(2000000000, "279037")]
    public void TheCodesAreTheOnesEveryAuthenticatorShows(long seconds, string expected)
    {
        var key = Encoding.ASCII.GetBytes("12345678901234567890");
        Assert.Equal(expected, Totp.Code(key, Totp.Step(DateTimeOffset.FromUnixTimeSeconds(seconds))));
        Assert.Equal(key, Totp.FromBase32(Totp.ToBase32(key)));
    }

    [Fact]
    public async Task TheSessionOfTheSecondStepBelongsToOnePersonOneSignInAndAShortTime()
    {
        var token = await SignInAsync(_owner, Shared);
        Assert.True(AdminEndpoints.Admin(Ctx(_owner, token), out _));                               // nobody configured yet: the owner holds every role
        Assert.False(AdminEndpoints.Admin(Ctx(_second, token), out _));                             // another person
        Assert.False(AdminEndpoints.Admin(Ctx(_owner, token, "outra-sessao"), out _));              // another sign-in of the same person
        Assert.False(AdminEndpoints.Admin(Ctx(_owner, token[..^2] + (token[^2] == 'A' ? "BB" : "AA")), out _));   // changed by hand
        _clock.Now += TimeSpan.FromMinutes(31); Assert.False(AdminEndpoints.Admin(Ctx(_owner, token), out _));     // after 30 minutes it is over
        Assert.Equal(403, Status(await AdminSecurity.VerifyAsync(Ctx(_outsider, Shared), _db, _clock, default)));  // not on the list
        Assert.Equal(403, Status(await AdminSecurity.VerifyAsync(Ctx(_owner, "errado"), _db, _clock, default)));
        Assert.Contains(await _db.AdminAudits.ToListAsync(), a => a.Action == "admin_mfa_failed" && a.AdminUserId == _owner);
    }

    [Fact]
    public async Task OnceTheAuthenticatorIsOnTheSharedCodeNoLongerOpensTheDoorAndNoCodeWorksTwice()
    {
        var token = await SignInAsync(_owner, Shared); var secret = await SecretAsync(_owner, token);
        Assert.Equal(400, Status(await AdminSecurity.ConfirmAsync(new AdminCodeRequest("000000"), Ctx(_owner, token), _db, _clock, default)));
        var first = CodeAt(secret, _clock.Now);
        Assert.Equal(204, Status(await AdminSecurity.ConfirmAsync(new AdminCodeRequest(first), Ctx(_owner, token), _db, _clock, default)));
        Assert.False(AdminEndpoints.Admin(Ctx(_owner, token), out _));                               // the sessions before the switch are over
        Assert.False(AdminEndpoints.Admin(Ctx(_owner, Shared), out _));                               // and the shared code is refused for this person
        Assert.Equal(403, Status(await AdminSecurity.VerifyAsync(Ctx(_owner, Shared), _db, _clock, default)));
        Assert.Equal(403, Status(await AdminSecurity.VerifyAsync(Ctx(_owner, first), _db, _clock, default)));   // the code used to confirm does not pass again
        _clock.Now += TimeSpan.FromSeconds(30); var next = CodeAt(secret, _clock.Now);
        var fresh = await SignInAsync(_owner, next); Assert.True(AdminEndpoints.Admin(Ctx(_owner, fresh), out _));
        Assert.Equal(403, Status(await AdminSecurity.VerifyAsync(Ctx(_owner, next), _db, _clock, default)));    // nor this one
        Assert.True(AdminEndpoints.Admin(Ctx(_second, Shared), out _));                               // the second person has no authenticator yet: the shared code still works for her
        Assert.DoesNotContain(secret, (await _db.AdminMembers.SingleAsync(x => x.UserId == _owner)).TotpSecret!);   // the secret is kept sealed
    }

    [Fact]
    public async Task EachRoleOpensOnlyItsOwnPartAndOnlySecurityChangesTheRoles()
    {
        var owner = await SignInAsync(_owner, Shared);
        Assert.Equal(409, Status(await AdminSecurity.RolesAsync(_owner, new AdminMemberRequest([AdminRoles.General], "tirando de mim"), Ctx(_owner, owner), _db, _clock, default)));   // keep_your_security_role
        Assert.Equal(409, Status(await AdminSecurity.RolesAsync(_outsider, new AdminMemberRequest([AdminRoles.Finance], "fora da lista"), Ctx(_owner, owner), _db, _clock, default)));  // not_listed
        Assert.Equal(400, Status(await AdminSecurity.RolesAsync(_second, new AdminMemberRequest([AdminRoles.Finance], ""), Ctx(_owner, owner), _db, _clock, default)));
        Assert.Equal(400, Status(await AdminSecurity.RolesAsync(_second, new AdminMemberRequest(["dono-de-tudo"], "papel que não existe"), Ctx(_owner, owner), _db, _clock, default)));
        var before = await SignInAsync(_second, Shared);
        Assert.Equal(204, Status(await AdminSecurity.RolesAsync(_second, new AdminMemberRequest([AdminRoles.Finance], "só o financeiro"), Ctx(_owner, owner), _db, _clock, default)));
        Assert.False(AdminEndpoints.Admin(Ctx(_second, before), out _, AdminRoles.Any));               // her old session ended with the change

        _clock.Now += TimeSpan.FromSeconds(1); var second = await SignInAsync(_second, Shared);
        Assert.True(AdminEndpoints.Admin(Ctx(_second, second), out _, AdminRoles.Finance));
        foreach (var other in new[] { AdminRoles.General, AdminRoles.Auditor, AdminRoles.Security }) Assert.False(AdminEndpoints.Admin(Ctx(_second, second), out _, other));
        Assert.Equal(403, Status(await AdminSecurity.MembersAsync(Ctx(_second, second), _db, default)));
        Assert.Equal(403, Status(await AdminSecurity.RolesAsync(_owner, new AdminMemberRequest([], "tentando tirar o dono"), Ctx(_second, second), _db, _clock, default)));
        var members = Body(await AdminSecurity.MembersAsync(Ctx(_owner, owner), _db, default));
        Assert.Equal(["finance"], members.EnumerateArray().Single(m => m.GetProperty("username").GetString() == "segunda").GetProperty("roles").EnumerateArray().Select(r => r.GetString()));

        _clock.Now += TimeSpan.FromSeconds(1);
        Assert.Equal(409, Status(await AdminSecurity.SwitchAsync(_owner, new AdminReasonRequest("me desligando"), false, Ctx(_owner, owner), _db, _clock, default)));
        Assert.Equal(204, Status(await AdminSecurity.SwitchAsync(_second, new AdminReasonRequest("saiu da equipe"), false, Ctx(_owner, owner), _db, _clock, default)));
        Assert.False(AdminEndpoints.Admin(Ctx(_second, second), out _, AdminRoles.Any));
        Assert.Equal(403, Status(await AdminSecurity.VerifyAsync(Ctx(_second, Shared), _db, _clock, default)));
        Assert.Equal(["admin_roles_changed", "admin_disabled"], (await _db.AdminAudits.Where(a => a.TargetId == _second && a.Action.StartsWith("admin_") && a.AdminUserId == _owner).OrderBy(a => a.CreatedAt).ToListAsync()).Select(a => a.Action).Distinct());
    }

    private async Task<long> BalanceAsync(Guid user) => (await _db.Wallets.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == user))?.AvailableCoins ?? 0;
    private async Task<IResult> AskAsync(Guid admin, long amount, string key) =>
        await EconomyAdmin.RequestAdjustAsync(admin, _ana, new WalletAdjustRequest(amount, "ajuste de teste", key), AdjustLimits.From(_services.GetRequiredService<IConfiguration>()), _services, _db, _clock, default);

    [Fact]
    public async Task ALargeAdjustmentWaitsForASecondPersonAndHappensOnlyOnce()
    {
        Assert.Equal(200, Status(await AskAsync(_owner, 9_999, "pequeno-0001")));                   // under the threshold: at once
        Assert.Equal(9_999, await BalanceAsync(_ana));

        var asked = await AskAsync(_owner, 10_000, "grande-00001"); Assert.Equal(202, Status(asked));
        var id = Body(asked).GetProperty("approvalId").GetGuid();
        Assert.Equal(202, Status(await AskAsync(_owner, 10_000, "grande-00001")));                  // the same request again: still the one approval
        Assert.Single(await _db.AdminApprovals.ToListAsync()); Assert.Equal(9_999, await BalanceAsync(_ana));

        var limits = AdjustLimits.From(_services.GetRequiredService<IConfiguration>());
        Assert.Equal(409, Status(await EconomyAdmin.ApproveAsAsync(_owner, id, new ApprovalDecisionRequest("eu mesmo"), limits, _services, _db, _clock, default)));   // same_person
        Assert.Equal(400, Status(await EconomyAdmin.ApproveAsAsync(_second, id, new ApprovalDecisionRequest(""), limits, _services, _db, _clock, default)));
        Assert.Equal(200, Status(await EconomyAdmin.ApproveAsAsync(_second, id, new ApprovalDecisionRequest("conferido com o ticket"), limits, _services, _db, _clock, default)));
        Assert.Equal(19_999, await BalanceAsync(_ana));
        Assert.Equal(409, Status(await EconomyAdmin.ApproveAsAsync(_second, id, new ApprovalDecisionRequest("de novo"), limits, _services, _db, _clock, default)));   // not_pending

        var approval = await _db.AdminApprovals.AsNoTracking().SingleAsync(); Assert.Equal("executed", approval.Status); Assert.Equal(_second, approval.DecidedBy);
        var audit = await _db.AdminAudits.AsNoTracking().SingleAsync(a => a.Action == "wallet_adjust_approved");
        Assert.Equal(_second, audit.AdminUserId);
        var meta = JsonDocument.Parse(audit.MetadataJson).RootElement;
        Assert.Equal(10_000, meta.GetProperty("amount").GetInt64()); Assert.Equal("ajuste de teste", meta.GetProperty("reason").GetString()); Assert.Equal("completed", meta.GetProperty("result").GetString()); Assert.Equal(_owner, meta.GetProperty("requestedBy").GetGuid());
        Assert.True((await Reconciliation.RunAsync(_db, _clock.Now, default)).Balanced);
    }

    [Fact]
    public async Task ARejectedOrExpiredRequestNeverTouchesTheWallet()
    {
        var limits = AdjustLimits.From(_services.GetRequiredService<IConfiguration>());
        var rejected = Body(await AskAsync(_owner, -15_000, "retirada-001")).GetProperty("approvalId").GetGuid();
        var expiring = Body(await AskAsync(_owner, 12_000, "vence-000001")).GetProperty("approvalId").GetGuid();
        var c = Ctx(_second, await SignInAsync(_second, Shared));
        Assert.Equal(200, Status(await EconomyAdmin.RejectAsync(rejected, new ApprovalDecisionRequest("não confere"), c, _db, _clock, default)));
        _clock.Now += TimeSpan.FromHours(25);
        var late = await EconomyAdmin.ApproveAsAsync(_second, expiring, new ApprovalDecisionRequest("tarde demais"), limits, _services, _db, _clock, default);
        Assert.Equal(409, Status(late)); Assert.Equal("expired", Body(late).GetProperty("status").GetString());
        Assert.Equal(0, await BalanceAsync(_ana)); Assert.Empty(await _db.LedgerTransactions.ToListAsync());
    }

    [Fact]
    public async Task NobodyIssuesMoreThanTheDailyLimitEvenWithApproval()
    {
        Assert.Equal(200, Status(await AskAsync(_owner, 9_000, "dia-00000001")));
        Assert.Equal(202, Status(await AskAsync(_owner, 12_000, "dia-00000002")));                  // waiting, but it counts: 21 000 of 25 000
        var refused = await AskAsync(_owner, 5_000, "dia-00000003"); Assert.Equal(422, Status(refused));
        Assert.Equal(4_000, Body(refused).GetProperty("remaining").GetInt64());
        Assert.Equal(200, Status(await AskAsync(_owner, -9_000, "dia-00000004")));                  // taking coins away is not issuing
        Assert.Equal(200, Status(await AskAsync(_second, 9_000, "dia-00000005")));                  // the limit is per person
        Assert.Contains(await _db.AdminAudits.ToListAsync(), a => a.Action == "wallet_adjust_refused" && a.MetadataJson.Contains("daily_issue_limit"));
        _clock.Now += TimeSpan.FromHours(24.5);                                                    // the request waiting has expired too
        Assert.Equal(200, Status(await AskAsync(_owner, 9_000, "dia-00000006")));
    }

    [Fact]
    public async Task EveryAuditRecordOfAnAdministratorsRequestCarriesTheAddress()
    {
        var app = new ApplicationBuilder(_services); app.UseAdminRequestStamp();
        app.Run(async c => { _db.AdminAudits.Add(new AdminAudit { Id = Guid.NewGuid(), AdminUserId = _owner, Action = "teste", MetadataJson = "{}", CreatedAt = _clock.Now }); await _db.SaveChangesAsync(); });
        var context = new DefaultHttpContext { RequestServices = _services }; context.Request.Path = "/api/v1/admin/economy/summary";
        context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.7"); context.Request.Headers.UserAgent = "Navegador de teste";
        await app.Build()(context);
        var record = await _db.AdminAudits.AsNoTracking().SingleAsync(a => a.Action == "teste");
        Assert.Equal("203.0.113.7", record.IpAddress); Assert.Equal("Navegador de teste", record.UserAgent);
    }
}
