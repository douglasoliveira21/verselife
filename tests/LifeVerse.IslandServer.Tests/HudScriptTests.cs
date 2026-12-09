using System.Text.Json;
using LifeVerse.IslandServer.Core;
using LifeVerse.Shared.Networking;
using LifeVerse.Wire;

namespace LifeVerse.IslandServer.Tests;

/// <summary>
/// The scripts of objects worn on the screen run on the island for their owner only (request of 8/12/2026): the HUD hears it was attached, its clicks, being moved or hidden, and that
/// it was taken off; what it changes in itself goes to its owner's game only; nobody else can click somebody's HUD; leaving stops it; a script of an object of the world may ask to put
/// its object on its owner's screen, never on somebody else's.
/// </summary>
public sealed class HudScriptTests
{
    private const string Panel = """
        function on_hud_attached(e) chat.say('ligado ' .. e.point .. ' ' .. tostring(attachment.isHud())) end
        function on_hud_clicked(e) chat.say('clique ' .. e.part .. ' ' .. e.part_name .. ' ' .. e.button) end
        function on_hud_position_changed(e) chat.say('movido ' .. e.position.x .. ' ' .. e.point) end
        function on_hud_visibility_changed(e) chat.say('visivel ' .. tostring(e.visible)) end
        function on_hud_detached(e) chat.say('tirado ' .. e.reason) end
        function on_chat(e)
          if e.message == 'canto' then attachment.setHudPosition(2, 1, 0); attachment.setHudScale(1.5); local p = attachment.getHudPosition(); chat.say('agora ' .. p.x .. ' ' .. p.y .. ' ' .. attachment.getHudPoint()) end
          if e.message == 'longe' then chat.say('tentando'); attachment.setHudPosition(99, 0, 0); chat.say('passou longe') end
          if e.message == 'some' then attachment.setHudVisible(false); chat.say('sumiu') end
        end
        """;

    private static string Huds(Guid attachment, Guid owner, string script = Panel, string point = "hud_bottom_right") => JsonSerializer.Serialize(new
    {
        huds = new[] { new { attachmentId = attachment, ownerUserId = owner, name = "Painel", point, position = new[] { 0f, 0f, 0f }, rotation = new[] { 0f, 0f, 0f }, scale = new[] { 1f, 1f, 1f }, visible = true, interactive = true,
            scripts = new[] { new { part = 0, partName = "Base", name = "painel", source = script, status = "active", instructionBudget = 10000, memoryLimitKb = 256 } } } }
    });

    private static Task<bool> Hears(IslandHarness island, TestClient who, string line, int ms = 10000) => island.PumpAsync(() => who.All<ReceiveChatMessage>().Any(m => m.DisplayName == "Painel" && m.Message == line), ms);
    private static void Event(TestClient who, object body) => who.Wire.Send(new ScriptDialogResponseMessage(JsonSerializer.Serialize(body)));
    private static IEnumerable<JsonElement> Ops(TestClient who, string operation) => who.All<BuildOperationAppliedMessage>().Where(m => m.OperationJson.Contains("\"" + operation + "\"")).Select(m => JsonDocument.Parse(m.OperationJson).RootElement);

    private static async Task<(IslandHarness Island, TestClient Ana, TestClient Bia, Guid Hud)> Start()
    {
        var island = new IslandHarness(); island.Api.ContentJson = JsonSerializer.Serialize(new { objects = Array.Empty<object>(), scripts = Array.Empty<object>(), state = new { }, grants = Array.Empty<object>(), islandName = "Teste" });
        var avatar = Guid.NewGuid(); var user = Guid.NewGuid(); var hud = Guid.NewGuid();
        island.Api.HudScriptsJson[avatar.ToString()] = Huds(hud, user);
        await island.StartAsync();
        var ana = await island.JoinAsync("Ana", avatar: avatar, user: user); var bia = await island.JoinAsync("Bia", 1f);
        return (island, ana, bia, hud);
    }

