using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Assets;
using LifeVerse.Api.Modules.Inventory;
using LifeVerse.Shared.Items;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>Scripts and notecards made in the inventory or in an object's contents: creating, reading, saving and the rights that guard them.</summary>
public sealed class TextItemsTests : IDisposable
{
    private sealed class MemoryStore : IObjectStore
    {
        public readonly Dictionary<string, byte[]> Files = [];
        public Task PutAsync(string key, byte[] bytes, CancellationToken ct) { Files[key] = bytes; return Task.CompletedTask; }
        public Task<Stream?> OpenReadAsync(string key, CancellationToken ct) => Task.FromResult<Stream?>(Files.TryGetValue(key, out var b) ? new MemoryStream(b) : null);
    }

    private const long Quota = 10L * 1024 * 1024;
    private readonly LifeVerseDbContext _db = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly AssetStorageService _storage = new(new MemoryStore(), NullLogger<AssetStorageService>.Instance);
    private readonly Guid _ana = Guid.NewGuid(), _bia = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    public void Dispose() => _db.Dispose();

    private async Task<TextItemView> Create(string kind, string? name = null, string? text = null, Guid? owner = null, bool inInventory = true)
    {
        var outcome = await TextItems.CreateAsync(_db, _storage, owner ?? _ana, new TextItemCreateRequest(kind, name, text, null, inInventory), Quota, _now, default);
        Assert.True(outcome.Ok, outcome.Error); return (TextItemView)outcome.Data!;
    }

    [Fact]
    public async Task ANewScriptAndNotecardGoToTheInventory_WithTheirTextAndCategory()
    {
        var script = await Create("script"); var note = await Create("notecard", "Regras", "Sem correr.");
        Assert.Equal("scripts", script.Category); Assert.Equal("Script novo", script.Name); Assert.Contains("function on_start", script.Text);
        Assert.Equal("notecards", note.Category); Assert.Equal("Regras", note.Name);
        var items = await _db.InventoryItems.Where(i => i.OwnerUserId == _ana).ToListAsync(); Assert.Equal(2, items.Count);
        var read = await TextItems.ReadAsync(_db, _storage, _ana, note.ItemId!.Value, default); Assert.True(read.Ok);
        Assert.Equal("Sem correr.", ((TextItemView)read.Data!).Text);
    }

    [Fact]
    public void TheStarterScriptCompiles() => Assert.True(LifeVerse.Scripting.ScriptCompiler.Compile(TextItems.DefaultScript).Valid);

    [Theory]
    [InlineData("texture", null, null, "invalid_kind")] [InlineData("notecard", "a\nb", null, "invalid_name")] [InlineData("notecard", "x", "a\0b", "invalid_text")]
    public async Task BadRequestsAreRefused(string kind, string? name, string? text, string error)
    {
        var outcome = await TextItems.CreateAsync(_db, _storage, _ana, new TextItemCreateRequest(kind, name, text, null, true), Quota, _now, default);
        Assert.False(outcome.Ok); Assert.Equal(error, outcome.Error);
        Assert.Equal("text_too_long", (await TextItems.CreateAsync(_db, _storage, _ana, new TextItemCreateRequest("notecard", "x", new string('a', TextItems.MaxBytes + 1), null, true), Quota, _now, default)).Error);
        Assert.Equal("not_found", (await TextItems.CreateAsync(_db, _storage, _ana, new TextItemCreateRequest("notecard", "x", "", Guid.NewGuid(), true), Quota, _now, default)).Error); // someone else's (or no) folder
    }

    [Fact]
    public async Task SavingMakesANewAsset_SoWhatWasGivenOrPutInObjectsKeepsItsText()
    {
        var note = await Create("notecard", "Aviso", "v1"); var before = note.AssetId;
        var saved = await TextItems.SaveAsync(_db, _storage, _ana, note.ItemId!.Value, new TextItemSaveRequest("Aviso 2", "v2"), Quota, _now, default);
        Assert.True(saved.Ok); var view = (TextItemView)saved.Data!;
        Assert.NotEqual(before, view.AssetId); Assert.Equal("Aviso 2", view.Name);
        Assert.Equal("v2", ((TextItemView)(await TextItems.ReadAsync(_db, _storage, _ana, note.ItemId.Value, default)).Data!).Text);
        Assert.Equal("v1", ((TextItemView)(await TextItems.ReadAssetAsync(_db, _storage, _ana, before, null, null, default)).Data!).Text); // the old one is still there for the objects that hold it
    }

