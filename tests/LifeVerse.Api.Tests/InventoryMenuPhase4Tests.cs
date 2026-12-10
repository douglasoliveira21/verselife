using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Inventory;
using LifeVerse.Shared.Items;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>
/// Phase 4 of the full inventory (9/12/2026): the menus of the right button of the Second Life viewer that were missing (copy, expand and collapse, sort, properties and give
/// for folders; attach at a chosen point, show a landmark on the map, a picture as a tattoo or exported, gestures turned on and off, materials and environment settings used,
/// give an item, copy or cut several), and what the server does for them: copying a whole folder, the properties of a folder and the active gestures.
/// </summary>
public sealed class InventoryMenuPhase4Tests : IDisposable
{
    private readonly LifeVerseDbContext _db = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly DateTimeOffset _now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid _me = Guid.NewGuid();

    public InventoryMenuPhase4Tests() { Seed(_db, _me, "Marina"); }
    public void Dispose() => _db.Dispose();

    private void Seed(LifeVerseDbContext db, Guid user, string name)
    {
        db.Users.Add(new User { Id = user, Username = name, NormalizedUsername = name.ToUpperInvariant(), Email = $"{name}@t.local", NormalizedEmail = $"{name}@T.LOCAL", PasswordHash = "x", CreatedAt = _now, UpdatedAt = _now });
        db.SaveChanges();
    }

    private static IReadOnlyList<InventoryAction> Inv(InventoryFacts f) => InventoryContextActions.For(f).Select(c => c.Action).ToList();
    private static InventoryChoice Choice(InventoryFacts f, InventoryAction a) => InventoryContextActions.For(f).Single(c => c.Action == a);

    private async Task<Guid> Folder(LifeVerseDbContext db, string name, Guid? parent = null)
    {
        var r = await InventoryOrganizer.CreateFolderAsync(db, _me, name, parent, _now, default); Assert.True(r.Ok, r.Error); return ((InventoryFolder)r.Data!).Id;
    }

    private Guid Item(LifeVerseDbContext db, Guid? folder, string name, int rights = ItemRights.All, string category = "objects", long bytes = 100)
    {
        var asset = new Asset { Id = Guid.NewGuid(), OwnerUserId = _me, CreatorUserId = _me, Name = name, Category = category, Status = "ready", CreatedAt = _now, UpdatedAt = _now };
        db.Assets.Add(asset); db.AssetVersions.Add(new AssetVersion { Id = Guid.NewGuid(), AssetId = asset.Id, Version = 1, ContentHash = "h" + asset.Id.ToString("N"), StorageKey = "k", MimeType = "model/gltf-binary", ByteSize = bytes, CreatedAt = _now });
        var item = new InventoryItem { Id = Guid.NewGuid(), OwnerUserId = _me, AssetId = asset.Id, FolderId = folder, DisplayName = name, OwnerRights = rights, NextOwnerRights = ItemRights.All, CreatedAt = _now, UpdatedAt = _now };
        db.InventoryItems.Add(item); db.SaveChanges(); return item.Id;
    }

    // ---- the menus -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void AnAnimationIsPlayedInTheWorldOnceOrOverAndOver_OnlyOnAnIsland()
    {
        Assert.Equal(new[] { InventoryAction.PlayInWorld, InventoryAction.PlayInWorldLoop, InventoryAction.Play, InventoryAction.StopAnimations }, InventoryContextActions.For(new InventoryFacts("animations", ItemRights.Standard)).Where(c => c.Group == InventoryGroup.Use).Select(c => c.Action).ToArray());
        Assert.Equal(("Tocar no mundo", "Tocar sem parar no mundo"), (Choice(new InventoryFacts("animations", 0), InventoryAction.PlayInWorld).Label, Choice(new InventoryFacts("animations", 0), InventoryAction.PlayInWorldLoop).Label));
        var away = Choice(new InventoryFacts("animations", ItemRights.Standard, InWorld: false), InventoryAction.PlayInWorld); Assert.False(away.Enabled); Assert.Contains("ilha", away.Hint);
        Assert.DoesNotContain(InventoryAction.PlayInWorld, Inv(new InventoryFacts("sounds", ItemRights.Standard)));
    }

