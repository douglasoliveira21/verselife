using System.IdentityModel.Tokens.Jwt;
using System.IO.Compression;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Assets;
using LifeVerse.Api.Modules.Inventory;
using LifeVerse.Shared.Items;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>
/// Sending a file that is already on the platform. A person who sends their own file again gets another item of the same asset; a person who sends the same bytes as
/// somebody else gets an asset of their own, never an item of the other person's (which came with every right and with that person's later versions).
/// </summary>
public sealed class UploadDedupTests : IDisposable
{
    private sealed class MemoryStore : IObjectStore
    {
        public readonly Dictionary<string, byte[]> Files = [];
        public Task PutAsync(string key, byte[] bytes, CancellationToken ct) { Files[key] = bytes; return Task.CompletedTask; }
        public Task<Stream?> OpenReadAsync(string key, CancellationToken ct) => Task.FromResult<Stream?>(Files.TryGetValue(key, out var b) ? new MemoryStream(b) : null);
    }

    private readonly LifeVerseDbContext _db = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly MemoryStore _store = new(); private readonly AssetStorageService _storage;
    private readonly Guid _ana = Guid.NewGuid(), _bia = Guid.NewGuid(), _caio = Guid.NewGuid();
    private static readonly byte[] Picture = TestFiles.Png(32, 24);

    public UploadDedupTests() => _storage = new AssetStorageService(_store, NullLogger<AssetStorageService>.Instance);
    public void Dispose() => _db.Dispose();

