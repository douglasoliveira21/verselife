using LifeVerse.IslandServer.Core;
using LifeVerse.Shared.Building;
using LifeVerse.Shared.Networking;
using LifeVerse.Wire;

namespace LifeVerse.IslandServer.Tests;

/// <summary>
/// Sitting through scripts goes the same way as a click on a seat: a chair that answers a touch with avatar.sit, the object hearing on_sit / on_stand, getting up by the sit key, by the script,
/// by leaving the island; a script cannot seat somebody who did not touch the object or allow it, and the seat is free again at once.
/// </summary>
public sealed class SeatScriptTests
{
    private static readonly Guid Chair = Guid.NewGuid();

    private const string ChairScript = """
        function on_touch(e)
          local ok, why = avatar.sit(e.avatar.id)
          if not ok then chat.say('nao: ' .. tostring(why)) end
        end
        function on_sit(e) chat.say('sentou ' .. e.avatar.name .. ' ' .. e.reason) end
        function on_stand(e) chat.say('levantou ' .. e.avatar.name .. ' ' .. e.reason) end
        function on_chat(e)
          if e.message == 'senta' then chat.say('tentando'); avatar.sit(e.avatar_id); chat.say('sentou sem tocar') end
          if e.message == 'levanta' then chat.say('levantar: ' .. tostring(avatar.stand(e.avatar_id))) end
          if e.message == 'onde' then chat.say('aqui: ' .. tostring(avatar.seatedOn(e.avatar_id) == object.getId())) end
        end
        """;

    private static IslandHarness Island()
    {
        var island = new IslandHarness();
        island.Api.ContentJson = FakeApi.Content(Chair, "Cadeira", 3f, 0f, ChairScript, physics: SeatRules.Write("{\"collision\":false}", new SeatSettings(1, .4f)));
        return island;
    }

    private static async Task<PlayerSnapshot> Sees(IslandHarness island, TestClient who, int peer, Func<PlayerSnapshot, bool> until)
    {
        Assert.True(await island.PumpAsync(() => who.Snapshot(peer) is { } s && until(s), 10000), "never seen: " + who.Snapshot(peer));
        return who.Snapshot(peer)!.Value;
    }

    /// <summary>Says something until the chair answers (its script may still be loading when the person arrives).</summary>
    private static async Task<bool> Says(IslandHarness island, TestClient who, string words, string answer)
    {
        for (var i = 0; i < 20; i++) { who.Wire.Send(new SendChatMessage(words)); if (await island.PumpAsync(() => who.All<ReceiveChatMessage>().Any(m => m.DisplayName == "Cadeira" && m.Message == answer), 500)) return true; }
        return false;
    }

    private static Task<bool> Hears(IslandHarness island, TestClient who, string line) => island.PumpAsync(() => who.All<ReceiveChatMessage>().Any(m => m.DisplayName == "Cadeira" && m.Message == line), 10000);

    [Fact]
    public async Task AChairSeatsWhoeverTouchesItAndHearsThemSitAndGetUp()
    {
        using var island = Island(); await island.StartAsync();
        var ana = await island.JoinAsync("Ana"); var bia = await island.JoinAsync("Bia", 1f);
        var before = await Sees(island, bia, ana.PeerId, s => s.Posture == NetworkPosture.Standing);
        ana.Wire.Send(new TouchObjectMessage(Chair.ToString()));
        var seated = await Sees(island, bia, ana.PeerId, s => s.Posture == NetworkPosture.SeatedObject);   // everybody sees it, like a click on Sentar aqui
        Assert.Equal(3f, seated.X, 2);
        Assert.True(await Hears(island, ana, "sentou Ana script"));
        ana.Wire.Send(new SendChatMessage("onde"));
        Assert.True(await Hears(island, ana, "aqui: true"));

        // the sit key (the "Levantar" button sends it) gets up, wherever the seat came from
        ana.Wire.Send(new SubmitInputMessage(1, 0, 0, (ushort)InputFlags.Sit));
        var up = await Sees(island, bia, ana.PeerId, s => s.Posture == NetworkPosture.Standing);
        Assert.Equal(before.X, up.X, 1); Assert.Equal(before.Z, up.Z, 1);
        Assert.True(await Hears(island, ana, "levantou Ana stood"));
    }

