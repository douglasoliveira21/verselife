using LifeVerse.Shared.Building;
using LifeVerse.Shared.Networking;
using LifeVerse.Wire;

namespace LifeVerse.IslandServer.Tests;

/// <summary>What the island decides and everybody sees: sitting on objects, the way the body faces and crouching.</summary>
public sealed class SeatAndPostureTests
{
    private static readonly Guid Bench = Guid.NewGuid();

    private static IslandHarness Island(int seats)
    {
        var island = new IslandHarness();
        // an object 1 m wide at x = 3, with its places 0.4 m over its bottom
        var physics = SeatRules.Write("{\"collision\":false}", new SeatSettings(seats, .4f));
        island.Api.ContentJson = FakeApi.Content(Bench, "banco", 3f, 0f, "-- nada", physics: physics);
        return island;
    }

    private static async Task<PlayerSnapshot> Sees(IslandHarness island, TestClient who, int peer, Func<PlayerSnapshot, bool> until)
    {
        Assert.True(await island.PumpAsync(() => who.Snapshot(peer) is { } s && until(s)), "never seen: " + who.Snapshot(peer));
        return who.Snapshot(peer)!.Value;
    }

    [Fact]
    public async Task AnObjectCreatedDuringTheGameCanBeSatOnAtOnce()
    {
        // the island must learn of an object the moment the platform accepts it (not at the next re-read), or nobody can sit on it, bump into it or script it
        using var island = new IslandHarness(); await island.StartAsync();
        var ana = await island.JoinAsync("Ana"); var bia = await island.JoinAsync("Bia", 1f); var made = Guid.NewGuid();
        var physics = SeatRules.Write("{\"collision\":false}", new SeatSettings(1, .4f));
        island.Api.BuildAnswer = _ => (200, System.Text.Json.JsonSerializer.Serialize(new { operation = "create", objectId = made, objectState = new { id = made, ownerUserId = Guid.NewGuid(), name = "banco novo", primitiveType = "cube", physicsJson = physics, positionX = 3f, positionY = 0f, positionZ = 0f, scaleX = 1f, scaleY = 1f, scaleZ = 1f, revision = 1 } }));
        ana.Wire.Send(new SubmitBuildOperationMessage("{\"operation\":\"create\",\"expectedRevision\":0,\"object\":{\"primitiveType\":\"cube\",\"positionX\":3,\"positionY\":0,\"positionZ\":0,\"rotationX\":0,\"rotationY\":0,\"rotationZ\":0,\"scaleX\":1,\"scaleY\":1,\"scaleZ\":1}}"));
        Assert.True(await island.PumpAsync(() => bia.All<BuildOperationAppliedMessage>().Any(m => m.OperationJson.Contains(made.ToString()))));
        ana.Wire.Send(new SitOnObjectMessage(made.ToString()));
        var seated = await Sees(island, bia, ana.PeerId, s => s.Posture == NetworkPosture.SeatedObject);
        Assert.Equal(3f, seated.X, 2);
    }

    [Fact]
    public async Task SomebodyElseSeesAPersonSitOnAnObjectAndGetUp()
    {
        using var island = Island(1); await island.StartAsync();
        var ana = await island.JoinAsync("Ana"); var bia = await island.JoinAsync("Bia", 1f);
        var before = await Sees(island, bia, ana.PeerId, s => s.Posture == NetworkPosture.Standing);
        ana.Wire.Send(new SitOnObjectMessage(Bench.ToString()));
        var seated = await Sees(island, bia, ana.PeerId, s => s.Posture == NetworkPosture.SeatedObject);
        Assert.Equal(NetworkMotionState.Sit, seated.Motion);
        Assert.Equal(3f, seated.X, 2); Assert.Equal(-.1f, seated.Y, 2);   // the bench spans -0.5..0.5 m; its places are 0.4 m over the bottom
        Assert.Equal(MathF.PI, MathF.Abs(seated.Yaw), 2);

        // the place is taken
        bia.Wire.Send(new SitOnObjectMessage(Bench.ToString()));
        Assert.True(await island.PumpAsync(() => bia.All<SeatRejectedMessage>().Any(r => r.Code == "occupied")));

        // the sit key gets up, back where Ana was
        ana.Wire.Send(new SubmitInputMessage(1, 0, 0, (ushort)InputFlags.Sit));
        var up = await Sees(island, bia, ana.PeerId, s => s.Posture == NetworkPosture.Standing);
        Assert.Equal(before.X, up.X, 1); Assert.Equal(before.Z, up.Z, 1);

        // and the place is free again
        bia.Wire.Send(new SitOnObjectMessage(Bench.ToString()));
        await Sees(island, ana, bia.PeerId, s => s.Posture == NetworkPosture.SeatedObject);
    }

