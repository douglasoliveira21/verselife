using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Assets;
using LifeVerse.Api.Modules.Inventory;
using LifeVerse.Shared.Items;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>
/// Phase 1 of the full inventory (9/12/2026): the new system folders, "Itens recebidos" (gifts, transfers and purchases arrive there with who sent them and when),
/// giving a whole folder, the new item kinds (calling card, material, setting, photo), the received/used/creator filters, the audit of organizing, and the bin.
/// </summary>
public sealed class InventoryReceivedTests : IDisposable
{
    private sealed class MemoryStore : IObjectStore
    {
        public readonly Dictionary<string, byte[]> Files = [];
        public Task PutAsync(string key, byte[] bytes, CancellationToken ct) { Files[key] = bytes; return Task.CompletedTask; }
        public Task<Stream?> OpenReadAsync(string key, CancellationToken ct) => Task.FromResult<Stream?>(Files.TryGetValue(key, out var b) ? new MemoryStream(b) : null);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }

    private readonly LifeVerseDbContext _db = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).UseSystemFolders().Options);
    private readonly AssetStorageService _storage = new(new MemoryStore(), NullLogger<AssetStorageService>.Instance);
    private readonly DateTimeOffset _now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
    private readonly User _ana, _bia;
    private int _key;

    public InventoryReceivedTests() { _ana = NewUser("ana"); _bia = NewUser("bia"); }
    public void Dispose() => _db.Dispose();
    private string Key() => "chave-" + (++_key).ToString("D6");

    private User NewUser(string name)
    {
        var u = new User { Id = Guid.NewGuid(), Username = name, NormalizedUsername = name.ToUpperInvariant(), Email = $"{name}@t.local", NormalizedEmail = $"{name}@T.LOCAL", PasswordHash = "x", CreatedAt = _now, UpdatedAt = _now };
        _db.Users.Add(u); _db.SaveChanges(); return u;
    }

    private InventoryItem NewItem(User owner, string name = "Peça", string category = "objects", int rights = 15, Guid? folder = null, User? creator = null)
    {
        var asset = new Asset { Id = Guid.NewGuid(), OwnerUserId = owner.Id, CreatorUserId = (creator ?? owner).Id, Name = name, Category = category, CreatedAt = _now, UpdatedAt = _now };
        var item = new InventoryItem { Id = Guid.NewGuid(), OwnerUserId = owner.Id, AssetId = asset.Id, DisplayName = name, OwnerRights = rights, NextOwnerRights = 15, FolderId = folder, CreatedAt = _now, UpdatedAt = _now };
        _db.Assets.Add(asset); _db.InventoryItems.Add(item); _db.SaveChanges(); return item;
    }

    private async Task<InventoryFolder> System(User who, string key) { await SystemFolders.EnsureAsync(_db, who.Id, _now, default); await _db.SaveChangesAsync(); return await _db.InventoryFolders.SingleAsync(f => f.OwnerUserId == who.Id && f.SystemType == key); }
    private async Task<InventoryFolder> Folder(User who, string name, Guid? parent) => (InventoryFolder)(await InventoryOrganizer.CreateFolderAsync(_db, who.Id, name, parent, _now, default)).Data!;
    private Task<InventoryItem> Fresh(Guid id) => _db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == id);

    private async Task<List<JsonElement>> List(InventoryQuery q, User who)
    {
        var context = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, who.Id.ToString())], "test")) };
        var result = await InventoryEndpoints.ListAsync(q, context, new FixedClock(_now.AddMinutes(30)), _db, default);
        return [.. JsonSerializer.SerializeToElement((result as IValueHttpResult)?.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web)).GetProperty("items").EnumerateArray()];
    }

    // ---- folders -------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task EveryoneGetsTheNewSystemFolders_AndNewKindsGoToTheirs()
    {
        await SystemFolders.EnsureAsync(_db, _ana.Id, _now, default); await _db.SaveChangesAsync();
        var keys = await _db.InventoryFolders.Where(f => f.OwnerUserId == _ana.Id && f.SystemType != null).Select(f => f.SystemType!).ToListAsync();
        Assert.Equal(17 + SystemFolders.ClothingKinds.Count, keys.Count); // 17 at the top and the subfolders of "Roupas" (phase 3)
        foreach (var key in new[] { "received", "outfits", "favorites", "materials", "calling_cards", "photo_album", "settings" }) Assert.Contains(key, keys);
        Assert.Equal(("photo_album", "materials", "calling_cards", "settings", "textures"), (SystemFolders.KeyOf("photos"), SystemFolders.KeyOf("materials"), SystemFolders.KeyOf("callingcards"), SystemFolders.KeyOf("settings"), SystemFolders.KeyOf("images")));
        Assert.Equal("system_folder", (await InventoryOrganizer.DeleteFolderAsync(_db, _ana.Id, (await System(_ana, "received")).Id, _now, default)).Error);
    }

    // ---- received ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task AnAcceptedGiftArrivesInReceivedItems_WithWhoSentItAndWhen()
    {
        var mine = await Folder(_ana, "Minhas coisas", null); var item = NewItem(_ana, folder: mine.Id);
        var offer = await ItemTransfers.OfferAsync(_db, _ana.Id, item.Id, _bia.Id, "transfer", null, false, Key(), _now, default); Assert.True(offer.Ok, offer.Error);
        var later = _now.AddMinutes(5); Assert.True((await ItemTransfers.AcceptAsync(_db, _bia.Id, offer.Offer!.Id, later, default)).Ok);
        var got = await Fresh(item.Id);
        Assert.Equal((_bia.Id, (await System(_bia, "received")).Id, later, _ana.Id), (got.OwnerUserId, got.FolderId, got.ReceivedAt, got.ReceivedFromUserId));
    }

    [Fact]
    public async Task ACopyKeptByTheGiverAlsoArrivesAsReceived_ButOwnCopiesDoNot()
    {
        var item = NewItem(_ana);
        var offer = await ItemTransfers.OfferAsync(_db, _ana.Id, item.Id, _bia.Id, "gift", null, true, Key(), _now, default); Assert.True(offer.Ok, offer.Error);
        var accepted = await ItemTransfers.AcceptAsync(_db, _bia.Id, offer.Offer!.Id, _now, default); Assert.True(accepted.Ok);
        var copy = await Fresh(accepted.Item!.Id); Assert.Equal(((await System(_bia, "received")).Id, _ana.Id), (copy.FolderId, copy.ReceivedFromUserId));
        var own = await ItemTransfers.CopyAsync(_db, _ana.Id, item.Id, _now, default); Assert.True(own.Ok);
        var ownCopy = await Fresh(own.Item!.Id); Assert.Null(ownCopy.ReceivedAt); Assert.Equal((await System(_ana, "objects")).Id, ownCopy.FolderId);
        Assert.Null((await Fresh(item.Id)).ReceivedAt); // the giver's own item is not "received"
    }

    [Fact]
    public async Task ReceivedItemsCanBeListedAndCounted_WithTheSendersName()
    {
        var item = NewItem(_ana, "Chapéu");
        var offer = await ItemTransfers.OfferAsync(_db, _ana.Id, item.Id, _bia.Id, "gift", null, false, Key(), _now, default); await ItemTransfers.AcceptAsync(_db, _bia.Id, offer.Offer!.Id, _now, default);
        NewItem(_bia, "Meu");
        var received = await List(new InventoryQuery(View: "received"), _bia); Assert.Equal("Chapéu", Assert.Single(received).GetProperty("name").GetString());
        Assert.Equal("ana", received[0].GetProperty("receivedFromName").GetString());
        Assert.Single(await List(new InventoryQuery(Received: true), _bia)); Assert.Equal(2, (await List(new InventoryQuery(), _bia)).Count);
    }

    // ---- giving a folder -------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task AFolderGivenArrivesWithItsSubfolders_AndWhatCannotBeGivenStays()
    {
        var kit = await Folder(_ana, "Kit", null); var clothes = await Folder(_ana, "Roupas", kit.Id);
        var top = NewItem(_ana, "Manual", folder: kit.Id); var shirt = NewItem(_ana, "Camisa", folder: clothes.Id); var mine = NewItem(_ana, "Só minha", rights: ItemRights.Copy | ItemRights.Modify, folder: clothes.Id);
        var given = await ItemTransfers.OfferFolderAsync(_db, _ana.Id, kit.Id, _bia.Id, "gift", "para você", false, Key(), _now, default);
        Assert.True(given.Ok, given.Error); Assert.Equal((2, 1), (given.Offered, given.LeftOut));
        Assert.Equal(ItemRightsService.Active, (await Fresh(mine.Id)).Status); Assert.Equal(ItemRightsService.Offered, (await Fresh(shirt.Id)).Status);
        Assert.Equal(2, (await ItemTransfers.ListAsync(_db, _bia.Id, true, true, _now, default)).Count(o => o.BatchId == given.BatchId));

        var (done, failed, _) = await ItemTransfers.AnswerBatchAsync(_db, _bia.Id, given.BatchId!.Value, true, _now, default); Assert.Equal((2, 0), (done, failed));
        var received = await System(_bia, "received");
        var kitThere = await _db.InventoryFolders.SingleAsync(f => f.OwnerUserId == _bia.Id && f.ParentId == received.Id && f.Name == "Kit");
        var clothesThere = await _db.InventoryFolders.SingleAsync(f => f.OwnerUserId == _bia.Id && f.ParentId == kitThere.Id && f.Name == "Roupas");
        Assert.Equal((_bia.Id, kitThere.Id), ((await Fresh(top.Id)).OwnerUserId, (await Fresh(top.Id)).FolderId));
        Assert.Equal((_bia.Id, clothesThere.Id, _ana.Id), ((await Fresh(shirt.Id)).OwnerUserId, (await Fresh(shirt.Id)).FolderId, (await Fresh(shirt.Id)).ReceivedFromUserId));
        Assert.Equal(_ana.Id, (await Fresh(mine.Id)).OwnerUserId);
        Assert.Contains(_db.ItemAudit, a => a.Action == "transfer_offer" && a.Detail.Contains("folder \"Kit\""));
    }

    [Fact]
    public async Task AFolderOfferCountsAsOne_TheSameKeyGivesTheSameBatch_AndRejectingGivesEverythingBack()
    {
        var kit = await Folder(_ana, "Kit", null); var a = NewItem(_ana, "A", folder: kit.Id); var b = NewItem(_ana, "B", folder: kit.Id);
        var key = Key(); var first = await ItemTransfers.OfferFolderAsync(_db, _ana.Id, kit.Id, _bia.Id, "gift", null, false, key, _now, default);
        var again = await ItemTransfers.OfferFolderAsync(_db, _ana.Id, kit.Id, _bia.Id, "gift", null, false, key, _now, default);
        Assert.True(again.Ok); Assert.Equal(first.BatchId, again.BatchId); Assert.Equal(2, await _db.ItemOffers.CountAsync());
        for (var n = 0; n < ItemTransfers.MaxOutgoing - 1; n++) Assert.True((await ItemTransfers.OfferAsync(_db, _ana.Id, NewItem(_ana).Id, _bia.Id, "gift", null, false, Key(), _now, default)).Ok); // 1 batch + 19 single offers = 20
        Assert.Equal("too_many_offers", (await ItemTransfers.OfferAsync(_db, _ana.Id, NewItem(_ana).Id, _bia.Id, "gift", null, false, Key(), _now, default)).Error);

        var (done, _, _) = await ItemTransfers.AnswerBatchAsync(_db, _bia.Id, first.BatchId!.Value, false, _now, default); Assert.Equal(2, done);
        Assert.All(new[] { await Fresh(a.Id), await Fresh(b.Id) }, i => Assert.Equal((_ana.Id, ItemRightsService.Active, kit.Id), (i.OwnerUserId, i.Status, i.FolderId)));
    }

    [Fact]
    public async Task SystemFoldersAndEmptyFoldersAreNotGiven()
    {
        var objects = await System(_ana, "objects"); NewItem(_ana, folder: objects.Id);
        Assert.Equal("system_folder", (await ItemTransfers.OfferFolderAsync(_db, _ana.Id, objects.Id, _bia.Id, "gift", null, false, Key(), _now, default)).Error);
        var empty = await Folder(_ana, "Vazia", null);
        Assert.Equal("nothing_to_give", (await ItemTransfers.OfferFolderAsync(_db, _ana.Id, empty.Id, _bia.Id, "gift", null, false, Key(), _now, default)).Error);
        Assert.Equal("not_found", (await ItemTransfers.OfferFolderAsync(_db, _bia.Id, empty.Id, _ana.Id, "gift", null, false, Key(), _now, default)).Error); // not hers
        Assert.Equal("to_self", (await ItemTransfers.OfferFolderAsync(_db, _ana.Id, empty.Id, _ana.Id, "gift", null, false, Key(), _now, default)).Error);
    }

    // ---- new kinds -----------------------------------------------------------------------------------------------------------------

    private Task<InventoryOutcome> Make(string kind, string? text) => TextItems.CreateAsync(_db, _storage, _ana.Id, new TextItemCreateRequest(kind, null, text, null, true), 10L * 1024 * 1024, _now, default);

    [Fact]
    public async Task CallingCardsMaterialsAndSettingsAreCheckedAndGoToTheirFolders()
    {
        Assert.Equal("invalid_person", (await Make("callingcard", $"{{\"userId\":\"{Guid.NewGuid()}\"}}")).Error);
        var card = await Make("callingcard", $"{{\"userId\":\"{_bia.Id}\"}}"); Assert.True(card.Ok, card.Error);
        Assert.Equal((await System(_ana, "calling_cards")).Id, (await Fresh(((TextItemView)card.Data!).ItemId!.Value)).FolderId);

        Assert.Equal("invalid_material", (await Make("material", "{\"roughness\":7}")).Error);
        Assert.Equal("invalid_material", (await Make("material", $"{{\"texture\":\"{Guid.NewGuid()}\"}}")).Error); // an image nobody has
        var material = await Make("material", null); Assert.True(material.Ok, material.Error);
        Assert.Equal((await System(_ana, "materials")).Id, (await Fresh(((TextItemView)material.Data!).ItemId!.Value)).FolderId);

        Assert.Equal("invalid_setting", (await Make("setting", "{\"kind\":\"weather\",\"look\":{}}")).Error);
        Assert.Equal("invalid_setting", (await Make("setting", "{\"kind\":\"environment\",\"look\":{\"hour\":99}}")).Error);
        var setting = await Make("setting", "{\"kind\":\"environment\",\"look\":{\"hour\":18}}"); Assert.True(setting.Ok, setting.Error);
        Assert.Equal((await System(_ana, "settings")).Id, (await Fresh(((TextItemView)setting.Data!).ItemId!.Value)).FolderId);
        Assert.Equal("setting", ((TextItemView)setting.Data!).Kind);
    }

    [Fact]
    public async Task APhotoMustBeAPicture()
    {
        var text = await AssetValidator.InspectAsync("foto.glb", "", [1, 2, 3], default, "photos"); Assert.False(text.Valid);
        Assert.Contains("photos", LifeVerse.Api.Modules.Assets.Uploads.UploadPaths.Categories);
    }

    // ---- search and filters --------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task SearchByCreatorAndTheUsedFilter()
    {
        var made = NewItem(_ana, "Feito pela Bia", creator: _bia); NewItem(_ana, "Feito por mim");
        Assert.Equal(["Feito pela Bia"], (await List(new InventoryQuery(Creator: "bi"), _ana)).Select(e => e.GetProperty("name").GetString()));
        Assert.Equal("bia", (await List(new InventoryQuery(Creator: "bia"), _ana))[0].GetProperty("creatorName").GetString());
        await InventoryOrganizer.TouchAsync(_db, _ana.Id, made.Id, _now, default);
        Assert.Equal(["Feito pela Bia"], (await List(new InventoryQuery(Used: true), _ana)).Select(e => e.GetProperty("name").GetString()));
    }

    // ---- audit and bin -------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task OrganizingIsAudited()
    {
        var box = await Folder(_ana, "Caixa", null); var item = NewItem(_ana);
        Assert.True((await InventoryOrganizer.MoveAsync(_db, _ana.Id, [item.Id], null, box.Id, _now, default)).Ok);
        Assert.True((await InventoryOrganizer.UpdateFolderAsync(_db, _ana.Id, box.Id, "Baú", null, false, _now, default)).Ok);
        Assert.True((await InventoryOrganizer.DeleteFolderAsync(_db, _ana.Id, box.Id, _now, default)).Ok);
        Assert.True((await InventoryOrganizer.RestoreFolderAsync(_db, _ana.Id, box.Id, _now, default)).Ok);
        var actions = await _db.ItemAudit.Where(a => a.ActorUserId == _ana.Id).Select(a => a.Action).ToListAsync();
        foreach (var action in new[] { "folder_create", "move", "folder_update", "folder_delete", "folder_restore" }) Assert.Contains(action, actions);
    }

    [Fact]
    public async Task AnItemRestoredAfterItsFolderWasEmptiedFromTheBinGoesToTheFolderOfItsKind()
    {
        var box = await Folder(_ana, "Caixa", null); var item = NewItem(_ana, "Livro", "notecards", folder: box.Id);
        var context = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, _ana.Id.ToString())], "test")) };
        await AssetEndpoints.DeleteItemAsync(item.Id, context, _db, new FixedClock(_now), default);
        Assert.True((await InventoryOrganizer.DeleteFolderAsync(_db, _ana.Id, box.Id, _now, default)).Ok);
        Assert.True((await InventoryOrganizer.PurgeFolderAsync(_db, _ana.Id, box.Id, _now, default)).Ok);
        await AssetEndpoints.RestoreItemAsync(item.Id, context, _db, default);
        var back = await Fresh(item.Id); Assert.Null(back.DeletedAt); Assert.Equal((await System(_ana, "notecards")).Id, back.FolderId);
        Assert.Contains(_db.ItemAudit, a => a.Action == "delete" && a.ItemId == item.Id); Assert.Contains(_db.ItemAudit, a => a.Action == "restore" && a.ItemId == item.Id);
    }

    // ---- real PostgreSQL -----------------------------------------------------------------------------------------------------------

    [PostgresFact]
    public async Task OnPostgres_TheMigrationAppliesAndReceivingGivingFoldersAndTheNewFiltersWork()
    {
        var admin = Environment.GetEnvironmentVariable("LIFEVERSE_TEST_PG")!; var name = "lifeverse_rcv_" + Guid.NewGuid().ToString("N")[..12];
        await using (var connection = new NpgsqlConnection(admin)) { await connection.OpenAsync(); await using var command = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", connection); await command.ExecuteNonQueryAsync(); }
        try
        {
            var options = new DbContextOptionsBuilder<LifeVerseDbContext>().UseNpgsql(new NpgsqlConnectionStringBuilder(admin) { Database = name }.ConnectionString).UseSystemFolders().Options;
            await using var db = new LifeVerseDbContext(options); await db.Database.MigrateAsync();
            foreach (var u in new[] { _ana, _bia }) db.Users.Add(new User { Id = u.Id, Username = u.Username, NormalizedUsername = u.NormalizedUsername, Email = u.Email, NormalizedEmail = u.NormalizedEmail, PasswordHash = "x", CreatedAt = _now, UpdatedAt = _now });
            await db.SaveChangesAsync();
            var kit = (InventoryFolder)(await InventoryOrganizer.CreateFolderAsync(db, _ana.Id, "Kit", null, _now, default)).Data!; var inner = (InventoryFolder)(await InventoryOrganizer.CreateFolderAsync(db, _ana.Id, "Roupas", kit.Id, _now, default)).Data!;
            Guid Put(string itemName, Guid folder, User creator)
            {
                var asset = new Asset { Id = Guid.NewGuid(), OwnerUserId = _ana.Id, CreatorUserId = creator.Id, Name = itemName, Category = "objects", CreatedAt = _now, UpdatedAt = _now };
                var item = new InventoryItem { Id = Guid.NewGuid(), OwnerUserId = _ana.Id, AssetId = asset.Id, DisplayName = itemName, FolderId = folder, CreatedAt = _now, UpdatedAt = _now };
                db.Assets.Add(asset); db.InventoryItems.Add(item); return item.Id;
            }
            var a = Put("Manual", kit.Id, _ana); var b = Put("Camisa", inner.Id, _bia); await db.SaveChangesAsync();

            var given = await ItemTransfers.OfferFolderAsync(db, _ana.Id, kit.Id, _bia.Id, "gift", "oi", false, Key(), _now, default); Assert.True(given.Ok, given.Error); Assert.Equal(2, given.Offered);
            Assert.True((await ItemTransfers.OfferFolderAsync(db, _ana.Id, kit.Id, _bia.Id, "gift", "oi", false, "chave-000001", _now, default)).Ok); // same key: same batch, nothing new
            Assert.Equal(2, await db.ItemOffers.CountAsync());
            var single = Put("Solto", kit.Id, _ana); await db.SaveChangesAsync();
            Assert.True((await ItemTransfers.OfferAsync(db, _ana.Id, single, _bia.Id, "gift", null, false, Key(), _now, default)).Ok); // counting pending offers by batch runs on PostgreSQL
            db.ChangeTracker.Clear();
            var (done, failed, _) = await ItemTransfers.AnswerBatchAsync(db, _bia.Id, given.BatchId!.Value, true, _now, default); Assert.Equal((2, 0), (done, failed));
            var shirt = await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == b);
            var path = await db.InventoryFolders.AsNoTracking().Where(f => f.Id == shirt.FolderId).Select(f => new { f.Name, Parent = db.InventoryFolders.Where(p => p.Id == f.ParentId).Select(p => p.Name).First() }).SingleAsync();
            Assert.Equal(("Roupas", "Kit", _ana.Id), (path.Name, path.Parent, shirt.ReceivedFromUserId));

            var context = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, _bia.Id.ToString())], "test")) };
            JsonElement[] Items(IResult r) => [.. JsonSerializer.SerializeToElement((r as IValueHttpResult)?.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web)).GetProperty("items").EnumerateArray()];
            var received = Items(await InventoryEndpoints.ListAsync(new InventoryQuery(View: "received", Sort: "name"), context, new FixedClock(_now), db, default));
            Assert.Equal(["Camisa", "Manual"], received.Select(e => e.GetProperty("name").GetString()));
            Assert.Equal("ana", received[0].GetProperty("receivedFromName").GetString());
            var byCreator = Items(await InventoryEndpoints.ListAsync(new InventoryQuery(Creator: "BI", Received: true), context, new FixedClock(_now), db, default));
            Assert.Equal("Camisa", Assert.Single(byCreator).GetProperty("name").GetString()); Assert.Equal("bia", byCreator[0].GetProperty("creatorName").GetString());
            Assert.True(await db.ItemAudit.AnyAsync(e => e.Action == "folder_create" && e.ActorUserId == _ana.Id));
        }
        finally { NpgsqlConnection.ClearAllPools(); await using var connection = new NpgsqlConnection(admin); await connection.OpenAsync(); await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)", connection); await command.ExecuteNonQueryAsync(); }
    }
}