    [Fact]
    public async Task AScriptCannotSeatSomebodyWhoNeitherTouchedNorAllowedIt()
    {
        using var island = Island(); await island.StartAsync();
        var ana = await island.JoinAsync("Ana"); var bia = await island.JoinAsync("Bia", 1f);
        ana.Wire.Send(new SendChatMessage("senta"));
        Assert.True(await Says(island, ana, "senta", "tentando"));
        await island.PumpForAsync(400);   // avatar.sit raised an error: the script stops there (its owner is told) and nobody sits
        Assert.DoesNotContain(ana.All<ReceiveChatMessage>(), m => m.Message == "sentou sem tocar" || m.Message.StartsWith("sentou Ana"));
        Assert.Equal(NetworkPosture.Standing, bia.Snapshot(ana.PeerId)!.Value.Posture);
    }

    [Fact]
    public async Task TheScriptGetsUpOnlyWhoSitsOnItsObjectAndATakenSeatIsRefused()
    {
        using var island = Island(); await island.StartAsync();
        var ana = await island.JoinAsync("Ana"); var bia = await island.JoinAsync("Bia", 1f);
        Assert.True(await Says(island, bia, "levanta", "levantar: false"));   // standing: nothing to get up from
        ana.Wire.Send(new TouchObjectMessage(Chair.ToString()));
        await Sees(island, bia, ana.PeerId, s => s.Posture == NetworkPosture.SeatedObject);
        bia.Wire.Send(new TouchObjectMessage(Chair.ToString()));
        Assert.True(await Hears(island, bia, "nao: occupied"));
        ana.Wire.Send(new SendChatMessage("levanta"));
        Assert.True(await Hears(island, ana, "levantar: true"));
        await Sees(island, bia, ana.PeerId, s => s.Posture == NetworkPosture.Standing);
        Assert.True(await Hears(island, ana, "levantou Ana script"));
    }

    [Fact]
    public async Task LeavingTheIslandSeatedFreesTheSeatAtOnce()
    {
        using var island = Island(); await island.StartAsync();
        var ana = await island.JoinAsync("Ana"); var bia = await island.JoinAsync("Bia", 1f);
        ana.Wire.Send(new SitOnObjectMessage(Chair.ToString()));
        await Sees(island, bia, ana.PeerId, s => s.Posture == NetworkPosture.SeatedObject);
        Assert.True(await Hears(island, bia, "sentou Ana asked"));
        ana.Dispose();   // the connection drops while seated
        Assert.True(await Hears(island, bia, "levantou Ana left"));
        bia.Wire.Send(new SitOnObjectMessage(Chair.ToString()));
        await Sees(island, bia, bia.PeerId, s => s.Posture == NetworkPosture.SeatedObject);
    }

    [Fact]
    public async Task ATeleportWhileSeatedGetsUpFreesTheSeatAndTellsTheObject()
    {
        using var island = Island(); await island.StartAsync();
        var ana = await island.JoinAsync("Ana"); var bia = await island.JoinAsync("Bia", 1f);
        ana.Wire.Send(new TouchObjectMessage(Chair.ToString()));
        await Sees(island, bia, ana.PeerId, s => s.Posture == NetworkPosture.SeatedObject);
        ana.Wire.Send(new RequestTeleportMessage("", 20, 20));
        Assert.True(await island.PumpAsync(() => ana.All<TeleportResultMessage>().Any(t => t.Ok), 6000));
        var there = await Sees(island, bia, ana.PeerId, s => s.Posture == NetworkPosture.Standing);
        Assert.Equal(20f, there.X, 0); Assert.Equal(20f, there.Z, 0);
        Assert.True(await Hears(island, bia, "levantou Ana teleport"));
        bia.Wire.Send(new SitOnObjectMessage(Chair.ToString()));
        await Sees(island, ana, bia.PeerId, s => s.Posture == NetworkPosture.SeatedObject);
    }

    [Fact]
    public void GettingUpFromASeatThatMovedAwayLandsBesideIt()
    {
        Assert.Equal((1f, 0f, 1f), IslandServer.Core.IslandServer.StandSpot(1f, 0f, 1f, 2f, .4f, 1f, 0f));   // close: back where they stood
        var (x, _, z) = IslandServer.Core.IslandServer.StandSpot(0f, 0f, 0f, 20f, .4f, 0f, 0f);   // carried 20 m away, facing -Z
        Assert.Equal(20f, x, 3); Assert.Equal(-IslandServer.Core.IslandServer.BesideSeat, z, 3);
    }
}
