using System.Security.Claims;
using System.Text.Json;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Assets;
using LifeVerse.Api.Modules.Inventory;
using LifeVerse.Api.Modules.Users;
using LifeVerse.Shared.Avatar;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>The skin beyond its colour: the rules of skinSettingsJson, the pictures a person may use, who may download them, looks and the skin as a body part.</summary>
public sealed class AvatarSkinTests : IDisposable
{
    private sealed class MemoryStore : IObjectStore
    {
        public readonly Dictionary<string, byte[]> Files = [];
        public Task PutAsync(string key, byte[] bytes, CancellationToken ct) { Files[key] = bytes; return Task.CompletedTask; }
        public Task<Stream?> OpenReadAsync(string key, CancellationToken ct) => Task.FromResult<Stream?>(Files.TryGetValue(key, out var b) ? new MemoryStream(b) : null);
    }

    private readonly LifeVerseDbContext _db = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly MemoryStore _store = new(); private readonly AssetStorageService _storage;
    private readonly DateTimeOffset _now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid _me = Guid.NewGuid(), _other = Guid.NewGuid();

    public AvatarSkinTests()
    {
        _storage = new AssetStorageService(_store, NullLogger<AssetStorageService>.Instance);
        foreach (var user in new[] { _me, _other })
        {
            var avatar = new Avatar { Id = Guid.NewGuid(), UserId = user, DisplayName = "Pessoa " + user.ToString()[..4], BaseModel = "human_a", CreatedAt = _now, UpdatedAt = _now };
            avatar.Appearance = new AvatarAppearance { Id = Guid.NewGuid(), AvatarId = avatar.Id, SkinColor = "#C98F65", HairColor = "#2B1B14", HairStyle = "short", CreatedAt = _now, UpdatedAt = _now };
            foreach (var (slot, key) in new[] { ("top", "tee_basic"), ("bottom", "pants_basic"), ("shoes", "sneakers_basic") }) avatar.EquippedItems.Add(new EquippedItem { Id = Guid.NewGuid(), AvatarId = avatar.Id, Slot = slot, ItemKey = key, TintColor = "#FFFFFF", EquippedAt = _now });
            _db.Avatars.Add(avatar);
        }
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    private Guid Picture(Guid owner, string mime = "image/png")
    {
        var asset = new Asset { Id = Guid.NewGuid(), OwnerUserId = owner, CreatorUserId = owner, Name = "pele", Category = "textures", CreatedAt = _now, UpdatedAt = _now };
        var key = "k/" + asset.Id; _store.Files[key] = [137, 80, 78, 71, 1, 2, 3];
        _db.Assets.Add(asset); _db.AssetVersions.Add(new AssetVersion { Id = Guid.NewGuid(), AssetId = asset.Id, Version = 1, ContentHash = "h" + asset.Id.ToString("N"), StorageKey = key, MimeType = mime, ByteSize = 7, CreatedAt = _now });
        _db.SaveChanges(); return asset.Id;
    }

    private static HttpContext As(Guid user) => new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", user.ToString())])) };

    [Theory]
    [InlineData("{}", null)]
    [InlineData("{\"gloss\":70}", null)]
    [InlineData("{\"gloss\":170}", "bad_gloss")]
    [InlineData("{\"uv\":\"lifeverse_man\",\"regions\":{\"head\":{\"texture\":\"9b1d0a47-7c4e-4a8f-9d3c-7f1f0c2b8a11\"}}}", null)]
    [InlineData("{\"regions\":{\"tail\":{\"texture\":\"9b1d0a47-7c4e-4a8f-9d3c-7f1f0c2b8a11\"}}}", "bad_region:tail")]
    [InlineData("{\"regions\":{\"head\":{\"texture\":\"not-an-id\"}}}", "bad_asset:head")]
    [InlineData("{\"uv\":\"someone_else\"}", "bad_uv")]
    [InlineData("{\"wings\":1}", "unknown_skin_setting:wings")]
    [InlineData("[1]", "skin_not_object")]
    public void SkinSettings_AreCheckedStrictly(string json, string? expected) => Assert.Equal(expected, SkinRules.Check(json));

    [Fact]
    public void SkinSettings_RoundTripAndSayWhereTheyFit()
    {
        var head = Guid.NewGuid(); var normal = Guid.NewGuid(); var model = Guid.NewGuid();
        var skin = new SkinSettings(65f, SkinRules.UvOf(model), new Dictionary<string, SkinLayer> { ["head"] = new(head, normal), ["lower"] = new(null, null) });
        var json = SkinRules.Write(skin); Assert.Null(SkinRules.Check(json)); var back = SkinRules.Read(json);
        Assert.Equal(65f, back.Gloss); Assert.Equal("model:" + model.ToString("D"), back.Uv); Assert.Single(back.Regions); Assert.Equal(head, back.Regions["head"].Texture); Assert.Equal(normal, back.Regions["head"].Normal);
        Assert.Equal([head, normal], SkinRules.Assets(back));
        Assert.True(SkinRules.Fits(back, model)); Assert.False(SkinRules.Fits(back, null), "made for an own body: not for the man of LifeVerse");
        Assert.Equal("{}", SkinRules.Write(SkinSettings.Plain));
        Assert.Equal("head", SkinRules.RegionOfMaterial("Ga_Skin_Head")); Assert.Equal("upper", SkinRules.RegionOfMaterial("Ga_Skin_Body")); Assert.Equal("upper", SkinRules.RegionOfMaterial("Ga_Skin_Arm")); Assert.Equal("lower", SkinRules.RegionOfMaterial("Ga_Skin_Leg"));
        Assert.True(SkinRules.Smoothness(0) < SkinRules.Smoothness(100));
    }

    [Fact]
    public async Task OnlyPicturesOfThePersonGoOnTheirSkin()
    {
        var mine = Picture(_me); var theirs = Picture(_other); var model = Picture(_me, "model/gltf-binary");
        string Skin(Guid id) => "{\"uv\":\"lifeverse_man\",\"regions\":{\"upper\":{\"texture\":\"" + id + "\"}}}";
        Assert.Null(await AvatarSkin.CheckPicturesAsync(_db, _me, Skin(mine), default));
        Assert.Equal("skin_picture_not_yours", await AvatarSkin.CheckPicturesAsync(_db, _me, Skin(theirs), default));
        Assert.Equal("skin_picture_not_image", await AvatarSkin.CheckPicturesAsync(_db, _me, Skin(model), default));
        Assert.Equal("skin_picture_not_yours", await AvatarSkin.CheckPicturesAsync(_db, _me, Skin(Guid.NewGuid()), default));
        // a copy in the inventory is the person's to use
        _db.InventoryItems.Add(new InventoryItem { Id = Guid.NewGuid(), OwnerUserId = _me, AssetId = theirs, DisplayName = "presente", CreatedAt = _now, UpdatedAt = _now }); _db.SaveChanges();
        Assert.Null(await AvatarSkin.CheckPicturesAsync(_db, _me, Skin(theirs), default));
    }

    [Fact]
    public async Task APictureOnAWornSkinIsSeenByOthersAndNoOtherPictureIs()
    {
        var worn = Picture(_me); var kept = Picture(_me);
        var avatar = _db.Avatars.Include(a => a.Appearance).Include(a => a.EquippedItems).Single(a => a.UserId == _me);
        var request = new SaveAvatarRequest(avatar.DisplayName, "human_a", "#C98F65", "#2B1B14", "short", .003f, false, [new("top", "tee_basic", "#FFFFFF"), new("bottom", "pants_basic", "#FFFFFF"), new("shoes", "sneakers_basic", "#FFFFFF")],
            SkinSettingsJson: "{\"gloss\":55,\"uv\":\"lifeverse_man\",\"regions\":{\"head\":{\"texture\":\"" + worn + "\"}}}");
        Assert.Empty(AvatarCatalog.Validate(request)); UserEndpoints.ApplyAvatar(_db, avatar, request, _now); await _db.SaveChangesAsync();
        Assert.Contains(worn.ToString("D"), avatar.Appearance!.SkinSettingsJson);
        using (var d = JsonDocument.Parse(await AvatarAppearanceJson.BuildAsync(_db, avatar, default))) Assert.Contains(worn.ToString("D"), d.RootElement.GetProperty("skinSettingsJson").GetString());
        Assert.Contains(worn.ToString("D"), UserEndpoints.ToResponse(avatar).SkinSettingsJson);

        var seen = await AvatarSkin.DownloadAsync(worn, As(_other), _db, _storage, default);
        Assert.IsType<FileStreamHttpResult>(seen);
        Assert.IsType<NotFound>(await AvatarSkin.DownloadAsync(kept, As(_other), _db, _storage, default));
        Assert.IsType<UnauthorizedHttpResult>(await AvatarSkin.DownloadAsync(worn, new DefaultHttpContext(), _db, _storage, default));
        // a save without skin settings (an older client) keeps the skin
        UserEndpoints.ApplyAvatar(_db, avatar, request with { SkinSettingsJson = null }, _now); await _db.SaveChangesAsync(); Assert.Contains(worn.ToString("D"), avatar.Appearance.SkinSettingsJson);
    }

    [Fact]
    public async Task ALookKeepsTheSkinAndASharedLookLeavesThePicturesOfItsOwner()
    {
        var picture = Picture(_me);
        var avatar = _db.Avatars.Include(a => a.Appearance).Include(a => a.EquippedItems).Single(a => a.UserId == _me);
        avatar.Appearance!.SkinSettingsJson = "{\"uv\":\"lifeverse_man\",\"regions\":{\"lower\":{\"texture\":\"" + picture + "\"}}}"; await _db.SaveChangesAsync();
        var snapshot = AvatarLooks.Snapshot(avatar); Assert.Contains(picture.ToString("D"), snapshot.SkinSettingsJson);
        Assert.Contains(picture.ToString("D"), AvatarLooks.ToRequest(avatar, snapshot).SkinSettingsJson);
        var saved = await AvatarLooks.SaveCurrentAsync(_db, _me, "Com pele", _now, default); Assert.True(saved.Ok, saved.Error);
        avatar.Appearance.SkinSettingsJson = "{}"; await _db.SaveChangesAsync();
        var lookId = (await _db.AvatarLooks.SingleAsync()).Id; var applied = await AvatarLooks.ApplyAsync(_db, _me, lookId, _now, default); Assert.True(applied.Ok, applied.Error);
        Assert.Contains(picture.ToString("D"), (await _db.AvatarAppearances.SingleAsync(a => a.AvatarId == avatar.Id)).SkinSettingsJson);
    }

    [Fact]
    public async Task ASkinBodyPartMayCarryItsPictures()
    {
        Assert.Null(await TextItems.CheckContentAsync(_db, "bodyparts", "{\"part\":\"skin\",\"color\":\"#E0B090\",\"settings\":{\"gloss\":40,\"uv\":\"lifeverse_man\",\"regions\":{\"head\":{\"texture\":\"" + Guid.NewGuid() + "\"}}}}", default));
        Assert.Equal("bad_gloss", await TextItems.CheckContentAsync(_db, "bodyparts", "{\"part\":\"skin\",\"color\":\"#E0B090\",\"settings\":{\"gloss\":400}}", default));
        Assert.Equal("invalid_skin", await TextItems.CheckContentAsync(_db, "bodyparts", "{\"part\":\"skin\",\"color\":\"#E0B090\",\"settings\":3}", default));
        Assert.Null(await TextItems.CheckContentAsync(_db, "bodyparts", "{\"part\":\"skin\",\"color\":\"#E0B090\"}", default));
    }
}