    private async Task<(int Status, JsonElement Body)> Upload(Guid user, byte[] bytes, string file = "foto.png", string category = "textures")
    {
        var boundary = "----LifeVerse" + Guid.NewGuid().ToString("N");
        byte[] payload = [.. Encoding.UTF8.GetBytes($"--{boundary}\r\nContent-Disposition: form-data; name=\"category\"\r\n\r\n{category}\r\n--{boundary}\r\nContent-Disposition: form-data; name=\"file\"; filename=\"{file}\"\r\nContent-Type: application/octet-stream\r\n\r\n"), .. bytes, .. Encoding.UTF8.GetBytes($"\r\n--{boundary}--\r\n")];
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().BuildServiceProvider(), User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, user.ToString())], "test")) };
        context.Request.ContentType = $"multipart/form-data; boundary={boundary}"; context.Request.ContentLength = payload.Length; context.Request.Body = new MemoryStream(payload);
        var method = typeof(AssetEndpoints).GetMethod("UploadAsync", BindingFlags.NonPublic | BindingFlags.Static)!;
        var result = await (Task<IResult>)method.Invoke(null, [context.Request, context, _db, _storage, TimeProvider.System, CancellationToken.None])!;
        _db.ChangeTracker.Clear(); // every request of the real API has its own context
        return ((result as IStatusCodeHttpResult)?.StatusCode ?? 200, JsonSerializer.SerializeToElement((result as IValueHttpResult)?.Value));
    }

    private async Task<(InventoryItem Item, Asset Asset)> Only(Guid user)
    {
        var item = await _db.InventoryItems.AsNoTracking().SingleAsync(i => i.OwnerUserId == user);
        return (item, await _db.Assets.AsNoTracking().SingleAsync(a => a.Id == item.AssetId));
    }

    [Fact]
    public async Task TheSameBytesSentByAnotherPersonBecomeTheirOwnAsset()
    {
        var first = await Upload(_ana, Picture, "praia-da-ana.png"); var second = await Upload(_bia, Picture, "praia-da-bia.png");
        Assert.Equal(201, first.Status); Assert.Equal(201, second.Status);
        var ana = await Only(_ana); var bia = await Only(_bia);
        Assert.NotEqual(ana.Asset.Id, bia.Asset.Id);
        Assert.Equal(_bia, bia.Asset.OwnerUserId); Assert.Equal(_bia, bia.Asset.CreatorUserId); Assert.Equal("praia-da-bia", bia.Asset.Name); Assert.Equal("praia-da-bia", bia.Item.DisplayName); // nothing of the first person comes along
        Assert.Equal(bia.Asset.Id, second.Body.GetProperty("assetId").GetGuid());
        var keys = await _db.AssetVersions.AsNoTracking().OrderBy(v => v.StorageKey).Select(v => v.StorageKey).ToListAsync();
        Assert.Equal(2, keys.Distinct().Count()); Assert.All(new[] { _ana, _bia }, who => Assert.Single(keys, k => k.StartsWith(who.ToString("N") + "/", StringComparison.Ordinal))); Assert.All(keys, k => Assert.True(_store.Files.ContainsKey(k)));
    }

    [Fact]
    public async Task SendingYourOwnFileAgainGivesAnotherItemOfTheSameAsset()
    {
        await Upload(_ana, Picture); var again = await Upload(_ana, Picture, "outro-nome.png");
        Assert.Equal(200, again.Status); Assert.True(again.Body.GetProperty("reused").GetBoolean());
        var asset = await _db.Assets.AsNoTracking().SingleAsync(); Assert.Equal(1, await _db.AssetVersions.CountAsync());
        var items = await _db.InventoryItems.AsNoTracking().ToListAsync(); Assert.Equal(2, items.Count); Assert.All(items, i => { Assert.Equal(_ana, i.OwnerUserId); Assert.Equal(asset.Id, i.AssetId); Assert.Equal(ItemRights.All, i.OwnerRights); });
    }

    [Fact]
    public async Task AFileTwoPeopleAlreadyHaveCanStillBeSentByAnyoneAndEachGetsTheirOwn()
    {
        await Upload(_ana, Picture); await Upload(_bia, Picture);
        var third = await Upload(_caio, Picture); var back = await Upload(_bia, Picture); // two assets with the same bytes used to make the next upload fail
        Assert.Equal(201, third.Status); Assert.Equal(200, back.Status);
        Assert.Equal((await _db.Assets.AsNoTracking().SingleAsync(a => a.OwnerUserId == _bia)).Id, back.Body.GetProperty("assetId").GetGuid());
        Assert.Equal(3, await _db.Assets.CountAsync());
        Assert.All(await _db.InventoryItems.AsNoTracking().Join(_db.Assets, i => i.AssetId, a => a.Id, (i, a) => new { Holder = i.OwnerUserId, Maker = a.OwnerUserId }).ToListAsync(), x => Assert.Equal(x.Holder, x.Maker));
    }

    [Fact]
    public async Task AnItemBoughtFromSomeoneDoesNotMakeTheirAssetYoursWhenYouSendTheSameFile()
    {
        await Upload(_ana, Picture); var ana = await Only(_ana);
        _db.InventoryItems.Add(new InventoryItem { Id = Guid.NewGuid(), OwnerUserId = _bia, AssetId = ana.Asset.Id, DisplayName = "comprada", OwnerRights = ItemRights.None, NextOwnerRights = ItemRights.None, CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow }); await _db.SaveChangesAsync(); _db.ChangeTracker.Clear();
        Assert.Equal(201, (await Upload(_bia, Picture)).Status);
        var full = await _db.InventoryItems.AsNoTracking().Where(i => i.OwnerUserId == _bia && i.OwnerRights == ItemRights.All).SingleAsync(); Assert.NotEqual(ana.Asset.Id, full.AssetId); // the restricted item stays restricted: no second item of that asset with every right
    }

    [Fact]
    public async Task OnlyTheCurrentVersionAndTheSameCategoryCountAsTheSameFile()
    {
        await Upload(_ana, Picture); var asset = await _db.Assets.SingleAsync();
        _db.AssetVersions.Add(new AssetVersion { Id = Guid.NewGuid(), AssetId = asset.Id, Version = 2, ContentHash = "outra", StorageKey = "k2", MimeType = "image/png", ByteSize = 1, CreatedAt = DateTimeOffset.UtcNow }); asset.CurrentVersion = 2; await _db.SaveChangesAsync(); _db.ChangeTracker.Clear();
        Assert.Equal(201, (await Upload(_ana, Picture)).Status); // the old bytes are no longer what that asset shows
        Assert.Equal(2, await _db.Assets.CountAsync());
        var model = LifeVerse.Shared.Avatar.HumanoidTemplate.Build();
        Assert.Equal(201, (await Upload(_ana, model, "boneco.glb", "models")).Status);
        Assert.Equal(201, (await Upload(_ana, model, "boneco.glb", "accessories")).Status);
        Assert.Equal(["accessories", "models"], await _db.Assets.AsNoTracking().Where(a => a.Category != "textures").Select(a => a.Category).OrderBy(c => c).ToListAsync());
    }

    private async Task Unpack(Guid user, params (string Name, byte[] Bytes)[] files)
    {
        var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, true)) foreach (var (name, bytes) in files) { using var entry = zip.CreateEntry(name, CompressionLevel.NoCompression).Open(); entry.Write(bytes); }
        var (ok, error, _) = await PackUnzip.UnpackAsync(_db, _storage, user, "pacote.zip", memory.ToArray(), DateTimeOffset.UtcNow, default); Assert.True(ok, error);
        _db.ChangeTracker.Clear();
    }

    [Fact]
    public async Task APackFollowsTheSameRuleAsAnUpload()
    {
        await Upload(_ana, Picture); var ana = await Only(_ana);
        await Unpack(_bia, ("praia.png", Picture));
        var bia = await Only(_bia); Assert.NotEqual(ana.Asset.Id, bia.Asset.Id); Assert.Equal(_bia, bia.Asset.OwnerUserId); Assert.Equal("praia", bia.Asset.Name);
        await Unpack(_ana, ("de-novo.png", Picture));
        Assert.Equal(2, await _db.Assets.CountAsync()); // their own file is not stored twice
        Assert.All(await _db.InventoryItems.AsNoTracking().Where(i => i.OwnerUserId == _ana).ToListAsync(), i => Assert.Equal(ana.Asset.Id, i.AssetId));
    }
}
