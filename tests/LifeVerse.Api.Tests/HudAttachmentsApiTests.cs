using System.Text;
using System.Text.Json;
using LifeVerse.Api.Data;
using LifeVerse.Api.Modules.Assets;
using LifeVerse.Api.Modules.Inventory;
using LifeVerse.Api.Modules.Users;
using LifeVerse.Shared.Avatar;
using LifeVerse.Shared.Items;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>
/// Objects worn on the screen (request of 8/12/2026): the HUD's own space and points, its personal settings kept with the attachment (shown, locked, opacity, layer, folded, label,
/// clickable), a HUD may go far from its point (any screen) where a body attachment may not, several HUDs at one point, and the scripts of a worn construction reaching the island.
/// </summary>
[Collection("Attachment limits")]
public sealed class HudAttachmentsApiTests : IDisposable
{
    private sealed class MemoryStore : IObjectStore
    {
        public readonly Dictionary<string, byte[]> Files = [];
        public Task PutAsync(string key, byte[] bytes, CancellationToken ct) { Files[key] = bytes; return Task.CompletedTask; }
        public Task<Stream?> OpenReadAsync(string key, CancellationToken ct) => Task.FromResult<Stream?>(Files.TryGetValue(key, out var b) ? new MemoryStream(b) : null);
    }

