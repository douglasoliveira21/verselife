using System.Net.Http.Json;
using System.Text.Json;
using LifeVerse.IslandServer.Core;
using LifeVerse.Shared.Building;
using LifeVerse.Scripting;

namespace LifeVerse.IslandServer.Scripts;

/// <summary>
/// Where the physical objects come to rest is kept: the simulation only lives on the island server, so once a body sleeps (or the island closes) its pose is sent to the API and becomes the object's
/// position. The cache is changed at once so the walls and the simulation agree, and the API is told in batches; what it could not take stays pending and is tried again.
/// </summary>
public sealed partial class IslandScripting
{
    /// <summary>A body that moved less than this (metres) and turned less than this (radians) is where the object already is.</summary>
    public const float RestMoved = .01f, RestTurned = .01f;
    private const int RestBatch = 100;

    private readonly Dictionary<Guid, RestPose> _restPending = [];
    private bool _restSending;

    private readonly record struct RestPose(float X, float Y, float Z, float Rx, float Ry, float Rz);

    /// <summary>Whether a pose is waiting to be sent.</summary>
    public bool RestPending => _restPending.Count > 0;

    /// <summary>
    /// The poses (at rest, or all of them when <paramref name="includeAwake"/>) that differ from where the object is kept. They are queued for the API and the cached objects follow them.
    /// Returns the ones queued, so the simulation can take them as its new "where it was put".
    /// </summary>
    public IReadOnlyList<BodyPose> NoteRest(IReadOnlyList<BodyPose> poses, bool includeAwake)
    {
        List<BodyPose>? noted = null;
        foreach (var pose in poses)
        {
            if (!includeAwake && !pose.Asleep) continue;
            if (!_objects.TryGetValue(pose.Id, out var o)) continue;
            var dx = pose.X - o.Position.X; var dy = pose.Y - o.Position.Y; var dz = pose.Z - o.Position.Z;
            var turned = PoseMath.Between(PoseMath.FromEuler(o.Rotation.X, o.Rotation.Y, o.Rotation.Z), (pose.QX, pose.QY, pose.QZ, pose.QW));
            if (MathF.Sqrt(dx * dx + dy * dy + dz * dz) < RestMoved && turned < RestTurned) continue;
            var (rx, ry, rz) = PoseMath.ToEuler(pose.QX, pose.QY, pose.QZ, pose.QW);
            _restPending[pose.Id] = new RestPose(pose.X, pose.Y, pose.Z, rx, ry, rz);
            o.Position = new Vec3(pose.X, pose.Y, pose.Z); o.Rotation = new Vec3(rx, ry, rz); UpdateObstacle(o);
            (noted ??= []).Add(pose);
        }
        return noted ?? (IReadOnlyList<BodyPose>)[];
    }

    /// <summary>The poses still waiting are what the objects are, whatever the API last said (a re-read must not put a rested body back where it started).</summary>
    private void KeepPendingRest(Dictionary<Guid, CachedObject> fresh)
    {
        foreach (var (id, rest) in _restPending)
            if (fresh.TryGetValue(id, out var o)) { o.Position = new Vec3(rest.X, rest.Y, rest.Z); o.Rotation = new Vec3(rest.Rx, rest.Ry, rest.Rz); }
    }

    /// <summary>Sends the poses waiting. Only one batch is in flight at a time; a refusal is final for those objects (they are not bodies, or are protected), a failure is tried again.</summary>
    public async Task FlushRestAsync(CancellationToken ct)
    {
        if (_restPending.Count == 0 || _restSending) return;
        _restSending = true;
        try
        {
            var sent = _restPending.Take(RestBatch).ToList();
            var body = new { bodies = sent.Select(p => new { id = p.Key, x = p.Value.X, y = p.Value.Y, z = p.Value.Z, rx = p.Value.Rx, ry = p.Value.Ry, rz = p.Value.Rz }).ToArray() };
            using var response = await _api.PutAsJsonAsync($"{_config.ApiBaseUrl}/api/v1/platform/servers/{_config.InstanceId}/physics-rest", body, ct);
            if (!response.IsSuccessStatusCode) { _log("physics_rest_failed", new { status = (int)response.StatusCode }); if ((int)response.StatusCode is 400 or 404) foreach (var (id, _) in sent) _restPending.Remove(id); return; }
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct)); var root = document.RootElement;
            foreach (var (id, pose) in sent) if (_restPending.TryGetValue(id, out var now) && now == pose) _restPending.Remove(id);   // a newer pose stays for the next batch
            if (root.TryGetProperty("refused", out var refused) && refused.ValueKind == JsonValueKind.Array)
                foreach (var one in refused.EnumerateArray()) if (Guid.TryParse(one.GetString(), out var refusedId)) _restPending.Remove(refusedId);
            if (root.TryGetProperty("objects", out var objects) && objects.ValueKind == JsonValueKind.Array && objects.GetArrayLength() > 0)
            {
                foreach (var one in objects.EnumerateArray())
                    if (one.TryGetProperty("id", out var idElement) && idElement.TryGetGuid(out var id) && _objects.TryGetValue(id, out var cached) && one.TryGetProperty("revision", out var revision) && revision.TryGetInt32(out var number)) cached.Revision = number;
                _broadcastApplied("{\"operation\":\"rest\",\"objects\":" + objects.GetRawText() + "}");   // the players learn the new revision and position of the objects (without moving what they draw)
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException) { _log("physics_rest_failed", new { error = exception.Message }); }
        finally { _restSending = false; }
    }
}
