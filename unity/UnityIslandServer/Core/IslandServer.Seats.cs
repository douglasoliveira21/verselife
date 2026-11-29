using LifeVerse.Shared.Building;
using LifeVerse.Shared.Networking;
using LifeVerse.Wire;

namespace LifeVerse.IslandServer.Core;

/// <summary>
/// Sitting on objects, the way the body faces and the posture everybody is told about. The island decides: a person asks for an object, takes the nearest free place of it, is moved there and everybody sees
/// them there; getting up (the sit key, a teleport, the object going away) puts them back where they were.
/// </summary>
public sealed partial class IslandServer
{
    private sealed record Seat(Guid Object, int Index, float Yaw, float BackX, float BackY, float BackZ);

    private void OnSitOnObject(Player player, string objectId)
    {
        void Refuse(string code) => _wire.Send(player.PeerId, new SeatRejectedMessage(code));
        var state = player.State;
        if (player.Seat is not null || state.Seated || state.Flying || state.Swimming || _fleet.VehicleOf(player.PeerId) is not null) { Refuse("not_possible"); return; }
        if (!Guid.TryParse(objectId, out var id) || _scripting is null || !_scripting.TryGetSeatObject(id, out var thing)) { Refuse("not_found"); return; }
        var poses = SeatRules.Poses(thing.Position, thing.Rotation, thing.Scale, thing.PhysicsJson, player.Facing);
        var best = -1; var bestDistance = SeatRules.Reach * SeatRules.Reach; var near = false;
        for (var i = 0; i < poses.Count; i++)
        {
            var dx = poses[i].X - state.X; var dz = poses[i].Z - state.Z; var distance = dx * dx + dz * dz;
            if (distance > SeatRules.Reach * SeatRules.Reach || Math.Abs(poses[i].Y - state.Y) > SeatRules.Reach) continue;
            near = true;
            if (!Taken(id, i, player) && distance <= bestDistance) { best = i; bestDistance = distance; }
        }
        if (best < 0) { Refuse(near ? "occupied" : "too_far"); return; }
        var pose = poses[best];
        player.Seat = new Seat(id, best, pose.Yaw, state.X, state.Y, state.Z);
        state.Seated = true; state.Crouching = false; Pin(player, pose);
        _log.Write("seat_taken", new { player.PeerId, objectId = id, place = best });
    }

    private bool Taken(Guid thing, int index, Player asking) =>
        _players.Values.Concat(_suspended.Values.Select(s => s.Player)).Any(p => !ReferenceEquals(p, asking) && p.AvatarId != asking.AvatarId && p.Seat is { } seat && seat.Object == thing && seat.Index == index);

    private void Pin(Player player, SeatPose pose)
    {
        var state = player.State;
        state.X = pose.X; state.Y = pose.Y; state.Z = pose.Z; state.VelocityX = state.VelocityY = state.VelocityZ = 0;
        player.Facing = pose.Yaw; player.Motion = NetworkMotionState.Sit;
    }

    /// <summary>After a step of the movement: whoever sits on an object stays with it (it may have been moved); whoever got up, or lost the object, goes back to where they were.</summary>
    private void KeepSeat(Player player)
    {
        if (player.Seat is not { } seat) return;
        if (player.State.Seated && _scripting is not null && _scripting.TryGetSeatObject(seat.Object, out var thing))
        {
            var poses = SeatRules.Poses(thing.Position, thing.Rotation, thing.Scale, thing.PhysicsJson, seat.Yaw);
            if (seat.Index < poses.Count) { Pin(player, poses[seat.Index]); player.Seat = seat with { Yaw = poses[seat.Index].Yaw }; return; }
        }
        StandFromSeat(player);
    }

    private void StandFromSeat(Player player)
    {
        if (player.Seat is not { } seat) return;
        player.Seat = null; var state = player.State; state.Seated = false;
        state.X = seat.BackX; state.Z = seat.BackZ; state.VelocityX = state.VelocityY = state.VelocityZ = 0;
        state.Y = Math.Max(seat.BackY, _terrain.SampleHeight(state.X, state.Z) + AuthoritativeMovement.GroundOffset);
        _scripting?.Obstacles.Resolve(state);   // something may have been built where they stood
        player.Motion = NetworkMotionState.Idle;
    }

    /// <summary>The body faces what the person's game says; without that (older inputs, tests) the way it walks, kept when it stops.</summary>
    private static void UpdateFacing(Player player)
    {
        if (player.Seat is not null) return;
        var wanted = player.LatestInput.Facing;
        if (wanted >= -2f * MathF.PI && wanted <= 2f * MathF.PI) { player.Facing = wanted; return; }
        var state = player.State;
        if (state.VelocityX * state.VelocityX + state.VelocityZ * state.VelocityZ > .09f) player.Facing = MathF.Atan2(state.VelocityX, -state.VelocityZ);
    }

    private NetworkPosture PostureOf(Player player) =>
        _fleet.VehicleOf(player.PeerId) is not null ? NetworkPosture.Driving
        : player.Seat is not null ? NetworkPosture.SeatedObject
        : player.State.Seated ? NetworkPosture.SeatedGround
        : player.State.Crouching ? NetworkPosture.Crouching
        : NetworkPosture.Standing;
}
