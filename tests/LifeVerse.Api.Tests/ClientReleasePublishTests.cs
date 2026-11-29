using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Assets;
using LifeVerse.Api.Modules.Platform;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>Publishing a version of the game from the administration panel: the installer arrives in parts, only a newer version goes out, and the games are told of it and download it from the API.</summary>
public sealed class ClientReleaseStoreTests : IDisposable
{
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "lv-release-tests-" + Guid.NewGuid().ToString("N"));
    private readonly Clock _clock = new(); private readonly LocalObjectStore _store; private readonly ClientReleaseStore _releases; private readonly Guid _admin = Guid.NewGuid();
    private static readonly ClientReleaseOptions Configured = new() { Latest = "0.7.0", Minimum = "0.6.0", DownloadUrlWindows = "https://example.com/old.exe", Notes = "antiga" };

    public ClientReleaseStoreTests() { _store = new LocalObjectStore(Path.Combine(_folder, "store")); _releases = new ClientReleaseStore(_store, _clock, Configured, Path.Combine(_folder, "staging")); }
    public void Dispose() { try { Directory.Delete(_folder, true); } catch (IOException) { } }

    private static byte[] Installer(string version, int size = 5000, byte seed = 7) => TestInstaller.Of(version, size, seed);

    private async Task<Guid> Send(byte[] bytes, int part = 1500)
    {
        var upload = _releases.Begin();
        for (var at = 0; at < bytes.Length; at += part)
        {
            var (received, error) = await _releases.AppendAsync(upload, at, new MemoryStream(bytes, at, Math.Min(part, bytes.Length - at)), default);
            Assert.Null(error); Assert.Equal(Math.Min(bytes.Length, at + part), received);
        }
        return upload;
    }

    [Fact]
    public async Task APublishedInstallerBecomesTheCurrentVersionWithItsChecksum()
    {
        Assert.Null(await _releases.CurrentAsync(default));
        var bytes = Installer("0.7.1"); var outcome = await _releases.PublishAsync(await Send(bytes), " 0.7.1 ", true, " correções ", _admin, default);
        var release = Assert.IsType<PublishedRelease>(outcome.Release);
        Assert.Equal(("0.7.1", "0.7.1", "correções", "LifeVerse-Setup-0.7.1.exe", (long)bytes.Length), (release.Version, release.Minimum, release.Notes, release.FileName, release.Size));
        Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), release.Sha256);
        await using var stream = await _releases.OpenInstallerAsync(release, default); var copy = new MemoryStream(); await stream!.CopyToAsync(copy); Assert.Equal(bytes, copy.ToArray());
        // another instance of the API, or the same one after a restart, reads the same
        var other = new ClientReleaseStore(_store, _clock, Configured, Path.Combine(_folder, "staging2")); Assert.Equal(release, await other.CurrentAsync(default));
    }

    [Fact]
    public async Task AnOptionalVersionLeavesTheMinimumAsItWas()
    {
        var first = await _releases.PublishAsync(await Send(Installer("0.7.1")), "0.7.1", false, "", _admin, default); Assert.Equal(("0.7.1", "0.6.0"), (first.Release!.Version, first.Release.Minimum));
        var second = await _releases.PublishAsync(await Send(Installer("0.8.0", seed: 8)), "0.8.0", true, "", _admin, default); Assert.Equal("0.8.0", second.Release!.Minimum);
        var third = await _releases.PublishAsync(await Send(Installer("0.8.1", seed: 9)), "0.8.1", false, "", _admin, default); Assert.Equal(("0.8.1", "0.8.0"), (third.Release!.Version, third.Release.Minimum));
    }

    [Theory]
    [InlineData("0.7", "bad_version")] [InlineData("v0.7.1", "bad_version")] [InlineData("0.7.1-beta", "bad_version")] [InlineData("../0.7.1", "bad_version")] [InlineData("", "bad_version")]
    [InlineData("0.7.0", "version_not_newer")] [InlineData("0.6.9", "version_not_newer")]
    public async Task OnlyAWellFormedNewerVersionIsPublished(string version, string error)
    {
        var outcome = await _releases.PublishAsync(await Send(Installer("0.7.1")), version, true, "", _admin, default);
        Assert.Equal(error, outcome.Error); Assert.Null(outcome.Release); Assert.NotEmpty(outcome.Message!); Assert.Null(await _releases.CurrentAsync(default));
    }

    [Fact]
    public async Task WhatIsNotAWindowsProgramOrIsNotThereIsRefused()
    {
        var text = await Send("isto não é um programa"u8.ToArray()); Assert.Equal("not_an_installer", (await _releases.PublishAsync(text, "0.7.1", true, "", _admin, default)).Error);
        Assert.Equal("unknown_upload", (await _releases.PublishAsync(Guid.NewGuid(), "0.7.1", true, "", _admin, default)).Error);
        Assert.Equal("notes_too_long", (await _releases.PublishAsync(text, "0.7.1", true, new string('x', 1001), _admin, default)).Error);
    }

    [Fact]
    public async Task TheInstallerHasToBeOfTheVersionItIsPublishedAs()
    {
        var other = await _releases.PublishAsync(await Send(Installer("0.7.1")), "0.7.2", true, "", _admin, default); Assert.Equal("version_mismatch", other.Error); Assert.Contains("0.7.1", other.Message);
        var silent = Installer("0.7.2"); Array.Clear(silent, TestInstaller.VersionAt + 8, 8);
        Assert.Equal("no_version", (await _releases.PublishAsync(await Send(silent), "0.7.2", true, "", _admin, default)).Error);
        var none = Installer("0.7.2"); Array.Clear(none, TestInstaller.VersionAt, 16);
        Assert.Equal("no_version", (await _releases.PublishAsync(await Send(none), "0.7.2", true, "", _admin, default)).Error);
        Assert.Null(await _releases.CurrentAsync(default));
    }

    [Fact]
    public async Task APartOutOfPlaceOrTooLargeChangesNothing()
    {
        var upload = await Send(Installer("0.7.1", 3000));
        Assert.Equal((3000L, "wrong_offset"), await _releases.AppendAsync(upload, 0, new MemoryStream(Installer("0.7.1", 100)), default));
        Assert.Equal((3000L, "too_large"), await _releases.AppendAsync(upload, 3000, new MemoryStream(new byte[ClientReleaseStore.MaxPartBytes + 1]), default));
        Assert.Equal(3000, _releases.Received(upload));
        Assert.Equal(((long?)null, "unknown_upload"), await _releases.AppendAsync(Guid.NewGuid(), 0, new MemoryStream([1]), default));
    }

    [Fact]
    public async Task AbandonedUploadsAreThrownAwayAfterADay()
    {
        var old = await Send(Installer("0.7.1")); _clock.Now = DateTimeOffset.UtcNow.AddDays(2); var fresh = _releases.Begin();
        Assert.Null(_releases.Received(old)); Assert.Equal(0, _releases.Received(fresh));
    }

    [Fact]
    public async Task WithdrawingGivesTheWordBackToTheConfiguration()
    {
        await _releases.PublishAsync(await Send(Installer("0.7.1")), "0.7.1", true, "", _admin, default); await _releases.WithdrawAsync(default);
        Assert.Null(await _releases.CurrentAsync(default));
        Assert.NotNull((await _releases.PublishAsync(await Send(Installer("0.7.1")), "0.7.1", true, "", _admin, default)).Release);
    }

    [Fact]
    public async Task ADamagedManifestPublishesNothing()
    {
        await _store.PutAsync(ClientReleaseStore.ManifestKey, "{ isto não é json"u8.ToArray(), default); Assert.Null(await _releases.CurrentAsync(default));
    }

    [Theory]
    [InlineData("http", "", "", "http://api.example.com")] [InlineData("http", "https", "", "https://api.example.com")] [InlineData("http", "https, http", "", "https://api.example.com")]
    [InlineData("https", "", "", "https://api.example.com")] [InlineData("http", "ftp", "", "http://api.example.com")] [InlineData("http", "", "https://jogo.example.com", "https://jogo.example.com")] [InlineData("http", "", "javascript:x", "http://api.example.com")]
    public void TheDownloadLinkPointsWhereThePlayersReachTheApi(string scheme, string reported, string configured, string expected)
    {
        var context = new DefaultHttpContext(); context.Request.Scheme = scheme; context.Request.Host = new HostString("api.example.com"); if (reported.Length > 0) context.Request.Headers["X-Forwarded-Proto"] = reported;
        Assert.Equal(expected, ClientReleaseEndpoints.BaseUrl(context.Request, new ClientReleaseOptions { PublicBaseUrl = configured }));
    }
}