    [Fact]
    public async Task WithoutModify_ANotecardIsReadOnly_AndAScriptCannotBeOpened()
    {
        var note = await Create("notecard", "Leia", "texto"); var script = await Create("script");
        foreach (var id in new[] { note.ItemId!.Value, script.ItemId!.Value }) (await _db.InventoryItems.SingleAsync(i => i.Id == id)).OwnerRights = ItemRights.Copy | ItemRights.Transfer;
        await _db.SaveChangesAsync();
        var read = await TextItems.ReadAsync(_db, _storage, _ana, note.ItemId.Value, default); Assert.True(read.Ok); Assert.False(((TextItemView)read.Data!).CanModify);
        Assert.Equal("no_modify", (await TextItems.SaveAsync(_db, _storage, _ana, note.ItemId.Value, new TextItemSaveRequest(null, "x"), Quota, _now, default)).Error);
        Assert.Equal("no_modify", (await TextItems.ReadAsync(_db, _storage, _ana, script.ItemId.Value, default)).Error);
        Assert.Equal("no_modify", (await TextItems.ScriptForObjectAsync(_db, _storage, _ana, script.ItemId.Value, default)).Error);
    }

    [Fact]
    public async Task OnlyTheHolderReadsAnItem_AndOnlyACopyableScriptGoesIntoAnObject()
    {
        var script = await Create("script", "Porta", "function on_touch(event)\nend\n");
        Assert.Equal("not_found", (await TextItems.ReadAsync(_db, _storage, _bia, script.ItemId!.Value, default)).Error);
        var (name, source, error) = await TextItems.ScriptForObjectAsync(_db, _storage, _ana, script.ItemId.Value, default);
        Assert.Null(error); Assert.Equal("Porta", name); Assert.Contains("on_touch", source);
        (await _db.InventoryItems.SingleAsync(i => i.Id == script.ItemId)).OwnerRights = ItemRights.Modify | ItemRights.Transfer; await _db.SaveChangesAsync();
        Assert.Equal("no_copy", (await TextItems.ScriptForObjectAsync(_db, _storage, _ana, script.ItemId.Value, default)).Error);
    }

    [Fact]
    public async Task ANotecardMadeInAnObject_HasNoInventoryItem_AndIsReadByWhoeverBuildsOnTheIsland()
    {
        var note = await Create("notecard", "Placa", "Bem-vindo", inInventory: false);
        Assert.Null(note.ItemId); Assert.Empty(await _db.InventoryItems.ToListAsync());
        Assert.Null(ContentAssets.ValidateSettings($"[{{\"assetId\":\"{note.AssetId}\",\"name\":\"Placa\",\"category\":\"notecards\"}}]"));
        Assert.Null(await ContentAssets.ValidateAsync(_db, _ana, $"[{{\"assetId\":\"{note.AssetId}\",\"name\":\"Placa\",\"category\":\"notecards\"}}]", null, default)); // the maker may put it in an object

        var island = new Island { Id = Guid.NewGuid(), OwnerUserId = _ana, Name = "Ilha", Slug = "ilha", CreatedAt = _now, UpdatedAt = _now };
        var obj = new BuildObject { Id = Guid.NewGuid(), IslandId = island.Id, Name = "Placa", PrimitiveType = "cube", ContentJson = $"[{{\"assetId\":\"{note.AssetId}\",\"name\":\"Placa\",\"category\":\"notecards\"}}]", CreatedAt = _now, UpdatedAt = _now };
        _db.Islands.Add(island); _db.BuildObjects.Add(obj); await _db.SaveChangesAsync();
        Assert.Equal("not_found", (await TextItems.ReadAssetAsync(_db, _storage, _bia, note.AssetId, island.Id, obj.Id, default)).Error); // a visitor who cannot build there
        _db.IslandPermissions.Add(new IslandPermission { Id = Guid.NewGuid(), IslandId = island.Id, UserId = _bia, Permission = "build", PrincipalType = "user", GrantedByUserId = _ana, CreatedAt = _now }); await _db.SaveChangesAsync();
        var read = await TextItems.ReadAssetAsync(_db, _storage, _bia, note.AssetId, island.Id, obj.Id, default);
        Assert.True(read.Ok); Assert.Equal("Bem-vindo", ((TextItemView)read.Data!).Text); Assert.False(((TextItemView)read.Data!).CanModify);
        Assert.Equal("not_found", (await TextItems.ReadAssetAsync(_db, _storage, _bia, note.AssetId, island.Id, Guid.NewGuid(), default)).Error); // the object must hold it
    }
}
