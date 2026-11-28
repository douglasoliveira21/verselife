using System.IdentityModel.Tokens.Jwt;
using System.IO.Compression;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Assets;
using LifeVerse.Api.Modules.Assets.Uploads;
using LifeVerse.Api.Modules.Inventory;
using LifeVerse.Api.Modules.Land;
using LifeVerse.Shared.Avatar;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>Sending a file with a price: the quote, the money, the record, and that a request sent twice or failed half way never charges twice or keeps the money.</summary>
public sealed class UploadServiceTests : IDisposable
{
    private sealed class MemoryStore : IObjectStore
    {
        public readonly Dictionary<string, byte[]> Files = []; public bool Broken;
        public Task PutAsync(string key, byte[] bytes, CancellationToken ct) { if (Broken) throw new IOException("the storage is down"); Files[key] = bytes; return Task.CompletedTask; }
        public Task<Stream?> OpenReadAsync(string key, CancellationToken ct) => Task.FromResult<Stream?>(Files.TryGetValue(key, out var b) ? new MemoryStream(b) : null);
    }

    private readonly LifeVerseDbContext _db = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly MemoryStore _store = new(); private readonly AssetStorageService _storage;
    private readonly Guid _ana = Guid.NewGuid(), _bia = Guid.NewGuid();
    private DateTimeOffset _now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
    private static readonly byte[] Key = Encoding.UTF8.GetBytes("a test key for the quotes, thirty-two bytes");
    private static readonly UploadPrices Free = new(), Priced = new(Image: 10, ImageLarge: 25, Sound: 7, Animation: 9, ModelBase: 5, ModelPerThousandTriangles: 2, ModelPerTexture: 3, ModelPerHull: 1);

    public UploadServiceTests()
    {
        _storage = new AssetStorageService(_store, NullLogger<AssetStorageService>.Instance);
        foreach (var user in new[] { _ana, _bia }) _db.Avatars.Add(new Avatar { Id = Guid.NewGuid(), UserId = user, DisplayName = "Pessoa", BaseModel = "human_a", CreatedAt = _now, UpdatedAt = _now });
        _db.SaveChanges();
    }
    public void Dispose() => _db.Dispose();

    private void Give(Guid user, long coins) { _db.Wallets.Add(new Wallet { Id = Guid.NewGuid(), UserId = user, AvailableCoins = coins, CreatedAt = _now, UpdatedAt = _now }); _db.SaveChanges(); _db.ChangeTracker.Clear(); }
    private async Task<long> Coins(Guid user) => (await _db.Wallets.AsNoTracking().SingleAsync(w => w.UserId == user)).AvailableCoins;

    private static UploadInput Picture(Guid user, byte[]? bytes = null, string? name = null, string? description = null, Guid? folder = null) => new(user, UploadPaths.Asset, "textures", "foto.png", bytes ?? TestFiles.Png(32, 24), name, description, folder);

    private static JsonElement Body(UploadAnswer answer) => JsonSerializer.SerializeToElement(answer.Body);

    private async Task<UploadAnswer> Send(UploadInput input, UploadPrices prices, string key = "chave-0001", string? quote = null, long quota = InventoryStorage.DefaultQuotaBytes)
    {
        var answer = await UploadService.RunAsync(_db, _storage, prices, Key, input, key, quote, _now, quota, default); _db.ChangeTracker.Clear(); return answer;
    }

    /// <summary>The quote the platform hands back when one is missing.</summary>
    private async Task<string> QuoteFor(UploadInput input, UploadPrices prices, string key = "chave-0001")
    {
        var asked = await Send(input, prices, key); Assert.Equal(402, asked.Status); return Body(asked).GetProperty("quoteId").GetString()!;
    }

