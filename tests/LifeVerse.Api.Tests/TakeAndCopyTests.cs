using System.Text.Json;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Assets;
using LifeVerse.Api.Modules.Inventory;
using LifeVerse.Api.Modules.Platform;
using LifeVerse.Api.Modules.Worlds;
using LifeVerse.Shared.Items;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>"Pegar", "Pegar cópia" and "Criar cópia" of the menu of the right button: decided by the server from the stored objects, with the rights of every part and whole linksets.</summary>
public sealed class TakeAndCopyTests : IDisposable
{
    private sealed class MemoryStore : IObjectStore
    {
        public readonly Dictionary<string, byte[]> Files = [];
        public Task PutAsync(string key, byte[] bytes, CancellationToken ct) { Files[key] = bytes; return Task.CompletedTask; }
        public Task<Stream?> OpenReadAsync(string key, CancellationToken ct) => Task.FromResult<Stream?>(Files.TryGetValue(key, out var b) ? new MemoryStream(b) : null);
    }

    private readonly LifeVerseDbContext _db = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly AssetStorageService _storage; private readonly MemoryStore _store = new();
    private readonly Island _island; private readonly Guid _instance = Guid.NewGuid();
    private readonly Guid _owner = Guid.NewGuid(), _ana = Guid.NewGuid(), _beto = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    public TakeAndCopyTests()
    {
        _storage = new AssetStorageService(_store, NullLogger<AssetStorageService>.Instance);
        _island = new Island { Id = Guid.NewGuid(), OwnerUserId = _owner, Name = "Ilha", Slug = "ilha", IsPublic = true, Size = 400 };
        _db.Islands.Add(_island); _db.ServerInstances.Add(new ServerInstance { Id = _instance, IslandId = _island.Id, Hostname = "h", Status = "healthy" });
        foreach (var builder in new[] { _ana, _beto }) _db.IslandPermissions.Add(new IslandPermission { Id = Guid.NewGuid(), IslandId = _island.Id, UserId = builder, Permission = "build", PrincipalType = "user", GrantedByUserId = _owner });
        _db.SaveChanges();
    }
    public void Dispose() => _db.Dispose();

    private static BuildObjectRequest Cube(float x = 0, string name = "Caixa", string material = "{\"color\":\"#ff0000\"}", string? content = null, Guid? group = null, Guid? parent = null) =>
        new("cube", x, 1, 0, 0, 0, 0, 1, 1, 1, material, "{\"collision\":true}", group, 0, "{}", name, "descrição", parent, null, content);

    private async Task<(int Status, JsonElement Body)> Send(Guid actor, string operation, BuildObjectRequest? @object = null, Guid[]? ids = null, Guid? package = null, float ox = 0, string? properties = null)
    {
        JsonElement? props = properties is null ? null : JsonDocument.Parse(properties).RootElement.Clone();
        var result = await BuildOperations.ApplyAsync(_instance, new ServerBuildOperationRequest(actor, operation, null, @object, 0, ids, package, ox, 0, 0, null, null, props), _db, _storage, TimeProvider.System, default);
        _db.ChangeTracker.Clear();
        return ((result as IStatusCodeHttpResult)?.StatusCode ?? 200, JsonSerializer.SerializeToElement((result as IValueHttpResult)?.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    }

    private async Task<Guid> Create(Guid actor, BuildObjectRequest o) { var (s, b) = await Send(actor, "create", o); Assert.True(s == 200, s + " " + b); return b.GetProperty("objectId").GetGuid(); }
    private async Task Set(Guid id, Action<BuildObject> change) { var o = await _db.BuildObjects.SingleAsync(x => x.Id == id); change(o); await _db.SaveChangesAsync(); _db.ChangeTracker.Clear(); }
    private Task<BuildObject?> Live(Guid id) => _db.BuildObjects.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.DeletedAt == null);
    private static string Code(JsonElement body) => body.GetProperty("code").GetString()!;

    private async Task<PackageDto> PackageOf(Guid itemId)
    {
        var item = await _db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == itemId);
        var (package, error) = await BuildPackageEndpoints.LoadAsync(_db, _storage, item, default); Assert.True(package is not null, error); return package!;
    }

