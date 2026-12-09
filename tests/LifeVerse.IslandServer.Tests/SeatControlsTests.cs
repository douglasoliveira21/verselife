using System.Text.Json;
using LifeVerse.IslandServer.Core;
using LifeVerse.Shared.Building;
using LifeVerse.Shared.Networking;
using LifeVerse.Wire;

namespace LifeVerse.IslandServer.Tests;

/// <summary>
/// The controls of a seat (request of 8/12/2026): a chair leaves W A S D to the camera, a car made of objects takes them all for its script, a custom seat takes the keys it
/// registered; the person's game is told when sitting and when the script changes its mind; keys reach a script only from whoever sits on its object; a script that ends gives the keys back.
/// </summary>
public sealed class SeatControlsTests
{
    private static readonly Guid Seat = Guid.NewGuid();

    private static IslandHarness Island(string script)
    {
        var island = new IslandHarness();
        island.Api.ContentJson = FakeApi.Content(Seat, "Assento", 3f, 0f, script, physics: SeatRules.Write("{\"collision\":false}", new SeatSettings(1, .4f)));
        return island;
    }

    private static (Guid? Id, SeatControlSet Set)? LastControls(TestClient who) =>
        who.All<BuildOperationAppliedMessage>().Select(m => SeatControls.Parse(m.OperationJson)).LastOrDefault(p => p is not null);

    private static Task<bool> Hears(IslandHarness island, TestClient who, string line) => island.PumpAsync(() => who.All<ReceiveChatMessage>().Any(m => m.DisplayName == "Assento" && m.Message == line), 10000);

    private static void Key(TestClient who, string key, bool pressed) => who.Wire.Send(new ScriptDialogResponseMessage(JsonSerializer.Serialize(new { seat_input = true, key, pressed })));

    private static async Task Sit(IslandHarness island, TestClient who)
    {
        for (var i = 0; i < 20 && who.Snapshot(who.PeerId) is not { Posture: NetworkPosture.SeatedObject }; i++) { who.Wire.Send(new SitOnObjectMessage(Seat.ToString())); await island.PumpAsync(() => who.Snapshot(who.PeerId) is { Posture: NetworkPosture.SeatedObject }, 500); }
        Assert.Equal(NetworkPosture.SeatedObject, who.Snapshot(who.PeerId)?.Posture);
    }

    [Fact]
    public async Task AChairWithAnOldScriptLeavesTheKeysToTheCamera()
    {
        using var island = Island("function on_seat_input(e) chat.say('tecla ' .. e.key) end\nfunction on_sit(e) chat.say('sentou') end");
        await island.StartAsync(); var ana = await island.JoinAsync("Ana");
        await Sit(island, ana); Assert.True(await Hears(island, ana, "sentou"));
        Assert.True(await island.PumpAsync(() => LastControls(ana) is not null, 3000));
        var (id, set) = LastControls(ana)!.Value;
        Assert.Equal(Seat, id); Assert.Equal(SeatControlMode.Camera, set.Mode); Assert.Empty(set.Inputs);
        Key(ana, "W", true); await island.PumpForAsync(400);
        Assert.DoesNotContain(ana.All<ReceiveChatMessage>(), m => m.Message.StartsWith("tecla"));   // a camera key never reaches a script
    }

    [Fact]
    public async Task ACarTakesEveryWalkingKeyForItsScript()
    {
        using var island = Island("""
            seat.setControlMode('VEHICLE_CONTROL')
            function on_seat_input(e) chat.say(e.avatar.name .. ' ' .. e.key .. ' ' .. e.action .. ' ' .. tostring(e.pressed)) end
            function on_chat(e) if e.message == 'modo' then chat.say(seat.getControlMode()) end end
            """);
        await island.StartAsync(); var ana = await island.JoinAsync("Ana"); var bia = await island.JoinAsync("Bia", 1f);
        await Sit(island, ana);
        Assert.True(await island.PumpAsync(() => LastControls(ana) is { Set.Mode: SeatControlMode.Vehicle }, 5000));
        Assert.Equal("ACCELERATE", SeatControls.ActionFor(LastControls(ana)!.Value.Set, "W"));
        Key(ana, "W", true); Assert.True(await Hears(island, ana, "Ana W ACCELERATE true"));
        Key(ana, "S", true); Assert.True(await Hears(island, ana, "Ana S BRAKE true"));
        Key(ana, "A", false); Assert.True(await Hears(island, ana, "Ana A STEER_LEFT false"));
        Key(ana, "D", true); Assert.True(await Hears(island, ana, "Ana D STEER_RIGHT true"));
        Key(bia, "W", true); Key(ana, "X", true); await island.PumpForAsync(400);   // somebody standing beside it, and a key no seat may take: nothing
        Assert.DoesNotContain(ana.All<ReceiveChatMessage>(), m => m.Message.StartsWith("Bia") || m.Message.Contains(" X "));
        // getting up is still the person's
        ana.Wire.Send(new SubmitInputMessage(1, 0, 0, (ushort)InputFlags.Sit));
        Assert.True(await island.PumpAsync(() => bia.Snapshot(ana.PeerId) is { Posture: NetworkPosture.Standing }, 10000));
        var heard = ana.All<ReceiveChatMessage>().Count(); Key(ana, "W", true); await island.PumpForAsync(400);
        Assert.Equal(heard, ana.All<ReceiveChatMessage>().Count());   // stood up: the car hears nothing more
    }

