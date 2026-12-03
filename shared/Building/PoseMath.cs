namespace LifeVerse.Shared.Building;

/// <summary>
/// Turns the orientation of a simulated body (a quaternion) into the three angles an object keeps in the database, and back. The angles follow the order the island physics reads
/// them in (Unity's <c>Quaternion.Euler</c>: Z, then X, then Y), so a body saved at rest is put back exactly where it was.
/// </summary>
public static class PoseMath
{
    /// <summary>The X, Y and Z angles in degrees of a unit quaternion (X between -90 and 90).</summary>
    public static (float X, float Y, float Z) ToEuler(float qx, float qy, float qz, float qw)
    {
        var length = MathF.Sqrt(qx * qx + qy * qy + qz * qz + qw * qw);
        if (!(length > 1e-6f)) return (0, 0, 0);
        qx /= length; qy /= length; qz /= length; qw /= length;
        var r00 = 1 - 2 * (qy * qy + qz * qz); var r02 = 2 * (qx * qz + qy * qw);
        var r10 = 2 * (qx * qy + qz * qw); var r11 = 1 - 2 * (qx * qx + qz * qz);
        var r12 = 2 * (qy * qz - qx * qw); var r20 = 2 * (qx * qz - qy * qw); var r22 = 1 - 2 * (qx * qx + qy * qy);
        const float toDegrees = 180f / MathF.PI;
        var x = MathF.Asin(Math.Clamp(-r12, -1f, 1f));
        float y, z;
        if (MathF.Abs(r12) > .999999f) { y = MathF.Atan2(-r20, r00); z = 0; } // looking straight up or down: the turns about Y and Z are one, all of it goes to Y
        else { y = MathF.Atan2(r02, r22); z = MathF.Atan2(r10, r11); }
        return (x * toDegrees, y * toDegrees, z * toDegrees);
    }

    /// <summary>The quaternion (X, Y, Z, W) of angles in degrees applied Z, then X, then Y.</summary>
    public static (float X, float Y, float Z, float W) FromEuler(float xDegrees, float yDegrees, float zDegrees)
    {
        const float toRadians = MathF.PI / 180f;
        float hx = xDegrees * toRadians / 2, hy = yDegrees * toRadians / 2, hz = zDegrees * toRadians / 2;
        float sx = MathF.Sin(hx), cx = MathF.Cos(hx), sy = MathF.Sin(hy), cy = MathF.Cos(hy), sz = MathF.Sin(hz), cz = MathF.Cos(hz);
        return (cy * sx * cz + sy * cx * sz, sy * cx * cz - cy * sx * sz, cy * cx * sz - sy * sx * cz, cy * cx * cz + sy * sx * sz);
    }

    /// <summary>The angle between two unit quaternions, in radians.</summary>
    public static float Between((float X, float Y, float Z, float W) a, (float X, float Y, float Z, float W) b)
    {
        var dot = MathF.Abs(a.X * b.X + a.Y * b.Y + a.Z * b.Z + a.W * b.W);
        return 2f * MathF.Acos(MathF.Min(1f, dot));
    }
}
