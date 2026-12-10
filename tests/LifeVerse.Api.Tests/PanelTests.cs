using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Identity;
using LifeVerse.Api.Modules.Platform;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>The panel as a service of its own: which addresses may call the API, how an account learns it is an administrator's, and changing one's own password.</summary>
public sealed class PanelOriginTests
{
    [Theory]
    [InlineData(null, "")] [InlineData("", "")] [InlineData("*", "")] [InlineData("https://*.example.com", "")] [InlineData("ftp://example.com", "")] [InlineData("painel.example.com", "")]
    [InlineData("https://painel.example.com/", "https://painel.example.com")] [InlineData("https://painel.example.com/entrar?x=1", "https://painel.example.com")]
    [InlineData(" https://a.example.com , http://localhost:8080 , https://a.example.com ", "https://a.example.com|http://localhost:8080")]
    public void OnlyPlainWebOriginsAreAllowed(string? configured, string expected) => Assert.Equal(expected, string.Join('|', PanelOrigins.Parse(configured)));
}

public sealed class OwnPasswordTests : IDisposable
{
    private readonly LifeVerseDbContext _db = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly Guid _ana = Guid.NewGuid(), _here = Guid.NewGuid(), _there = Guid.NewGuid();
    private readonly AuthService _auth;

    public OwnPasswordTests()
    {
        var jwt = new JwtOptions { Issuer = "t", Audience = "t", SigningKey = new string('k', 48) };
        _auth = new AuthService(_db, new TokenService(jwt, TimeProvider.System), jwt, TimeProvider.System, NullLogger<AuthService>.Instance);
        var user = new User { Id = _ana, Username = "ana", NormalizedUsername = "ANA", Email = "ana@example.test", NormalizedEmail = "ANA@EXAMPLE.TEST", PasswordHash = "", Status = "active", CreatedAt = DateTimeOffset.UtcNow };
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, "Antiga123"); _db.Users.Add(user);
        foreach (var id in new[] { _here, _there }) _db.Sessions.Add(new Session { Id = id, UserId = _ana, FamilyId = id, RefreshTokenHash = id.ToString("N"), CreatedAt = DateTimeOffset.UtcNow, ExpiresAt = DateTimeOffset.UtcNow.AddDays(3) });
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    [Theory]
    [InlineData("errada", "Nova1234", "wrong_password")] [InlineData("", "Nova1234", "wrong_password")] [InlineData(null, "Nova1234", "wrong_password")]
    [InlineData("Antiga123", "curta", "weak_password")] [InlineData("Antiga123", "semmaiuscula1", "weak_password")] [InlineData("Antiga123", null, "weak_password")] [InlineData("Antiga123", "Antiga123", "same_password")]
    public async Task NothingChangesWhenThePasswordIsRefused(string? current, string? wanted, string why)
    {
        var before = _db.Users.Single().PasswordHash;
        Assert.Equal(why, await _auth.ChangePasswordAsync(_ana, _here, current, wanted, default));
        Assert.Equal(before, _db.Users.Single().PasswordHash); Assert.All(_db.Sessions, s => Assert.Null(s.RevokedAt));
    }

    [Fact]
    public async Task TheNewPasswordEndsEveryOtherSignIn()
    {
        Assert.Null(await _auth.ChangePasswordAsync(_ana, _here, "Antiga123", "Nova1234", default));
        Assert.Null(_db.Sessions.Single(s => s.Id == _here).RevokedAt); Assert.NotNull(_db.Sessions.Single(s => s.Id == _there).RevokedAt);
        var user = _db.Users.Single();
        Assert.Equal(PasswordVerificationResult.Success, new PasswordHasher<User>().VerifyHashedPassword(user, user.PasswordHash, "Nova1234"));
        Assert.Equal("wrong_password", await _auth.ChangePasswordAsync(_ana, _here, "Antiga123", "Outra1234", default));
    }

    [Fact]
    public async Task ASuspendedAccountChangesNothing()
    {
        _db.Users.Single().Status = "suspended"; _db.SaveChanges();
        Assert.Equal("wrong_password", await _auth.ChangePasswordAsync(_ana, _here, "Antiga123", "Nova1234", default));
    }
}