    [Fact]
    public void TheScriptsAndTheGameNameTheSameEightPoints()
    {
        Assert.Equal(LifeVerse.Shared.Avatar.HudLayout.Points.OrderBy(k => k), LifeVerse.Scripting.HudPoints.Keys.OrderBy(k => k));
        foreach (var key in LifeVerse.Shared.Avatar.HudLayout.Points)
        {
            Assert.Equal(LifeVerse.Shared.Avatar.HudLayout.ScriptName(key), LifeVerse.Scripting.HudPoints.ScriptName(key));
            Assert.Equal(key, LifeVerse.Scripting.HudPoints.PointOf(LifeVerse.Shared.Avatar.HudLayout.ScriptName(key)));
            Assert.Equal(key, LifeVerse.Shared.Avatar.HudLayout.PointOf(LifeVerse.Shared.Avatar.HudLayout.ScriptName(key)));
        }
        Assert.Equal((double)LifeVerse.Shared.Avatar.HudLayout.MaxOffset, (double)LifeVerse.Scripting.HudPoints.MaxOffset);
    }

    [Fact]
    public async Task AWornHudRunsItsScriptsForItsOwnerAndHearsWhatTheyDo()
    {
        var (island, ana, bia, hud) = await Start(); using var _ = island;
        Assert.True(await Hears(island, ana, "ligado BOTTOM_RIGHT true"), "requests " + island.Api.HudScriptRequests + " running " + island.Server.ScriptingForTests?.HudScriptsRunning + " chat " + string.Join(" / ", ana.All<ReceiveChatMessage>().Select(m => m.DisplayName + ": " + m.Message)) + " logs " + string.Join(" | ", island.Logs.ToString().Split((char)10).Where(l => l.Contains("hud") || l.Contains("script")).Take(12)));
        Event(ana, new { hud_object = true, attachmentId = hud, @event = "clicked", part = 2, partName = "Botão", x = .3, y = .7, button = "left" });
        Assert.True(await Hears(island, ana, "clique 2 Botão left"));
        Event(ana, new { hud_object = true, attachmentId = hud, @event = "moved", point = "hud_top_left", position = new[] { 3f, -2f, 0f }, rotation = new[] { 0f, 0f, 30f }, scale = new[] { 2f, 2f, 2f } });
        Assert.True(await Hears(island, ana, "movido 3 TOP_LEFT"), string.Join(" / ", ana.All<ReceiveChatMessage>().Select(m => m.DisplayName + ": " + m.Message)) + " refused " + island.Server.ScriptingForTests!.HudEventsRefused);
        Event(ana, new { hud_object = true, attachmentId = hud, @event = "visibility", visible = false });
        Assert.True(await Hears(island, ana, "visivel false"));
        // somebody else cannot click it
        var before = island.Server.ScriptingForTests!.HudEventsRefused;
        Event(bia, new { hud_object = true, attachmentId = hud, @event = "clicked", part = 0 });
        Assert.True(await island.PumpAsync(() => island.Server.ScriptingForTests!.HudEventsRefused > before, 3000));
        Assert.DoesNotContain(ana.All<ReceiveChatMessage>(), m => m.Message.StartsWith("clique 0"));
    }

    [Fact]
    public async Task WhatTheScriptChangesGoesToItsOwnersScreenOnly()
    {
        var (island, ana, bia, hud) = await Start(); using var _ = island;
        Assert.True(await Hears(island, ana, "ligado BOTTOM_RIGHT true"));
        ana.Wire.Send(new SendChatMessage("canto"));
        Assert.True(await Hears(island, ana, "agora 2 1 BOTTOM_RIGHT"), string.Join(" / ", ana.All<ReceiveChatMessage>().Select(m => m.DisplayName + ": " + m.Message)));
        Assert.True(await island.PumpAsync(() => Ops(ana, "hud_object").Count() >= 2, 3000));
        var moved = Ops(ana, "hud_object").First(o => o.GetProperty("change").GetString() == "position");
        Assert.Equal(hud, moved.GetProperty("attachmentId").GetGuid()); Assert.Equal(2f, moved.GetProperty("values")[0].GetSingle());
        Assert.Equal(1.5f, Ops(ana, "hud_object").First(o => o.GetProperty("change").GetString() == "scale").GetProperty("values")[1].GetSingle());
        ana.Wire.Send(new SendChatMessage("longe")); Assert.True(await Hears(island, ana, "tentando"));   // past 24 HUD metres: an error, the script stops at that line
        await island.PumpForAsync(400); Assert.DoesNotContain(ana.All<ReceiveChatMessage>(), m => m.Message == "passou longe");
        ana.Wire.Send(new SendChatMessage("some")); Assert.True(await Hears(island, ana, "sumiu"));
        Assert.True(await island.PumpAsync(() => Ops(ana, "hud_object").Any(o => o.GetProperty("change").GetString() == "visible"), 3000));
        await island.PumpForAsync(300);
        Assert.Empty(Ops(bia, "hud_object"));   // a HUD is personal
    }