    [Fact]
    public async Task ACustomSeatTakesOnlyItsKeysAndTellsWhoeverSitsWhenItChanges()
    {
        using var island = Island("""
            seat.setControlMode('CUSTOM_CONTROL')
            seat.registerInput('SPACE', 'BUZINA')
            function on_seat_input(e) chat.say(e.key .. ' ' .. e.action) end
            function on_chat(e)
              if e.message == 'mais' then seat.registerInput('W', 'SUBIR'); chat.say('ok') end
              if e.message == 'ruim' then local ok = pcall(seat.registerInput, 'X', 'FUGIR'); chat.say('x ' .. tostring(ok)) end
            end
            """);
        await island.StartAsync(); var ana = await island.JoinAsync("Ana");
        await Sit(island, ana);
        Assert.True(await island.PumpAsync(() => LastControls(ana) is { Set.Mode: SeatControlMode.Custom }, 5000));
        var set = LastControls(ana)!.Value.Set;
        Assert.Equal("BUZINA", SeatControls.ActionFor(set, "UP")); Assert.Null(SeatControls.ActionFor(set, "W"));   // W stays with the camera
        Key(ana, "UP", true); Assert.True(await Hears(island, ana, "UP BUZINA"));
        Key(ana, "W", true); await island.PumpForAsync(300); Assert.DoesNotContain(ana.All<ReceiveChatMessage>(), m => m.Message.StartsWith("W "));
        ana.Wire.Send(new SendChatMessage("mais")); Assert.True(await Hears(island, ana, "ok"));
        Assert.True(await island.PumpAsync(() => LastControls(ana) is { } c && SeatControls.ActionFor(c.Set, "W") == "SUBIR", 3000));   // the seated person learns it at once
        Key(ana, "W", true); Assert.True(await Hears(island, ana, "W SUBIR"));
    }

    [Fact]
    public async Task KeysAreRateLimitedAndAnEndedScriptGivesThemBack()
    {
        using var island = Island("seat.setControlMode('VEHICLE_CONTROL')\nfunction on_seat_input(e) end");
        await island.StartAsync(); var ana = await island.JoinAsync("Ana");
        await Sit(island, ana);
        Assert.True(await island.PumpAsync(() => LastControls(ana) is { Set.Mode: SeatControlMode.Vehicle }, 5000));
        for (var i = 0; i < 60; i++) Key(ana, "W", i % 2 == 0);
        Assert.True(await island.PumpAsync(() => island.Server.ScriptingForTests?.SeatInputsRefused >= 10, 3000), "refused " + island.Server.ScriptingForTests?.SeatInputsRefused);
        island.Server.ScriptingForTests!.ClearSeatControls(new LifeVerse.Scripting.ScriptDefinition(Guid.NewGuid(), Seat, Guid.Empty, "", "", 1));
        Assert.Equal(SeatControlMode.Vehicle, island.Server.ScriptingForTests.ControlsOf(Seat).Mode);   // only the script that chose may give them back
    }

    [Fact]
    public void TheRulesOfTheKeys()
    {
        Assert.True(SeatControls.TryParseMode("vehicle_control", out var m) && m == SeatControlMode.Vehicle);
        Assert.False(SeatControls.TryParseMode("voar", out _));
        Assert.Equal("W", SeatControls.KeyOf("arrow_up")); Assert.Equal("UP", SeatControls.KeyOf("Space")); Assert.Null(SeatControls.KeyOf("X")); Assert.Null(SeatControls.KeyOf("ESC"));
        Assert.False(SeatControls.IsAction("a b")); Assert.False(SeatControls.IsAction(new string('a', 33))); Assert.True(SeatControls.IsAction("STEER_LEFT"));
        var custom = new SeatControlSet(SeatControlMode.Vehicle, new Dictionary<string, string> { ["W"] = "TURBO" });
        Assert.Equal("TURBO", SeatControls.ActionFor(custom, "W")); Assert.Equal("BRAKE", SeatControls.ActionFor(custom, "S"));   // registered beats the mode
        var back = SeatControls.Parse(SeatControls.Json(Seat, custom))!.Value;
        Assert.Equal(Seat, back.ObjectId); Assert.Equal(SeatControlMode.Vehicle, back.Set.Mode); Assert.Equal("TURBO", back.Set.Inputs["W"]); Assert.Equal("STEER_LEFT", back.Set.Inputs["A"]);
        Assert.Null(SeatControls.Parse("{\"operation\":\"script_hud\"}")); Assert.Null(SeatControls.Parse("não é json"));
    }
}