    [Fact]
    public void PricesComeFromTheConfigurationAndAreZeroUntilSet()
    {
        Assert.True(UploadPrices.From(null).Free); Assert.Equal(30, UploadPrices.From(null).QuoteMinutes);
        var set = UploadPrices.From(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Economy:Uploads:Image"] = "10", ["Economy:Uploads:Sound"] = "-4", ["Economy:Uploads:ModelBase"] = "99999999999999", ["Economy:Uploads:QuoteMinutes"] = "5" }).Build());
        Assert.Equal((10L, 0L, UploadPrices.Ceiling, 5), (set.Image, set.Sound, set.ModelBase, set.QuoteMinutes)); Assert.False(set.Free);
        Assert.Equal(10, Priced.Of(new UploadPart("image", 1024, 1024))); Assert.Equal(25, Priced.Of(new UploadPart("image", 1025, 1024)));
        Assert.Equal(5 + 2 * 1 + 3 * 2 + 1 * 4, Priced.Of(new UploadPart("model", Triangles: 1, Textures: 2, Hulls: 4))); Assert.Equal(5 + 2 * 2, Priced.Of(new UploadPart("model", Triangles: 1001)));
        Assert.Equal(0, Priced.Of(new UploadPart("image", 10, 10, Owned: true))); Assert.Equal(17, Priced.Of([new UploadPart("image", 10, 10), new UploadPart("sound")]));
        Assert.Equal(UploadPrices.Ceiling, (Priced with { ModelPerTexture = UploadPrices.Ceiling }).Of(new UploadPart("model", Textures: int.MaxValue)));
    }

    [Fact]
    public void AQuoteCannotBeWrittenOrChangedByTheGame()
    {
        var quote = new UploadQuote(Guid.NewGuid(), _ana, "asset", "textures", new string('a', 64), 100, 10, _now.AddMinutes(30)); var token = UploadQuotes.Sign(quote, Key);
        Assert.Equal(quote, UploadQuotes.Read(token, Key, _now).Quote);
        Assert.Equal("quote_expired", UploadQuotes.Read(token, Key, _now.AddMinutes(30)).Error);
        var cheaper = UploadQuotes.Sign(quote with { Price = 0 }, Encoding.UTF8.GetBytes("another key")); Assert.Equal("quote_invalid", UploadQuotes.Read(cheaper, Key, _now).Error);
        foreach (var bad in new[] { null, "", "a.b", cheaper.Split('.')[0] + "." + token.Split('.')[1], token + "x", "!!!.???" }) Assert.Equal("quote_invalid", UploadQuotes.Read(bad, Key, _now).Error);
    }

    [Fact]
    public async Task AFreeUploadCreatesTheAssetWithItsNameAndFolderAndKeepsARecord()
    {
        var folder = new InventoryFolder { Id = Guid.NewGuid(), OwnerUserId = _ana, Name = "Fotos", CreatedAt = _now, UpdatedAt = _now }; _db.InventoryFolders.Add(folder); await _db.SaveChangesAsync(); _db.ChangeTracker.Clear();
        var answer = await Send(Picture(_ana, name: "  Praia | de manhã\n ", description: new string('d', 200), folder: folder.Id), Free);
        Assert.Equal(201, answer.Status); Assert.True(answer.Ok);
        var asset = await _db.Assets.AsNoTracking().SingleAsync(); var item = await _db.InventoryItems.AsNoTracking().SingleAsync();
        Assert.Equal("Praia  de manhã", asset.Name); Assert.Equal(127, asset.Description.Length); Assert.Equal(folder.Id, item.FolderId); Assert.Equal(asset.Name, item.DisplayName);
        var record = await _db.Uploads.AsNoTracking().SingleAsync(); Assert.Equal(("done", 0L, 0L), (record.Status, record.QuotedPrice, record.ChargedPrice)); Assert.Equal(asset.Id, record.AssetId); Assert.Equal(item.Id, record.ItemId);
        Assert.Equal(0, await _db.PaymentHolds.CountAsync()); Assert.Equal(0, await _db.LedgerTransactions.CountAsync()); Assert.Equal(asset.Id, Body(answer).GetProperty("assetId").GetGuid());
        var elsewhere = await Send(Picture(_bia, folder: folder.Id), Free, "chave-da-bia"); Assert.Equal(400, elsewhere.Status); Assert.Equal("bad_folder", Body(elsewhere).GetProperty("error").GetString()); // somebody else's folder
    }

    [Fact]
    public async Task APricedUploadAsksForTheQuoteChargesOnceAndPaysThePlatform()
    {
        Give(_ana, 100); var input = Picture(_ana);
        var asked = await Send(input, Priced); Assert.Equal(402, asked.Status); Assert.Equal("quote_required", Body(asked).GetProperty("error").GetString()); Assert.Equal(10, Body(asked).GetProperty("price").GetInt64());
        Assert.Equal(0, await _db.Uploads.CountAsync()); Assert.Equal(0, await _db.Assets.CountAsync()); // a refused quote leaves nothing
        var quote = Body(asked).GetProperty("quoteId").GetString();
        var sent = await Send(input, Priced, quote: quote); Assert.Equal(201, sent.Status); Assert.Equal(10, Body(sent).GetProperty("charged").GetInt64()); Assert.Equal(90, await Coins(_ana));
        var again = await Send(input, Priced, quote: quote); var third = await Send(input, Priced);   // the same request, with and without the quote
        foreach (var replay in new[] { again, third }) { Assert.Equal(200, replay.Status); Assert.True(Body(replay).GetProperty("replayed").GetBoolean()); Assert.Equal(Body(sent).GetProperty("itemId").GetGuid(), Body(replay).GetProperty("itemId").GetGuid()); }
        Assert.Equal(90, await Coins(_ana)); Assert.Equal(1, await _db.InventoryItems.CountAsync());
        var other = await Send(Picture(_ana, TestFiles.Png(40, 24)), Priced); Assert.Equal(409, other.Status); Assert.Equal("key_reused", Body(other).GetProperty("error").GetString());

        var record = await _db.Uploads.AsNoTracking().SingleAsync(); var hold = await _db.PaymentHolds.AsNoTracking().SingleAsync(); Assert.Equal("settled", hold.Status); Assert.Equal(hold.Id, record.HoldId); Assert.Equal(10, record.ChargedPrice);
        var paid = await _db.LedgerTransactions.AsNoTracking().SingleAsync(t => t.Type == "upload_fee"); Assert.Equal(record.LedgerTransactionId, paid.Id); Assert.Equal(10, paid.Amount);
        var platform = await _db.LedgerAccounts.AsNoTracking().SingleAsync(a => a.UserId == null && a.AccountType == IslandHosting.PlatformAccount);
        Assert.Equal(10, await _db.LedgerEntries.Where(e => e.AccountId == platform.Id).SumAsync(e => e.Credit)); Assert.Equal(await _db.LedgerEntries.SumAsync(e => e.Debit), await _db.LedgerEntries.SumAsync(e => e.Credit));
        Assert.False(await _db.LedgerAccounts.AnyAsync(a => a.AccountType == "land_escrow"));
    }

    [Fact]
    public async Task WithoutMoneyNothingIsStoredAndTheSameKeyWorksLater()
    {
        Give(_ana, 4); var input = Picture(_ana); var quote = await QuoteFor(input, Priced);
        var poor = await Send(input, Priced, quote: quote); Assert.Equal(409, poor.Status); Assert.Equal("insufficient_balance", Body(poor).GetProperty("error").GetString());
        Assert.Empty(_store.Files); Assert.Equal(0, await _db.Assets.CountAsync()); Assert.Equal(4, await Coins(_ana)); Assert.Equal(("failed", "charge"), await _db.Uploads.Select(u => new ValueTuple<string, string>(u.Status, u.Step)).SingleAsync());
        var wallet = await _db.Wallets.SingleAsync(w => w.UserId == _ana); wallet.AvailableCoins = 50; await _db.SaveChangesAsync(); _db.ChangeTracker.Clear();
        Assert.Equal(201, (await Send(input, Priced, quote: quote)).Status); Assert.Equal(40, await Coins(_ana));
        var record = await _db.Uploads.AsNoTracking().SingleAsync(); Assert.Equal(("done", 2), (record.Status, record.Attempt));
    }

    [Fact]
    public async Task WhenTheFileCannotBeKeptTheMoneyComesBack()
    {
        Give(_ana, 100); var input = Picture(_ana); var quote = await QuoteFor(input, Priced);
        var full = await Send(input, Priced, quote: quote, quota: 1); Assert.Equal(409, full.Status); Assert.Equal("storage_full", Body(full).GetProperty("error").GetString());
        Assert.Equal(100, await Coins(_ana)); Assert.Equal("released", (await _db.PaymentHolds.AsNoTracking().SingleAsync()).Status); Assert.Equal(("failed", "storage_full"), await _db.Uploads.Select(u => new ValueTuple<string, string>(u.Status, u.Error)).SingleAsync());
        _store.Broken = true;
        await Assert.ThrowsAsync<IOException>(() => Send(input, Priced, quote: quote)); _db.ChangeTracker.Clear();
        Assert.Equal(100, await Coins(_ana)); Assert.All(await _db.PaymentHolds.AsNoTracking().ToListAsync(), h => Assert.Equal("released", h.Status)); Assert.Equal(0, await _db.Assets.CountAsync()); Assert.Equal(0, await _db.LedgerTransactions.CountAsync(t => t.Type == "upload_fee"));
        _store.Broken = false; Assert.Equal(201, (await Send(input, Priced, quote: quote)).Status); Assert.Equal(90, await Coins(_ana)); Assert.Equal(1, await _db.Uploads.CountAsync());
    }

    [Fact]
    public async Task AQuoteOnlyServesItsPersonItsFileAndItsPrice()
    {
        Give(_ana, 100); Give(_bia, 100); var input = Picture(_ana); var quote = await QuoteFor(input, Priced);
        async Task Refused(UploadInput what, UploadPrices prices, string expected, string key)
        {
            var answer = await Send(what, prices, key, quote); Assert.Equal(402, answer.Status); Assert.Equal(expected, Body(answer).GetProperty("error").GetString()); Assert.NotEqual(quote, Body(answer).GetProperty("quoteId").GetString());
        }
        await Refused(Picture(_bia), Priced, "quote_invalid", "chave-da-bia"); await Refused(Picture(_ana, TestFiles.Png(40, 24)), Priced, "quote_invalid", "chave-0002"); await Refused(input with { Category = "objects" }, Priced, "quote_invalid", "chave-0003");
        await Refused(input, Priced with { Image = 11 }, "quote_changed", "chave-0004");
        _now = _now.AddMinutes(31); await Refused(input, Priced, "quote_expired", "chave-0005"); _now = _now.AddMinutes(-31);
        Assert.Equal(100, await Coins(_ana)); Assert.Equal(100, await Coins(_bia));
        Assert.Equal(201, (await Send(input, Priced with { Image = 3 }, "chave-0006", quote)).Status); Assert.Equal(97, await Coins(_ana)); // cheaper than quoted: the lower price is charged
        var mine = await Send(input, Priced, "chave-0007"); Assert.Equal(200, mine.Status); Assert.Equal(0, Body(mine).GetProperty("charged").GetInt64()); Assert.Equal(97, await Coins(_ana)); // their own file again costs nothing
    }

    [Fact]
    public async Task BadRequestsAreRefusedBeforeAnyMoney()
    {
        Give(_ana, 100);
        foreach (var (input, key, error) in new[]
        {
            (Picture(_ana), "curta", "bad_key"), (Picture(_ana), "com espaço no meio", "bad_key"), (Picture(_ana) with { Path = "elsewhere" }, "chave-0001", "bad_path"),
            (Picture(_ana) with { Category = "scripts" }, "chave-0001", "invalid_category"), (Picture(_ana, Encoding.ASCII.GetBytes("nao e imagem")), "chave-0001", "invalid_file"), (Picture(_ana, []), "chave-0001", "empty_file"),
        })
        {
            var answer = await Send(input, Priced, key); Assert.Equal(400, answer.Status); Assert.Equal(error, Body(answer).GetProperty("error").GetString());
        }
        Assert.Equal(0, await _db.Uploads.CountAsync()); Assert.Equal(0, await _db.PaymentHolds.CountAsync()); Assert.Equal(100, await Coins(_ana));
    }

    private static byte[] Zip(params (string Name, byte[] Bytes)[] files)
    {
        var memory = new MemoryStream(); using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, true)) foreach (var (name, bytes) in files) { using var entry = zip.CreateEntry(name, CompressionLevel.NoCompression).Open(); entry.Write(bytes); }
        return memory.ToArray();
    }

    [Fact]
    public async Task EveryWayInHasThePriceOfWhatItBringsAndNoneIsFreeBySneakingAroundTheQuote()
    {
        await Send(Picture(_ana), Free, "chave-gratis"); var asset = await _db.Assets.AsNoTracking().SingleAsync(); var body = HumanoidTemplate.Build();
        var inputs = new[]
        {
            Picture(_bia), new UploadInput(_ana, UploadPaths.Version, "version", "nova.png", TestFiles.Png(48, 48), AssetId: asset.Id),
            new UploadInput(_ana, UploadPaths.Pack, "pack", "pacote.zip", Zip(("a.png", TestFiles.Png(20, 20)), ("b.png", TestFiles.Png(21, 21)))),
            new UploadInput(_ana, UploadPaths.AvatarModel, "models", "corpo.glb", body), new UploadInput(_ana, UploadPaths.AvatarWearable, "clothing", "roupa.glb", body), new UploadInput(_ana, UploadPaths.AvatarAnimation, "animations", "anim.glb", body),
        };
        foreach (var input in inputs)
        {
            Assert.Null(await UploadService.PriceGateAsync(_db, Free, input, default));
            var gate = await UploadService.PriceGateAsync(_db, Priced, input, default); Assert.NotNull(gate); Assert.Equal(402, gate!.Status); Assert.Equal("quote_required", Body(gate).GetProperty("error").GetString());
            Assert.True(Body(gate).GetProperty("price").GetInt64() > 0, input.Path);
        }
        var pack = await UploadService.PriceGateAsync(_db, Priced, inputs[2], default); Assert.Equal(20, Body(pack!).GetProperty("price").GetInt64());
        // a pack of files the person already has costs nothing, and a file that cannot be measured is refused, not waved through
        Assert.Null(await UploadService.PriceGateAsync(_db, Priced, new UploadInput(_ana, UploadPaths.Pack, "pack", "meu.zip", Zip(("a.png", TestFiles.Png(32, 24)))), default));
        var broken = await UploadService.PriceGateAsync(_db, Priced, new UploadInput(_ana, UploadPaths.AvatarModel, "models", "x.glb", [1, 2, 3]), default); Assert.Equal(400, broken!.Status);
    }

    [Fact]
    public async Task ANewVersionAndAPackCanBePaidThroughTheUploadRoute()
    {
        Give(_ana, 100); await Send(Picture(_ana), Free, "chave-gratis"); var asset = await _db.Assets.AsNoTracking().SingleAsync();
        var version = new UploadInput(_ana, UploadPaths.Version, "version", "nova.png", TestFiles.Png(48, 48), AssetId: asset.Id, Notes: "cores novas");
        var done = await Send(version, Priced, "chave-versao", await QuoteFor(version, Priced, "chave-versao")); Assert.Equal(200, done.Status); Assert.IsType<VersionResult>(done.Result); Assert.Equal(90, await Coins(_ana)); Assert.Equal(2, (await _db.Assets.AsNoTracking().SingleAsync()).CurrentVersion);
        var same = await Send(version, Priced, "chave-versao-2", await QuoteFor(version, Priced, "chave-versao-2")); Assert.Equal(409, same.Status); Assert.Equal(90, await Coins(_ana)); // nothing changed: nothing charged
        var pack = new UploadInput(_ana, UploadPaths.Pack, "pack", "pacote.zip", Zip(("a.png", TestFiles.Png(20, 20)), ("b.png", TestFiles.Png(21, 21))));
        Assert.Equal(200, (await Send(pack, Priced, "chave-pacote", await QuoteFor(pack, Priced, "chave-pacote"))).Status); Assert.Equal(70, await Coins(_ana)); Assert.Equal(3, await _db.InventoryItems.CountAsync());
    }

    private async Task<(int Status, JsonElement Body)> OldRoute(Guid user, byte[] bytes, IConfiguration configuration)
    {
        var boundary = "----LifeVerse" + Guid.NewGuid().ToString("N");
        byte[] payload = [.. Encoding.UTF8.GetBytes($"--{boundary}\r\nContent-Disposition: form-data; name=\"category\"\r\n\r\ntextures\r\n--{boundary}\r\nContent-Disposition: form-data; name=\"file\"; filename=\"foto.png\"\r\nContent-Type: application/octet-stream\r\n\r\n"), .. bytes, .. Encoding.UTF8.GetBytes($"\r\n--{boundary}--\r\n")];
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().AddSingleton(configuration).BuildServiceProvider(), User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, user.ToString())], "test")) };
        context.Request.ContentType = $"multipart/form-data; boundary={boundary}"; context.Request.ContentLength = payload.Length; context.Request.Body = new MemoryStream(payload);
        var method = typeof(AssetEndpoints).GetMethod("UploadAsync", BindingFlags.NonPublic | BindingFlags.Static)!;
        var result = await (Task<IResult>)method.Invoke(null, [context.Request, context, _db, _storage, TimeProvider.System, CancellationToken.None])!; _db.ChangeTracker.Clear();
        return ((result as IStatusCodeHttpResult)?.StatusCode ?? 200, JsonSerializer.SerializeToElement((result as IValueHttpResult)?.Value));
    }

    [Fact]
    public async Task TheOldRouteKeepsAHistoryWhenFreeAndRefusesWhenThereIsAPrice()
    {
        var free = new ConfigurationBuilder().Build(); var priced = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Economy:Uploads:Image"] = "10" }).Build();
        var ok = await OldRoute(_ana, TestFiles.Png(16, 16), free); Assert.Equal(201, ok.Status);
        var record = await _db.Uploads.AsNoTracking().SingleAsync(); Assert.Equal(("done", "asset", 0L), (record.Status, record.Path, record.ChargedPrice)); Assert.StartsWith("direct-", record.ClientKey);
        var refused = await OldRoute(_ana, TestFiles.Png(17, 17), priced); Assert.Equal(402, refused.Status); Assert.Equal("quote_required", refused.Body.GetProperty("error").GetString()); Assert.Equal(1, await _db.Assets.CountAsync()); Assert.Equal(1, await _db.Uploads.CountAsync());
        Assert.Equal(200, (await OldRoute(_ana, TestFiles.Png(16, 16), priced)).Status); // their own file again is free
        var bad = await OldRoute(_ana, Encoding.ASCII.GetBytes("nada"), free); Assert.Equal(400, bad.Status); Assert.Equal(1, await _db.Uploads.CountAsync(u => u.Status == "failed"));
    }

    private static (int Status, JsonElement Body) Read(IResult result) => ((result as IStatusCodeHttpResult)?.StatusCode ?? 200, JsonSerializer.SerializeToElement((result as IValueHttpResult)?.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web)));

    private DefaultHttpContext As(Guid user, IConfiguration configuration) => new() { RequestServices = new ServiceCollection().AddSingleton(configuration).BuildServiceProvider(), User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, user.ToString())], "test")) };

    [Fact]
    public async Task TheQuoteRouteAnswersWithPriceValidityAndWhetherItCanBePaid()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Economy:Uploads:Image"] = "10", ["Jwt:SigningKey"] = "a-signing-key-of-the-tests-0123456789" }).Build();
        var bytes = TestFiles.Png(32, 24); var hash = UploadService.Hash(bytes); var request = new UploadQuoteRequest("asset", "textures", "foto.png", bytes.Length, hash, null, new QuoteMetrics(32, 24), null);
        var (status, body) = Read(await UploadEndpoints.QuoteAsync(request, As(_ana, configuration), _db, TimeProvider.System, default));
        Assert.Equal(200, status); Assert.Equal(10, body.GetProperty("price").GetInt64()); Assert.False(body.GetProperty("authorized").GetBoolean()); Assert.Equal("insufficient_balance", body.GetProperty("reason").GetString()); Assert.True(body.GetProperty("expiresAt").GetDateTimeOffset() > DateTimeOffset.UtcNow.AddMinutes(25));
        Give(_ana, 100); var again = Read(await UploadEndpoints.QuoteAsync(request, As(_ana, configuration), _db, TimeProvider.System, default)).Body; Assert.True(again.GetProperty("authorized").GetBoolean());
        // the quote the route gives is the one the upload takes
        var sent = await UploadService.RunAsync(_db, _storage, UploadPrices.From(configuration), UploadQuotes.Key(configuration), Picture(_ana, bytes), "chave-0001", again.GetProperty("quoteId").GetString(), DateTimeOffset.UtcNow, InventoryStorage.DefaultQuotaBytes, default); _db.ChangeTracker.Clear();
        Assert.Equal(201, sent.Status); Assert.Equal(90, await Coins(_ana));
        var owned = Read(await UploadEndpoints.QuoteAsync(request, As(_ana, configuration), _db, TimeProvider.System, default)).Body; Assert.Equal(0, owned.GetProperty("price").GetInt64()); Assert.Equal("already_yours", owned.GetProperty("warnings")[0].GetString());
        foreach (var bad in new[] { request with { Path = "x" }, request with { Sha256 = "abc" }, request with { Size = 0 }, request with { Category = "scripts" }, request with { FileName = "" } })
            Assert.Equal(400, Read(await UploadEndpoints.QuoteAsync(bad, As(_ana, configuration), _db, TimeProvider.System, default)).Status);
        Assert.Equal(404, Read(await UploadEndpoints.QuoteAsync(request with { Path = "version", AssetId = Guid.NewGuid() }, As(_ana, configuration), _db, TimeProvider.System, default)).Status);

        var mine = Read(await UploadEndpoints.ListAsync(As(_ana, configuration), _db, default)).Body; Assert.Equal(1, mine.GetArrayLength()); Assert.Equal(10, mine[0].GetProperty("charged").GetInt64());
        Assert.Equal(0, Read(await UploadEndpoints.ListAsync(As(_bia, configuration), _db, default)).Body.GetArrayLength()); Assert.Equal(404, Read(await UploadEndpoints.ReadAsync(mine[0].GetProperty("id").GetGuid(), As(_bia, configuration), _db, default)).Status);
        var can = Read(await UploadEndpoints.CapabilitiesAsync(As(_ana, configuration), _db, default)).Body; Assert.False(can.GetProperty("free").GetBoolean()); Assert.Equal(90, can.GetProperty("balance").GetInt64()); Assert.Equal(120, can.GetProperty("perMinute").GetInt32()); Assert.Equal(10, can.GetProperty("prices").GetProperty("image").GetInt64());
    }
}
