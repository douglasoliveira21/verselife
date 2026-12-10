using System.Text.Json;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Inventory;
using LifeVerse.Api.Modules.Users;
using LifeVerse.Shared.Avatar;
using LifeVerse.Shared.Items;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>
/// Phase 2 of the full inventory (9/12/2026): links of the inventory (they point, never copy, and never count as holding the thing) and outfits in "Aparências" (a folder of links
/// tied to a saved look: save, put on replacing or adding, update, rename and delete in step with the look, and the looks made before outfits get their folder).
/// </summary>
public sealed class InventoryOutfitTests : IDisposable
{
    private readonly LifeVerseDbContext _db = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).UseSystemFolders().Options);
    private readonly DateTimeOffset _now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid _me = Guid.NewGuid(), _friend = Guid.NewGuid();
    private int _key;

    public InventoryOutfitTests() { Seed(_db, _me, "Marina"); Seed(_db, _friend, "Rafa"); AvatarAttachments.Limits = AttachmentPoints.DefaultLimits; }
    public void Dispose() { AvatarAttachments.Limits = AttachmentPoints.DefaultLimits; _db.Dispose(); }

    private void Seed(LifeVerseDbContext db, Guid user, string name)
    {
        db.Users.Add(new User { Id = user, Username = name, NormalizedUsername = name.ToUpperInvariant(), Email = $"{name}@t.local", NormalizedEmail = $"{name}@T.LOCAL", PasswordHash = "x", CreatedAt = _now, UpdatedAt = _now });
        var avatar = new Avatar { Id = Guid.NewGuid(), UserId = user, DisplayName = name, BaseModel = "human_a", CreatedAt = _now, UpdatedAt = _now };
        avatar.Appearance = new AvatarAppearance { Id = Guid.NewGuid(), AvatarId = avatar.Id, SkinColor = "#C98F65", HairColor = "#2B1B14", HairStyle = "short", CreatedAt = _now, UpdatedAt = _now };
        foreach (var (slot, key) in new[] { ("top", "tee_basic"), ("bottom", "pants_basic"), ("shoes", "sneakers_basic") }) avatar.EquippedItems.Add(new EquippedItem { Id = Guid.NewGuid(), AvatarId = avatar.Id, Slot = slot, ItemKey = key, TintColor = "#FFFFFF", EquippedAt = _now });
        db.Avatars.Add(avatar); db.SaveChanges();
    }

    private Guid Item(LifeVerseDbContext db, Guid owner, string name = "Chapéu", int rights = ItemRights.All, Guid? folder = null)
    {
        var asset = new Asset { Id = Guid.NewGuid(), OwnerUserId = owner, CreatorUserId = owner, Name = name, Category = "models", CreatedAt = _now, UpdatedAt = _now };
        var item = new InventoryItem { Id = Guid.NewGuid(), OwnerUserId = owner, AssetId = asset.Id, DisplayName = name, OwnerRights = rights, FolderId = folder, CreatedAt = _now, UpdatedAt = _now };
        db.Assets.Add(asset); db.AssetVersions.Add(new AssetVersion { Id = Guid.NewGuid(), AssetId = asset.Id, Version = 1, ContentHash = "h", StorageKey = "k", MimeType = "model/gltf-binary", ByteSize = 1, CreatedAt = _now }); db.InventoryItems.Add(item); db.SaveChanges(); return item.Id;
    }
    private Guid Item(string name = "Chapéu", int rights = ItemRights.All, Guid? folder = null) => Item(_db, _me, name, rights, folder);

    private async Task Wear(LifeVerseDbContext db, Guid item, string point) { var r = await AvatarAttachments.AttachAsync(db, _me, new(item, point, null, null, null, null), _now, default); Assert.True(r.Ok, r.Error); }
    private Task<List<Guid>> Worn(LifeVerseDbContext db) => db.AvatarAttachments.AsNoTracking().Where(a => a.Equipped && db.Avatars.Any(v => v.Id == a.AvatarId && v.UserId == _me)).Select(a => a.InventoryItemId).ToListAsync();
    private async Task<InventoryFolder> Folder(string name, Guid? parent = null) => (InventoryFolder)(await InventoryOrganizer.CreateFolderAsync(_db, _me, name, parent, _now, default)).Data!;
    private async Task<LinkView> Link(Guid target, Guid? folder = null, string? name = null) { var r = await InventoryLinks.CreateAsync(_db, _me, new(target, folder, name), _now, default); Assert.True(r.Ok, r.Error); return (LinkView)r.Data!; }

    // ---- links ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task ALinkPointsAtTheItemWithoutCopyingIt_AndDeletingItLeavesTheItem()
    {
        var box = await Folder("Atalhos"); var hat = Item();
        var link = await Link(hat, box.Id, "Meu chapéu");
        Assert.Equal(("Meu chapéu", "Chapéu", "models", false), (link.Name, link.TargetName, link.Category, link.Broken));
        Assert.Equal(1, await _db.InventoryItems.CountAsync(i => i.OwnerUserId == _me)); // nothing was copied
        Assert.Single(await InventoryLinks.ListAsync(_db, _me, box.Id, false, default)); Assert.Empty(await InventoryLinks.ListAsync(_db, _me, null, false, default));
        var renamed = await InventoryLinks.UpdateAsync(_db, _me, link.LinkId, new("Chapéu de sol", null, true), _now, default); Assert.True(renamed.Ok);
        Assert.Equal(("Chapéu de sol", (Guid?)null), (((LinkView)renamed.Data!).Name, ((LinkView)renamed.Data!).FolderId));
        Assert.True((await InventoryLinks.DeleteAsync(_db, _me, link.LinkId, _now, default)).Ok);
        Assert.Empty(await _db.InventoryLinks.ToListAsync()); Assert.Null((await _db.InventoryItems.SingleAsync(i => i.Id == hat)).DeletedAt);
        Assert.Contains(_db.ItemAudit, a => a.Action == "link_create"); Assert.Contains(_db.ItemAudit, a => a.Action == "link_delete");
    }

    [Fact]
    public async Task OnlyOwnLiveItemsCanBeLinked()
    {
        Assert.Equal("not_found", (await InventoryLinks.CreateAsync(_db, _me, new(Item(_db, _friend), null, null), _now, default)).Error);
        var hat = Item(); var theirs = (InventoryFolder)(await InventoryOrganizer.CreateFolderAsync(_db, _friend, "Dela", null, _now, default)).Data!;
        Assert.Equal("not_found", (await InventoryLinks.CreateAsync(_db, _me, new(hat, theirs.Id, null), _now, default)).Error);
        Assert.Equal("invalid_name", (await InventoryLinks.CreateAsync(_db, _me, new(hat, null, "  "), _now, default)).Error);
    }

    [Fact]
    public async Task ALinkBreaksWhenTheItemIsGivenAway_AndNeverCountsAsHoldingIt()
    {
        var hat = Item(rights: ItemRights.Transfer | ItemRights.Modify); var link = await Link(hat);
        var asset = (await _db.InventoryItems.SingleAsync(i => i.Id == hat)).AssetId;
        var offer = await ItemTransfers.OfferAsync(_db, _me, hat, _friend, "transfer", null, false, "chave-" + (++_key).ToString("D6"), _now, default); Assert.True(offer.Ok, offer.Error);
        Assert.True((await ItemTransfers.AcceptAsync(_db, _friend, offer.Offer!.Id, _now, default)).Ok);
        Assert.True(Assert.Single(await InventoryLinks.ListAsync(_db, _me, null, true, default)).Broken);
        Assert.False(await _db.InventoryItems.AnyAsync(i => i.OwnerUserId == _me && i.AssetId == asset && i.DeletedAt == null)); // the link is not an item of the asset: every "does this person hold it" check stays false
        Assert.NotNull(link);
    }

    [Fact]
    public async Task ALinkIsBrokenWhileTheItemIsInTheBin_AndTheDeleteWarningCountsLinksAndOutfits()
    {
        var hat = Item(); await Link(hat); await Wear(_db, hat, "skull");
        Assert.True((await InventoryOutfits.SaveAsync(_db, _me, "Praia", _now, default)).Ok);
        var warning = JsonSerializer.SerializeToElement(await InventoryLinks.PointingAtAsync(_db, _me, hat, default));
        Assert.Equal(2, warning.GetProperty("count").GetInt32()); Assert.Equal("Praia", Assert.Single(warning.GetProperty("outfits").EnumerateArray()).GetString());
        (await _db.InventoryItems.SingleAsync(i => i.Id == hat)).DeletedAt = _now; await _db.SaveChangesAsync();
        Assert.All(await InventoryLinks.ListAsync(_db, _me, null, true, default), l => Assert.True(l.Broken));
        (await _db.InventoryItems.SingleAsync(i => i.Id == hat)).DeletedAt = null; await _db.SaveChangesAsync();
        Assert.All(await InventoryLinks.ListAsync(_db, _me, null, true, default), l => Assert.False(l.Broken));
    }

    [Fact]
    public async Task LinksMoveAndGoToTheBinWithTheirFolder_AndAreRemovedWithItForGood()
    {
        var a = await Folder("A"); var b = await Folder("B"); var link = await Link(Item(), a.Id);
        Assert.True((await InventoryOrganizer.MoveAsync(_db, _me, null, null, b.Id, _now, default, [link.LinkId])).Ok);
        Assert.Equal(b.Id, (await _db.InventoryLinks.SingleAsync()).FolderId);
        Assert.True((await InventoryOrganizer.DeleteFolderAsync(_db, _me, b.Id, _now, default)).Ok);
        Assert.Empty(await InventoryLinks.ListAsync(_db, _me, null, true, default));
        Assert.True((await InventoryOrganizer.RestoreFolderAsync(_db, _me, b.Id, _now, default)).Ok);
        Assert.Single(await InventoryLinks.ListAsync(_db, _me, b.Id, false, default));
        Assert.True((await InventoryOrganizer.DeleteFolderAsync(_db, _me, b.Id, _now, default)).Ok); Assert.True((await InventoryOrganizer.PurgeFolderAsync(_db, _me, b.Id, _now, default)).Ok);
        Assert.Empty(await _db.InventoryLinks.ToListAsync()); Assert.Single(await _db.InventoryItems.Where(i => i.DeletedAt == null).ToListAsync());
    }

    // ---- outfits -------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task SavingAnOutfitMakesAFolderOfLinksInAparenciasTiedToALook()
    {
        var hat = Item("Chapéu"); var glasses = Item("Óculos"); await Wear(_db, hat, "skull"); await Wear(_db, glasses, "nose");
        var saved = await InventoryOutfits.SaveAsync(_db, _me, "Praia", _now, default); Assert.True(saved.Ok, saved.Error); var outfit = (OutfitView)saved.Data!;
        var folder = await _db.InventoryFolders.SingleAsync(f => f.Id == outfit.FolderId);
        var outfits = await _db.InventoryFolders.SingleAsync(f => f.OwnerUserId == _me && f.SystemType == SystemFolders.Outfits);
        Assert.Equal((outfits.Id, "Praia"), (folder.ParentId, folder.Name));
        Assert.Equal("Praia", (await _db.AvatarLooks.SingleAsync(l => l.Id == folder.LookId)).Name);
        Assert.Equal(new[] { glasses, hat }.OrderBy(x => x), outfit.Links.Select(l => l.TargetItemId).OrderBy(x => x));
        Assert.Equal("name_taken", (await InventoryOutfits.SaveAsync(_db, _me, "praia", _now, default)).Error);
        Assert.Equal(2, await _db.InventoryItems.CountAsync(i => i.OwnerUserId == _me)); // no piece was copied
    }

    [Fact]
    public async Task VestirReplacesEverything_AdicionarPutsThePiecesOverWhatIsWorn()
    {
        var hat = Item("Chapéu"); var glasses = Item("Óculos"); await Wear(_db, hat, "skull");
        var outfit = (OutfitView)(await InventoryOutfits.SaveAsync(_db, _me, "Só chapéu", _now, default)).Data!;
        var row = await _db.AvatarAttachments.SingleAsync(a => a.InventoryItemId == hat); Assert.True((await AvatarAttachments.DetachAsync(_db, _me, row.Id, _now, default)).Ok);
        await Wear(_db, glasses, "nose");

        var added = await InventoryOutfits.WearAsync(_db, _me, outfit.FolderId, "add", _now, default); Assert.True(added.Ok, added.Error);
        Assert.Equal(new[] { glasses, hat }.OrderBy(x => x), (await Worn(_db)).OrderBy(x => x));

        var replaced = await InventoryOutfits.WearAsync(_db, _me, outfit.FolderId, "replace", _now, default); Assert.True(replaced.Ok, replaced.Error);
        Assert.Equal([hat], await Worn(_db));
        Assert.Equal("bad_mode", (await InventoryOutfits.WearAsync(_db, _me, outfit.FolderId, "meio", _now, default)).Error);
        Assert.Contains(_db.ItemAudit, a => a.Action == "outfit_wear");
    }

    [Fact]
    public async Task AddingKeepsTheBodyAndTheHair_AndTakesThePiecesOfTheOutfit()
    {
        var now = new LookSnapshot("human_a", "#111111", "#222222", "long", "#333333", "none", "{}", "{}", "{}", "{}", [new("top", "tee_basic", "#FFFFFF"), new("hair", "long", "#FFFFFF")]);
        var outfit = now with { SkinColor = "#999999", EquippedItems = [new("top", "shirt_x", "#FFFFFF"), new("hat", "cap_x", "#FFFFFF"), new("hair", "bun", "#FFFFFF")], WithAttachments = true, BodyAttachments = [] };
        var merged = AvatarLooks.Merge(now, outfit);
        Assert.Equal("#111111", merged.SkinColor);
        Assert.Equal(("shirt_x", "cap_x", "long"), (merged.EquippedItems.Single(i => i.Slot == "top").ItemKey, merged.EquippedItems.Single(i => i.Slot == "hat").ItemKey, merged.EquippedItems.Single(i => i.Slot == "hair").ItemKey));
        Assert.False(merged.WithBodyAndAnimations);
    }

    [Fact]
    public async Task UpdatingAnOutfitTakesWhatIsWornNow()
    {
        var hat = Item("Chapéu"); var glasses = Item("Óculos"); await Wear(_db, hat, "skull");
        var outfit = (OutfitView)(await InventoryOutfits.SaveAsync(_db, _me, "Praia", _now, default)).Data!;
        await Wear(_db, glasses, "nose");
        var updated = await InventoryOutfits.UpdateAsync(_db, _me, outfit.FolderId, _now, default); Assert.True(updated.Ok, updated.Error);
        Assert.Equal(2, ((OutfitView)updated.Data!).Links.Count);
        Assert.Equal("not_an_outfit", (await InventoryOutfits.UpdateAsync(_db, _me, (await Folder("Comum")).Id, _now, default)).Error);
    }

    [Fact]
    public async Task LooksSavedBeforeOutfitsGetTheirFolder_AndNamesAndDeletionStayInStep()
    {
        var hat = Item(); await Wear(_db, hat, "skull");
        var old = (LookSummary)(await AvatarLooks.SaveCurrentAsync(_db, _me, "Antigo", _now, default)).Data!;
        var list = await InventoryOutfits.ListAsync(_db, _me, _now, default);
        var outfit = Assert.Single(list); Assert.Equal(("Antigo", old.Id, hat), (outfit.Name, outfit.LookId, Assert.Single(outfit.Links).TargetItemId));
        Assert.Single(await InventoryOutfits.ListAsync(_db, _me, _now, default)); // running again makes nothing new

        Assert.True((await InventoryOrganizer.UpdateFolderAsync(_db, _me, outfit.FolderId, "Novo nome", null, false, _now, default)).Ok);
        Assert.Equal("Novo nome", (await _db.AvatarLooks.AsNoTracking().SingleAsync(l => l.Id == old.Id)).Name);
        Assert.True((await AvatarLooks.RenameAsync(_db, _me, old.Id, "Pelo estúdio", _now, default)).Ok);
        Assert.Equal("Pelo estúdio", (await _db.InventoryFolders.AsNoTracking().SingleAsync(f => f.Id == outfit.FolderId)).Name);

        Assert.True((await AvatarLooks.DeleteAsync(_db, _me, old.Id, default)).Ok); // deleting the look in the studio sends the outfit folder to the bin, as a plain folder of links
        var binned = await _db.InventoryFolders.AsNoTracking().SingleAsync(f => f.Id == outfit.FolderId); Assert.NotNull(binned.DeletedAt); Assert.Null(binned.LookId);
        Assert.Empty(await InventoryOutfits.ListAsync(_db, _me, _now, default)); Assert.Null((await _db.InventoryItems.SingleAsync(i => i.Id == hat)).DeletedAt);
    }

    [Fact]
    public async Task RemovingAnOutfitFolderForGoodRemovesItsLook_ButNeverThePieces()
    {
        var hat = Item(); await Wear(_db, hat, "skull");
        var outfit = (OutfitView)(await InventoryOutfits.SaveAsync(_db, _me, "Praia", _now, default)).Data!;
        Assert.True((await InventoryOrganizer.DeleteFolderAsync(_db, _me, outfit.FolderId, _now, default)).Ok);
        Assert.True(await _db.AvatarLooks.AnyAsync(l => l.Id == outfit.LookId)); // still in the bin: it can come back
        Assert.True((await InventoryOrganizer.PurgeFolderAsync(_db, _me, outfit.FolderId, _now, default)).Ok);
        Assert.False(await _db.AvatarLooks.AnyAsync(l => l.Id == outfit.LookId)); Assert.Empty(await _db.InventoryLinks.ToListAsync());
        Assert.Null((await _db.InventoryItems.SingleAsync(i => i.Id == hat)).DeletedAt); Assert.Equal([hat], await Worn(_db));
    }

    // ---- real PostgreSQL -----------------------------------------------------------------------------------------------------------

    [PostgresFact]
    public async Task OnPostgres_LinksAndOutfitsWorkWithTheMigrationAndTheLock()
    {
        var admin = Environment.GetEnvironmentVariable("LIFEVERSE_TEST_PG")!; var name = "lifeverse_out_" + Guid.NewGuid().ToString("N")[..12];
        await using (var connection = new NpgsqlConnection(admin)) { await connection.OpenAsync(); await using var command = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", connection); await command.ExecuteNonQueryAsync(); }
        try
        {
            var options = new DbContextOptionsBuilder<LifeVerseDbContext>().UseNpgsql(new NpgsqlConnectionStringBuilder(admin) { Database = name }.ConnectionString).UseSystemFolders().Options;
            await using var db = new LifeVerseDbContext(options); await db.Database.MigrateAsync();
            Seed(db, _me, "Marina");
            var hat = Item(db, _me, "Chapéu"); var glasses = Item(db, _me, "Óculos"); await Wear(db, hat, "skull");
            var old = await AvatarLooks.SaveCurrentAsync(db, _me, "Antigo", _now, default); Assert.True(old.Ok, old.Error);
            db.ChangeTracker.Clear();
            Assert.Single(await InventoryOutfits.ListAsync(db, _me, _now, default)); // the old look gets its folder inside the lock
            var saved = await InventoryOutfits.SaveAsync(db, _me, "Praia", _now, default); Assert.True(saved.Ok, saved.Error);
            var outfit = (OutfitView)saved.Data!; db.ChangeTracker.Clear();
            var row = await db.AvatarAttachments.SingleAsync(a => a.InventoryItemId == hat); Assert.True((await AvatarAttachments.DetachAsync(db, _me, row.Id, _now, default)).Ok);
            await Wear(db, glasses, "nose"); db.ChangeTracker.Clear();
            Assert.True((await InventoryOutfits.WearAsync(db, _me, outfit.FolderId, "add", _now, default)).Ok); db.ChangeTracker.Clear();
            Assert.Equal(2, (await Worn(db)).Count);
            Assert.True((await InventoryOutfits.UpdateAsync(db, _me, outfit.FolderId, _now, default)).Ok); db.ChangeTracker.Clear();
            Assert.Equal(2, (await InventoryOutfits.ListAsync(db, _me, _now, default)).Single(o => o.Name == "Praia").Links.Count);
            var link = await InventoryLinks.CreateAsync(db, _me, new(glasses, null, null), _now, default); Assert.True(link.Ok, link.Error);
            Assert.Equal(2, JsonSerializer.SerializeToElement(await InventoryLinks.PointingAtAsync(db, _me, glasses, default)).GetProperty("count").GetInt32()); // the one in "Praia" and the loose one
            Assert.True((await InventoryOrganizer.DeleteFolderAsync(db, _me, outfit.FolderId, _now, default)).Ok); Assert.True((await InventoryOrganizer.PurgeFolderAsync(db, _me, outfit.FolderId, _now, default)).Ok);
            Assert.False(await db.AvatarLooks.AnyAsync(l => l.Id == outfit.LookId));
        }
        finally { NpgsqlConnection.ClearAllPools(); await using var connection = new NpgsqlConnection(admin); await connection.OpenAsync(); await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)", connection); await command.ExecuteNonQueryAsync(); }
    }
}