    [Fact]
    public async Task ThePlayedFileIsGivenOnlyForAnAnimationOfThePersonOfThatAvatar()
    {
        var other = Guid.NewGuid(); Seed(_db, other, "Rafa");
        var mine = new Avatar { Id = Guid.NewGuid(), UserId = _me, DisplayName = "Marina", BaseModel = "human_a", CreatedAt = _now, UpdatedAt = _now };
        var theirs = new Avatar { Id = Guid.NewGuid(), UserId = other, DisplayName = "Rafa", BaseModel = "human_a", CreatedAt = _now, UpdatedAt = _now };
        _db.Avatars.AddRange(mine, theirs); _db.SaveChanges();
        var dance = Item(_db, null, "Dança", category: "animations"); var ball = Item(_db, null, "Bola");
        var played = await PlayedAnimations.FindAsync(_db, mine.Id, dance, default);
        Assert.NotNull(played); Assert.Equal(_db.InventoryItems.Single(i => i.Id == dance).AssetId, played!.AssetId);
        Assert.Null(await PlayedAnimations.FindAsync(_db, theirs.Id, dance, default));   // someone else's avatar cannot "play" my item
        Assert.Null(await PlayedAnimations.FindAsync(_db, mine.Id, ball, default));      // only animations
        Assert.Null(await PlayedAnimations.FindAsync(_db, Guid.NewGuid(), dance, default));
        var item = _db.InventoryItems.Single(i => i.Id == dance); item.DeletedAt = _now; _db.SaveChanges();
        Assert.Null(await PlayedAnimations.FindAsync(_db, mine.Id, dance, default));     // a deleted item plays nothing
    }

    [Fact]
    public void TheWordsOfAPlayedAnimationAreChecked()
    {
        Assert.True(LifeVerse.Shared.Avatar.PlayedAnimation.IsValid(Guid.NewGuid().ToString(), "Dança"));
        Assert.True(LifeVerse.Shared.Avatar.PlayedAnimation.IsValid("", ""));   // stop
        Assert.False(LifeVerse.Shared.Avatar.PlayedAnimation.IsValid("", "Dança"));
        Assert.False(LifeVerse.Shared.Avatar.PlayedAnimation.IsValid("abc", "Dança"));
        Assert.False(LifeVerse.Shared.Avatar.PlayedAnimation.IsValid(Guid.Empty.ToString(), "Dança"));
        Assert.False(LifeVerse.Shared.Avatar.PlayedAnimation.IsValid(Guid.NewGuid().ToString(), new string('a', 65)));
        Assert.False(LifeVerse.Shared.Avatar.PlayedAnimation.IsValid(Guid.NewGuid().ToString(), "linha" + (char)10 + "nova"));
        var t = _now; Assert.True(LifeVerse.Shared.Avatar.PlayedAnimation.MayRelay(null, t)); Assert.False(LifeVerse.Shared.Avatar.PlayedAnimation.MayRelay(t, t.AddMilliseconds(100))); Assert.True(LifeVerse.Shared.Avatar.PlayedAnimation.MayRelay(t, t.AddMilliseconds(400)));
    }

    [Fact]
    public void AFolderIsCopiedSortedGivenAndShowsItsProperties_ExpandAndCollapseOnlyWithSubfolders()
    {
        var plain = Inv(new InventoryFacts("", 0, IsFolder: true));
        Assert.Contains(InventoryAction.Copy, plain); Assert.Contains(InventoryAction.Properties, plain); Assert.Contains(InventoryAction.Give, plain); Assert.Contains(InventoryAction.SortByName, plain);
        Assert.DoesNotContain(InventoryAction.ExpandAll, plain); Assert.DoesNotContain(InventoryAction.CollapseAll, plain);
        var withSub = Inv(new InventoryFacts("", 0, IsFolder: true, HasSubfolders: true)); Assert.Contains(InventoryAction.ExpandAll, withSub); Assert.Contains(InventoryAction.CollapseAll, withSub);
        var byName = Inv(new InventoryFacts("", 0, IsFolder: true, Sort: "name")); Assert.Contains(InventoryAction.SortByDate, byName); Assert.DoesNotContain(InventoryAction.SortByName, byName);
        var system = Inv(new InventoryFacts("", 0, IsFolder: true, SystemFolder: true)); Assert.DoesNotContain(InventoryAction.Give, system); Assert.Contains(InventoryAction.Copy, system); Assert.Contains(InventoryAction.Properties, system);
        Assert.DoesNotContain(InventoryAction.Give, Inv(new InventoryFacts("", 0, IsFolder: true, SystemFolder: true, OutfitsFolder: true)));
    }

