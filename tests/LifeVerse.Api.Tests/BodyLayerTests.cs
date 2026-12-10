using System.Text;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Assets;
using LifeVerse.Api.Modules.Inventory;
using LifeVerse.Api.Modules.Users;
using LifeVerse.Shared.Avatar;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>
/// Phase 3 of the full inventory (9/12/2026): the other clothing types of the Second Life viewer (undershirt, underpants, socks, skirt; a dress is a top that covers the bottom), the
/// subfolders of "Roupas" by type, and the layers worn on the skin (tattoos, alpha masks, universal layers): kept as items, worn in order on the avatar, seen by everybody.
/// </summary>
public sealed class BodyLayerTests : IDisposable
{
    private sealed class MemoryStore : IObjectStore
    {
        public readonly Dictionary<string, byte[]> Files = [];
        public Task PutAsync(string key, byte[] bytes, CancellationToken ct) { Files[key] = bytes; return Task.CompletedTask; }
        public Task<Stream?> OpenReadAsync(string key, CancellationToken ct) => Task.FromResult<Stream?>(Files.TryGetValue(key, out var b) ? new MemoryStream(b) : null);
    }

    private readonly LifeVerseDbContext _db = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).UseSystemFolders().Options);
    private readonly AssetStorageService _storage = new(new MemoryStore(), NullLogger<AssetStorageService>.Instance);
    private readonly DateTimeOffset _now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid _me = Guid.NewGuid(), _friend = Guid.NewGuid();

    public BodyLayerTests() { Seed(_db, _me, "Marina"); Seed(_db, _friend, "Rafa"); }
    public void Dispose() => _db.Dispose();

    private void Seed(LifeVerseDbContext db, Guid user, string name)
    {
        db.Users.Add(new User { Id = user, Username = name, NormalizedUsername = name.ToUpperInvariant(), Email = $"{name}@t.local", NormalizedEmail = $"{name}@T.LOCAL", PasswordHash = "x", CreatedAt = _now, UpdatedAt = _now });
        var avatar = new Avatar { Id = Guid.NewGuid(), UserId = user, DisplayName = name, BaseModel = "human_a", CreatedAt = _now, UpdatedAt = _now };
        avatar.Appearance = new AvatarAppearance { Id = Guid.NewGuid(), AvatarId = avatar.Id, SkinColor = "#C98F65", HairColor = "#2B1B14", HairStyle = "short", CreatedAt = _now, UpdatedAt = _now };
        foreach (var (slot, key) in new[] { ("top", "tee_basic"), ("bottom", "pants_basic"), ("shoes", "sneakers_basic") }) avatar.EquippedItems.Add(new EquippedItem { Id = Guid.NewGuid(), AvatarId = avatar.Id, Slot = slot, ItemKey = key, TintColor = "#FFFFFF" });
        db.Avatars.Add(avatar); db.SaveChanges();
    }

    /// <summary>A picture (an image asset) in the inventory of <paramref name="owner"/>.</summary>
    private Guid Picture(LifeVerseDbContext db, Guid owner, string mime = "image/png")
    {
        var asset = new Asset { Id = Guid.NewGuid(), OwnerUserId = owner, CreatorUserId = owner, Name = "Desenho", Category = "textures", Status = "ready", CreatedAt = _now, UpdatedAt = _now };
        db.Assets.Add(asset); db.AssetVersions.Add(new AssetVersion { Id = Guid.NewGuid(), AssetId = asset.Id, Version = 1, ContentHash = "p" + asset.Id.ToString("N"), StorageKey = "k", MimeType = mime, ByteSize = 1, CreatedAt = _now });
        db.InventoryItems.Add(new InventoryItem { Id = Guid.NewGuid(), OwnerUserId = owner, AssetId = asset.Id, DisplayName = "Desenho", CreatedAt = _now, UpdatedAt = _now }); db.SaveChanges();
        return asset.Id;
    }

    private static string Tattoo(Guid picture, string region = "upper", string kind = "tattoo") => "{\"kind\":\"" + kind + "\",\"uv\":\"lifeverse_man\",\"regions\":{\"" + region + "\":{\"texture\":\"" + picture + "\",\"tint\":\"#FF8800\",\"opacity\":0.75}}}";

    private async Task<TextItemView> Layer(LifeVerseDbContext db, Guid owner, string kind, string? text = null, string name = "Dragão")
    {
        var r = await TextItems.CreateAsync(db, _storage, owner, new(kind, name, text, null, true), long.MaxValue, _now, default); Assert.True(r.Ok, r.Error);
        return (TextItemView)r.Data!;
    }

    private async Task<string> Appearance(LifeVerseDbContext db, Guid user) => await db.AvatarAppearances.AsNoTracking().Where(a => a.Avatar.UserId == user).Select(a => a.BodyLayersJson).SingleAsync();

    // ---- rules -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void TheRulesOfALayer_CheckWhatItHolds()
    {
        var picture = Guid.NewGuid();
        Assert.Null(BodyLayerRules.Check(Tattoo(picture))); Assert.Null(BodyLayerRules.Check(BodyLayerRules.Empty("alpha"), "alpha"));
        Assert.Equal("bad_layer_kind", BodyLayerRules.Check(Tattoo(picture), "alpha"));
        Assert.Equal("bad_region:feet", BodyLayerRules.Check(Tattoo(picture, "feet")));
        Assert.Equal("hide_only_alpha", BodyLayerRules.Check("{\"kind\":\"tattoo\",\"regions\":{\"head\":{\"hide\":true}}}"));
        Assert.Null(BodyLayerRules.Check("{\"kind\":\"alpha\",\"regions\":{\"lower\":{\"hide\":true}}}"));
        Assert.Equal("bad_opacity:upper", BodyLayerRules.Check("{\"kind\":\"tattoo\",\"regions\":{\"upper\":{\"opacity\":2}}}"));
        Assert.Equal("bad_uv", BodyLayerRules.Check("{\"kind\":\"tattoo\",\"uv\":\"other\",\"regions\":{}}"));
        Assert.Equal("unknown_layer_setting:script", BodyLayerRules.Check("{\"kind\":\"tattoo\",\"script\":1}"));
        Assert.Equal("layer_too_long", BodyLayerRules.Check("{\"kind\":\"tattoo\",\"x\":\"" + new string('a', 3000) + "\"}"));

        var layer = BodyLayerRules.Read(Tattoo(picture))! with { ItemId = Guid.NewGuid(), Name = "Dragão" };
        var again = BodyLayerRules.Read(BodyLayerRules.Write(layer))!;
        Assert.Equal((layer.Kind, layer.Uv, layer.ItemId, layer.Name, "#FF8800", .75f, picture), (again.Kind, again.Uv, again.ItemId, again.Name, again.Regions["upper"].Tint, again.Regions["upper"].Opacity, again.Regions["upper"].Texture!.Value));
        Assert.Equal([picture], BodyLayerRules.Assets([again]));
    }

    [Fact]
    public void TattoosArePaintedBeforeUniversalLayers_AndAlphaMasksOnlyHide()
    {
        var t1 = new BodyLayer("tattoo", "lifeverse_man", new Dictionary<string, BodyLayerRegion>()); var u = t1 with { Kind = "universal" }; var t2 = t1 with { Name = "2" };
        var a = new BodyLayer("alpha", "lifeverse_man", new Dictionary<string, BodyLayerRegion> { ["lower"] = new(null, Hide: true) });
        Assert.Equal([t1, t2, u], BodyLayerRules.PaintOrder([u, t1, a, t2]));
        Assert.Equal(["lower"], BodyLayerRules.HiddenRegions([t1, a]));
        // a pixel: half see-through orange at full opacity over grey, and at no opacity nothing changes
        var over = BodyLayerRules.Paint((.5f, .5f, .5f), (1f, 1f, 1f, .5f), (1f, .5f, 0f), 1f);
        Assert.Equal((.75f, .5f, .25f), (MathF.Round(over.R, 3), MathF.Round(over.G, 3), MathF.Round(over.B, 3)));
        Assert.Equal((.5f, .5f, .5f), BodyLayerRules.Paint((.5f, .5f, .5f), (1f, 1f, 1f, 1f), (1f, 0f, 0f), 0f));
        Assert.True(BodyLayerRules.Fits(t1, null)); Assert.False(BodyLayerRules.Fits(t1, Guid.NewGuid()));
    }

    [Fact]
    public void TheNewClothingTypesAreOptionalSlots_AndADressIsATopThatCoversTheBottom()
    {
        foreach (var slot in new[] { "undershirt", "underpants", "socks", "skirt" })
        {
            Assert.Contains(slot, AvatarRules.Slots); Assert.Contains(slot, WearableValidator.ClothingSlots); Assert.DoesNotContain(slot, AvatarRules.RequiredSlots);
            Assert.Contains(AvatarRules.Catalog, i => i.Slot == slot && i.Key == "none");
        }
        Assert.Equal("dress", AvatarRules.ClothingType("top", ["bottom"])); Assert.Equal("top", AvatarRules.ClothingType("top", [])); Assert.Equal("socks", AvatarRules.ClothingType("socks", null));
        var request = new SaveAvatarRequest("Marina", "human_a", "#C98F65", "#2B1B14", "short", .003f, false, [new("top", "tee_basic", "#FFFFFF"), new("bottom", "pants_basic", "#FFFFFF"), new("shoes", "sneakers_basic", "#FFFFFF"), new("socks", "none", "#FFFFFF")]);
        Assert.Empty(AvatarCatalog.Validate(request));
    }

    // ---- the subfolders of "Roupas" ------------------------------------------------------------------------------------------

    [Fact]
    public async Task ClothingGoesIntoTheSubfolderOfItsType_AndOnlyThatTypeMayBePutThere()
    {
        var tattoo = await Layer(_db, _me, "tattoo"); var alpha = await Layer(_db, _me, "alpha", name: "Sem pernas");
        var folders = await _db.InventoryFolders.AsNoTracking().Where(f => f.OwnerUserId == _me).ToListAsync();
        var clothing = folders.Single(f => f.SystemType == "clothing");
        Assert.Equal(SystemFolders.ClothingKinds.Count, folders.Count(f => f.ParentId == clothing.Id && f.SystemType!.StartsWith("clothing:")));
        var tattoos = folders.Single(f => f.SystemType == "clothing:tattoos"); var alphas = folders.Single(f => f.SystemType == "clothing:alphas");
        Assert.Equal(("Tatuagens", tattoos.Id), (tattoos.Name, (await _db.InventoryItems.SingleAsync(i => i.Id == tattoo.ItemId)).FolderId!.Value));
        Assert.Equal(alphas.Id, (await _db.InventoryItems.SingleAsync(i => i.Id == alpha.ItemId)).FolderId);

        // a rigged sock goes to "Meias", a dress to "Vestidos", a rigid hat stays in "Roupas"
        Guid Wearable(string slot, string kind, string covers = "[]")
        {
            var asset = new Asset { Id = Guid.NewGuid(), OwnerUserId = _me, CreatorUserId = _me, Name = slot, Category = kind == "clothing" ? "clothing" : "accessories", Status = "ready", CreatedAt = _now, UpdatedAt = _now };
            _db.Assets.Add(asset); _db.AvatarWearables.Add(new AvatarWearable { Id = Guid.NewGuid(), AvatarId = Guid.NewGuid(), Name = slot, Slot = slot, Kind = kind, ContentHash = "h", StorageKey = "k", AssetId = asset.Id, ReportJson = "{\"covers\":" + covers + "}", CreatedAt = _now });
            var item = new InventoryItem { Id = Guid.NewGuid(), OwnerUserId = _me, AssetId = asset.Id, DisplayName = slot, CreatedAt = _now, UpdatedAt = _now }; _db.InventoryItems.Add(item); return item.Id;
        }
        var sock = Wearable("socks", "clothing"); var dress = Wearable("top", "clothing", "[\"bottom\"]"); var hat = Wearable("hat", "attachment"); await _db.SaveChangesAsync();
        var byKey = await _db.InventoryFolders.AsNoTracking().Where(f => f.OwnerUserId == _me && f.SystemType != null).ToDictionaryAsync(f => f.SystemType!, f => f.Id);
        Assert.Equal((byKey["clothing:socks"], byKey["clothing:dress"], byKey["clothing"]), ((await _db.InventoryItems.FindAsync(sock))!.FolderId!.Value, (await _db.InventoryItems.FindAsync(dress))!.FolderId!.Value, (await _db.InventoryItems.FindAsync(hat))!.FolderId!.Value));

        // the wrong type is refused: by moving, by a link, by making it there, and folders do not go into a typed subfolder
        Assert.Equal("wrong_clothing_type", (await InventoryOrganizer.MoveAsync(_db, _me, [tattoo.ItemId!.Value], null, alphas.Id, _now, default)).Error);
        Assert.Equal("wrong_clothing_type", (await InventoryOrganizer.MoveAsync(_db, _me, [hat], null, byKey["clothing:socks"], _now, default)).Error);
        Assert.True((await InventoryOrganizer.MoveAsync(_db, _me, [tattoo.ItemId!.Value], null, clothing.Id, _now, default)).Ok);
        Assert.True((await InventoryOrganizer.MoveAsync(_db, _me, [tattoo.ItemId!.Value], null, tattoos.Id, _now, default)).Ok);
        Assert.Equal("wrong_clothing_type", (await InventoryLinks.CreateAsync(_db, _me, new(sock, alphas.Id, null), _now, default)).Error);
        Assert.True((await InventoryLinks.CreateAsync(_db, _me, new(alpha.ItemId!.Value, alphas.Id, null), _now, default)).Ok);
        Assert.Equal("wrong_clothing_type", (await TextItems.CreateAsync(_db, _storage, _me, new("tattoo", null, null, alphas.Id, true), long.MaxValue, _now, default)).Error);
        Assert.Equal("wrong_clothing_type", (await InventoryOrganizer.CreateFolderAsync(_db, _me, "Minhas", tattoos.Id, _now, default)).Error);
        Assert.Equal("system_folder", (await InventoryOrganizer.DeleteFolderAsync(_db, _me, tattoos.Id, _now, default)).Error);
    }

    // ---- wearing layers ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task ATattooIsWornInOrder_SeenByEverybody_AndTakenOff()
    {
        var picture = Picture(_db, _me); var dragon = await Layer(_db, _me, "tattoo", Tattoo(picture)); var rose = await Layer(_db, _me, "tattoo", Tattoo(picture, "head"), "Rosa");
        Assert.False(await AvatarSkin.IsOnSomeSkinAsync(_db, picture, default)); // nobody wears it yet: not handed out
        Assert.True((await BodyLayers.WearAsync(_db, _storage, _me, dragon.ItemId!.Value, null, _now, default)).Ok);
        var worn = await BodyLayers.WearAsync(_db, _storage, _me, rose.ItemId!.Value, 0, _now, default); Assert.True(worn.Ok, worn.Error);
        Assert.Equal(["Rosa", "Dragão"], ((List<BodyLayer>)worn.Data!).Select(l => l.Name));
        var json = await Appearance(_db, _me); Assert.Equal(2, BodyLayerRules.ReadWorn(json).Count);
        Assert.True(await AvatarSkin.IsOnSomeSkinAsync(_db, picture, default)); // now anybody may download it to see her

        var avatar = await _db.Avatars.AsNoTracking().Include(a => a.Appearance).Include(a => a.EquippedItems).SingleAsync(a => a.UserId == _me);
        Assert.Equal(json, UserEndpoints.ToResponse(avatar).BodyLayersJson);
        Assert.Contains("bodyLayersJson", await AvatarAppearanceJson.BuildAsync(_db, avatar, default));

        // wearing it again moves it; taking it off leaves the other
        Assert.Equal(["Dragão", "Rosa"], ((List<BodyLayer>)(await BodyLayers.WearAsync(_db, _storage, _me, rose.ItemId!.Value, null, _now, default)).Data!).Select(l => l.Name));
        Assert.Equal(["Rosa"], ((List<BodyLayer>)(await BodyLayers.TakeOffAsync(_db, _me, dragon.ItemId!.Value, _now, default)).Data!).Select(l => l.Name));
        Assert.Single(await BodyLayers.WornAsync(_db, _me, default));
    }

    [Fact]
    public async Task OnlyLayersOfTheirOwnWithTheirOwnPictures_CanBeWorn()
    {
        var theirs = Picture(_db, _friend); var notAnImage = Picture(_db, _me, "model/gltf-binary");
        Assert.Equal("skin_picture_not_yours", (await TextItems.CreateAsync(_db, _storage, _me, new("tattoo", null, Tattoo(theirs), null, true), long.MaxValue, _now, default)).Error);
        Assert.Equal("skin_picture_not_image", (await TextItems.CreateAsync(_db, _storage, _me, new("tattoo", null, Tattoo(notAnImage), null, true), long.MaxValue, _now, default)).Error);
        var note = await TextItems.CreateAsync(_db, _storage, _me, new("notecard", "Nota", "oi", null, true), long.MaxValue, _now, default);
        Assert.Equal("not_a_layer", (await BodyLayers.WearAsync(_db, _storage, _me, ((TextItemView)note.Data!).ItemId!.Value, null, _now, default)).Error);
        var hers = await Layer(_db, _friend, "tattoo", Tattoo(theirs));
        Assert.Equal("not_found", (await BodyLayers.WearAsync(_db, _storage, _me, hers.ItemId!.Value, null, _now, default)).Error);
    }

    [Fact]
    public async Task AGivenTattooCarriesItsPictures_AndLeavesTheAvatarWhenItIsGone()
    {
        var picture = Picture(_db, _friend); var made = await Layer(_db, _friend, "tattoo", Tattoo(picture));
        // the friend gives it (a copy of the item: same asset, held by me now)
        var mine = new InventoryItem { Id = Guid.NewGuid(), OwnerUserId = _me, AssetId = made.AssetId, DisplayName = "Dragão", CreatedAt = _now, UpdatedAt = _now }; _db.InventoryItems.Add(mine); await _db.SaveChangesAsync();
        var worn = await BodyLayers.WearAsync(_db, _storage, _me, mine.Id, null, _now, default); Assert.True(worn.Ok, worn.Error);   // the picture is the maker's: allowed
        mine.DeletedAt = _now; await _db.SaveChangesAsync();
        var avatarId = await _db.Avatars.Where(a => a.UserId == _me).Select(a => a.Id).SingleAsync();
        Assert.True(await BodyLayers.ReconcileAsync(_db, avatarId, default)); Assert.Equal("[]", await Appearance(_db, _me));
    }

    [Fact]
    public async Task ChangingAWornLayerChangesItOnTheAvatar_AndTheLimitHolds()
    {
        var picture = Picture(_db, _me); var alpha = await Layer(_db, _me, "alpha", BodyLayerRules.Empty("alpha"), "Sem pés");
        Assert.True((await BodyLayers.WearAsync(_db, _storage, _me, alpha.ItemId!.Value, null, _now, default)).Ok);
        Assert.True((await TextItems.SaveAsync(_db, _storage, _me, alpha.ItemId!.Value, new("Sem pernas", "{\"kind\":\"alpha\",\"regions\":{\"lower\":{\"hide\":true}}}"), long.MaxValue, _now, default)).Ok);
        var worn = BodyLayerRules.ReadWorn(await Appearance(_db, _me)).Single();
        Assert.Equal(("Sem pernas", true), (worn.Name, worn.Regions["lower"].Hide));
        Assert.Equal("bad_layer_kind", (await TextItems.SaveAsync(_db, _storage, _me, alpha.ItemId!.Value, new(null, Tattoo(picture)), long.MaxValue, _now, default)).Error); // an alpha stays an alpha

        for (var i = 1; i < BodyLayerRules.MaxWorn; i++) Assert.True((await BodyLayers.WearAsync(_db, _storage, _me, (await Layer(_db, _me, "universal", null, "U" + i)).ItemId!.Value, null, _now, default)).Ok);
        Assert.Equal("too_many_layers", (await BodyLayers.WearAsync(_db, _storage, _me, (await Layer(_db, _me, "tattoo")).ItemId!.Value, null, _now, default)).Error);
    }

    [Fact]
    public async Task AnOutfitKeepsTheLayers_AndPutsThemBack()
    {
        var picture = Picture(_db, _me); var dragon = await Layer(_db, _me, "tattoo", Tattoo(picture));
        Assert.True((await BodyLayers.WearAsync(_db, _storage, _me, dragon.ItemId!.Value, null, _now, default)).Ok);
        var saved = await InventoryOutfits.SaveAsync(_db, _me, "Tatuado", _now, default); Assert.True(saved.Ok, saved.Error);
        var outfit = (OutfitView)saved.Data!; Assert.Contains(outfit.Links, l => l.TargetItemId == dragon.ItemId); // the tattoo is a piece of the outfit
        Assert.True((await BodyLayers.TakeOffAsync(_db, _me, dragon.ItemId!.Value, _now, default)).Ok); _db.ChangeTracker.Clear();
        Assert.True((await InventoryOutfits.WearAsync(_db, _me, outfit.FolderId, "replace", _now, default)).Ok); _db.ChangeTracker.Clear();
        Assert.Equal("Dragão", BodyLayerRules.ReadWorn(await Appearance(_db, _me)).Single().Name);
        // adding an outfit puts its layers over the ones worn, once
        Assert.True((await InventoryOutfits.WearAsync(_db, _me, outfit.FolderId, "add", _now, default)).Ok); _db.ChangeTracker.Clear();
        Assert.Single(BodyLayerRules.ReadWorn(await Appearance(_db, _me)));
    }

    [PostgresFact]
    public async Task OnPostgres_LayersAreKeptWithTheMigration_AndTheirPicturesFound()
    {
        var admin = Environment.GetEnvironmentVariable("LIFEVERSE_TEST_PG")!; var name = "lifeverse_lay_" + Guid.NewGuid().ToString("N")[..12];
        await using (var connection = new NpgsqlConnection(admin)) { await connection.OpenAsync(); await using var command = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", connection); await command.ExecuteNonQueryAsync(); }
        try
        {
            var options = new DbContextOptionsBuilder<LifeVerseDbContext>().UseNpgsql(new NpgsqlConnectionStringBuilder(admin) { Database = name }.ConnectionString).UseSystemFolders().Options;
            await using var db = new LifeVerseDbContext(options); await db.Database.MigrateAsync();
            Seed(db, _me, "Marina");
            var picture = Picture(db, _me); var tattoo = await Layer(db, _me, "tattoo", Tattoo(picture));
            Assert.Equal("clothing:tattoos", await db.InventoryFolders.Where(f => f.Id == db.InventoryItems.Single(i => i.Id == tattoo.ItemId).FolderId).Select(f => f.SystemType).SingleAsync());
            var worn = await BodyLayers.WearAsync(db, _storage, _me, tattoo.ItemId!.Value, null, _now, default); Assert.True(worn.Ok, worn.Error);
            db.ChangeTracker.Clear();
            Assert.True(await AvatarSkin.IsOnSomeSkinAsync(db, picture, default)); Assert.False(await AvatarSkin.IsOnSomeSkinAsync(db, Guid.NewGuid(), default));
            Assert.Equal("Dragão", (await BodyLayers.WornAsync(db, _me, default)).Single().Name);
        }
        finally { NpgsqlConnection.ClearAllPools(); await using var connection = new NpgsqlConnection(admin); await connection.OpenAsync(); await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)", connection); await command.ExecuteNonQueryAsync(); }
    }
}
