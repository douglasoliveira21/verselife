using System.IdentityModel.Tokens.Jwt;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Assets;
using LifeVerse.Api.Modules.Assets.Uploads;
using LifeVerse.Api.Modules.Inventory;
using LifeVerse.Shared.Avatar;
using LifeVerse.Shared.Building;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>The models and levels the tests send: the body of the game template, and lighter copies of it that keep fewer of its boxes.</summary>
internal static class LevelFiles
{
    public static readonly byte[] High = HumanoidTemplate.Build();
    public static readonly byte[] Medium = HumanoidTemplate.Build(new TemplateOptions { BoxBones = ["hips", "spine", "chest", "head", "upper_arm_l", "upper_arm_r"] });
    public static readonly byte[] Low = HumanoidTemplate.Build(new TemplateOptions { BoxBones = ["hips", "head"] });
    public static readonly byte[] Lowest = HumanoidTemplate.Build(new TemplateOptions { BoxBones = ["hips"] });

    public static UploadLevel Level(string name, byte[] bytes) => new(ModelLevels.Role(ModelLevels.IndexOf(name)), name + ".glb", bytes);
    public static UploadInput Model(Guid user, params UploadLevel[] levels) => new(user, UploadPaths.Asset, "models", "corpo.glb", High, "Corpo", Levels: levels);
    public static UploadLevel[] All => [Level("medium", Medium), Level("low", Low), Level("lowest", Lowest)];
}

/// <summary>The rules of a level of detail, the same the game's upload window applies.</summary>
public sealed class ModelLevelRulesTests
{
    private static ModelOutline Of(byte[] bytes) => ModelLevels.Outline(bytes)!;

    [Fact]
    public void TheOutlineIsReadFromTheFile()
    {
        var high = Of(LevelFiles.High); var low = Of(LevelFiles.Low);
        Assert.True(high.Rigged); Assert.Equal(1, high.Instances); Assert.True(high.Triangles > low.Triangles && low.Triangles > 0); Assert.NotEmpty(high.Materials);
        var still = Of(TestFiles.Glb()); Assert.Equal((1, 1, 1, false), (still.Triangles, still.Instances, still.Surfaces, still.Rigged)); Assert.Equal(["Mat"], still.Materials);
        Assert.True(Of(TestFiles.Glb(new TestFiles.ModelOptions(Rigged: true))).Rigged);
        foreach (var bad in new[] { Array.Empty<byte>(), Encoding.ASCII.GetBytes("nada"), TestFiles.Glb().Take(40).ToArray() }) Assert.Null(ModelLevels.Outline(bad));
    }

    [Fact]
    public void ALevelHasToFitTheHighOneAndTheOneAbove()
    {
        var high = Of(LevelFiles.High); var medium = Of(LevelFiles.Medium); var low = Of(LevelFiles.Low);
        Assert.Null(ModelLevels.Problem(medium, high, high)); Assert.Null(ModelLevels.Problem(low, high, medium)); Assert.Null(ModelLevels.Problem(high, high, high));
        Assert.Contains("mais triângulos", ModelLevels.Problem(medium, high, low));
        Assert.Contains("material", ModelLevels.Problem(Of(TestFiles.Glb()), high, high));
        var still = Of(TestFiles.Glb()); var bound = Of(TestFiles.Glb(new TestFiles.ModelOptions(Rigged: true)));
        Assert.Contains("esqueleto", ModelLevels.Problem(still, bound, bound)); Assert.Contains("esqueleto", ModelLevels.Problem(bound, still, still));
        var twice = Of(TestFiles.Glb()); twice.Instances = 2; Assert.Contains("peças", ModelLevels.Problem(twice, still, still));
        twice.Instances = 1; twice.Surfaces = 3; Assert.Contains("superfícies", ModelLevels.Problem(twice, still, still));
    }

