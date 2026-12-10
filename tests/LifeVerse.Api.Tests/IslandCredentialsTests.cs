using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Platform;
using LifeVerse.IslandSupervisor;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>Financial Core, phase 4: every island server with a credential of its own, tied to its island and instance and short-lived, reaching only its own routes; the supervisor keeps the platform key.</summary>
public sealed class IslandCredentialsTests : IDisposable
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider { public DateTimeOffset Now = now; public override DateTimeOffset GetUtcNow() => Now; }

    private const string Key = "chave-da-plataforma-0123456789-abcdef";
    private readonly Clock _clock = new(new DateTimeOffset(2026, 12, 10, 22, 0, 0, TimeSpan.Zero));
    private readonly LifeVerseDbContext _db = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly Guid _island = Guid.NewGuid(), _other = Guid.NewGuid(), _instance = Guid.NewGuid(), _otherInstance = Guid.NewGuid();

    public IslandCredentialsTests()
    {
        var owner = Guid.NewGuid();
        _db.Islands.AddRange(new Island { Id = _island, OwnerUserId = owner, Name = "Minha", Slug = "minha", Size = 256 }, new Island { Id = _other, OwnerUserId = owner, Name = "Outra", Slug = "outra", Size = 256 });
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    private IConfiguration Config(bool platformKeyOnIslandRoutes = true) => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["IslandServer:SharedKey"] = Key, ["IslandServer:PlatformKeyOnIslandRoutes"] = platformKeyOnIslandRoutes ? "true" : "false" }).Build();

    private HttpContext Ctx(IConfiguration config, string key, string path = "/")
    {
        var services = new ServiceCollection().AddSingleton(config).AddSingleton<TimeProvider>(_clock).BuildServiceProvider();
        var c = new DefaultHttpContext { RequestServices = services }; c.Request.Path = path; c.Request.Headers["X-LifeVerse-Service-Key"] = key; return c;
    }

    /// <summary>What the gate answers for a call: the status it sets, or 200 when the route runs.</summary>
    private async Task<int> GateAsync(IConfiguration config, string key, string path)
    {
        var context = Ctx(config, key, path); var ran = false;
        var app = new ApplicationBuilder(context.RequestServices); app.UseIslandCredentialScope(); app.Run(_ => { ran = true; return Task.CompletedTask; });
        await app.Build()(context);
        return ran ? 200 : context.Response.StatusCode;
    }

    private static int Status(IResult r) => r is ForbidHttpResult ? 403 : r is IStatusCodeHttpResult { StatusCode: { } code } ? code : 200;

    [Fact]
    public async Task AnIslandReachesOnlyItsOwnRoutes()
    {
        var config = Config(); var (mine, expires) = IslandCredentials.Issue(config, _island, _instance, _clock.Now);
        Assert.Equal(_clock.Now.AddHours(2), expires);
        foreach (var path in new[] { $"/api/v1/platform/servers/{_instance}/heartbeat", $"/api/v1/platform/servers/{_instance}/script-payment", $"/api/v1/platform/servers/{_instance}", "/api/v1/platform/servers/register", "/api/v1/platform/entry-tokens/validate", $"/api/v1/platform/avatars/{Guid.NewGuid()}/appearance" })
            Assert.Equal(200, await GateAsync(config, mine, path));
        foreach (var path in new[] { $"/api/v1/platform/servers/{_otherInstance}/script-payment", $"/api/v1/platform/servers/{_otherInstance}/heartbeat", "/api/v1/platform/supervisor/pending", "/api/v1/platform/supervisor/island-credentials", $"/api/v1/platform/welcome-island/{_island}", "/api/v1/platform/search/reindex" })
            Assert.Equal(403, await GateAsync(config, mine, path));
        Assert.Equal(401, await GateAsync(config, mine[..^4] + "AAAA", $"/api/v1/platform/servers/{_instance}/heartbeat"));         // changed by hand
        Assert.Equal(401, await GateAsync(config, "qualquer-coisa-com-mais-de-32-letras-aqui", $"/api/v1/platform/servers/{_instance}/heartbeat"));
        _clock.Now += TimeSpan.FromHours(2); Assert.Equal(401, await GateAsync(config, mine, $"/api/v1/platform/servers/{_instance}/heartbeat"));   // it does not last
        var otherKey = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["IslandServer:SharedKey"] = Key + "-outra" }).Build();
        Assert.Null(IslandCredentials.Read(otherKey, IslandCredentials.Issue(config, _island, _instance, _clock.Now).Token, _clock.Now));   // signed with the platform key: another key, another platform
    }

    [Fact]
    public async Task ThePlatformKeyCanBeTakenAwayFromTheIslandRoutes()
    {
        Assert.Equal(200, await GateAsync(Config(), Key, $"/api/v1/platform/servers/{_instance}/script-payment"));   // as before, until the islands run with credentials
        var closed = Config(platformKeyOnIslandRoutes: false);
        Assert.Equal(403, await GateAsync(closed, Key, $"/api/v1/platform/servers/{_instance}/script-payment"));
        Assert.Equal(403, await GateAsync(closed, Key, "/api/v1/platform/servers/register"));
        Assert.Equal(200, await GateAsync(closed, Key, "/api/v1/platform/supervisor/pending"));
        Assert.Equal(200, await GateAsync(closed, Key, "/api/v1/platform/supervisor/island-credentials"));
        Assert.Equal(200, await GateAsync(closed, IslandCredentials.Issue(closed, _island, _instance, _clock.Now).Token, $"/api/v1/platform/servers/{_instance}/script-payment"));
    }

    [Fact]
    public async Task OnlyTheSupervisorIssuesCredentialsAndAnIslandRegistersOnlyAsItself()
    {
        var config = Config(); var mine = IslandCredentials.Issue(config, _island, _instance, _clock.Now).Token;
        Assert.Equal(403, Status(await PlatformEndpoints.RegisterAsync(new RegisterServerRequest(_instance, _other, "h", 7777), Ctx(config, mine), config, _db, _clock, default)));
        Assert.Equal(403, Status(await PlatformEndpoints.RegisterAsync(new RegisterServerRequest(_otherInstance, _island, "h", 7777), Ctx(config, mine), config, _db, _clock, default)));
        Assert.Empty(await _db.ServerInstances.ToListAsync());   // registering as itself is in IslandCredentialsPostgresTests (it needs a real database)
    }

    private sealed class Child : IChildProcess { public bool HasExited => false; public int? ExitCode => null; public void Stop(TimeSpan grace) { } }
    private sealed class Launcher : IProcessLauncher { public List<IslandLaunch> Started { get; } = []; public IChildProcess Start(IslandLaunch launch) { Started.Add(launch); return new Child(); } }
    private sealed class Pending(Guid island) : IPendingIslands { public Task<IReadOnlyList<PendingIsland>> GetAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<PendingIsland>>([new PendingIsland(island, "ilha")]); }
    private sealed class Credentials(string? answer) : IIslandCredentials { public List<(Guid, Guid)> Asked { get; } = []; public Task<string?> IssueAsync(Guid island, Guid instance, CancellationToken ct) { Asked.Add((island, instance)); return Task.FromResult(answer); } }

    [Fact]
    public async Task TheSupervisorGivesTheIslandItsOwnCredentialAndNeverThePlatformKey()
    {
        var options = new SupervisorOptions(BaseEnvironment: new Dictionary<string, string> { ["LIFEVERSE_API_URL"] = "http://api", ["LIFEVERSE_SERVICE_KEY"] = Key });
        var launcher = new Launcher(); var credentials = new Credentials("lvi1.credencial-de-teste-com-mais-de-32-letras");
        await new IslandProcessSupervisor(options, new Pending(_island), launcher, () => _clock.Now, _ => { }, credentials).TickAsync(default);
        var launch = Assert.Single(launcher.Started);
        Assert.Equal("lvi1.credencial-de-teste-com-mais-de-32-letras", launch.Environment["LIFEVERSE_ISLAND_CREDENTIAL"]);
        Assert.Equal("", launch.Environment["LIFEVERSE_SERVICE_KEY"]);   // set empty, so the key the supervisor was started with is not inherited either
        Assert.Equal((_island, launch.InstanceId), Assert.Single(credentials.Asked));

        var older = new Launcher();   // an API that does not issue credentials yet: the island starts the old way
        await new IslandProcessSupervisor(options, new Pending(_island), older, () => _clock.Now, _ => { }, new Credentials(null)).TickAsync(default);
        Assert.Equal(Key, Assert.Single(older.Started).Environment["LIFEVERSE_SERVICE_KEY"]);
    }
}
