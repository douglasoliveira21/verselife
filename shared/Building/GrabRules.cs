using System.Numerics;

namespace LifeVerse.Shared.Building;

/// <summary>
/// Picking up a physical object with the hand ("Segurar"), carrying it and throwing it. The island decides everything; the client only asks and shows. These are the limits both sides use:
/// how far the person may reach, how far in front the object may be carried, how heavy it can be, how hard it can be thrown, and how long the island waits before it takes the object out of a hand that stopped answering.
/// </summary>
public static class GrabRules
{
    /// <summary>How far (metres) the object may be from the person when the hand closes on it.</summary>
    public const float Reach = 8f;
    /// <summary>The object is carried at most this far (metres) from the person's chest, and never lower than the feet.</summary>
    public const float HoldDistance = 6f;
    public const float MinHoldDistance = 1f, DefaultHoldDistance = 2.5f;
    /// <summary>The heaviest thing a hand lifts (kg).</summary>
    public const float MaxMass = 100f;
    /// <summary>The fastest a hand carries an object (m/s) and the fastest it throws one.</summary>
    public const float MaxCarrySpeed = 15f, MaxThrowSpeed = 14f;
    /// <summary>Seconds without a word from the person after which the island lets the object go.</summary>
    public const double Timeout = 3;
    /// <summary>How often (seconds) the client says where the hand is.</summary>
    public const float UpdateEvery = .1f;
    /// <summary>The height of the chest above the feet (metres) the carry distance is measured from.</summary>
    public const float ChestHeight = 1.3f;

    /// <summary>The place the island carries the object to: where the person asked, but within <see cref="HoldDistance"/> of the chest and not below the feet.</summary>
    public static Vector3 ClampTarget(Vector3 feet, Vector3 asked)
    {
        if (!float.IsFinite(asked.X) || !float.IsFinite(asked.Y) || !float.IsFinite(asked.Z)) return feet + new Vector3(0, ChestHeight, 0);
        var chest = feet + new Vector3(0, ChestHeight, 0); var offset = asked - chest; var length = offset.Length();
        if (length > HoldDistance) offset *= HoldDistance / length;
        var target = chest + offset; if (target.Y < feet.Y) target.Y = feet.Y;
        return target;
    }

    /// <summary>The velocity of a throw: toward <paramref name="direction"/> at <paramref name="speed"/>, never faster than <see cref="MaxThrowSpeed"/>. A direction that makes no sense throws nothing (zero).</summary>
    public static Vector3 ThrowVelocity(Vector3 direction, float speed)
    {
        var length = direction.Length(); if (!(length > 1e-4f) || !float.IsFinite(length) || !float.IsFinite(speed) || speed <= 0f) return Vector3.Zero;
        return direction / length * Math.Min(speed, MaxThrowSpeed);
    }
}