    /// <summary>A parent and a child linked together, owned by Ana.</summary>
    private async Task<(Guid Root, Guid Child)> Linkset()
    {
        var group = Guid.NewGuid();
        var root = await Create(_ana, Cube(0, "Mesa", group: group));
        var child = await Create(_ana, Cube(0.5f, "Perna", group: group, parent: root));
        return (root, child);
    }

    // 1 + 8 of the request: take one's own object; take a copy and the original stays exactly where it is

    [Fact]
    public async Task TakingOnesOwnObjectMovesItToTheInventoryUnderItsName()
    {
        var id = await Create(_ana, Cube(3, "Cadeira"));
        var (status, body) = await Send(_ana, "take", ids: [id]);
        Assert.Equal(200, status);
        Assert.Null(await Live(id));
        var item = await _db.InventoryItems.AsNoTracking().SingleAsync(i => i.OwnerUserId == _ana);
        Assert.Equal("Cadeira", item.DisplayName); Assert.Equal("taken", item.Origin);
        Assert.Equal(item.Id, body.GetProperty("itemIds")[0].GetGuid());
    }

    [Fact]
    public async Task TakingACopyLeavesTheOriginalUntouchedAndMakesAnIndependentItem()
    {
        var id = await Create(_ana, Cube(3, "Luminária"));
        var before = await Live(id);
        var (status, body) = await Send(_ana, "take_copy", ids: [id]);
        Assert.Equal(200, status);
        var after = await Live(id);
        Assert.NotNull(after);
        Assert.Equal((before!.PositionX, before.PositionY, before.PositionZ, before.Revision, before.MaterialJson), (after!.PositionX, after.PositionY, after.PositionZ, after.Revision, after.MaterialJson));
        var itemId = body.GetProperty("itemId").GetGuid();
        var item = await _db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == itemId);
        Assert.Equal(_ana, item.OwnerUserId); Assert.Equal("Luminária", item.DisplayName); Assert.Equal("take_copy", item.Origin);
        var package = await PackageOf(itemId); Assert.Single(package.Objects); Assert.Equal("{\"color\":\"#ff0000\"}", package.Objects[0].MaterialJson);

