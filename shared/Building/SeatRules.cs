using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LifeVerse.Shared.Building;

/// <summary>
/// Where people sit on an object, as its builder chose: how many places side by side, how high over the bottom of the object, how far forward and which way they face. It travels inside the object's
/// <c>PhysicsJson</c> under "seat", which the API stores without reading.
/// </summary>
public sealed record SeatSettings(int Count = 1, float Height = .45f, float Forward = 0f, int Facing = 0);

/// <summary>A place to sit in the world: the point the hips rest on (game space) and the way the person faces (radians, as in the movement snapshots: forward is (sin, 0, -cos)).</summary>
public readonly record struct SeatPose(float X, float Y, float Z, float Yaw);

public static class SeatRules
{
    public const int MaxSeats = 4;
    public const float MinHeight = .05f, MaxHeight = 4f, MaxForward = 4f;
    /// <summary>How far from the seat (metres, along the ground) somebody may ask for it.</summary>
    public const float Reach = 6f;

    /// <summary>The seats the builder defined, or null when the object has none (people then sit on its top). Values outside the limits are brought inside them.</summary>
    public static SeatSettings? Read(string? physicsJson)
    {
        try
        {
            if (JsonNode.Parse(string.IsNullOrWhiteSpace(physicsJson) ? "{}" : physicsJson) is not JsonObject o || o["seat"] is not JsonObject seat) return null;
            double Number(string key, double fallback) => seat[key] is JsonValue v && v.TryGetValue<double>(out var n) && !double.IsNaN(n) && !double.IsInfinity(n) ? n : fallback;
            var facing = (int)Math.Round(Number("facing", 0) / 90.0) * 90;
            return new SeatSettings((int)Math.Clamp(Number("count", 1), 1, MaxSeats), (float)Math.Clamp(Number("height", .45), MinHeight, MaxHeight), (float)Math.Clamp(Number("forward", 0), -MaxForward, MaxForward), ((facing % 360) + 360) % 360);
        }
        catch (JsonException) { return null; }
        catch (ArgumentException) { return null; }
    }

    /// <summary>The seats written into the existing JSON (other keys are kept); null takes them away.</summary>
    public static string Write(string? existing, SeatSettings? seat)
    {
        JsonObject o;
        try { o = JsonNode.Parse(string.IsNullOrWhiteSpace(existing) ? "{}" : existing!) as JsonObject ?? new JsonObject(); } catch (JsonException) { o = new JsonObject(); }
        if (seat is null) o.Remove("seat");
        else o["seat"] = new JsonObject { ["count"] = Math.Clamp(seat.Count, 1, MaxSeats), ["height"] = Math.Round(Math.Clamp(seat.Height, MinHeight, MaxHeight), 3), ["forward"] = Math.Round(Math.Clamp(seat.Forward, -MaxForward, MaxForward), 3), ["facing"] = seat.Facing };
        return o.ToJsonString();
    }

    /// <summary>
    /// The places of an object. Without a definition there is one, on its top, facing <paramref name="fallbackYaw"/> (the way the person already faces). With one, they are spread along the object's width,
    /// at the chosen height over its bottom, turned with the object.
    /// </summary>
    public static IReadOnlyList<SeatPose> Poses(Vector3 position, Vector3 degrees, Vector3 scale, string? physicsJson, float fallbackYaw)
    {
        var rotation = Quaternion.CreateFromYawPitchRoll(degrees.Y * MathF.PI / 180f, degrees.X * MathF.PI / 180f, degrees.Z * MathF.PI / 180f);
        var seat = Read(physicsJson);
        if (seat is null)
        {
            var half = scale * .5f;
            var top = MathF.Abs(Vector3.Transform(new Vector3(half.X, 0, 0), rotation).Y) + MathF.Abs(Vector3.Transform(new Vector3(0, half.Y, 0), rotation).Y) + MathF.Abs(Vector3.Transform(new Vector3(0, 0, half.Z), rotation).Y);
            return new[] { new SeatPose(position.X, position.Y + top, position.Z, fallbackYaw) };
        }
        var turn = seat.Facing * MathF.PI / 180f; var front = Vector3.Transform(new Vector3(MathF.Sin(turn), 0, MathF.Cos(turn)), rotation);
        var yaw = front.X * front.X + front.Z * front.Z < 1e-6f ? fallbackYaw : MathF.Atan2(front.X, -front.Z);
        // side by side across the way they face
        var sideways = seat.Facing % 180 == 0; var width = MathF.Abs(sideways ? scale.X : scale.Z); var spacing = width / seat.Count;
        var poses = new SeatPose[seat.Count];
        for (var i = 0; i < seat.Count; i++)
        {
            var across = (i - (seat.Count - 1) * .5f) * spacing;
            var local = new Vector3(sideways ? across : 0f, -scale.Y * .5f + seat.Height, sideways ? 0f : across) + new Vector3(MathF.Sin(turn), 0, MathF.Cos(turn)) * seat.Forward;
            var at = position + Vector3.Transform(local, rotation);
            poses[i] = new SeatPose(at.X, at.Y, at.Z, yaw);
        }
        return poses;
    }
}
