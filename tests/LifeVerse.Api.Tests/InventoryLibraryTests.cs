using System.Text.Json;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Inventory;
using LifeVerse.Shared.Items;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>
/// The public Library (phase 7 of the full inventory): it starts empty, only an administrator fills it and only with their own assets, everybody reads it, and copying makes an
/// ordinary item of the person (in the system folder of its kind, or the folder asked) with the rights the Library gives. Taking things out leaves the copies.
/// </summary>
public sealed class InventoryLibraryTests : IDisposable
{
    private readonly LifeVerseDbContext _db = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).UseSystemFolders().ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options);
    private readonly Guid _admin = Guid.NewGuid(), _ana = Guid.NewGuid(), _bia = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public void Dispose() => _db.Dispose();

    private async Task<Guid> Asset(Guid owner, string category = "textures", string name = "Madeira")
    {
        var asset = new Asset { Id = Guid.NewGuid(), OwnerUserId = owner, CreatorUserId = owner, Name = name, Category = category, CreatedAt = _now, UpdatedAt = _now };
        _db.Assets.Add(asset); _db.AssetVersions.Add(new AssetVersion { Id = Guid.NewGuid(), AssetId = asset.Id, Version = 1, ContentHash = "h", StorageKey = "k/" + asset.Id, MimeType = "image/png", ByteSize = 1234, CreatedAt = _now });
        await _db.SaveChangesAsync(); return asset.Id;
    }

    private static JsonElement Json(object? data) => JsonSerializer.SerializeToElement(data, Web);
    private static Guid Id(InventoryOutcome o) { Assert.True(o.Ok, o.Error); return Json(o.Data).GetProperty("id").GetGuid(); }

    private async Task<Guid> Entry(Guid asset, Guid? folder = null, string? name = null, int? owner = null, int? next = null) =>
        Id(await InventoryLibrary.AddEntryAsync(_db, _admin, new LibraryEntryRequest(asset, folder, name, owner, next), _now, default));

    private async Task<InventoryItem> Copy(Guid person, Guid entry, Guid? folder = null)
    {
        var outcome = await InventoryLibrary.CopyAsync(_db, person, entry, folder, _now, default); Assert.True(outcome.Ok, outcome.Error);
        var id = Json(outcome.Data).GetProperty("itemId").GetGuid(); return await _db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == id);
    }

    [Fact]
    public async Task TheLibraryStartsEmpty()
    {
        var root = Json(await InventoryLibrary.FoldersAsync(_db, default));
        Assert.Equal(0, root.GetProperty("folders").GetArrayLength()); Assert.Equal(0, root.GetProperty("topItems").GetInt32());
        Assert.Equal(0, Json(await InventoryLibrary.ItemsAsync(_db, null, 1, 50, default)).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task AnAdministratorPutsOnlyTheirOwnAssetsAndTheCopyRightIsRequired()
    {
        var anas = await Asset(_ana);
        var refused = await InventoryLibrary.AddEntryAsync(_db, _admin, new LibraryEntryRequest(anas, null, null, null, null), _now, default);
        Assert.Equal("not_your_asset", refused.Error);
        var mine = await Asset(_admin);
        Assert.Equal("library_needs_copy", (await InventoryLibrary.AddEntryAsync(_db, _admin, new LibraryEntryRequest(mine, null, null, ItemRights.Modify | ItemRights.Transfer, null), _now, default)).Error);
        Assert.Equal("not_found", (await InventoryLibrary.AddEntryAsync(_db, _admin, new LibraryEntryRequest(mine, Guid.NewGuid(), null, null, null), _now, default)).Error);
        await Entry(mine);
        var page = Json(await InventoryLibrary.ItemsAsync(_db, null, 1, 50, default));
        Assert.Equal(1, page.GetProperty("total").GetInt32()); var item = page.GetProperty("items")[0];
        Assert.Equal("Madeira", item.GetProperty("name").GetString()); Assert.Equal("textures", item.GetProperty("category").GetString()); Assert.Equal("image/png", item.GetProperty("mimeType").GetString());
        Assert.Equal(0, await _db.InventoryItems.CountAsync());   // putting something in the Library gives nobody an item
    }

    [Fact]
    public async Task CopyingMakesAnItemOfThePersonInTheSystemFolderOfItsKind()
    {
        var entry = await Entry(await Asset(_admin), name: "Piso de madeira", owner: ItemRights.Copy | ItemRights.Modify, next: ItemRights.Copy);
        var item = await Copy(_ana, entry);
        Assert.Equal(_ana, item.OwnerUserId); Assert.Equal("Piso de madeira", item.DisplayName); Assert.Equal("library", item.Origin);
        Assert.Equal(ItemRights.Copy | ItemRights.Modify, item.OwnerRights); Assert.Equal(ItemRights.Copy, item.NextOwnerRights); Assert.Equal(ItemRights.None, item.GroupRights);
        var textures = await _db.InventoryFolders.SingleAsync(f => f.OwnerUserId == _ana && f.SystemType == "textures");
        Assert.Equal(textures.Id, item.FolderId);   // no folder asked: the system folder of its kind, as everything new
        Assert.Null(item.ReceivedAt);   // nobody gave it: it does not go to «Itens recebidos»
        var again = await Copy(_ana, entry); Assert.NotEqual(item.Id, again.Id);   // as in Second Life, every copy is a new item
        Assert.Equal(item.AssetId, again.AssetId);   // the file itself is never duplicated
        Assert.True(await _db.ItemOwnerRecords.AnyAsync(r => r.ItemId == item.Id && r.Reason == "library"));
    }

    [Fact]
    public async Task CopyingIntoAFolderChecksThatItIsTheirsAndTakesThatKind()
    {
        var entry = await Entry(await Asset(_admin));
        var bias = new InventoryFolder { Id = Guid.NewGuid(), OwnerUserId = _bia, Name = "Da Bia", CreatedAt = _now, UpdatedAt = _now }; _db.InventoryFolders.Add(bias); await _db.SaveChangesAsync();
        Assert.Equal("not_found", (await InventoryLibrary.CopyAsync(_db, _ana, entry, bias.Id, _now, default)).Error);
        var mine = Id(await InventoryOrganizer.CreateFolderAsync(_db, _ana, "Materiais da casa", null, _now, default));
        Assert.Equal(mine, (await Copy(_ana, entry, mine)).FolderId);
        await Copy(_ana, entry);   // makes the system folders
        var shirts = await _db.InventoryFolders.FirstAsync(f => f.OwnerUserId == _ana && f.SystemType!.StartsWith(SystemFolders.ClothingPrefix));
        Assert.Equal("wrong_clothing_type", (await InventoryLibrary.CopyAsync(_db, _ana, entry, shirts.Id, _now, default)).Error);   // a subfolder of «Roupas» takes only clothes of its type, as everywhere in the inventory
        Assert.Equal("not_found", (await InventoryLibrary.CopyAsync(_db, _ana, Guid.NewGuid(), null, _now, default)).Error);
    }

    [Fact]
    public async Task FoldersAreMadeRenamedMovedAndTakenOutWithWhatTheyHoldButCopiesStay()
    {
        var clothes = Id(await InventoryLibrary.CreateFolderAsync(_db, new LibraryFolderRequest("Roupas básicas", null, null), _now, default));
        var shirts = Id(await InventoryLibrary.CreateFolderAsync(_db, new LibraryFolderRequest("Camisas", clothes, null), _now, default));
        Assert.Equal("name_taken", (await InventoryLibrary.CreateFolderAsync(_db, new LibraryFolderRequest("Camisas", clothes, null), _now, default)).Error);
        Assert.Equal("cycle", (await InventoryLibrary.UpdateFolderAsync(_db, clothes, new LibraryFolderRequest(null, shirts, null), _now, default)).Error);
        Assert.True((await InventoryLibrary.UpdateFolderAsync(_db, shirts, new LibraryFolderRequest("Camisetas", null, true), _now, default)).Ok);
        Assert.True((await InventoryLibrary.UpdateFolderAsync(_db, shirts, new LibraryFolderRequest(null, clothes, null), _now, default)).Ok);
        var entry = await Entry(await Asset(_admin, "clothing", "Camiseta branca"), shirts);
        var root = Json(await InventoryLibrary.FoldersAsync(_db, default));
        var listed = root.GetProperty("folders").EnumerateArray().Single(f => f.GetProperty("id").GetGuid() == shirts);
        Assert.Equal("Camisetas", listed.GetProperty("name").GetString()); Assert.Equal(clothes, listed.GetProperty("parentId").GetGuid()); Assert.Equal(1, listed.GetProperty("itemCount").GetInt32());
        var copy = await Copy(_ana, entry);

        Assert.True((await InventoryLibrary.DeleteFolderAsync(_db, clothes, _now, default)).Ok);
        Assert.Equal(0, Json(await InventoryLibrary.FoldersAsync(_db, default)).GetProperty("folders").GetArrayLength());
        Assert.Equal(0, Json(await InventoryLibrary.ItemsAsync(_db, shirts, 1, 50, default)).GetProperty("total").GetInt32());
        Assert.Equal("not_found", (await InventoryLibrary.CopyAsync(_db, _bia, entry, null, _now, default)).Error);
        Assert.True(await _db.InventoryItems.AnyAsync(i => i.Id == copy.Id && i.DeletedAt == null));   // Ana keeps her copy
    }

    [Fact]
    public async Task EntriesAreEditedAndRemoved()
    {
        var entry = await Entry(await Asset(_admin));
        Assert.Equal("library_needs_copy", (await InventoryLibrary.UpdateEntryAsync(_db, entry, new LibraryEntryPatch(null, null, null, ItemRights.Transfer, null), _now, default)).Error);
        Assert.True((await InventoryLibrary.UpdateEntryAsync(_db, entry, new LibraryEntryPatch("Madeira clara", null, null, ItemRights.Copy, ItemRights.All), _now, default)).Ok);
        var item = Json(await InventoryLibrary.ItemsAsync(_db, null, 1, 50, default)).GetProperty("items")[0];
        Assert.Equal("Madeira clara", item.GetProperty("name").GetString()); Assert.Equal(ItemRights.Copy, item.GetProperty("ownerRights").GetInt32());
        Assert.Equal(ItemRights.Copy, item.GetProperty("nextOwnerRights").GetInt32());   // the next owner never gets more than the holder
        Assert.True((await InventoryLibrary.RemoveEntryAsync(_db, _admin, entry, _now, default)).Ok);
        Assert.Equal("not_found", (await InventoryLibrary.RemoveEntryAsync(_db, _admin, entry, _now, default)).Error);
    }

    [Fact]
    public async Task TheFileIsReadableWhileInTheLibraryAndByWhoKeptACopy()
    {
        var asset = await Asset(_admin); var entry = await Entry(asset);
        Assert.True(await InventoryLibrary.ReadableAsync(_db, _bia, asset, default));   // public while it is there
        await Copy(_ana, entry);
        Assert.True((await InventoryLibrary.RemoveEntryAsync(_db, _admin, entry, _now, default)).Ok);
        Assert.True(await InventoryLibrary.ReadableAsync(_db, _ana, asset, default));   // her copy still works
        Assert.False(await InventoryLibrary.ReadableAsync(_db, _bia, asset, default));
        Assert.False(await InventoryLibrary.ReadableAsync(_db, _bia, await Asset(_admin, name: "Outro"), default));   // an asset never in the Library stays private
    }

    [Fact]
    public async Task PagesOfALongFolderComeInOrder()
    {
        for (var i = 0; i < 130; i++) await Entry(await Asset(_admin, name: $"Item {i:000}"));
        var first = Json(await InventoryLibrary.ItemsAsync(_db, null, 1, 100, default)); var second = Json(await InventoryLibrary.ItemsAsync(_db, null, 2, 100, default));
        Assert.True(first.GetProperty("hasMore").GetBoolean()); Assert.False(second.GetProperty("hasMore").GetBoolean());
        Assert.Equal(100, first.GetProperty("items").GetArrayLength()); Assert.Equal(30, second.GetProperty("items").GetArrayLength());
        Assert.Equal("Item 000", first.GetProperty("items")[0].GetProperty("name").GetString()); Assert.Equal("Item 129", second.GetProperty("items")[29].GetProperty("name").GetString());
        Assert.Equal(100, Json(await InventoryLibrary.ItemsAsync(_db, null, 1, 5000, default)).GetProperty("pageSize").GetInt32());   // the page never passes 100
    }

    [Fact]
    public void ACopyTellsTheOtherWindowsOfThePerson() =>
        Assert.True(InventorySync.Changes("POST", "/api/v1/inventory/library/" + Guid.NewGuid() + "/copy"));
}