/// <summary>Bytes that begin as a Windows program does and carry the version resource of one.</summary>
internal static class TestInstaller
{
    public const int VersionAt = 64;
    public static byte[] Of(string version, int size, byte seed)
    {
        var bytes = new byte[size]; new Random(seed).NextBytes(bytes); bytes[0] = (byte)'M'; bytes[1] = (byte)'Z';
        if (size < VersionAt + 16) return bytes;
        var parts = version.Split('.').Select(uint.Parse).ToArray();
        new byte[] { 0xBD, 0x04, 0xEF, 0xFE, 0x00, 0x00, 0x01, 0x00 }.CopyTo(bytes, VersionAt);
        BitConverter.GetBytes(parts[0] << 16 | parts[1]).CopyTo(bytes, VersionAt + 8); BitConverter.GetBytes(parts[2] << 16).CopyTo(bytes, VersionAt + 12);
        return bytes;
    }
}

/// <summary>The same through HTTP, with the routes as the API maps them.</summary>
[Collection("AdminEnvironment")]
public sealed class ClientReleaseHttpTests : IAsyncLifetime
{
    private sealed class HeaderUser(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(Request.Headers.TryGetValue("X-Test-User", out var user)
            ? AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, user.ToString())], "test")), "test")) : AuthenticateResult.NoResult());
    }

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "lv-release-http-" + Guid.NewGuid().ToString("N"));
    private readonly Guid _admin = Guid.NewGuid(); private readonly string _database = Guid.NewGuid().ToString();
    private readonly string? _oldIds = Environment.GetEnvironmentVariable("LIFEVERSE_ADMIN_USER_IDS"), _oldMfa = Environment.GetEnvironmentVariable("LIFEVERSE_ADMIN_MFA_TOKEN");
    private WebApplication _app = null!; private HttpClient _http = null!;

    public async Task InitializeAsync()
    {
        Environment.SetEnvironmentVariable("LIFEVERSE_ADMIN_USER_IDS", _admin.ToString()); Environment.SetEnvironmentVariable("LIFEVERSE_ADMIN_MFA_TOKEN", "mfa-de-teste");
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0"); builder.Logging.ClearProviders();
        var options = new ClientReleaseOptions { Latest = "0.7.0", Minimum = "0.7.0", DownloadUrlLinux = "https://example.com/linux.tar.gz" };
        var releases = new ClientReleaseStore(new LocalObjectStore(Path.Combine(_folder, "store")), TimeProvider.System, options, Path.Combine(_folder, "staging"));
        builder.Services.AddSingleton(options); builder.Services.AddSingleton(releases); builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddDbContext<LifeVerseDbContext>(o => o.UseInMemoryDatabase(_database));
        builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, HeaderUser>("test", null); builder.Services.AddAuthorization();
        _app = builder.Build(); _app.UseAuthentication(); _app.UseAuthorization(); _app.MapClientReleaseEndpoints(); await _app.StartAsync();
        _http = new HttpClient { BaseAddress = new Uri(_app.Urls.First()) };
    }

    public async Task DisposeAsync()
    {
        _http.Dispose(); await _app.DisposeAsync();
        Environment.SetEnvironmentVariable("LIFEVERSE_ADMIN_USER_IDS", _oldIds); Environment.SetEnvironmentVariable("LIFEVERSE_ADMIN_MFA_TOKEN", _oldMfa);
        try { Directory.Delete(_folder, true); } catch (IOException) { }
    }

    private async Task<HttpResponseMessage> Ask(HttpMethod method, string path, Guid? user = null, string mfa = "mfa-de-teste", HttpContent? body = null, string? proto = null)
    {
        var request = new HttpRequestMessage(method, path) { Content = body };
        if (user is { } who) request.Headers.Add("X-Test-User", who.ToString()); request.Headers.Add("X-Admin-MFA", mfa); if (proto != null) request.Headers.Add("X-Forwarded-Proto", proto);
        return await _http.SendAsync(request);
    }

    private static async Task<JsonElement> Body(HttpResponseMessage response) => (await response.Content.ReadFromJsonAsync<JsonElement>());

    [Fact]
    public async Task OnlyTheAdministratorPublishes()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Ask(HttpMethod.Post, "/api/v1/admin/releases/uploads")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Ask(HttpMethod.Post, "/api/v1/admin/releases/uploads", Guid.NewGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Ask(HttpMethod.Post, "/api/v1/admin/releases/uploads", _admin, "errado")).StatusCode);
        var some = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Forbidden, (await Ask(HttpMethod.Put, $"/api/v1/admin/releases/uploads/{some}?offset=0", Guid.NewGuid(), body: new ByteArrayContent([1]))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Ask(HttpMethod.Post, $"/api/v1/admin/releases/uploads/{some}/publish", Guid.NewGuid(), body: JsonContent.Create(new { version = "9.9.9" }))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Ask(HttpMethod.Delete, "/api/v1/admin/releases/current", Guid.NewGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Ask(HttpMethod.Get, "/api/v1/admin/releases", Guid.NewGuid())).StatusCode);
    }

    [Fact]
    public async Task AnInstallerSentInPartsReachesTheGames()
    {
        var before = await Body(await Ask(HttpMethod.Get, "/api/v1/client/release?platform=windows")); Assert.Equal("0.7.0", before.GetProperty("latest").GetString());
        var bytes = TestInstaller.Of("0.7.1", 9 * 1024 * 1024 + 123, 3);   // larger than one part of the panel
        var upload = (await Body(await Ask(HttpMethod.Post, "/api/v1/admin/releases/uploads", _admin))).GetProperty("uploadId").GetGuid();
        const int part = 8 * 1024 * 1024;
        var first = await Ask(HttpMethod.Put, $"/api/v1/admin/releases/uploads/{upload}?offset=0", _admin, body: new ByteArrayContent(bytes, 0, part)); Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var again = await Ask(HttpMethod.Put, $"/api/v1/admin/releases/uploads/{upload}?offset=0", _admin, body: new ByteArrayContent(bytes, 0, 100)); Assert.Equal(HttpStatusCode.Conflict, again.StatusCode); Assert.Equal(part, (await Body(again)).GetProperty("received").GetInt64());
        Assert.Equal(part, (await Body(await Ask(HttpMethod.Get, $"/api/v1/admin/releases/uploads/{upload}", _admin))).GetProperty("received").GetInt64());
        Assert.Equal(HttpStatusCode.OK, (await Ask(HttpMethod.Put, $"/api/v1/admin/releases/uploads/{upload}?offset={part}", _admin, body: new ByteArrayContent(bytes, part, bytes.Length - part))).StatusCode);
        var old = await Ask(HttpMethod.Post, $"/api/v1/admin/releases/uploads/{upload}/publish", _admin, body: JsonContent.Create(new { version = "0.7.0", mandatory = true, notes = "" })); Assert.Equal(HttpStatusCode.BadRequest, old.StatusCode); Assert.Contains("maior", (await Body(old)).GetProperty("message").GetString());
        var published = await Ask(HttpMethod.Post, $"/api/v1/admin/releases/uploads/{upload}/publish", _admin, body: JsonContent.Create(new { version = "0.7.1", mandatory = true, notes = "Fotos grandes" })); Assert.Equal(HttpStatusCode.OK, published.StatusCode);

        var told = await Body(await Ask(HttpMethod.Get, "/api/v1/client/release?platform=windows", proto: "https"));
        Assert.Equal(("0.7.1", "0.7.1", "Fotos grandes"), (told.GetProperty("latest").GetString(), told.GetProperty("minimum").GetString(), told.GetProperty("notes").GetString()));
        var link = new Uri(told.GetProperty("downloadUrl").GetString()!); Assert.Equal(("https", "/api/v1/client/download/LifeVerse-Setup-0.7.1.exe"), (link.Scheme, link.AbsolutePath));
        Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), told.GetProperty("sha256").GetString());
        var download = await Ask(HttpMethod.Get, link.AbsolutePath); Assert.Equal(HttpStatusCode.OK, download.StatusCode); Assert.Equal(bytes.Length, download.Content.Headers.ContentLength); Assert.Equal(bytes, await download.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await Ask(HttpMethod.Get, "/api/v1/client/download/LifeVerse-Setup-0.7.0.exe")).StatusCode);
        Assert.Equal("https://example.com/linux.tar.gz", (await Body(await Ask(HttpMethod.Get, "/api/v1/client/release?platform=linux"))).GetProperty("downloadUrl").GetString());

        using (var scope = _app.Services.CreateScope()) { var audit = Assert.Single(scope.ServiceProvider.GetRequiredService<LifeVerseDbContext>().AdminAudits); Assert.Equal(("client_release_published_0.7.1_mandatory", _admin), (audit.Action, audit.AdminUserId)); }
        Assert.Equal(HttpStatusCode.NoContent, (await Ask(HttpMethod.Delete, "/api/v1/admin/releases/current", _admin)).StatusCode);
        Assert.Equal("0.7.0", (await Body(await Ask(HttpMethod.Get, "/api/v1/client/release?platform=windows"))).GetProperty("latest").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await Ask(HttpMethod.Get, link.AbsolutePath)).StatusCode);
    }
}