    [Fact]
    public async Task TakingItOffTellsItAndLeavingStopsIt()
    {
        var (island, ana, bia, hud) = await Start(); using var _ = island;
        Assert.True(await Hears(island, ana, "ligado BOTTOM_RIGHT true"));
        Assert.True(island.Server.ScriptingForTests!.HudScriptsRunning >= 1);
        island.Api.HudScriptsJson[ana.Admission!.AvatarId.ToString()] = "{\"huds\":[]}";
        ana.Wire.Send(new RefreshAppearanceMessage());   // the game says the person changed what they wear
        Assert.True(await Hears(island, ana, "tirado detached"));
        Assert.True(await island.PumpAsync(() => island.Server.ScriptingForTests!.HudScriptsRunning == 0, 5000));
        // put on again, then the person leaves: its scripts stop
        island.Api.HudScriptsJson[ana.Admission!.AvatarId.ToString()] = Huds(hud, ana.Admission.UserId);
        await island.PumpForAsync(1200); ana.Wire.Send(new RefreshAppearanceMessage());
        Assert.True(await island.PumpAsync(() => ana.All<ReceiveChatMessage>().Count(m => m.Message == "ligado BOTTOM_RIGHT true") >= 2, 10000));
        ana.Dispose();
        Assert.True(await island.PumpAsync(() => island.Server.ScriptingForTests!.HudScriptsRunning == 0, 5000));
        Assert.NotNull(bia);
    }

    [Fact]
    public async Task AHudOfSomebodyElseFromThePlatformIsIgnored()
    {
        var island = new IslandHarness(); using var _ = island;
        island.Api.ContentJson = JsonSerializer.Serialize(new { objects = Array.Empty<object>(), scripts = Array.Empty<object>(), state = new { }, grants = Array.Empty<object>(), islandName = "Teste" });
        var avatar = Guid.NewGuid(); island.Api.HudScriptsJson[avatar.ToString()] = Huds(Guid.NewGuid(), Guid.NewGuid());   // owned by another user
        await island.StartAsync(); var ana = await island.JoinAsync("Ana", avatar: avatar, user: Guid.NewGuid());
        Assert.True(await island.PumpAsync(() => island.Api.HudScriptRequests > 0, 5000));
        await island.PumpForAsync(800);
        Assert.Equal(0, island.Server.ScriptingForTests!.HudScriptsRunning);
        Assert.NotNull(ana);
    }

    [Fact]
    public async Task AnObjectOfTheWorldMayAskToGoOnItsOwnersScreenOnly()
    {
        var island = new IslandHarness(); using var _ = island;
        var user = Guid.NewGuid(); var thing = Guid.NewGuid();
        island.Api.ContentJson = FakeApi.Content(thing, "Radar", 2f, 0f, """
            function on_touch(e) local ok, why = attachment.toHud(e.avatar.id, 'TOP_RIGHT'); chat.say('pedido ' .. tostring(ok) .. ' ' .. tostring(why)) end
            """, owner: user);
        await island.StartAsync();
        var ana = await island.JoinAsync("Ana", user: user); var bia = await island.JoinAsync("Bia", 1f);
        for (var i = 0; i < 20 && !ana.All<ReceiveChatMessage>().Any(m => m.Message.StartsWith("pedido")); i++) { ana.Wire.Send(new TouchObjectMessage(thing.ToString())); await island.PumpAsync(() => ana.All<ReceiveChatMessage>().Any(m => m.Message.StartsWith("pedido")), 500); }
        Assert.Contains(ana.All<ReceiveChatMessage>(), m => m.Message == "pedido true nil");
        var asked = Assert.Single(Ops(ana, "hud_attach_request"));
        Assert.Equal(thing, asked.GetProperty("objectId").GetGuid()); Assert.Equal("hud_top_right", asked.GetProperty("point").GetString());
        await island.PumpForAsync(5200);   // one request every few seconds
        bia.Wire.Send(new TouchObjectMessage(thing.ToString()));
        Assert.True(await island.PumpAsync(() => bia.All<ReceiveChatMessage>().Any(m => m.Message == "pedido false not_owner"), 5000));
        Assert.Empty(Ops(bia, "hud_attach_request"));
    }
}
