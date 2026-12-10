using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Assets;
using LifeVerse.Api.Modules.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>The system folders of the inventory (Animações, Roupas, Texturas…): routing of new items, protection of the folders, the backfill of what already exists, and the new item kinds (gesture, landmark, body part).</summary>
public sealed class SystemFoldersTests : IDisposable
{
    private sealed class MemoryStore : IObjectStore
    {
        public readonly Dictionary<string, byte[]> Files = [];
        public Task PutAsync(string key, byte[] bytes, CancellationToken ct) { Files[key] = bytes; return Task.CompletedTask; }
        public Task<Stream?> OpenReadAsync(string key, CancellationToken ct) => Task.FromResult<Stream?>(Files.TryGetValue(key, out var b) ? new MemoryStream(b) : null);
    }

    private const long Quota = 10L * 1024 * 1024;
    private readonly string _name = Guid.NewGuid().ToString();
    private readonly Microsoft.EntityFrameworkCore.Storage.InMemoryDatabaseRoot _root = new(); // both contexts see the same data
    private readonly LifeVerseDbContext _db, _off;
    private readonly AssetStorageService _storage = new(new MemoryStore(), NullLogger<AssetStorageService>.Instance);
    private readonly Guid _ana = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    public SystemFoldersTests()
    {
        _db = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(_name, _root).UseSystemFolders().Options);
        _off = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(_name, _root).Options);
    }
    public void Dispose() { _db.Dispose(); _off.Dispose(); }

    private async Task<TextItemView> Make(LifeVerseDbContext db, string kind, string? text = null)
    {
        var outcome = await TextItems.CreateAsync(db, _storage, _ana, new TextItemCreateRequest(kind, null, text, null, true), Quota, _now, default);
        Assert.True(outcome.Ok, outcome.Error); return (TextItemView)outcome.Data!;
    }

    private async Task<InventoryFolder> FolderOf(LifeVerseDbContext db, string key) => await db.InventoryFolders.SingleAsync(f => f.OwnerUserId == _ana && f.SystemType == key);

    [Fact]
    public async Task NewItemsGoToTheSystemFolderOfTheirKind()
    {
        var note = await Make(_db, "notecard", "oi"); var script = await Make(_db, "script");
        var noteItem = await _db.InventoryItems.SingleAsync(i => i.Id == note.ItemId); var scriptItem = await _db.InventoryItems.SingleAsync(i => i.Id == script.ItemId);
        Assert.Equal((await FolderOf(_db, "notecards")).Id, noteItem.FolderId); Assert.Equal((await FolderOf(_db, "scripts")).Id, scriptItem.FolderId);
        Assert.Equal("Notas", (await FolderOf(_db, "notecards")).Name);
    }

    [Fact]
    public async Task WithTheSwitchOff_NothingChanges()
    {
        var note = await Make(_off, "notecard", "oi");
        Assert.Null((await _off.InventoryItems.SingleAsync(i => i.Id == note.ItemId)).FolderId); Assert.False(await _off.InventoryFolders.AnyAsync());
    }

    [Fact]
    public async Task ASystemFolderCannotBeRenamedMovedOrDeleted_ButCanHoldSubfoldersAndItems()
    {
        await Make(_db, "notecard", "oi"); var notes = await FolderOf(_db, "notecards");
        Assert.Equal("system_folder", (await InventoryOrganizer.UpdateFolderAsync(_db, _ana, notes.Id, "Outro nome", null, false, _now, default)).Error);
        var mine = (InventoryFolder)(await InventoryOrganizer.CreateFolderAsync(_db, _ana, "Minhas", null, _now, default)).Data!;
        Assert.Equal("system_folder", (await InventoryOrganizer.UpdateFolderAsync(_db, _ana, notes.Id, null, mine.Id, false, _now, default)).Error);
        Assert.Equal("system_folder", (await InventoryOrganizer.DeleteFolderAsync(_db, _ana, notes.Id, _now, default)).Error);
        Assert.Equal("system_folder", (await InventoryOrganizer.MoveAsync(_db, _ana, null, [notes.Id], mine.Id, _now, default)).Error);
        Assert.True((await InventoryOrganizer.CreateFolderAsync(_db, _ana, "Reuniões", notes.Id, _now, default)).Ok);
        Assert.True((await InventoryOrganizer.UpdateFolderAsync(_db, _ana, notes.Id, notes.Name, null, false, _now, default)).Ok); // "renaming" to the same name is not a change
        var note = await Make(_db, "notecard", "dois");
        Assert.True((await InventoryOrganizer.MoveAsync(_db, _ana, [note.ItemId!.Value], null, mine.Id, _now, default)).Ok);
        Assert.Equal(mine.Id, (await _db.InventoryItems.SingleAsync(i => i.Id == note.ItemId)).FolderId); // moved by hand, so it stays where it was put
    }

    [Fact]
    public async Task AFolderCalledLikeASystemOneGetsASuffix()
    {
        _off.InventoryFolders.Add(new InventoryFolder { Id = Guid.NewGuid(), OwnerUserId = _ana, Name = "Notas", CreatedAt = _now, UpdatedAt = _now }); await _off.SaveChangesAsync();
        await SystemFolders.EnsureAsync(_db, _ana, _now, default); await _db.SaveChangesAsync();
        Assert.Equal("Notas (sistema)", (await FolderOf(_db, "notecards")).Name); Assert.Equal(SystemFolders.All.Count + SystemFolders.ClothingKinds.Count, await _db.InventoryFolders.CountAsync(f => f.SystemType != null));
    }

    [Fact]
    public async Task TheBackfillMovesWhatExists_AndRunningItAgainChangesNothing()
    {
        var note = await Make(_off, "notecard", "oi"); var gesture = await Make(_off, "gesture");
        var binned = await Make(_off, "notecard", "x"); var bin = await _off.InventoryItems.SingleAsync(i => i.Id == binned.ItemId); bin.DeletedAt = _now; await _off.SaveChangesAsync();
        Assert.Equal(2, await SystemFolders.BackfillAsync(_db, _ana, _now, default)); Assert.Equal(0, await SystemFolders.BackfillAsync(_db, _ana, _now, default));
        Assert.Equal((await FolderOf(_db, "notecards")).Id, (await _db.InventoryItems.SingleAsync(i => i.Id == note.ItemId)).FolderId);
        Assert.Equal((await FolderOf(_db, "gestures")).Id, (await _db.InventoryItems.SingleAsync(i => i.Id == gesture.ItemId)).FolderId);
        Assert.Null((await _db.InventoryItems.SingleAsync(i => i.Id == binned.ItemId)).FolderId); // what is in the bin stays out of the folders
    }

    [Theory]
    [InlineData("objects", "objects")] [InlineData("models", "objects")] [InlineData("packs", "objects")] [InlineData("accessories", "clothing")] [InlineData("clothing", "clothing")]
    [InlineData("textures", "textures")] [InlineData("sounds", "sounds")] [InlineData("animations", "animations")] [InlineData("bodyparts", "body_parts")] [InlineData("landmarks", "landmarks")] [InlineData(null, "objects")]
    public void EachKindHasItsFolder(string? category, string folder) => Assert.Equal(folder, SystemFolders.KeyOf(category));

    [Fact]
    public async Task GesturesLandmarksAndBodyPartsAreValidatedAndKeptLikeNotes()
    {
        var island = new Island { Id = Guid.NewGuid(), OwnerUserId = _ana, Name = "Ilha", Slug = "ilha", IsPublic = true, Size = 400 }; _db.Islands.Add(island); await _db.SaveChangesAsync();
        var gesture = await Make(_db, "gesture", """{"trigger":"/oi","steps":[{"type":"animation","id":"wave"},{"type":"chat","text":"Olá!"},{"type":"wait","seconds":1.5}]}""");
        Assert.Equal("gestures", gesture.Category); Assert.Equal("Gesto novo", gesture.Name);
        var landmark = await Make(_db, "landmark", $$"""{"islandId":"{{island.Id}}","x":10,"y":0,"z":-4,"note":"Praça"}"""); Assert.Equal("landmarks", landmark.Category);
        var shape = await Make(_db, "bodypart", """{"part":"shape","body":{"height":1.05},"face":{"noseSize":0.9}}"""); Assert.Equal("bodyparts", shape.Category);
        await Make(_db, "bodypart", """{"part":"hair","style":"bob","color":"#112233"}""");
        var read = await TextItems.ReadAsync(_db, _storage, _ana, landmark.ItemId!.Value, default); Assert.True(read.Ok); Assert.Contains("Praça", ((TextItemView)read.Data!).Text);
        Assert.Equal((await FolderOf(_db, "landmarks")).Id, (await _db.InventoryItems.SingleAsync(i => i.Id == landmark.ItemId)).FolderId);
        Assert.True((await TextItems.SaveAsync(_db, _storage, _ana, gesture.ItemId!.Value, new TextItemSaveRequest("Oi", """{"steps":[{"type":"animation","id":"dance"}]}"""), Quota, _now, default)).Ok);
    }

    [Theory]
    [InlineData("gesture", "{\"steps\":[]}", "invalid_steps")] [InlineData("gesture", "{\"steps\":[{\"type\":\"animation\",\"id\":\"voar\"}]}", "invalid_animation")]
    [InlineData("gesture", "{\"trigger\":\"oi\",\"steps\":[{\"type\":\"wait\",\"seconds\":1}]}", "invalid_trigger")] [InlineData("gesture", "{\"steps\":[{\"type\":\"wait\",\"seconds\":99}]}", "invalid_wait")]
    [InlineData("gesture", "não é json", "invalid_json")] [InlineData("landmark", "{\"islandId\":\"00000000-0000-0000-0000-000000000001\",\"x\":1,\"y\":1,\"z\":1}", "invalid_island")]
    [InlineData("landmark", "{}", "invalid_island")] [InlineData("bodypart", "{\"part\":\"shape\",\"body\":{\"height\":9}}", "out_of_range:height")] [InlineData("bodypart", "{\"part\":\"skin\",\"color\":\"vermelho\"}", "invalid_color")]
    [InlineData("bodypart", "{\"part\":\"hair\",\"style\":\"careca-voadora\"}", "invalid_style")] [InlineData("landmark", null, "invalid_text")]
    public async Task BadContentIsRefused(string kind, string? text, string error)
    {
        var outcome = await TextItems.CreateAsync(_db, _storage, _ana, new TextItemCreateRequest(kind, null, text, null, true), Quota, _now, default);
        Assert.False(outcome.Ok); Assert.Equal(error, outcome.Error);
    }

    // ---- real PostgreSQL ---------------------------------------------------------------------------------------------------------

    [PostgresFact]
    public async Task OnPostgres_TheMigrationAppliesTheBackfillWorksAndTheIndexKeepsOneFolderPerKind()
    {
        var admin = Environment.GetEnvironmentVariable("LIFEVERSE_TEST_PG")!; var name = "lifeverse_sf_" + Guid.NewGuid().ToString("N")[..12];
        await using (var connection = new NpgsqlConnection(admin)) { await connection.OpenAsync(); await using var command = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", connection); await command.ExecuteNonQueryAsync(); }
        try
        {
            var options = new DbContextOptionsBuilder<LifeVerseDbContext>().UseNpgsql(new NpgsqlConnectionStringBuilder(admin) { Database = name }.ConnectionString).UseSystemFolders().Options;
            await using var db = new LifeVerseDbContext(options); await db.Database.MigrateAsync();
            var user = new User { Id = _ana, Username = "ana", NormalizedUsername = "ANA", Email = "a@t.local", NormalizedEmail = "A@T.LOCAL", PasswordHash = "x", CreatedAt = _now, UpdatedAt = _now }; db.Users.Add(user); await db.SaveChangesAsync();
            var note = await Make(db, "notecard", "oi"); var script = await Make(db, "script");
            var folders = await db.InventoryFolders.Where(f => f.OwnerUserId == _ana && f.SystemType != null).ToListAsync(); Assert.Equal(SystemFolders.All.Count + SystemFolders.ClothingKinds.Count, folders.Count); // all of them are made the first time one is needed
            Assert.Equal(folders.Single(f => f.SystemType == "notecards").Id, (await db.InventoryItems.SingleAsync(i => i.Id == note.ItemId)).FolderId);
            Assert.Equal(0, await SystemFolders.BackfillAsync(db, _ana, _now, default)); Assert.Equal(SystemFolders.All.Count + SystemFolders.ClothingKinds.Count, await db.InventoryFolders.CountAsync(f => f.SystemType != null));
            db.InventoryFolders.Add(new InventoryFolder { Id = Guid.NewGuid(), OwnerUserId = _ana, Name = "Duplicada", SystemType = "notecards", CreatedAt = _now, UpdatedAt = _now });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        finally { NpgsqlConnection.ClearAllPools(); await using var connection = new NpgsqlConnection(admin); await connection.OpenAsync(); await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)", connection); await command.ExecuteNonQueryAsync(); }
    }
}
