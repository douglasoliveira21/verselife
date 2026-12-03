using System.Text.Json;
using LifeVerse.Shared.Building;
using LifeVerse.Shared.Networking;

namespace LifeVerse.IslandServer.Core;

/// <summary>Object physics, driven from the tick: keeps the bodies in step with the objects, shoves them with walkers, steps the simulation and tells the players the poses that changed.</summary>
public sealed partial class IslandServer
{
    private const int PosesPerMessage = 40;
    private const double PoseInterval = .1;
    private const float MovedEnough = .004f;

    private IIslandPhysics? _physics;
    private int _physicsObjectsVersion = -1;
    private double _physicsCheck, _poseTimer;
    private readonly Dictionary<int, Dictionary<Guid, (BodyPose Pose, double At)>> _sentTo = new();   // per person: the last pose of each body told to them, and when (the rate depends on the distance)
    private double _physicsClock;
    private const double RestEvery = 3;
    private double _restTimer;
    private IReadOnlyList<BodyPose>? _lastPoses;

    /// <summary>The island is closing: every body goes where it is now (the last poses the simulation gave), asleep or not, so a restart finds the world as it was left.</summary>
    private void NoteAllPosesForClosing()
    {
        if (_scripting is null || _lastPoses is null) return;
        lock (_tickGate) _scripting.NoteRest(_lastPoses, true);
    }

    /// <summary>The physics of this island. Set it before <see cref="StartAsync"/>; with none, objects never move by themselves.</summary>
    public IIslandPhysics? Physics
    {
        get => _physics;
        set { _physics = value; _physicsObjectsVersion = -1; _sentTo.Clear(); }
    }

    private void TickPhysics(float delta)
    {
        if (_physics is null || _scripting is null) return;
        TickGrabs();
        _physicsClock += delta; _physicsCheck += delta;
        if (_physicsCheck >= .5)
        {
            _physicsCheck = 0;
            _physics.SetTerrain(_terrain);
            if (_scripting.ObjectsVersion != _physicsObjectsVersion) { _physicsObjectsVersion = _scripting.ObjectsVersion; _physics.Sync(_scripting.Bodies()); }
        }
        if (_physics.BodyCount == 0) return;
        foreach (var player in _players.Values)
            if (player.Authenticated && !player.State.Seated) _physics.Push(player.State.X, player.State.Y, player.State.Z, player.State.VelocityX, player.State.VelocityZ);
        _physics.Step(Math.Min(delta, 1f / 20f));
        _poseTimer += delta;
        if (_poseTimer < PoseInterval) return;
        _poseTimer = 0;
        _physics.Viewers(_players.Values.Where(x => x.Authenticated).Select(x => (x.State.X, x.State.Y, x.State.Z)).ToList());
        var poses = _physics.Poses();
        _lastPoses = poses;
        foreach (var rested in _scripting.NoteRest(poses, false)) _physics.Rested(rested);   // a body that fell asleep somewhere else is where the object is now
        _restTimer += PoseInterval;
        if (_scripting.RestPending && _restTimer >= RestEvery) { _restTimer = 0; _ = _scripting.FlushRestAsync(_cts.Token); }
        var people = _players.Values.Where(x => x.Authenticated).ToList();
        var alive = new HashSet<Guid>(poses.Select(p => p.Id));
        foreach (var gone in _sentTo.Keys.Where(peer => people.All(x => x.PeerId != peer)).ToList()) _sentTo.Remove(gone);
        foreach (var player in people)
        {
            if (!_sentTo.TryGetValue(player.PeerId, out var seen)) _sentTo[player.PeerId] = seen = new Dictionary<Guid, (BodyPose, double)>();
            var changed = new List<BodyPose>();
            foreach (var pose in poses)
            {
                if (seen.TryGetValue(pose.Id, out var sent))
                {
                    if (pose.Asleep && sent.Pose.Asleep) continue;
                    if (!pose.Asleep && !sent.Pose.Asleep && Moved(sent.Pose, pose) < MovedEnough && RotationDelta(sent.Pose, pose) < .01f) continue;
                    // falling asleep goes at once (the client must end up where it stopped); a body in motion goes as often as its distance from this person deserves
                    if (!pose.Asleep && !sent.Pose.Asleep && _physicsClock - sent.At < PhysicsLod.IntervalAt(DistanceTo(player, pose)) - 1e-6) continue;
                }
                seen[pose.Id] = (pose, _physicsClock); changed.Add(pose);
            }
            if (seen.Count > poses.Count) foreach (var gone in seen.Keys.Where(id => !alive.Contains(id)).ToList()) seen.Remove(gone);
            foreach (var message in PoseMessages(changed)) _wire.Send(player.PeerId, new LifeVerse.Wire.BuildOperationAppliedMessage(message));
        }
    }

    private static float DistanceTo(Player player, BodyPose pose)
    {
        float dx = player.State.X - pose.X, dy = player.State.Y - pose.Y, dz = player.State.Z - pose.Z;
        return MathF.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    private static float Moved(BodyPose a, BodyPose b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) + (a.Z - b.Z) * (a.Z - b.Z));

    /// <summary>The angle between two orientations, in radians.</summary>
    private static float RotationDelta(BodyPose a, BodyPose b)
    {
        var dot = Math.Abs(a.QX * b.QX + a.QY * b.QY + a.QZ * b.QZ + a.QW * b.QW);
        return 2f * MathF.Acos(Math.Min(1f, dot));
    }

    private static float Round(float value) => MathF.Round(value, 3);

    private static IEnumerable<string> PoseMessages(IReadOnlyList<BodyPose> poses)
    {
        for (var start = 0; start < poses.Count; start += PosesPerMessage)
            yield return JsonSerializer.Serialize(new
            {
                operation = "physics",
                bodies = poses.Skip(start).Take(PosesPerMessage).Select(p => new { id = p.Id, p = new[] { Round(p.X), Round(p.Y), Round(p.Z) }, q = new[] { Round(p.QX), Round(p.QY), Round(p.QZ), Round(p.QW) }, asleep = p.Asleep }),
            });
    }

    /// <summary>The pose of every body, as messages for somebody who has just arrived.</summary>
    private void SendPhysicsState(int peerId)
    {
        if (_physics is null || _physics.BodyCount == 0) return;
        var all = _physics.Poses(); var seen = _sentTo[peerId] = new Dictionary<Guid, (BodyPose, double)>(); foreach (var pose in all) seen[pose.Id] = (pose, _physicsClock);
        foreach (var message in PoseMessages(all)) _wire.Send(peerId, new LifeVerse.Wire.BuildOperationAppliedMessage(message));
    }
}