    [Fact]
    public void AnObjectIsAttachedAtAChosenPoint_AndOnlyWhatMayBeGivenIsGiven()
    {
        var model = Inv(new InventoryFacts("objects", ItemRights.All, Attachable: true)); Assert.Contains(InventoryAction.AttachTo, model); Assert.Contains(InventoryAction.Give, model);
        Assert.DoesNotContain(InventoryAction.AttachTo, Inv(new InventoryFacts("objects", ItemRights.All, Attachable: true, Attached: true)));
        Assert.DoesNotContain(InventoryAction.Give, Inv(new InventoryFacts("objects", ItemRights.Copy | ItemRights.Modify, Attachable: true)));   // no Transfer right
        Assert.False(Choice(new InventoryFacts("objects", ItemRights.All, Attachable: true, Attached: true), InventoryAction.Give).Enabled);   // worn: take it off first
    }

    [Fact]
    public void ALandmarkShowsOnTheMap_APictureBecomesATattooOrAFile_AndOnlyACopyableOneLeavesTheGame()
    {
        Assert.Contains(InventoryAction.ShowOnMap, Inv(new InventoryFacts("landmarks", ItemRights.All)));
        var picture = Inv(new InventoryFacts("textures", ItemRights.All)); Assert.Contains(InventoryAction.WearAsTattoo, picture); Assert.Contains(InventoryAction.Export, picture);
        Assert.False(Choice(new InventoryFacts("textures", ItemRights.Transfer), InventoryAction.Export).Enabled);
        Assert.True(Choice(new InventoryFacts("photos", ItemRights.All), InventoryAction.Export).Enabled);
    }

    [Fact]
    public void AGestureIsTurnedOffAndOn_AMaterialGoesOnTheChosenObject_ASettingIsUsedInTheOwnSky()
    {
        Assert.Contains(InventoryAction.Deactivate, Inv(new InventoryFacts("gestures", ItemRights.All))); Assert.Contains(InventoryAction.Activate, Inv(new InventoryFacts("gestures", ItemRights.All, Active: false)));
        Assert.False(Choice(new InventoryFacts("materials", ItemRights.All), InventoryAction.ApplyMaterial).Enabled); Assert.True(Choice(new InventoryFacts("materials", ItemRights.All, ObjectSelected: true), InventoryAction.ApplyMaterial).Enabled);
        Assert.True(Choice(new InventoryFacts("settings", ItemRights.All), InventoryAction.UseSetting).Enabled); Assert.False(Choice(new InventoryFacts("settings", ItemRights.All, InWorld: false), InventoryAction.UseSetting).Enabled);
        Assert.False(Choice(new InventoryFacts("settings", ItemRights.Copy | ItemRights.Transfer), InventoryAction.SaveSkyHere).Enabled);   // without Modify the setting is only used
    }

    [Fact]
    public void CopyingOrCuttingSeveralSaysHowMany()
    {
        Assert.Equal("Copiar (os 3 escolhidos)", Choice(new InventoryFacts("objects", ItemRights.All, Picked: 3), InventoryAction.Copy).Label);
        Assert.Equal("Recortar (os 3 escolhidos)", Choice(new InventoryFacts("objects", ItemRights.All, Picked: 3), InventoryAction.Cut).Label);
        Assert.Equal("Copiar", Choice(new InventoryFacts("objects", ItemRights.All), InventoryAction.Copy).Label);
    }

