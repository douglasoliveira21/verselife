using System.Numerics;
using LifeVerse.Shared.Building;
using LifeVerse.Shared.Networking;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>Crouching under things and the seats of objects, as the island and the game compute them.</summary>
public sealed class CrouchAndSeatTests
{
    private const float Dt = 1f / 60f;

    // a table top between 1.35 m and 1.55 m over the ground, from x = 2 to x = 6
    private static ObstacleField Table()
    {
        var field = new ObstacleField();
        field.Set(Guid.NewGuid(), ObstacleField.For("cube", new Vector3(4f, 1.45f, 0f), Vector3.Zero, new Vector3(4f, .2f, 4f)));
        return field;
    }

    private static NetworkMotionState Walk(AuthoritativePlayerState state, ObstacleField? field, float seconds, float x, InputFlags flags)
    {
        var motion = NetworkMotionState.Idle;
        for (var i = 0; i < (int)(seconds / Dt); i++) motion = AuthoritativeMovement.Step(state, new MovementInput((uint)i, x, 0f, flags), Dt, null, float.NegativeInfinity, float.PositiveInfinity, field);
        return motion;
    }

    [Fact]
    public void CrouchingIsSlowerAndRunningDoesNotSpeedItUp()
    {
        var state = new AuthoritativePlayerState();
        var motion = Walk(state, null, 2f, 1f, InputFlags.Crouch | InputFlags.Run);
        Assert.True(state.Crouching);
        Assert.Equal(NetworkMotionState.Walk, motion);
        Assert.Equal(AuthoritativeMovement.CrouchSpeed, state.VelocityX, 3);
        Walk(state, null, .5f, 0f, InputFlags.None);
        Assert.False(state.Crouching);
    }

    [Fact]
    public void ATableStopsAStandingPersonAndLetsACrouchedOneUnder()
    {
        var standing = new AuthoritativePlayerState();
        Walk(standing, Table(), 3f, 1f, InputFlags.None);
        Assert.True(standing.X < 1.7f, "stopped at the edge: " + standing.X);
        var crouched = new AuthoritativePlayerState();
        Walk(crouched, Table(), 3f, 1f, InputFlags.Crouch);
        Assert.True(crouched.X > 3.5f, "under the table: " + crouched.X);
        Assert.Equal(0f, crouched.Y, 3);
    }

    [Fact]
    public void NobodyStandsUpOrJumpsWhileSomethingIsOverTheHead()
    {
        var field = Table(); var state = new AuthoritativePlayerState();
        Walk(state, field, 3f, 1f, InputFlags.Crouch);
        Walk(state, field, .5f, 0f, InputFlags.None);
        Assert.True(state.Crouching, "the key is up but the table is over the head");
        Walk(state, field, .3f, 0f, InputFlags.Jump);
        Assert.Equal(0f, state.Y, 3);
        Assert.True(state.Crouching);
        // walking out, still without the key: up as soon as there is room
        Walk(state, field, 4f, -1f, InputFlags.None);
        Assert.False(state.Crouching);
        Assert.True(state.X < 1.6f);
    }

    [Fact]
    public void AWallBesideThePersonIsNotACeiling()
    {
        var field = new ObstacleField();
        field.Set(Guid.NewGuid(), ObstacleField.For("cube", new Vector3(1f, 1.5f, 0f), Vector3.Zero, new Vector3(.4f, 3f, 4f)));
        var state = new AuthoritativePlayerState();
        Walk(state, field, 1f, 1f, InputFlags.Crouch);   // pressed against it
        Walk(state, field, .2f, 1f, InputFlags.None);
        Assert.False(state.Crouching);
    }

    [Fact]
    public void FlyingAndSittingEndTheCrouch()
    {
        var state = new AuthoritativePlayerState();
        Walk(state, null, .2f, 0f, InputFlags.Crouch);
        AuthoritativeMovement.Step(state, new MovementInput(1, 0, 0, InputFlags.Fly | InputFlags.Crouch), Dt);
        Assert.False(state.Crouching);
        var seated = new AuthoritativePlayerState();
        Walk(seated, null, .2f, 0f, InputFlags.Crouch);
        AuthoritativeMovement.Step(seated, new MovementInput(1, 0, 0, InputFlags.Sit | InputFlags.Crouch), Dt);
        Assert.True(seated.Seated);
        Assert.False(seated.Crouching);
    }