        var (again, second) = await Send(_ana, "take_copy", ids: [id]); // two copies are two different items
        Assert.Equal(200, again); Assert.NotEqual(itemId, second.GetProperty("itemId").GetGuid());
    }

    [Fact]
    public async Task ACopyTakenFromTheWorldCanBePlacedAgainWhileTheOriginalStays()
    {
        var id = await Create(_ana, Cube(3));
        var (_, body) = await Send(_ana, "take_copy", ids: [id]);
        var (status, placed) = await Send(_ana, "rez", package: body.GetProperty("itemId").GetGuid(), ox: 10);
        Assert.Equal(200, status);
        var made = placed.GetProperty("objects")[0].GetProperty("id").GetGuid();
        Assert.NotEqual(id, made); Assert.NotNull(await Live(id)); Assert.NotNull(await Live(made));
    }

    // 3: duplicate in the world

    [Fact]
    public async Task DuplicatingMakesANewObjectBesideTheOriginalWithItsCreatorAndRights()
    {
        var id = await Create(_ana, Cube(3, "Vaso"));
        await Set(id, o => { o.OwnerRights = ItemRights.Copy | ItemRights.Transfer; o.NextOwnerRights = ItemRights.Copy; });
        var (status, body) = await Send(_ana, "duplicate", ids: [id], ox: 2);
        Assert.Equal(200, status);
        var copyId = body.GetProperty("objects")[0].GetProperty("id").GetGuid();
        var copy = await Live(copyId); var original = await Live(id);
        Assert.NotNull(original); Assert.NotNull(copy); Assert.NotEqual(id, copyId);
        Assert.Equal(original!.PositionX + 2, copy!.PositionX, 3);
        Assert.Equal((original.Name, original.CreatorUserId, original.OwnerRights, original.NextOwnerRights, original.MaterialJson), (copy.Name, copy.CreatorUserId, copy.OwnerRights, copy.NextOwnerRights, copy.MaterialJson));
    }

    // 4 + 7: somebody else's object

    [Fact]
    public async Task SomebodyElsesObjectIsNeverTakenOrDuplicated()
    {
        var id = await Create(_ana, Cube());
        Assert.Equal("not_owner", Code((await Send(_beto, "take", ids: [id])).Body));
        Assert.Equal("not_owner", Code((await Send(_beto, "duplicate", ids: [id])).Body));
        Assert.NotNull(await Live(id));
    }

    [Fact]
    public async Task SomebodyElseTakesACopyOnlyWhenTheOwnerAllowsAndItCanBePassedOn()
    {
        var id = await Create(_ana, Cube(1, "Quadro"));
        Assert.Equal("copy_not_allowed", Code((await Send(_beto, "take_copy", ids: [id])).Body));

        await Set(id, o => { o.PermissionsJson = BuildSharing.With(o.PermissionsJson, null, null, true, null, null); o.OwnerRights = ItemRights.Copy | ItemRights.Modify; });
        Assert.Equal("no_transfer", Code((await Send(_beto, "take_copy", ids: [id])).Body)); // a copy for somebody else is passing it on

        await Set(id, o => { o.OwnerRights = ItemRights.Standard; o.NextOwnerRights = ItemRights.Copy; });
        var (status, body) = await Send(_beto, "take_copy", ids: [id]);
        Assert.Equal(200, status);
        var item = await _db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == body.GetProperty("itemId").GetGuid());
        Assert.Equal(_beto, item.OwnerUserId); Assert.Equal("copied", item.Origin);
        Assert.Equal(ItemRights.Copy, item.OwnerRights); // the rights the owner set for the next owner, never more
        Assert.NotNull(await Live(id));
    }

    [Fact]
    public async Task NobodyCopiesFromSomebodyWhoBlockedThem()
    {
        var id = await Create(_ana, Cube());
        await Set(id, o => o.PermissionsJson = BuildSharing.With(o.PermissionsJson, null, null, true, null, null));
        _db.UserBlocks.Add(new UserBlock { Id = Guid.NewGuid(), UserId = _ana, BlockedUserId = _beto, CreatedAt = _now }); await _db.SaveChangesAsync();
        Assert.Equal("blocked", Code((await Send(_beto, "take_copy", ids: [id])).Body));
    }

    // 5 + 6: No Copy and No Modify

    [Fact]
    public async Task AnObjectThatCannotBeCopiedIsNeitherCopiedToTheInventoryNorDuplicated()
    {
        var id = await Create(_ana, Cube());
        await Set(id, o => o.OwnerRights = ItemRights.Modify | ItemRights.Transfer);
        Assert.Equal("no_copy", Code((await Send(_ana, "take_copy", ids: [id])).Body));
        Assert.Equal("no_copy", Code((await Send(_ana, "duplicate", ids: [id])).Body));
        Assert.Equal(0, await _db.InventoryItems.CountAsync());
        Assert.Equal(1, await _db.BuildObjects.CountAsync(o => o.DeletedAt == null));
        Assert.Equal(200, (await Send(_ana, "take", ids: [id])).Status); // but the owner can still take the only one there is
    }

    [Fact]
    public async Task APartThatCannotBeCopiedMakesTheWholeLinksetUncopyable()
    {
        var (root, child) = await Linkset();
        await Set(child, o => o.OwnerRights = ItemRights.Modify | ItemRights.Transfer);
        Assert.Equal("no_copy", Code((await Send(_ana, "take_copy", ids: [root])).Body));
    }

    [Fact]
    public async Task AnObjectThatCannotBeModifiedCannotBeChanged()
    {
        var id = await Create(_ana, Cube());
        await Set(id, o => o.OwnerRights = ItemRights.Copy | ItemRights.Transfer);
        var result = await BuildOperations.ApplyAsync(_instance, new ServerBuildOperationRequest(_ana, "update", id, Cube(0, "Outro nome"), 1), _db, _storage, TimeProvider.System, default);
        Assert.Equal(403, (result as IStatusCodeHttpResult)?.StatusCode);
    }

    // 9 + 10: linksets, and what objects are made of

    [Fact]
    public async Task ClickingOnePartTakesACopyOfTheWholeLinksetWithItsTree()
    {
        var (root, child) = await Linkset();
        var (status, body) = await Send(_ana, "take_copy", ids: [child]);
        Assert.Equal(200, status); Assert.Equal(2, body.GetProperty("copied").GetInt32()); Assert.Equal("Mesa (+1)", body.GetProperty("name").GetString());
        var package = await PackageOf(body.GetProperty("itemId").GetGuid());
        Assert.Equal(2, package.Objects.Length);
        var leg = package.Objects.Single(o => o.Name == "Perna"); var table = Array.FindIndex(package.Objects, o => o.Name == "Mesa");
        Assert.Equal(table, leg.Parent); Assert.NotNull(leg.Group); Assert.Equal(leg.Group, package.Objects[table].Group);
    }

    [Fact]
    public async Task DuplicatingALinksetMakesANewLinksetWithTheSameTreeAndLeavesTheOriginalAlone()
    {
        var (root, child) = await Linkset();
        var originalGroup = (await Live(root))!.GroupId;
        var (status, body) = await Send(_ana, "duplicate", ids: [root]);
        Assert.Equal(200, status);
        var copies = body.GetProperty("objects").EnumerateArray().Select(o => o.GetProperty("id").GetGuid()).ToList(); Assert.Equal(2, copies.Count);
        var made = await _db.BuildObjects.AsNoTracking().Where(o => copies.Contains(o.Id)).ToListAsync();
        var newRoot = made.Single(o => o.Name == "Mesa"); var newLeg = made.Single(o => o.Name == "Perna");
        Assert.NotNull(newRoot.GroupId); Assert.NotEqual(originalGroup, newRoot.GroupId); Assert.Equal(newRoot.GroupId, newLeg.GroupId);
        Assert.Equal(newRoot.Id, newLeg.ParentObjectId); Assert.Null(newRoot.ParentObjectId);
        Assert.Equal(root, (await Live(child))!.ParentObjectId); // the original tree did not move
        Assert.Equal(4, await _db.BuildObjects.CountAsync(o => o.DeletedAt == null)); // nothing duplicated twice
    }

    [Fact]
    public async Task TakingOnePartTakesTheWholeLinkset()
    {
        var (root, child) = await Linkset();
        Assert.Equal(200, (await Send(_ana, "take", ids: [child])).Status);
        Assert.Null(await Live(root)); Assert.Null(await Live(child));
        Assert.Equal(2, (await PackageOf((await _db.InventoryItems.AsNoTracking().SingleAsync()).Id)).Objects.Length);
    }

    [Fact]
    public async Task TheScriptsThatRunInAnObjectAreDuplicatedWithIt()
    {
        var id = await Create(_ana, Cube());
        _db.ObjectScripts.Add(new ObjectScript { Id = Guid.NewGuid(), ObjectId = id, OwnerUserId = _ana, Name = "porta", Source = "function on_touch() end", CreatedAt = _now, UpdatedAt = _now }); await _db.SaveChangesAsync();
        var (_, body) = await Send(_ana, "duplicate", ids: [id]);
        var copy = body.GetProperty("objects")[0].GetProperty("id").GetGuid();
        var script = await _db.ObjectScripts.AsNoTracking().SingleAsync(s => s.ObjectId == copy);
        Assert.Equal("function on_touch() end", script.Source); Assert.Equal(_ana, script.OwnerUserId);
        Assert.Equal(1, await _db.ObjectScripts.CountAsync(s => s.ObjectId == id));
    }

    [Fact]
    public async Task TheContentsAndMaterialsOfAnObjectGoIntoItsCopy()
    {
        var asset = new Asset { Id = Guid.NewGuid(), OwnerUserId = _ana, CreatorUserId = _ana, Name = "Som", Category = "sounds", CurrentVersion = 1, CreatedAt = _now, UpdatedAt = _now };
        _db.Assets.Add(asset); _db.InventoryItems.Add(new InventoryItem { Id = Guid.NewGuid(), OwnerUserId = _ana, AssetId = asset.Id, DisplayName = "Som", CreatedAt = _now, UpdatedAt = _now }); await _db.SaveChangesAsync();
        var content = $"[{{\"assetId\":\"{asset.Id}\",\"name\":\"Som\",\"category\":\"sounds\"}}]";
        var id = await Create(_ana, Cube(content: content));
        var (_, body) = await Send(_ana, "take_copy", ids: [id]);
        var package = await PackageOf(body.GetProperty("itemId").GetGuid());
        Assert.Contains(asset.Id.ToString(), package.Objects[0].ContentJson);
    }

    // 11: deleting without authorization; 12: two people at once

    [Fact]
    public async Task NobodyDeletesSomebodyElsesObject()
    {
        var id = await Create(_ana, Cube());
        var result = await BuildOperations.ApplyAsync(_instance, new ServerBuildOperationRequest(_beto, "delete", id, null, 1), _db, _storage, TimeProvider.System, default);
        Assert.Equal(403, (result as IStatusCodeHttpResult)?.StatusCode); Assert.NotNull(await Live(id));
    }

    [Fact]
    public async Task AProtectedObjectIsNotTakenUntilItIsUnprotected()
    {
        var id = await Create(_ana, Cube());
        await Set(id, o => o.EditLocked = true);
        Assert.Equal("object_protected", Code((await Send(_ana, "take", ids: [id])).Body));
        Assert.Equal(200, (await Send(_ana, "take_copy", ids: [id])).Status); // copying does not change it
    }

    [Fact]
    public async Task AnObjectTakenByItsOwnerIsGoneForWhoeverCopiesOrTakesItAfterwards()
    {
        var id = await Create(_ana, Cube());
        await Set(id, o => o.PermissionsJson = BuildSharing.With(o.PermissionsJson, null, null, true, null, null));
        var first = await Send(_ana, "take", ids: [id]); var second = await Send(_ana, "take", ids: [id]); var copy = await Send(_beto, "take_copy", ids: [id]);
        Assert.Equal(200, first.Status); Assert.Equal(404, second.Status); Assert.Equal(404, copy.Status);
        Assert.Equal(1, await _db.InventoryItems.CountAsync(i => i.OwnerUserId == _ana)); // taken once, never twice
        Assert.Equal(0, await _db.InventoryItems.CountAsync(i => i.OwnerUserId == _beto));
    }

    [Fact]
    public async Task TwoPeopleCopyingTheSameObjectEachGetTheirOwnItem()
    {
        var id = await Create(_ana, Cube());
        await Set(id, o => o.PermissionsJson = BuildSharing.With(o.PermissionsJson, null, null, true, null, null));
        var results = await Task.WhenAll(Send(_ana, "take_copy", ids: [id]), Send(_beto, "take_copy", ids: [id]));
        Assert.All(results, r => Assert.Equal(200, r.Status));
        Assert.Equal(1, await _db.InventoryItems.CountAsync(i => i.OwnerUserId == _ana)); Assert.Equal(1, await _db.InventoryItems.CountAsync(i => i.OwnerUserId == _beto));
        Assert.NotNull(await Live(id));
    }

    // ---- Lua scripts travel with the objects (phase 2) ----------------------------------------------------------------------------

    private const string Lua = "function on_touch(ev)\n  say(\"oi\")\nend";
    private async Task<Guid> Script(Guid objectId, Guid owner, string name = "porta", string status = "active")
    {
        var id = Guid.NewGuid(); _db.ObjectScripts.Add(new ObjectScript { Id = id, ObjectId = objectId, OwnerUserId = owner, Name = name, Source = Lua, Status = status, InstructionBudget = 5000, MemoryLimitKb = 128, CreatedAt = _now, UpdatedAt = _now });
        await _db.SaveChangesAsync(); _db.ChangeTracker.Clear(); return id;
    }
    private async Task<List<ObjectScript>> ScriptsOf(IEnumerable<Guid> objects) { var ids = objects.ToList(); return await _db.ObjectScripts.AsNoTracking().Where(s => ids.Contains(s.ObjectId)).ToListAsync(); }
    private static List<Guid> Ids(JsonElement body) => body.GetProperty("objects").EnumerateArray().Select(o => o.GetProperty("id").GetGuid()).ToList();

    [Fact]
    public async Task AnObjectTakenAndPlacedAgainRunsItsScriptsAgainInTheRightParts()
    {
        var (root, child) = await Linkset();
        await Script(root, _ana, "mesa"); await Script(child, _ana, "perna");
        var (_, taken) = await Send(_ana, "take", ids: [root]);
        var package = await PackageOf(taken.GetProperty("itemIds")[0].GetGuid());
        Assert.Equal("mesa", package.Objects.Single(o => o.Name == "Mesa").Scripts!.Single().Name);
        var (status, placed) = await Send(_ana, "rez", package: taken.GetProperty("itemIds")[0].GetGuid(), ox: 5);
        Assert.Equal(200, status);
        var made = await _db.BuildObjects.AsNoTracking().Where(o => Ids(placed).Contains(o.Id)).ToListAsync();
        var scripts = await ScriptsOf(made.Select(o => o.Id));
        Assert.Equal(2, scripts.Count);
        Assert.Equal("mesa", scripts.Single(s => s.ObjectId == made.Single(o => o.Name == "Mesa").Id).Name);
        Assert.Equal("perna", scripts.Single(s => s.ObjectId == made.Single(o => o.Name == "Perna").Id).Name);
        Assert.All(scripts, s => { Assert.Equal(Lua, s.Source); Assert.Equal(_ana, s.OwnerUserId); Assert.Equal("active", s.Status); Assert.Equal(5000, s.InstructionBudget); Assert.Equal(128, s.MemoryLimitKb); });
        Assert.Equal(made.Single(o => o.Name == "Mesa").Id, made.Single(o => o.Name == "Perna").ParentObjectId); // the linkset still hangs together
    }

    [Fact]
    public async Task ACopyTakenToTheInventoryCarriesTheScriptsAndTheOriginalKeepsItsOwn()
    {
        var id = await Create(_ana, Cube()); var original = await Script(id, _ana);
        var (_, body) = await Send(_ana, "take_copy", ids: [id]);
        var (_, placed) = await Send(_ana, "rez", package: body.GetProperty("itemId").GetGuid(), ox: 8);
        Assert.Single(await ScriptsOf(Ids(placed)));
        Assert.Equal(original, (await ScriptsOf([id])).Single().Id);
    }

    [Fact]
    public async Task ReturnedAndBoughtCopiesCarryTheirScripts()
    {
        var id = await Create(_ana, Cube()); await Script(id, _ana);
        await Set(id, o => o.PermissionsJson = BuildSharing.With(o.PermissionsJson, null, null, null, "copy", 0));
        var key = Guid.NewGuid().ToString("N");
        var buy = await BuildOperations.ApplyAsync(_instance, new ServerBuildOperationRequest(_beto, "buy", id, null, 0, null, null, 0, 0, 0, null, null, JsonDocument.Parse($"{{\"idempotencyKey\":\"{key}\",\"expectedPrice\":0}}").RootElement.Clone()), _db, _storage, TimeProvider.System, default);
        _db.ChangeTracker.Clear(); Assert.Equal(200, (buy as IStatusCodeHttpResult)?.StatusCode ?? 200);
        var bought = await _db.InventoryItems.AsNoTracking().SingleAsync(i => i.OwnerUserId == _beto);
        Assert.Single((await PackageOf(bought.Id)).Objects[0].Scripts!);

        Assert.Equal(200, (await Send(_owner, "return", ids: [id])).Status); // the owner of the island sends it back to Ana
        var returned = await _db.InventoryItems.AsNoTracking().SingleAsync(i => i.OwnerUserId == _ana && i.Origin == "returned");
        Assert.Single((await PackageOf(returned.Id)).Objects[0].Scripts!);
    }

    [Fact]
    public async Task AScriptInQuarantineStaysInQuarantineAfterTakingAndPlacing()
    {
        var id = await Create(_ana, Cube()); await Script(id, _ana, status: "quarantined");
        var (_, taken) = await Send(_ana, "take", ids: [id]);
        var (_, placed) = await Send(_ana, "rez", package: taken.GetProperty("itemIds")[0].GetGuid());
        Assert.Equal("quarantined", (await ScriptsOf(Ids(placed))).Single().Status);
    }

    [Fact]
    public async Task AConstructionWithAnInvalidScriptIsNotPlacedAtAll()
    {
        var package = PackageDocument.Create("Forjada", [new PackageSourceDto("cube", "Caixa", "", 0, 1, 0, 0, 0, 0, 1, 1, 1, "{}", "{}", "{}", "[]", null, Scripts: [new PackageScriptDto("ruim", "isto não é lua (((")])]);
        var item = await BuildPackageStore.SaveAsync(_db, _storage, _ana, package, _now, default); await _db.SaveChangesAsync(); _db.ChangeTracker.Clear();
        var (status, body) = await Send(_ana, "rez", package: item.Id);
        Assert.Equal(400, status); Assert.Equal("invalid_script", Code(body));
        Assert.Equal(0, await _db.BuildObjects.CountAsync()); Assert.Equal(0, await _db.ObjectScripts.CountAsync());
    }

    [Fact]
    public void AConstructionWithoutScriptsIsWrittenExactlyAsBefore()
    {
        var json = PackageDocument.Serialize(PackageDocument.Create("Velha", [new PackageSourceDto("cube", "Caixa", "", 0, 1, 0, 0, 0, 0, 1, 1, 1, "{}", "{}", "{}", "[]", null)]));
        Assert.DoesNotContain("scripts", json);
        Assert.NotNull(PackageDocument.Parse(json, out _));
        Assert.Null(PackageDocument.Parse(json.Replace("\"contentJson\":\"[]\"", "\"contentJson\":\"[]\",\"scripts\":[" + string.Join(",", Enumerable.Repeat("{\"name\":\"a\",\"source\":\"x\"}", 17)) + "]"), out var tooMany));
        Assert.Contains("16", tooMany);
    }

    [Fact]
    public async Task ANameAskedForIsTheNameOfTheItem()
    {
        var id = await Create(_ana, Cube());
        var (_, body) = await Send(_ana, "take_copy", ids: [id], properties: "{\"name\":\"Minha caixa\"}");
        Assert.Equal("Minha caixa", (await _db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == body.GetProperty("itemId").GetGuid())).DisplayName);
    }
}