    [Fact]
    public void TheWordsAndTheRolesAgree()
    {
        Assert.Equal(("lod_medium", "lodLowest", 1, 2, -1), (ModelLevels.Role(0), ModelLevels.Field(2), ModelLevels.IndexOf("low"), ModelLevels.IndexOf("lod_lowest"), ModelLevels.IndexOf("high")));
        Assert.Equal(-1, ModelLevels.IndexOf(null)); Assert.Equal("", AssetLevels.Fingerprint([]));
        Assert.Equal(AssetLevels.Fingerprint([("lod_low", "b"), ("lod_medium", "a")]), AssetLevels.Fingerprint([("lod_medium", "a"), ("lod_low", "b")])); Assert.NotEqual(AssetLevels.Fingerprint([("lod_low", "a")]), AssetLevels.Fingerprint([("lod_medium", "a")]));
    }
}

/// <summary>Keeping the levels of a model, handing them out, counting them and refusing the ones that do not fit.</summary>
public sealed class ModelLevelsTests : IDisposable
{
    private sealed class MemoryStore : IObjectStore
    {
        public readonly Dictionary<string, byte[]> Files = [];
        public Task PutAsync(string key, byte[] bytes, CancellationToken ct) { Files[key] = bytes; return Task.CompletedTask; }
        public Task<Stream?> OpenReadAsync(string key, CancellationToken ct) => Task.FromResult<Stream?>(Files.TryGetValue(key, out var b) ? new MemoryStream(b) : null);
    }

    private readonly LifeVerseDbContext _db = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly MemoryStore _store = new(); private readonly AssetStorageService _storage;
    private readonly Guid _ana = Guid.NewGuid(), _bia = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
    private static readonly byte[] Key = Encoding.UTF8.GetBytes("a test key for the quotes, thirty-two bytes");
    private static readonly UploadPrices Free = new(), Priced = new(ModelBase: 5, ModelPerThousandTriangles: 2);
    private int _keys;

    public ModelLevelsTests() => _storage = new AssetStorageService(_store, NullLogger<AssetStorageService>.Instance);
    public void Dispose() => _db.Dispose();

    private static JsonElement Body(object? body) => JsonSerializer.SerializeToElement(body, new JsonSerializerOptions(JsonSerializerDefaults.Web));

    private async Task<UploadAnswer> Send(UploadInput input, UploadPrices? prices = null, string? key = null, string? quote = null, long quota = InventoryStorage.DefaultQuotaBytes)
    {
        var answer = await UploadService.RunAsync(_db, _storage, prices ?? Free, Key, input, key ?? "chave-nivel-" + _keys++, quote, _now, quota, default); _db.ChangeTracker.Clear(); return answer;
    }