    [Fact]
    public void WithoutADefinitionThePersonSitsOnTopOfTheObject()
    {
        var pose = Assert.Single(SeatRules.Poses(new Vector3(3f, 1f, -2f), Vector3.Zero, new Vector3(2f, .5f, 1f), "{}", 1.2f));
        Assert.Equal(3f, pose.X, 3); Assert.Equal(1.25f, pose.Y, 3); Assert.Equal(-2f, pose.Z, 3); Assert.Equal(1.2f, pose.Yaw, 3);
    }

    [Fact]
    public void SeatsAreSpreadAlongTheBenchAndTurnWithIt()
    {
        var physics = SeatRules.Write("{\"collision\":true}", new SeatSettings(3, .4f, .1f, 0));
        Assert.Contains("\"collision\":true", physics);
        var poses = SeatRules.Poses(new Vector3(0f, .5f, 0f), Vector3.Zero, new Vector3(1.8f, 1f, .6f), physics, 0f);
        Assert.Equal(3, poses.Count);
        Assert.Equal(new[] { -.6f, 0f, .6f }, poses.Select(p => MathF.Round(p.X, 2)).ToArray());
        Assert.All(poses, p => { Assert.Equal(.4f, p.Y, 3); Assert.Equal(.1f, p.Z, 3); Assert.Equal(MathF.PI, MathF.Abs(p.Yaw), 3); });   // facing +Z of the world, which the snapshots call half a turn
        var turned = SeatRules.Poses(new Vector3(0f, .5f, 0f), new Vector3(0f, 90f, 0f), new Vector3(1.8f, 1f, .6f), physics, 0f);
        Assert.Equal(MathF.PI / 2f, turned[1].Yaw, 3);   // now facing +X
        Assert.Equal(.1f, turned[1].X, 3);
        Assert.True(MathF.Abs(turned[0].Z - turned[2].Z) > 1f && MathF.Abs(turned[0].X - turned[2].X) < .01f);
    }

    [Fact]
    public void SeatValuesAreBroughtWithinLimitsAndCanBeTakenAway()
    {
        var read = SeatRules.Read("{\"seat\":{\"count\":99,\"height\":-3,\"forward\":100,\"facing\":130}}")!;
        Assert.Equal(new SeatSettings(SeatRules.MaxSeats, SeatRules.MinHeight, SeatRules.MaxForward, 90), read);
        Assert.Null(SeatRules.Read("{}"));
        Assert.Null(SeatRules.Read("not json"));
        Assert.Null(SeatRules.Read(SeatRules.Write(SeatRules.Write(null, new SeatSettings()), null)));
        Assert.Null(PhysicsRules.Validate(SeatRules.Write(null, new SeatSettings(2))));
        Assert.NotNull(SeatRules.Read(PhysicsRules.Write(SeatRules.Write(null, new SeatSettings(2)), new PhysicsSettings(Collision: false))));
    }

    [Fact]
    public void ThePostureAndTheNewKeyTravelInSnapshotsAndInputs()
    {
        var bytes = SnapshotCodec.Encode(9, [new PlayerSnapshot(1, 0, 0, 0, 0, 0, 0, .5f, NetworkMotionState.Sit, 3, NetworkPosture.SeatedObject)]);
        Assert.True(SnapshotCodec.TryDecode(bytes, out var snapshot));
        Assert.Equal(NetworkPosture.SeatedObject, snapshot.Players[0].Posture);
        bytes[bytes.Length - 5] = 200;   // the posture byte, before the four of the acknowledged input
        Assert.False(SnapshotCodec.TryDecode(bytes, out _));
        Assert.Equal(256, (int)InputFlags.Crouch);
    }
}