/// <summary>The same through HTTP, with the administration routes as the API maps them.</summary>
[Collection("AdminEnvironment")]
public sealed class PanelHttpTests : IAsyncLifetime
{
    private sealed class HeaderUser(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(Request.Headers.TryGetValue("X-Test-User", out var user)
            ? AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, user.ToString())], "test")), "test")) : AuthenticateResult.NoResult());
    }

    private readonly Guid _admin = Guid.NewGuid();
    private readonly string? _oldIds = Environment.GetEnvironmentVariable("LIFEVERSE_ADMIN_USER_IDS"), _oldMfa = Environment.GetEnvironmentVariable("LIFEVERSE_ADMIN_MFA_TOKEN");
    private WebApplication _app = null!; private HttpClient _http = null!;

    private async Task<WebApplication> Start(string? panelUrl)
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0"); builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Panel:Url"] = panelUrl, ["Panel:Origins"] = "https://painel.example.com" });
        builder.Services.AddSingleton(TimeProvider.System); builder.Services.AddDbContext<LifeVerseDbContext>(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, HeaderUser>("test", null); builder.Services.AddAuthorization();
        builder.Services.AddCors(o => o.AddPolicy(PanelOrigins.Policy, p => PanelOrigins.Apply(p, builder.Configuration["Panel:Origins"])));
        var app = builder.Build(); app.UseCors(PanelOrigins.Policy); app.UseAuthentication(); app.UseAuthorization(); app.MapAdminEndpoints(); await app.StartAsync(); return app;
    }

    public async Task InitializeAsync()
    {
        Environment.SetEnvironmentVariable("LIFEVERSE_ADMIN_USER_IDS", _admin.ToString()); Environment.SetEnvironmentVariable("LIFEVERSE_ADMIN_MFA_TOKEN", "mfa-de-teste");
        _app = await Start(null); _http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = new Uri(_app.Urls.First()) };
    }

    public async Task DisposeAsync()
    {
        _http.Dispose(); await _app.DisposeAsync();
        Environment.SetEnvironmentVariable("LIFEVERSE_ADMIN_USER_IDS", _oldIds); Environment.SetEnvironmentVariable("LIFEVERSE_ADMIN_MFA_TOKEN", _oldMfa);
    }

    private async Task<HttpResponseMessage> Ask(HttpMethod method, string path, Guid? user = null, string? mfa = null, string? origin = null)
    {
        var request = new HttpRequestMessage(method, path); if (user is { } who) request.Headers.Add("X-Test-User", who.ToString()); if (mfa != null) request.Headers.Add("X-Admin-MFA", mfa); if (origin != null) request.Headers.Add("Origin", origin);
        if (method == HttpMethod.Options) { request.Headers.Add("Access-Control-Request-Method", "GET"); request.Headers.Add("Access-Control-Request-Headers", "authorization,x-admin-mfa"); }
        return await _http.SendAsync(request);
    }

    [Fact]
    public async Task AnAccountLearnsOnlyWhetherItIsAnAdministrators()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Ask(HttpMethod.Get, "/api/v1/admin/status")).StatusCode);
        async Task<bool> Status(Guid who) => (await (await Ask(HttpMethod.Get, "/api/v1/admin/status", who)).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("isAdmin").GetBoolean();
        Assert.True(await Status(_admin)); Assert.False(await Status(Guid.NewGuid()));
    }

    [Fact]
    public async Task TheSecondStepNeedsTheAccountAndTheCode()
    {
        var passed = await Ask(HttpMethod.Post, "/api/v1/admin/verify", _admin, "mfa-de-teste"); Assert.Equal(HttpStatusCode.OK, passed.StatusCode);
        // what the panel keeps is a short session of its own, not the code: it opens the administration for this account only
        var token = (await passed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!; Assert.StartsWith("lva1.", token);
        foreach (var (who, code) in new[] { (_admin, "errado"), (_admin, ""), (_admin, "mfa-de-test"), (Guid.NewGuid(), "mfa-de-teste") }) Assert.Equal(HttpStatusCode.Forbidden, (await Ask(HttpMethod.Post, "/api/v1/admin/verify", who, code)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Ask(HttpMethod.Post, "/api/v1/admin/verify", mfa: "mfa-de-teste")).StatusCode);
        // without a code configured on the server nobody passes
        Environment.SetEnvironmentVariable("LIFEVERSE_ADMIN_MFA_TOKEN", ""); Assert.Equal(HttpStatusCode.Forbidden, (await Ask(HttpMethod.Post, "/api/v1/admin/verify", _admin, "")).StatusCode);
    }

    [Fact]
    public async Task OnlyTheAddressOfThePanelMayCallFromABrowser()
    {
        var allowed = await Ask(HttpMethod.Options, "/api/v1/admin/status", origin: "https://painel.example.com"); Assert.Equal("https://painel.example.com", Assert.Single(allowed.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.Contains("X-Admin-MFA", string.Join(',', allowed.Headers.GetValues("Access-Control-Allow-Headers")), StringComparison.OrdinalIgnoreCase); Assert.False(allowed.Headers.Contains("Access-Control-Allow-Credentials"));
        Assert.False((await Ask(HttpMethod.Options, "/api/v1/admin/status", origin: "https://outro.example.com")).Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task OldBookmarksGoToThePanelWhenItsAddressIsKnown()
    {
        foreach (var old in new[] { "/admin", "/admin/economia" }) Assert.Equal(HttpStatusCode.NotFound, (await Ask(HttpMethod.Get, old)).StatusCode);
        await using var other = await Start("https://painel.example.com"); using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = new Uri(other.Urls.First()) };
        var moved = await client.GetAsync("/admin"); Assert.Equal(HttpStatusCode.Redirect, moved.StatusCode); Assert.Equal("https://painel.example.com/", moved.Headers.Location!.ToString());
    }
}

/// <summary>Rules the pages of the panel keep, read from their files.</summary>
public sealed class PanelFilesTests
{
    private static readonly string Root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../.."));
    private static string Read(string path) => File.ReadAllText(Path.Combine(Root, path));
    private static string Scripts() => string.Join('\n', Directory.EnumerateFiles(Path.Combine(Root, "web/panel/public/js"), "*.js", SearchOption.AllDirectories).Select(File.ReadAllText));

    [Fact]
    public void ThePagesNeverPutServerDataInAsHtml()
    {
        var code = Scripts();
        foreach (var way in new[] { "innerHTML", "outerHTML", "insertAdjacentHTML", "document.write", "eval(", "new Function", "setAttribute(\"style\"" }) Assert.DoesNotContain(way, code);
    }

    [Fact]
    public void NothingSecretOutlivesTheTab()
    {
        var code = Scripts();
        Assert.DoesNotContain("localStorage.", code); Assert.DoesNotContain("document.cookie", code); Assert.DoesNotContain("indexedDB", code);
        // the only things kept for the tab: the token that renews the sign-in and the theme; never the MFA code nor the password
        var kept = Regex.Matches(code, @"sessionStorage\.setItem\(([^,]+),").Select(m => m.Groups[1].Value.Trim()).ToHashSet();
        Assert.True(kept.SetEquals(["KEPT", "\"lv.theme\""]), string.Join(", ", kept));
        Assert.Contains("path.startsWith(\"/api/v1/admin/\")", Read("web/panel/public/js/api.js"));   // the MFA code goes only to the administration
    }

    [Fact]
    public void ThePageRunsOnlyItsOwnScripts()
    {
        var page = Read("web/panel/public/index.html"); Assert.All(Regex.Matches(page, "<script[^>]*>").Select(m => m.Value), tag => Assert.Contains("src=", tag));
        var rules = Read("web/panel/default.conf.template"); Assert.Contains("default-src 'none'", rules); Assert.Contains("script-src 'self';", rules); Assert.DoesNotContain("unsafe-", rules); Assert.Contains("connect-src 'self' ${API_URL}", rules); Assert.Contains("frame-ancestors 'none'", rules);
    }

    [Fact]
    public void EveryChangeToSomebodyAsksForAReason()
    {
        var actions = Read("web/panel/public/js/admin/actions.js"); Assert.Contains("Motivo (obrigatório)", actions);
        var people = Read("web/panel/public/js/admin/people.js"); foreach (var path in new[] { "/block", "/unblock", "/password", "/revoke-sessions" }) Assert.Matches(@"change\([^\n]*" + Regex.Escape(path) + @"[^\n]*reason: a\.reason", people);
    }

    [Fact]
    public void EveryFileTheImageCopiesIsThere()
    {
        var copies = Regex.Matches(Read("web/panel/Dockerfile"), @"(?m)^COPY (.+) (\S+)\r?$").SelectMany(m => m.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToArray();
        Assert.Contains(copies, c => c.EndsWith(".ttf", StringComparison.Ordinal));
        Assert.All(copies, c => Assert.True(File.Exists(Path.Combine(Root, c)) || Directory.Exists(Path.Combine(Root, c)), c));
    }

    [Fact]
    public void TheStartScriptHasUnixLineEnds() => Assert.DoesNotContain("\r", Read("web/panel/40-lifeverse-config.sh"));
}