    [Fact]
    public async Task ABenchTakesOnePersonPerPlaceAndSomebodyArrivingLaterSeesThemSeated()
    {
        using var island = Island(2); await island.StartAsync();
        var ana = await island.JoinAsync("Ana"); var bia = await island.JoinAsync("Bia", 1f);
        ana.Wire.Send(new SitOnObjectMessage(Bench.ToString())); bia.Wire.Send(new SitOnObjectMessage(Bench.ToString()));
        var late = await island.JoinAsync("Cris", 2f);
        var first = await Sees(island, late, ana.PeerId, s => s.Posture == NetworkPosture.SeatedObject);
        var second = await Sees(island, late, bia.PeerId, s => s.Posture == NetworkPosture.SeatedObject);
        Assert.Equal(.5f, MathF.Abs(first.X - second.X), 2);   // two places, half the width of the object apart
        late.Wire.Send(new SitOnObjectMessage(Bench.ToString()));
        Assert.True(await island.PumpAsync(() => late.All<SeatRejectedMessage>().Any(r => r.Code == "occupied")));
    }

    [Fact]
    public async Task SeatsOutOfReachOrThatDoNotExistAreRefused()
    {
        using var island = Island(1); await island.StartAsync();
        var far = await island.JoinAsync("Longe", 40f);
        far.Wire.Send(new SitOnObjectMessage(Bench.ToString()));
        Assert.True(await island.PumpAsync(() => far.All<SeatRejectedMessage>().Any(r => r.Code == "too_far")));
        far.Wire.Send(new SitOnObjectMessage(Guid.NewGuid().ToString()));
        Assert.True(await island.PumpAsync(() => far.All<SeatRejectedMessage>().Any(r => r.Code == "not_found")));
        far.Wire.Send(new SitOnObjectMessage("lixo"));
        Assert.True(await island.PumpAsync(() => far.All<SeatRejectedMessage>().Count(r => r.Code == "not_found") >= 2));
    }

    [Fact]
    public async Task TheOthersSeeWhereTheBodyFacesAndWhoIsCrouching()
    {
        using var island = new IslandHarness(); await island.StartAsync();
        var ana = await island.JoinAsync("Ana"); var bia = await island.JoinAsync("Bia", 1f);
        // walking toward -Z while facing +X: going sideways
        for (uint s = 1; s <= 30; s++) { ana.Wire.Send(new SubmitInputMessage(s, 0, -1, (ushort)InputFlags.None, MathF.PI / 2f)); await island.PumpForAsync(16); }
        var sideways = await Sees(island, bia, ana.PeerId, s => s.Motion == NetworkMotionState.Walk);
        Assert.Equal(MathF.PI / 2f, sideways.Yaw, 2);
        Assert.True(sideways.VelocityZ < -1f);
        // crouching, held
        for (uint s = 31; s <= 80; s++) { ana.Wire.Send(new SubmitInputMessage(s, 0, -1, (ushort)(InputFlags.Crouch | InputFlags.Run), 0f)); await island.PumpForAsync(16); }
        var crouched = await Sees(island, bia, ana.PeerId, s => s.Posture == NetworkPosture.Crouching);
        Assert.InRange(MathF.Abs(crouched.VelocityZ), 0f, AuthoritativeMovement.CrouchSpeed + .05f);
        ana.Wire.Send(new SubmitInputMessage(81, 0, 0, 0));
        await Sees(island, bia, ana.PeerId, s => s.Posture == NetworkPosture.Standing);
    }

    [Fact]
    public async Task AGameOfTheProtocolBeforeIsToldWhichOneTheIslandNeeds()
    {
        using var island = new IslandHarness(); await island.StartAsync();
        var admission = island.Api.Issue("Antiga");
        var old = island.Connect(); await island.PumpAsync(() => old.Wire.IsConnected);
        old.Wire.Send(new AuthenticateMessage(island.Api.TokenOf(admission), 13));   // since protocol 14 (animations of the inventory played in the world) a game of 13 is the old one
        Assert.True(await island.PumpAsync(() => old.All<ProtocolRejectedMessage>().Count > 0));
        Assert.Equal(14, old.Last<ProtocolRejectedMessage>()!.ServerVersion);
    }
}