    // ---- copying a whole folder -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task AFolderIsCopiedWhole_WithCopiesOfWhatMayBeCopied_LinksAsLinks_AndTheNoCopyItemsLeftOut()
    {
        var trip = await Folder(_db, "Viagem"); var beach = await Folder(_db, "Praia", trip);
        var hat = Item(_db, trip, "Chapéu"); var towel = Item(_db, beach, "Toalha"); var unique = Item(_db, beach, "Anel único", ItemRights.Transfer | ItemRights.Modify);
        _db.InventoryLinks.Add(new InventoryLink { Id = Guid.NewGuid(), OwnerUserId = _me, FolderId = beach, TargetItemId = hat, Name = "Chapéu (link)", CreatedAt = _now, UpdatedAt = _now }); _db.SaveChanges();

        var r = await InventoryFolderTools.CopyFolderAsync(_db, _me, trip, null, false, _now, default); Assert.True(r.Ok, r.Error); _db.ChangeTracker.Clear();
        var copy = _db.InventoryFolders.Single(f => f.Name == "Cópia de Viagem"); Assert.Null(copy.ParentId);   // next to the original, under a free name
        var copyBeach = _db.InventoryFolders.Single(f => f.ParentId == copy.Id); Assert.Equal("Praia", copyBeach.Name);
        Assert.Equal(["Chapéu"], _db.InventoryItems.Where(i => i.FolderId == copy.Id).Select(i => i.DisplayName).ToList());
        Assert.Equal(["Toalha"], _db.InventoryItems.Where(i => i.FolderId == copyBeach.Id).Select(i => i.DisplayName).ToList());   // the ring cannot be copied: left out
        Assert.Equal(towel, _db.InventoryItems.Single(i => i.FolderId == copyBeach.Id).CopiedFromItemId);
        Assert.Equal(hat, _db.InventoryLinks.Single(l => l.FolderId == copyBeach.Id).TargetItemId);   // the link points at the same original
        Assert.Equal(unique, _db.InventoryItems.Single(i => i.DisplayName == "Anel único").Id);   // the original stays where it was, alone
        Assert.Equal(1, (int)r.Data!.GetType().GetProperty("leftOut")!.GetValue(r.Data)!);

        var again = await InventoryFolderTools.CopyFolderAsync(_db, _me, trip, null, false, _now, default); Assert.True(again.Ok, again.Error);
        Assert.Single(_db.InventoryFolders.Where(f => f.Name == "Cópia de Viagem (2)"));
    }

    [Fact]
    public async Task AFolderCopyGoesWhereItWasPasted_ButNeverIntoItselfNorIntoAFolderOfOneClothingType()
    {
        var trip = await Folder(_db, "Viagem"); var beach = await Folder(_db, "Praia", trip); var other = await Folder(_db, "Outra"); Item(_db, trip, "Mala");
        var into = await InventoryFolderTools.CopyFolderAsync(_db, _me, trip, other, false, _now, default); Assert.True(into.Ok, into.Error);
        Assert.Equal("Viagem", _db.InventoryFolders.Single(f => f.ParentId == other).Name);   // the name is free there: kept
        Assert.Equal("cycle", (await InventoryFolderTools.CopyFolderAsync(_db, _me, trip, beach, false, _now, default)).Error);
        Assert.Equal("not_found", (await InventoryFolderTools.CopyFolderAsync(_db, _me, Guid.NewGuid(), null, false, _now, default)).Error);
        var shirts = new InventoryFolder { Id = Guid.NewGuid(), OwnerUserId = _me, Name = "Camisas", SystemType = SystemFolders.ClothingPrefix + "top", CreatedAt = _now, UpdatedAt = _now }; _db.InventoryFolders.Add(shirts); _db.SaveChanges();
        Assert.Equal("wrong_clothing_type", (await InventoryFolderTools.CopyFolderAsync(_db, _me, trip, shirts.Id, false, _now, default)).Error);
    }

    [Fact]
    public async Task ACopyThatWouldGoTooDeepIsRefusedWhole()
    {
        Guid? parent = null; var chain = new List<Guid>(); for (var i = 0; i < FolderRules.MaxDepth; i++) { var id = await Folder(_db, "N" + i, parent); chain.Add(id); parent = id; }
        var two = await Folder(_db, "Dois"); await Folder(_db, "Dentro", two);
        var before = _db.InventoryFolders.Count();
        Assert.Equal("too_deep", (await InventoryFolderTools.CopyFolderAsync(_db, _me, two, chain[^2], false, _now, default)).Error);
        Assert.Equal(before, _db.InventoryFolders.Count());
    }