    private DefaultHttpContext As(Guid user, string query = "", IConfiguration? configuration = null)
    {
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().AddSingleton(configuration ?? new ConfigurationBuilder().Build()).BuildServiceProvider(), User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, user.ToString())], "test")) };
        if (query.Length > 0) context.Request.QueryString = new QueryString(query); return context;
    }

    private async Task<(int Status, byte[]? Bytes, string? Tag)> Taken(IResult result)
    {
        if (result is FileStreamHttpResult file) { var memory = new MemoryStream(); await file.FileStream.CopyToAsync(memory); return (200, memory.ToArray(), file.EntityTag?.Tag.Value); }
        return (result is ForbidHttpResult ? 403 : (result as IStatusCodeHttpResult)?.StatusCode ?? 0, null, null);
    }

    private async Task<(int Status, byte[]? Bytes, string? Tag)> Download(Guid user, Guid asset, string query)
    {
        var method = typeof(AssetEndpoints).GetMethod("DownloadAsync", BindingFlags.NonPublic | BindingFlags.Static)!;
        return await Taken(await (Task<IResult>)method.Invoke(null, [asset, As(user, query), _db, _storage, CancellationToken.None])!);
    }

    [Fact]
    public async Task TheLevelsAreKeptWithTheVersionAndHandedOutOneByOne()
    {
        var sent = await Send(LevelFiles.Model(_ana, LevelFiles.All)); Assert.Equal(201, sent.Status);
        Assert.Equal(["lod_medium", "lod_low", "lod_lowest"], Body(sent.Body).GetProperty("result").GetProperty("levels").EnumerateArray().Select(x => x.GetString()!));
        var version = await _db.AssetVersions.AsNoTracking().SingleAsync(); var parts = await _db.AssetVersionParts.AsNoTracking().ToListAsync();
        Assert.Equal(3, parts.Count); Assert.All(parts, p => { Assert.Equal(version.Id, p.AssetVersionId); Assert.True(p.Triangles > 0 && p.Vertices > 0); Assert.Equal(_store.Files[p.StorageKey].LongLength, p.ByteSize); });
        var asset = sent.AssetId!.Value;
        Assert.Equal(LevelFiles.High, (await Download(_ana, asset, "")).Bytes);
        Assert.Equal(LevelFiles.Medium, (await Download(_ana, asset, "?level=medium")).Bytes); Assert.Equal(LevelFiles.Low, (await Download(_ana, asset, "?level=low")).Bytes); Assert.Equal(LevelFiles.Lowest, (await Download(_ana, asset, "?level=lod_lowest")).Bytes);
        Assert.Equal(400, (await Download(_ana, asset, "?level=high")).Status);
        Assert.Equal(403, (await Download(_bia, asset, "?level=low")).Status); // the same permission as the model itself
        var plain = await Send(new UploadInput(_ana, UploadPaths.Asset, "models", "so.glb", TestFiles.Glb()));
        Assert.Equal(404, (await Download(_ana, plain.AssetId!.Value, "?level=low")).Status);
    }

    [Fact]
    public async Task AnUploadWithALevelThatDoesNotFitKeepsNothing()
    {
        foreach (var (input, status, error) in new (UploadInput, int, string)[]
        {
            (LevelFiles.Model(_ana, LevelFiles.Level("medium", LevelFiles.Low), LevelFiles.Level("low", LevelFiles.Medium)), 422, "invalid_level"),
            (LevelFiles.Model(_ana, LevelFiles.Level("low", TestFiles.Glb())), 422, "invalid_level"),
            (LevelFiles.Model(_ana, LevelFiles.Level("low", Encoding.ASCII.GetBytes("nada"))), 422, "invalid_level"),
            (LevelFiles.Model(_ana, LevelFiles.Level("low", LevelFiles.Low), LevelFiles.Level("low", LevelFiles.Lowest)), 400, "bad_level"),
            (LevelFiles.Model(_ana, new UploadLevel("lod_high", "x.glb", LevelFiles.Low)), 400, "bad_level"),
            (new UploadInput(_ana, UploadPaths.Asset, "textures", "foto.png", TestFiles.Png(8, 8), Levels: [LevelFiles.Level("low", LevelFiles.Low)]), 400, "levels_not_allowed"),
            (new UploadInput(_ana, UploadPaths.AvatarModel, "models", "corpo.glb", LevelFiles.High, Levels: [LevelFiles.Level("low", LevelFiles.Low)]), 400, "levels_not_allowed"),
        })
        {
            var answer = await Send(input); Assert.Equal(status, answer.Status); Assert.Equal(error, Body(answer.Body).GetProperty("error").GetString());
        }
        var named = await Send(LevelFiles.Model(_ana, LevelFiles.Level("medium", LevelFiles.Low), LevelFiles.Level("low", LevelFiles.Medium)));
        Assert.Equal("low", Body(named.Body).GetProperty("level").GetString()); Assert.Contains("mais triângulos", Body(named.Body).GetProperty("detail").GetString());
        Assert.Empty(_store.Files); Assert.Equal(0, await _db.Assets.CountAsync()); Assert.Equal(0, await _db.AssetVersionParts.CountAsync()); Assert.Equal(0, await _db.Uploads.CountAsync());
    }

    [Fact]
    public async Task AFileSentAgainReusesTheAssetOnlyWithTheSameLevels()
    {
        var first = await Send(LevelFiles.Model(_ana, LevelFiles.All));
        var same = await Send(LevelFiles.Model(_ana, LevelFiles.All)); Assert.Equal(200, same.Status); Assert.Equal(first.AssetId, same.AssetId);
        var alone = await Send(LevelFiles.Model(_ana)); Assert.Equal(201, alone.Status); Assert.NotEqual(first.AssetId, alone.AssetId); // without them they would not be what was sent
        var fewer = await Send(LevelFiles.Model(_ana, LevelFiles.Level("low", LevelFiles.Low))); Assert.Equal(201, fewer.Status); Assert.NotEqual(first.AssetId, fewer.AssetId); Assert.NotEqual(alone.AssetId, fewer.AssetId);
        Assert.Equal(alone.AssetId, (await Send(LevelFiles.Model(_ana))).AssetId); Assert.Equal(fewer.AssetId, (await Send(LevelFiles.Model(_ana, LevelFiles.Level("low", LevelFiles.Low)))).AssetId);
        Assert.NotEqual(first.AssetId, (await Send(LevelFiles.Model(_bia, LevelFiles.All))).AssetId); // never somebody else's
        // the same key cannot carry other levels
        var kept = await Send(LevelFiles.Model(_ana, LevelFiles.All), key: "chave-fixa"); Assert.Equal(200, kept.Status);
        var other = await Send(LevelFiles.Model(_ana), key: "chave-fixa"); Assert.Equal(409, other.Status); Assert.Equal("key_reused", Body(other.Body).GetProperty("error").GetString());
        Assert.Equal(200, (await Send(LevelFiles.Model(_ana, LevelFiles.All), key: "chave-fixa")).Status);
    }

    [Fact]
    public async Task TheLevelsCostNothingButAQuoteOnlyServesTheOnesItWasAskedFor()
    {
        _db.Wallets.Add(new Wallet { Id = Guid.NewGuid(), UserId = _ana, AvailableCoins = 100, CreatedAt = _now, UpdatedAt = _now }); await _db.SaveChangesAsync(); _db.ChangeTracker.Clear();
        var alone = await Send(LevelFiles.Model(_ana), Priced); var with = await Send(LevelFiles.Model(_ana, LevelFiles.All), Priced);
        Assert.Equal(402, with.Status); Assert.Equal(Body(alone.Body).GetProperty("price").GetInt64(), Body(with.Body).GetProperty("price").GetInt64());
        var forAlone = Body(alone.Body).GetProperty("quoteId").GetString();
        var swapped = await Send(LevelFiles.Model(_ana, LevelFiles.All), Priced, quote: forAlone); Assert.Equal(402, swapped.Status); Assert.Equal("quote_invalid", Body(swapped.Body).GetProperty("error").GetString());
        var done = await Send(LevelFiles.Model(_ana, LevelFiles.All), Priced, quote: Body(with.Body).GetProperty("quoteId").GetString()); Assert.Equal(201, done.Status); Assert.Equal(Body(with.Body).GetProperty("price").GetInt64(), Body(done.Body).GetProperty("charged").GetInt64());
    }

    [Fact]
    public async Task TheQuoteRouteTakesTheLevelsAndTheUploadTakesThatQuote()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Economy:Uploads:ModelBase"] = "5", ["Jwt:SigningKey"] = "a-signing-key-of-the-tests-0123456789" }).Build();
        _db.Wallets.Add(new Wallet { Id = Guid.NewGuid(), UserId = _ana, AvailableCoins = 100, CreatedAt = _now, UpdatedAt = _now }); await _db.SaveChangesAsync(); _db.ChangeTracker.Clear();
        var levels = LevelFiles.All.Select(l => new QuoteLevel(ModelLevels.Names[ModelLevels.IndexOf(l.Role)], UploadService.Hash(l.Bytes).ToUpperInvariant(), l.Bytes.Length)).ToArray();
        var request = new UploadQuoteRequest("asset", "models", "corpo.glb", LevelFiles.High.Length, UploadService.Hash(LevelFiles.High), null, new QuoteMetrics(Triangles: 200), null, levels);
        async Task<(int Status, JsonElement Body)> Ask(UploadQuoteRequest what) { var result = await UploadEndpoints.QuoteAsync(what, As(_ana, "", configuration), _db, TimeProvider.System, default); return ((result as IStatusCodeHttpResult)?.StatusCode ?? 200, Body((result as IValueHttpResult)?.Value)); }
        var (status, body) = await Ask(request); Assert.Equal(200, status); Assert.Equal(5, body.GetProperty("price").GetInt64()); Assert.Equal(["medium", "low", "lowest"], body.GetProperty("restrictions").GetProperty("levels").EnumerateArray().Select(x => x.GetString()!));
        var sent = await UploadService.RunAsync(_db, _storage, UploadPrices.From(configuration), UploadQuotes.Key(configuration), LevelFiles.Model(_ana, LevelFiles.All), "chave-cotada", body.GetProperty("quoteId").GetString(), DateTimeOffset.UtcNow, InventoryStorage.DefaultQuotaBytes, default); _db.ChangeTracker.Clear();
        Assert.Equal(201, sent.Status);
        var owned = (await Ask(request)).Body; Assert.Equal(0, owned.GetProperty("price").GetInt64()); Assert.Equal("already_yours", owned.GetProperty("warnings")[0].GetString());
        Assert.Equal(5, (await Ask(request with { Levels = null })).Body.GetProperty("price").GetInt64()); // alone it is another thing
        foreach (var bad in new[]
        {
            request with { Levels = [levels[0] with { Level = "high" }] }, request with { Levels = [levels[0], levels[0]] }, request with { Levels = [levels[0] with { Sha256 = "abc" }] }, request with { Levels = [levels[0] with { Size = 0 }] },
            request with { Levels = [levels[0] with { Size = UploadPaths.MaxBytes }] }, request with { Levels = [null!] }, request with { Path = "avatar-model" },
        })
            Assert.Equal(400, (await Ask(bad)).Status);
        var can = await UploadEndpoints.CapabilitiesAsync(As(_ana, "", configuration), _db, default); Assert.Equal(["medium", "low", "lowest"], Body((can as IValueHttpResult)?.Value).GetProperty("levels").EnumerateArray().Select(x => x.GetString()!));
    }

    [Fact]
    public async Task TheLevelsTakeRoomAndFollowTheVersions()
    {
        var all = LevelFiles.All; var together = LevelFiles.High.LongLength + all.Sum(l => l.Bytes.LongLength);
        var full = await Send(LevelFiles.Model(_ana, all), quota: together - 1); Assert.Equal(409, full.Status); Assert.Equal("storage_full", Body(full.Body).GetProperty("error").GetString());
        var sent = await Send(LevelFiles.Model(_ana, all), quota: together); Assert.Equal(201, sent.Status); var asset = sent.AssetId!.Value;
        Assert.Equal(together, (await InventoryStorage.ReportAsync(_db, _ana, long.MaxValue, default)).UsedBytes);
        // a new version publishes its own levels (none here); the old ones go on counting and come back with their version
        var newer = HumanoidTemplate.Build(new TemplateOptions { Scale = 1.1f });
        Assert.True((await AssetVersioning.PublishAsync(_db, _storage, _ana, asset, "novo.glb", newer, null, _now, default, long.MaxValue)).Ok); _db.ChangeTracker.Clear();
        Assert.Equal(404, (await Download(_ana, asset, "?level=low")).Status); Assert.Equal(200, (await Download(_ana, asset, "?level=low&version=1")).Status);
        var report = await InventoryStorage.ReportAsync(_db, _ana, long.MaxValue, default); Assert.Equal(together + newer.LongLength, report.UsedBytes); Assert.Equal(together, report.OlderVersionsBytes);
        Assert.True((await AssetVersioning.ActivateAsync(_db, _ana, asset, 1, _now, default)).Ok); _db.ChangeTracker.Clear();
        Assert.Equal(LevelFiles.Low, (await Download(_ana, asset, "?level=low")).Bytes);
    }

    [Fact]
    public async Task WhoeverSeesTheModelOnAnIslandSeesItsLevels()
    {
        var sent = await Send(LevelFiles.Model(_ana, LevelFiles.Level("medium", LevelFiles.Medium), LevelFiles.Level("lowest", LevelFiles.Lowest))); var asset = sent.AssetId!.Value;
        var island = new Island { Id = Guid.NewGuid(), OwnerUserId = _ana, Name = "Ilha", Slug = "ilha", IsPublic = true, Size = 400 };
        _db.Islands.Add(island); await _db.SaveChangesAsync();
        async Task<(int Status, byte[]? Bytes, string? Tag)> File(string query) => await Taken(await MeshAssets.IslandAssetAsync(island.Id, asset, As(_bia, query), _db, _storage, default));
        Assert.Equal(404, (await File("?level=medium")).Status); // no object uses it yet
        _db.BuildObjects.Add(new BuildObject { Id = Guid.NewGuid(), IslandId = island.Id, CreatorUserId = _ana, OwnerUserId = _ana, Name = "o", PrimitiveType = "mesh", GeometryJson = "{\"assetId\":\"" + asset + "\"}" }); await _db.SaveChangesAsync(); _db.ChangeTracker.Clear();
        var medium = await File("?level=medium"); Assert.Equal(LevelFiles.Medium, medium.Bytes); Assert.Equal("\"" + UploadService.Hash(LevelFiles.Medium) + "\"", medium.Tag);
        Assert.Equal(LevelFiles.High, (await File("")).Bytes); Assert.Equal(404, (await File("?level=low")).Status); Assert.Equal(400, (await File("?level=xx")).Status);
        var listed = await AssetManifestEndpoints.ManifestAsync(island.Id, null, null, As(_bia), _db, default); var manifest = Assert.IsType<Ok<AssetManifest>>(listed).Value!;
        var entry = Assert.Single(manifest.Assets); Assert.Equal(LevelFiles.High.LongLength, manifest.TotalBytes);
        Assert.Equal([("lod_medium", UploadService.Hash(LevelFiles.Medium), (long)LevelFiles.Medium.Length), ("lod_lowest", UploadService.Hash(LevelFiles.Lowest), LevelFiles.Lowest.Length)], entry.Levels!.Select(l => (l.Role, l.Hash, l.Size)));
        var words = JsonSerializer.Serialize(manifest, new JsonSerializerOptions(JsonSerializerDefaults.Web)); Assert.Contains("\"levels\":[{\"role\":\"lod_medium\",\"hash\":", words);
    }

    [Fact]
    public async Task TheUploadRouteTakesTheLevelFilesOfTheForm()
    {
        var boundary = "----LifeVerse" + Guid.NewGuid().ToString("N"); var payload = new List<byte>();
        void Field(string name, string value) => payload.AddRange(Encoding.UTF8.GetBytes($"--{boundary}\r\nContent-Disposition: form-data; name=\"{name}\"\r\n\r\n{value}\r\n"));
        void Add(string name, byte[] bytes) { payload.AddRange(Encoding.UTF8.GetBytes($"--{boundary}\r\nContent-Disposition: form-data; name=\"{name}\"; filename=\"{name}.glb\"\r\nContent-Type: application/octet-stream\r\n\r\n")); payload.AddRange(bytes); payload.AddRange(Encoding.UTF8.GetBytes("\r\n")); }
        Field("category", "models"); Field("clientKey", "chave-do-formulario"); Add("file", LevelFiles.High); Add("lodMedium", LevelFiles.Medium); Add("lodLowest", LevelFiles.Lowest); payload.AddRange(Encoding.UTF8.GetBytes($"--{boundary}--\r\n"));
        var context = As(_ana); context.Request.ContentType = $"multipart/form-data; boundary={boundary}"; context.Request.ContentLength = payload.Count; context.Request.Body = new MemoryStream([.. payload]);
        var method = typeof(UploadEndpoints).GetMethod("UploadAsync", BindingFlags.NonPublic | BindingFlags.Static)!;
        var result = await (Task<IResult>)method.Invoke(null, [context.Request, context, _db, _storage, TimeProvider.System, null, CancellationToken.None])!; _db.ChangeTracker.Clear();
        Assert.Equal(201, (result as IStatusCodeHttpResult)?.StatusCode);
        Assert.Equal(["lod_lowest", "lod_medium"], (await _db.AssetVersionParts.AsNoTracking().Select(p => p.Role).ToListAsync()).Order(StringComparer.Ordinal));
    }
}