    private readonly LifeVerseDbContext _db = new(new DbContextOptionsBuilder<LifeVerseDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly MemoryStore _store = new();
    private readonly AssetStorageService _storage;
    private readonly DateTimeOffset _now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid _me, _avatar;

    public HudAttachmentsApiTests()
    {
        AvatarAttachments.Limits = AttachmentPoints.DefaultLimits; _storage = new AssetStorageService(_store, NullLogger<AssetStorageService>.Instance);
        _me = Guid.NewGuid(); _avatar = Guid.NewGuid();
        _db.Users.Add(new User { Id = _me, Username = "eu", NormalizedUsername = "EU", Email = "eu@t.local", NormalizedEmail = "EU@T.LOCAL", PasswordHash = "x", CreatedAt = _now, UpdatedAt = _now, PresenceStatus = "online" });
        _db.Avatars.Add(new Avatar { Id = _avatar, UserId = _me, DisplayName = "eu", BaseModel = "human_a", CreatedAt = _now, UpdatedAt = _now }); _db.SaveChanges();
    }
    public void Dispose() { AvatarAttachments.Limits = AttachmentPoints.DefaultLimits; _db.Dispose(); }

    private Guid Item(string name = "Relógio", string mime = "model/gltf-binary", string category = "models", byte[]? bytes = null, int rights = ItemRights.All)
    {
        var asset = new Asset { Id = Guid.NewGuid(), OwnerUserId = _me, CreatorUserId = _me, Name = name, Category = category, Status = "ready", CreatedAt = _now, UpdatedAt = _now, CurrentVersion = 1 };
        var key = "k-" + asset.Id; if (bytes is not null) _store.Files[key] = bytes;
        var item = new InventoryItem { Id = Guid.NewGuid(), OwnerUserId = _me, AssetId = asset.Id, DisplayName = name, OwnerRights = rights, Status = "active", CreatedAt = _now, UpdatedAt = _now };
        _db.Assets.Add(asset); _db.AssetVersions.Add(new AssetVersion { Id = Guid.NewGuid(), AssetId = asset.Id, Version = 1, ContentHash = "h", StorageKey = key, MimeType = mime, ByteSize = bytes?.Length ?? 1, CreatedAt = _now }); _db.InventoryItems.Add(item); _db.SaveChanges();
        return item.Id;
    }

    private async Task<Guid> Attach(Guid item, string point, float[]? pos = null)
    {
        var r = await AvatarAttachments.AttachAsync(_db, _me, new(item, point, "add", pos, null, null), _now, default); Assert.True(r.Ok, r.Error);
        return JsonSerializer.SerializeToElement(r.Data).GetProperty("id").GetGuid();
    }

    private static JsonElement HudOf(AttachmentResult r) => JsonSerializer.SerializeToElement(r.Data, new JsonSerializerOptions(JsonSerializerDefaults.Web)).GetProperty("hud");

    [Fact]
    public async Task AHudKeepsItsOwnSettingsAndAnUntouchedOneStoresNothing()
    {
        var id = await Attach(Item(), "hud_bottom_right");
        Assert.Equal("{}", _db.AvatarAttachments.Single(a => a.Id == id).SettingsJson);
        var r = await AvatarAttachments.HudAsync(_db, _me, id, new(Visible: false, Locked: true, Opacity: .5f, Layer: 3, Minimized: true, Label: "  Meu radar ", Interactive: false), _now, default);
        Assert.True(r.Ok, r.Error);
        var hud = HudOf(r);
        Assert.False(hud.GetProperty("visible").GetBoolean()); Assert.True(hud.GetProperty("locked").GetBoolean()); Assert.Equal(.5f, hud.GetProperty("opacity").GetSingle());
        Assert.Equal(3, hud.GetProperty("layer").GetInt32()); Assert.True(hud.GetProperty("minimized").GetBoolean()); Assert.Equal("Meu radar", hud.GetProperty("label").GetString()); Assert.False(hud.GetProperty("interactive").GetBoolean());
        // a placement change and a sway change keep the HUD's settings
        Assert.True((await AvatarAttachments.TransformAsync(_db, _me, id, new([1f, 2f, 0f], [0f, 0f, 45f], [1.5f, 1.5f, 1.5f]), _now, default)).Ok);
        Assert.True(AvatarAttachments.HudOf(_db.AvatarAttachments.Single(a => a.Id == id)) is { Locked: true, Layer: 3, Label: "Meu radar" });
        // only what is asked changes; an empty label clears it; back to the defaults stores nothing
        r = await AvatarAttachments.HudAsync(_db, _me, id, new(Visible: true, Locked: false, Opacity: 1f, Layer: 0, Minimized: false, Label: "", Interactive: true), _now, default);
        Assert.True(r.Ok, r.Error); Assert.Equal("{}", _db.AvatarAttachments.Single(a => a.Id == id).SettingsJson);
    }

    [Theory]
    [InlineData(0f, 0, "bad_opacity")] [InlineData(1.2f, 0, "bad_opacity")] [InlineData(float.NaN, 0, "bad_opacity")] [InlineData(1f, 99, "bad_layer")]
    public async Task BadSettingsAreRefused(float opacity, int layer, string error)
    {
        var id = await Attach(Item(), "hud_top");
        Assert.Equal(error, (await AvatarAttachments.HudAsync(_db, _me, id, new(Opacity: opacity, Layer: layer), _now, default)).Error);
        Assert.Equal("bad_label", (await AvatarAttachments.HudAsync(_db, _me, id, new(Label: new string('a', 61)), _now, default)).Error);
        Assert.Equal("nothing_to_change", (await AvatarAttachments.HudAsync(_db, _me, id, new(), _now, default)).Error);
    }

    [Fact]
    public async Task OnlyAWornHudOfOnesOwnHasHudSettings()
    {
        var body = await Attach(Item("Chapéu"), "head_top");
        Assert.Equal("not_hud", (await AvatarAttachments.HudAsync(_db, _me, body, new(Visible: false), _now, default)).Error);
        Assert.Equal("not_found", (await AvatarAttachments.HudAsync(_db, Guid.NewGuid(), body, new(Visible: false), _now, default)).Error);
        var hud = await Attach(Item(), "hud_center");
        Assert.True((await AvatarAttachments.DetachAsync(_db, _me, hud, _now, default)).Ok);
        Assert.Equal("not_attached", (await AvatarAttachments.HudAsync(_db, _me, hud, new(Visible: false), _now, default)).Error);
    }

    [Fact]
    public async Task AnObjectThatCannotBeModifiedMayStillBeHiddenButNotMoved()
    {
        var id = await Attach(Item(rights: ItemRights.Copy | ItemRights.Transfer), "hud_top_left");
        Assert.True((await AvatarAttachments.HudAsync(_db, _me, id, new(Visible: false, Locked: true), _now, default)).Ok);
        Assert.Equal("no_modify_right", (await AvatarAttachments.TransformAsync(_db, _me, id, new([1f, 0f, 0f], null, null), _now, default)).Error);
    }

    [Fact]
    public async Task AHudMayGoAcrossAnyScreenWhereABodyAttachmentMayNot()
    {
        var hud = await Attach(Item(), "hud_top_left", [9f, -4f, 0f]);   // 1800 pixels to the right, 800 down: the other side of a 1080p screen
        Assert.True((await AvatarAttachments.TransformAsync(_db, _me, hud, new([18f, -10f, 2f], null, null), _now, default)).Ok);   // and of a 4K one
        Assert.Equal("bad_position", (await AvatarAttachments.TransformAsync(_db, _me, hud, new([HudLayout.MaxOffset + 1f, 0f, 0f], null, null), _now, default)).Error);
        Assert.Equal("bad_position", (await AvatarAttachments.AttachAsync(_db, _me, new(Item("Chapéu"), "head_top", "add", [9f, 0f, 0f], null, null), _now, default)).Error);
    }

    [Fact]
    public async Task SeveralHudsShareAPointAndADetachedOneComesBackAsItWas()
    {
        var a = await Attach(Item("A"), "hud_bottom"); var b = await Attach(Item("B"), "hud_bottom"); var c = await Attach(Item("C"), "hud_bottom");
        Assert.Equal(3, _db.AvatarAttachments.Count(x => x.Equipped && x.AttachmentPoint == "hud_bottom"));   // none replaced the others
        Assert.True((await AvatarAttachments.HudAsync(_db, _me, b, new(Layer: 5, Label: "B de cima"), _now, default)).Ok);
        Assert.True((await AvatarAttachments.TransformAsync(_db, _me, b, new([2f, 1f, 0f], null, [2f, 2f, 2f]), _now, default)).Ok);
        Assert.True((await AvatarAttachments.DetachAsync(_db, _me, b, _now, default)).Ok);
        var item = _db.AvatarAttachments.Single(x => x.Id == b).InventoryItemId;
        var again = await AvatarAttachments.AttachAsync(_db, _me, new(item, "hud_bottom", "add", null, null, null), _now, default); Assert.True(again.Ok, again.Error);
        var row = _db.AvatarAttachments.Single(x => x.Id == b);
        Assert.Equal(2.0, row.PositionX, 3); Assert.Equal(2.0, row.ScaleX, 3); Assert.True(AvatarAttachments.HudOf(row) is { Layer: 5, Label: "B de cima" });
        Assert.NotEqual(a, c);
    }

    [Fact]
    public async Task TheIslandGetsTheScriptsOfWornHudConstructionsOnly()
    {
        var package = PackageDocument.Create("Painel", [
            new PackageSourceDto("cube", "Base", "", 0, 0, 0, 0, 0, 0, 1, 1, 1, "{}", "{}", "{}", "[]", null) { Scripts = [new PackageScriptDto("botao", "function on_hud_clicked(e) end")] },
            new PackageSourceDto("cube", "Botão", "", 1, 0, 0, 0, 0, 0, 1, 1, 1, "{}", "{}", "{}", "[]", null) { Scripts = [new PackageScriptDto("luz", "function on_hud_attached(e) end", InstructionBudget: 99999)] },
        ]);
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(package, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        var panel = Item("Painel", BuildPackageEndpoints.MimeType, BuildPackageEndpoints.Category, bytes);
        var hud = await Attach(panel, "hud_top_right");
        await Attach(Item("Chapéu com script", BuildPackageEndpoints.MimeType, BuildPackageEndpoints.Category, bytes), "head_top");   // worn on the body: not a HUD
        var worn = await HudScripts.ForAvatarAsync(_db, _storage, _avatar, default);
        var one = Assert.Single(worn);
        Assert.Equal(hud, one.AttachmentId); Assert.Equal(_me, one.OwnerUserId); Assert.Equal("hud_top_right", one.Point); Assert.Equal("Painel", one.Name);
        Assert.Equal(["botao", "luz"], one.Scripts.Select(s => s.Name)); Assert.Equal([0, 1], one.Scripts.Select(s => s.Part)); Assert.Equal("Botão", one.Scripts[1].PartName);
        Assert.Equal(10000, one.Scripts[1].InstructionBudget);   // never more than a script written on the spot
        Assert.True((await AvatarAttachments.DetachAsync(_db, _me, hud, _now, default)).Ok);
        Assert.Empty(await HudScripts.ForAvatarAsync(_db, _storage, _avatar, default));
    }

    // ---- the HUD's own space ----------------------------------------------------------------------------------------------------------

    [Fact]
    public void TheEightPointsAnchorWhereTheSecondLifeViewerPutsThem()
    {
        Assert.Equal(8, HudLayout.Points.Length); Assert.All(HudLayout.Points, p => Assert.True(AttachmentPoints.Find(p)?.IsHud));
        Assert.Equal((104f, 104f), HudLayout.Anchor("hud_top_left", 1920, 1080)); Assert.Equal((960f, 104f), HudLayout.Anchor("hud_top", 1920, 1080));
        Assert.Equal((1816f, 976f), HudLayout.Anchor("hud_bottom_right", 1920, 1080)); Assert.Equal((960f, 540f), HudLayout.Anchor("hud_center", 1920, 1080));
        Assert.Equal((960f, 660f), HudLayout.Anchor("hud_center2", 1920, 1080));   // the second middle, just under the first
        Assert.Equal((3736f, 2056f), HudLayout.Anchor("hud_bottom_right", 3840, 2160));   // a corner stays a corner on any screen
        Assert.Equal("hud_bottom_right", HudLayout.PointOf("BOTTOM_RIGHT")); Assert.Equal("hud_center2", HudLayout.PointOf("center_2")); Assert.Equal("hud_top", HudLayout.PointOf("hud_top"));
        Assert.Null(HudLayout.PointOf("head")); Assert.Equal("TOP_LEFT", HudLayout.ScriptName("hud_top_left"));
    }

    [Fact]
    public void AnOffsetIsHudMetresFromThePointAndComesBackTheSame()
    {
        var (x, y) = HudLayout.Center("hud_bottom_left", 1f, .5f, 1920, 1080);
        Assert.Equal(304f, x); Assert.Equal(876f, y);   // X to the right, Y up (the screen's pixels go down)
        var (ox, oy) = HudLayout.OffsetFor("hud_bottom_left", x, y, 1920, 1080); Assert.Equal(1f, ox, 4); Assert.Equal(.5f, oy, 4);
    }

    [Fact]
    public void AHudLostPastAnEdgeIsBroughtBackAndAReachableOneIsLeftAlone()
    {
        Assert.True(HudLayout.IsReachable("hud_top_right", 0f, 0f, 1f, 1f, 1280, 720));
        Assert.Equal((.3f, 0f), HudLayout.Recover("hud_top_right", .3f, 0f, 1f, 1f, 1280, 720));
        Assert.False(HudLayout.IsReachable("hud_top_right", 0f, 0f, 1f, 1f, 800, 0));   // a screen that shrank to nothing
        Assert.False(HudLayout.IsReachable("hud_top_right", 5f, 0f, 1f, 1f, 1920, 1080));   // 1000 pixels past the right edge
        var (x, y) = HudLayout.Recover("hud_top_right", 5f, 3f, 1f, 1f, 1920, 1080);
        var (cx, cy) = HudLayout.Center("hud_top_right", x, y, 1920, 1080);
        Assert.InRange(cx, 80f, 1840f); Assert.InRange(cy, 80f, 1000f); Assert.True(HudLayout.IsReachable("hud_top_right", x, y, 1f, 1f, 1920, 1080));
    }

    [Fact]
    public void TheLayerDecidesWhichHudIsOnTopThenTheDepthThenTheOrder()
    {
        Assert.True(HudLayout.Compare((1, 0f, 0), (0, 9f, 9)) > 0); Assert.True(HudLayout.Compare((0, 1f, 0), (0, 0f, 9)) > 0); Assert.True(HudLayout.Compare((0, 0f, 2), (0, 0f, 1)) > 0);
        Assert.Equal(HudSettings.Default, HudLayout.Read(null)); Assert.Null(HudLayout.Write(HudSettings.Default));
        var back = HudLayout.Read(JsonSerializer.SerializeToElement(new { hud = HudLayout.Write(new HudSettings(false, true, .25f, -2, true, "x", false)) }));
        Assert.Equal(new HudSettings(false, true, .25f, -2, true, "x", false), back);
        Assert.Equal(HudSettings.Default with { Opacity = HudLayout.MinOpacity }, HudLayout.Read(JsonSerializer.SerializeToElement(new { hud = new { opacity = -3 } })));   // a bad value read is clamped
    }
}