    // ---- properties and gestures -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task TheProperties_OfAFolder_CountWhatItHoldsDirectlyAndInside()
    {
        var trip = await Folder(_db, "Viagem"); var beach = await Folder(_db, "Praia", trip);
        Item(_db, trip, "Mala", bytes: 1000); Item(_db, beach, "Toalha", bytes: 500); Item(_db, beach, "Anel", ItemRights.Transfer, bytes: 24);
        var p = await InventoryFolderTools.PropertiesAsync(_db, _me, beach, default); Assert.NotNull(p);
        object? V(string name) => p!.GetType().GetProperty(name)!.GetValue(p);
        Assert.Equal("Viagem / Praia", V("path")); Assert.Equal(2, V("items")); Assert.Equal(1, V("notCopyable")); Assert.Equal(524L, V("bytes"));
        var top = await InventoryFolderTools.PropertiesAsync(_db, _me, trip, default); object? T(string name) => top!.GetType().GetProperty(name)!.GetValue(top);
        Assert.Equal(1, T("items")); Assert.Equal(3, T("itemsInside")); Assert.Equal(1, T("subfolders")); Assert.False((bool)T("isSystem")!);
        Assert.Null(await InventoryFolderTools.PropertiesAsync(_db, Guid.NewGuid(), beach, default));   // nobody else sees it
    }

    [Fact]
    public async Task OnlyAGestureIsTurnedOffAndOn_AndTheCopyOfAFolderKeepsItOff()
    {
        var folder = await Folder(_db, "Gestos meus"); var wave = Item(_db, folder, "Aceno", category: "gestures"); var hat = Item(_db, folder, "Chapéu");
        Assert.Null(await InventoryFolderTools.SetActiveAsync(_db, _me, wave, false, _now, default));
        Assert.True(_db.InventoryItems.Single(i => i.Id == wave).Deactivated);
        Assert.Equal("not_a_gesture", await InventoryFolderTools.SetActiveAsync(_db, _me, hat, false, _now, default));
        Assert.Equal("not_found", await InventoryFolderTools.SetActiveAsync(_db, Guid.NewGuid(), wave, false, _now, default));
        Assert.True((await InventoryFolderTools.CopyFolderAsync(_db, _me, folder, null, false, _now, default)).Ok);
        Assert.True(_db.InventoryItems.Single(i => i.DisplayName == "Aceno" && i.Id != wave).Deactivated);
        Assert.Null(await InventoryFolderTools.SetActiveAsync(_db, _me, wave, true, _now, default)); Assert.False(_db.InventoryItems.Single(i => i.Id == wave).Deactivated);
    }

    [PostgresFact]
    public async Task OnPostgres_AFolderIsCopiedInOneSave_AndAGestureStaysOff_WithTheMigration()
    {
        var admin = Environment.GetEnvironmentVariable("LIFEVERSE_TEST_PG")!; var name = "lifeverse_menu_" + Guid.NewGuid().ToString("N")[..12];
        await using (var connection = new NpgsqlConnection(admin)) { await connection.OpenAsync(); await using var command = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", connection); await command.ExecuteNonQueryAsync(); }
        try
        {
            var options = new DbContextOptionsBuilder<LifeVerseDbContext>().UseNpgsql(new NpgsqlConnectionStringBuilder(admin) { Database = name }.ConnectionString).Options;
            await using var db = new LifeVerseDbContext(options); await db.Database.MigrateAsync();
            Seed(db, _me, "Marina");
            var trip = await Folder(db, "Viagem"); var beach = await Folder(db, "Praia", trip); Item(db, trip, "Mala", bytes: 1000); var wave = Item(db, beach, "Aceno", category: "gestures");
            Assert.Null(await InventoryFolderTools.SetActiveAsync(db, _me, wave, false, _now, default));
            var r = await InventoryFolderTools.CopyFolderAsync(db, _me, trip, null, false, _now, default); Assert.True(r.Ok, r.Error);
            db.ChangeTracker.Clear();
            Assert.Equal(4, await db.InventoryFolders.CountAsync(f => f.OwnerUserId == _me)); Assert.Equal(4, await db.InventoryItems.CountAsync(i => i.OwnerUserId == _me));
            Assert.Equal(2, await db.InventoryItems.CountAsync(i => i.DisplayName == "Aceno" && i.Deactivated));
            var p = await InventoryFolderTools.PropertiesAsync(db, _me, trip, default); Assert.Equal(1100L, p!.GetType().GetProperty("bytes")!.GetValue(p));   // the bag and the gesture inside Praia
        }
        finally { NpgsqlConnection.ClearAllPools(); await using var connection = new NpgsqlConnection(admin); await connection.OpenAsync(); await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)", connection); await command.ExecuteNonQueryAsync(); }
    }
}