/// <summary>The same against a real PostgreSQL, migrated by the real migrations.</summary>
public sealed class ModelLevelsPostgresTests
{
    private static string Admin => Environment.GetEnvironmentVariable("LIFEVERSE_TEST_PG")!;

    private sealed class MemoryStore : IObjectStore
    {
        private readonly Dictionary<string, byte[]> _files = [];
        public Task PutAsync(string key, byte[] bytes, CancellationToken ct) { lock (_files) _files[key] = bytes; return Task.CompletedTask; }
        public Task<Stream?> OpenReadAsync(string key, CancellationToken ct) { lock (_files) return Task.FromResult<Stream?>(_files.TryGetValue(key, out var b) ? new MemoryStream(b) : null); }
    }

    [PostgresFact]
    public async Task TheMigrationKeepsTheLevelsAndDropsThemWithTheirVersion()
    {
        var name = "lifeverse_l_" + Guid.NewGuid().ToString("N")[..12];
        await using (var connection = new NpgsqlConnection(Admin)) { await connection.OpenAsync(); await using var command = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", connection); await command.ExecuteNonQueryAsync(); }
        try
        {
            var options = new DbContextOptionsBuilder<LifeVerseDbContext>().UseNpgsql(new NpgsqlConnectionStringBuilder(Admin) { Database = name }.ConnectionString).Options;
            await using (var migrate = new LifeVerseDbContext(options)) await migrate.Database.MigrateAsync();
            var user = Guid.NewGuid(); var island = Guid.NewGuid(); var now = DateTimeOffset.UtcNow;
            await using (var db = new LifeVerseDbContext(options))
            {
                db.Users.Add(new User { Id = user, Username = "ana", NormalizedUsername = "ANA", Email = "a@t.local", NormalizedEmail = "A@T.LOCAL", PasswordHash = "x", CreatedAt = now, UpdatedAt = now });
                db.Islands.Add(new Island { Id = island, OwnerUserId = user, Name = "Ilha", Slug = "ilha", IsPublic = true, Size = 400, CreatedAt = now, UpdatedAt = now });
                await db.SaveChangesAsync();
            }
            var storage = new AssetStorageService(new MemoryStore(), NullLogger<AssetStorageService>.Instance); var key = new byte[32];
            async Task<UploadAnswer> Send(UploadInput input, string k) { await using var db = new LifeVerseDbContext(options); return await UploadService.RunAsync(db, storage, new UploadPrices(), key, input, k, null, now, InventoryStorage.DefaultQuotaBytes, default); }
            var first = await Send(LevelFiles.Model(user, LevelFiles.All), "chave-pg-0001"); Assert.Equal(201, first.Status);
            Assert.Equal(first.AssetId, (await Send(LevelFiles.Model(user, LevelFiles.All), "chave-pg-0002")).AssetId);
            Assert.NotEqual(first.AssetId, (await Send(LevelFiles.Model(user), "chave-pg-0003")).AssetId);
            await using (var db = new LifeVerseDbContext(options))
            {
                var together = LevelFiles.High.LongLength * 2 + LevelFiles.All.Sum(l => l.Bytes.LongLength);
                Assert.Equal(together, (await InventoryStorage.ReportAsync(db, user, long.MaxValue, default)).UsedBytes);
                db.BuildObjects.Add(new BuildObject { Id = Guid.NewGuid(), IslandId = island, CreatorUserId = user, OwnerUserId = user, Name = "o", PrimitiveType = "mesh", GeometryJson = "{\"assetId\":\"" + first.AssetId + "\"}", CreatedAt = now, UpdatedAt = now }); await db.SaveChangesAsync();
                var context = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", user.ToString())])) };
                var manifest = Assert.IsType<Ok<AssetManifest>>(await AssetManifestEndpoints.ManifestAsync(island, null, null, context, db, default)).Value!;
                Assert.Equal(3, Assert.Single(manifest.Assets).Levels!.Count);
                Assert.Equal(3, await db.AssetVersionParts.CountAsync());
                await db.AssetVersions.Where(v => v.AssetId == first.AssetId).ExecuteDeleteAsync();
                Assert.Equal(0, await db.AssetVersionParts.CountAsync());
                var upload = await db.Uploads.AsNoTracking().SingleAsync(u => u.ClientKey == "chave-pg-0001"); Assert.Equal(64, upload.PartsHash.Length);
            }
        }
        finally { NpgsqlConnection.ClearAllPools(); await using var connection = new NpgsqlConnection(Admin); await connection.OpenAsync(); await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)", connection); await command.ExecuteNonQueryAsync(); }
    }
}
