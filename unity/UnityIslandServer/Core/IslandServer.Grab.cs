using System.Numerics;
using LifeVerse.Scripting;
using LifeVerse.Shared.Building;

namespace LifeVerse.IslandServer.Core;

/// <summary>
/// The hand: a person takes a physical object ("grab"), carries it where they point ("hold", about ten times a second), lets go ("drop") or throws it ("throw"). It travels in the build-operation message
/// (no new wire message), but the island answers it itself: the API is not asked, since nothing is saved until the object comes to rest (Phase 4). Only the island simulates, so only it decides: who may
/// (the owner of the object, or an island editor), how far, how heavy, where the object may be carried and how fast it is thrown. One object per hand, one hand per object, and it is let go when
/// the person stops answering, sits down or leaves.
/// </summary>
public sealed partial class IslandServer
{
    private sealed record Held(Guid Id, double LastSeen);
    private readonly Dictionary<int, Held> _held = new();

    private static Vector3 Point(float[]? values) => values is { Length: 3 } ? new Vector3(values[0], values[1], values[2]) : new Vector3(float.NaN);

    private void HandleGrab(Player actor, BuildCommand command)
    {
        if (_physics is null || _scripting is null) { BuildRejected(actor, "grab_unavailable"); return; }
        var feet = new Vector3(actor.State.X, actor.State.Y, actor.State.Z);
        switch (command.Operation)
        {
            case "grab":
            {
                if (command.ObjectId is not { } id) { BuildRejected(actor, "invalid_operation"); return; }
                DropHeld(actor.PeerId);
                if (_held.Values.Any(h => h.Id == id)) { BuildRejected(actor, "grab_taken"); return; }
                if (actor.State.Seated || _scripting.GetObject(id) is not { } thing || (thing.OwnerUserId != actor.UserId && !actor.CanEditTerrain)) { BuildRejected(actor, "grab_denied"); return; }
                var pose = _lastPoses?.Where(p => p.Id == id).Cast<BodyPose?>().FirstOrDefault();   // a pose of every body and every part of a link set
                if (pose is not { } where) { BuildRejected(actor, "grab_denied"); return; }
                if (Vector3.Distance(new Vector3(where.X, where.Y, where.Z), feet + new Vector3(0, GrabRules.ChestHeight, 0)) > GrabRules.Reach) { BuildRejected(actor, "grab_far"); return; }
                if (!_physics.Hold(id, new Vec3(where.X, where.Y, where.Z), GrabRules.MaxMass)) { BuildRejected(actor, "grab_heavy"); return; } // not a body, not movable, or too heavy
                _held[actor.PeerId] = new Held(id, _time);
                return;
            }
            case "hold":
                if (!_held.TryGetValue(actor.PeerId, out var holding)) return;
                var target = GrabRules.ClampTarget(feet, Point(command.Point));
                if (_physics.Hold(holding.Id, new Vec3(target.X, target.Y, target.Z), GrabRules.MaxMass)) _held[actor.PeerId] = holding with { LastSeen = _time }; else DropHeld(actor.PeerId);
                return;
            case "drop": DropHeld(actor.PeerId); return;
            case "throw":
            {
                if (!_held.TryGetValue(actor.PeerId, out var thrown)) return;
                DropHeld(actor.PeerId);
                var velocity = GrabRules.ThrowVelocity(Point(command.Direction), command.Speed);
                if (velocity != Vector3.Zero) _physics.Apply(thrown.Id, "velocity", new Vec3(velocity.X, velocity.Y, velocity.Z));
                return;
            }
        }
    }

    private void DropHeld(int peerId)
    {
        if (!_held.Remove(peerId, out var held)) return;
        _physics?.Release(held.Id);
    }

    /// <summary>A hand whose person stopped answering, sat down or left lets go.</summary>
    private void TickGrabs()
    {
        if (_held.Count == 0) return;
        foreach (var (peer, held) in _held.ToList())
            if (!_players.TryGetValue(peer, out var player) || !player.Authenticated || player.State.Seated || _time - held.LastSeen > GrabRules.Timeout) DropHeld(peer);
    }
}
