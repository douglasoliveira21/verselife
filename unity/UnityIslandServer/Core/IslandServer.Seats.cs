using LifeVerse.Shared.Building;
using LifeVerse.Shared.Networking;
using LifeVerse.Wire;

namespace LifeVerse.IslandServer.Core;

/// <summary>
/// Sitting on objects, the way the body faces and the posture everybody is told about. The island decides: a person asks for an object (or a script of the object asks for them: avatar.sit),
/// takes the nearest free place of it, is moved there and everybody sees them there; getting up (the sit key or the "Levantar" button, a script, a teleport, leaving, the object going away)
/// puts them back where they were, or beside the seat when it moved away, never inside something. Every way in and out goes through <see cref="TrySeat"/> and <see cref="StandFromSeat"/>, which tell
/// the object's scripts (on_sit, on_stand).
/// </summary>
public sealed partial class IslandServer
{
    private sealed record Seat(Guid Object, int Index, float Yaw, float BackX, float BackY, float BackZ);

    private void OnSitOnObject(Player player, string objectId)
    {
        var refused = Guid.TryParse(objectId, out var id) ? TrySeat(player, id, "asked") : "not_found";
        if (refused is not null) _wire.Send(player.PeerId, new SeatRejectedMessage(refused));
    }

    /// <summary>Puts a person on a place of an object: null when they sat, else why not (not_possible, not_found, occupied, too_far). <paramref name="reason"/> is what the object's scripts hear (asked, script).</summary>
    private string? TrySeat(Player player, Guid id, string reason)
    {
        var state = player.State;
        if (player.Seat is not null || state.Seated || state.Flying || state.Swimming || _fleet.VehicleOf(player.PeerId) is not null) return "not_possible";
        if (_scripting is null || !_scripting.TryGetSeatObject(id, out var thing)) return "not_found";
        var poses = SeatRules.Poses(thing.Position, thing.Rotation, thing.Scale, thing.PhysicsJson, player.Facing);
        var best = -1; var bestDistance = SeatRules.Reach * SeatRules.Reach; var near = false;
        for (var i = 0; i < poses.Count; i++)
        {
            var dx = poses[i].X - state.X; var dz = poses[i].Z - state.Z; var distance = dx * dx + dz * dz;
            if (distance > SeatRules.Reach * SeatRules.Reach || Math.Abs(poses[i].Y - state.Y) > SeatRules.Reach) continue;
            near = true;
            if (!Taken(id, i, player) && distance <= bestDistance) { best = i; bestDistance = distance; }
        }
        if (best < 0) return near ? "occupied" : "too_far";
        var pose = poses[best];
        player.Seat = new Seat(id, best, pose.Yaw, state.X, state.Y, state.Z);
        state.Seated = true; state.Crouching = false; Pin(player, pose);
        _log.Write("seat_taken", new { player.PeerId, objectId = id, place = best, reason });
        _scripting?.SeatChanged(id, PresenceOf(player), true, reason);
        return null;
    }

    /// <summary>A script of an object seats an avatar on it (avatar.sit). The person sees the "Levantar" button like any seat.</summary>
    private string? SeatByScript(Guid objectId, Guid avatarId) =>
        _players.Values.FirstOrDefault(p => p.Authenticated && p.AvatarId == avatarId) is { } player ? TrySeat(player, objectId, "script") : "not_here";

    /// <summary>A script of an object gets up an avatar seated on it (avatar.stand). False when they sit somewhere else.</summary>
    private bool StandByScript(Guid objectId, Guid avatarId)
    {
        if (_players.Values.FirstOrDefault(p => p.Authenticated && p.AvatarId == avatarId) is not { Seat: { } seat } player || seat.Object != objectId) return false;
        StandFromSeat(player, "script"); return true;
    }

    private IReadOnlyList<Guid> SittersOf(Guid objectId) => _players.Values.Where(p => p.Authenticated && p.Seat?.Object == objectId).Select(p => p.AvatarId).ToList();
    private Guid? SeatOfAvatar(Guid avatarId) => _players.Values.FirstOrDefault(p => p.Authenticated && p.AvatarId == avatarId)?.Seat?.Object;

    /// <summary>Leaves the seat without putting the person anywhere (a teleport or a push out of closed land already put them somewhere): the object's scripts are told.</summary>
    private void LeaveSeat(Player player, string reason)
    {
        if (player.Seat is not { } seat) return;
        player.Seat = null; _scripting?.SeatChanged(seat.Object, PresenceOf(player), false, reason);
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
            StandFromSeat(player, "removed"); return;   // the builder took that place away
        }
        StandFromSeat(player, player.State.Seated ? "removed" : "stood");
    }

    /// <summary>How far the seat may have gone from where the person sat down before they get up beside it instead (metres along the ground), and how far in front of it.</summary>
    public const float BackRange = 3f, BesideSeat = .8f;

    private void StandFromSeat(Player player, string reason)
    {
        if (player.Seat is not { } seat) return;
        var at = player.State; var seatX = at.X; var seatY = at.Y; var seatZ = at.Z; var yaw = seat.Yaw;
        player.Seat = null; var state = player.State; state.Seated = false;
        var (x, y, z) = StandSpot(seat, seatX, seatY, seatZ, yaw);
        state.X = x; state.Z = z; state.VelocityX = state.VelocityY = state.VelocityZ = 0;
        state.Y = Math.Max(y, _terrain.SampleHeight(state.X, state.Z) + AuthoritativeMovement.GroundOffset);
        _scripting?.Obstacles.Resolve(state);   // something may have been built where they stood: the nearest free spot
        state.Y = Math.Max(state.Y, _terrain.SampleHeight(state.X, state.Z) + AuthoritativeMovement.GroundOffset);
        player.Motion = NetworkMotionState.Idle;
        _log.Write("seat_left", new { player.PeerId, objectId = seat.Object, reason });
        _scripting?.SeatChanged(seat.Object, PresenceOf(player), false, reason);
    }

    /// <summary>
    /// Where a person gets up: where they stood before sitting; but when the seat has moved more than <see cref="BackRange"/> from there (a seat carried away, a script that sat them from a distance),
    /// in front of the seat, on the ground. Obstacles are resolved after.
    /// </summary>
    public static (float X, float Y, float Z) StandSpot(float backX, float backY, float backZ, float seatX, float seatY, float seatZ, float yaw)
    {
        var dx = seatX - backX; var dz = seatZ - backZ;
        if (dx * dx + dz * dz <= BackRange * BackRange) return (backX, backY, backZ);
        return (seatX + MathF.Sin(yaw) * BesideSeat, seatY, seatZ - MathF.Cos(yaw) * BesideSeat);   // forward is (sin, 0, -cos)
    }

    private static (float X, float Y, float Z) StandSpot(Seat seat, float seatX, float seatY, float seatZ, float yaw) => StandSpot(seat.BackX, seat.BackY, seat.BackZ, seatX, seatY, seatZ, yaw);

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
