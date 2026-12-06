namespace LifeVerse.Shared.Camera;

/// <summary>
/// How the person wants the ALT camera (the inspection camera of the Second Life viewer) to behave. Every value is brought within sensible limits by
/// <see cref="Clamped"/>, so a bad setting can never leave the camera unusable.
/// </summary>
public sealed record InspectOptions
{
    /// <summary>Holding ALT turns the camera into the inspection camera.</summary>
    public bool Enabled { get; init; } = true;
    /// <summary>With ALT held, moving the mouse (no button) turns around the point. Off: only the drags of the Second Life viewer (ALT + left button) move it.</summary>
    public bool OrbitOnMove { get; init; } = true;
    /// <summary>A multiplier of the mouse sensitivity of the game (1 is the same speed as turning the camera with the right button).</summary>
    public float Sensitivity { get; init; } = 1f;
    /// <summary>A multiplier of how much a wheel notch (or a vertical drag with ALT and the left button) brings the camera closer.</summary>
    public float ZoomSpeed { get; init; } = 1f;
    /// <summary>0 is instant, 1 is the softest glide.</summary>
    public float Smoothing { get; init; } = .5f;
    /// <summary>How close the camera may come to the point looked at (metres): small enough to look at a ring on a finger.</summary>
    public float MinDistance { get; init; } = .25f;
    public float MaxDistance { get; init; } = 60f;
    public bool InvertH { get; init; }
    public bool InvertV { get; init; }

    public InspectOptions Clamped()
    {
        float C(float v, float lo, float hi, float fallback) => float.IsFinite(v) ? Math.Clamp(v, lo, hi) : fallback;
        var min = C(MinDistance, .05f, 5f, .25f);
        return this with
        {
            Sensitivity = C(Sensitivity, .1f, 5f, 1f), ZoomSpeed = C(ZoomSpeed, .1f, 5f, 1f), Smoothing = C(Smoothing, 0f, 1f, .5f),
            MinDistance = min, MaxDistance = Math.Max(C(MaxDistance, 2f, 250f, 60f), min + 1f),
        };
    }
}

/// <summary>What is going on around the ALT key at the moment it goes down: what decides whether that press belongs to the camera.</summary>
public readonly record struct InspectGate(bool Enabled, bool Typing, bool Ctrl, bool Shift, bool ButtonHeld, bool OverInterface, bool FirstPerson, bool Detached, bool AppFocused, bool ToolDragging);

/// <summary>
/// The rules of the ALT camera, in one place so they can be tested without a game: when a press of ALT is the camera's, how a mouse movement turns around
/// the point, how the wheel comes closer, how the glide works and how close a wall lets the camera be.
/// </summary>
public static class CameraInspectRules
{
    /// <summary>The steepest the camera looks (degrees): nearly from straight above or below, never over the top (the view would turn upside down).</summary>
    public const float PitchLimit = 85f;
    /// <summary>A mouse report larger than this (pixels in one frame) is a jump of the cursor, not a hand moving: it is cut down so the view does not leap.</summary>
    public const float MaxStepPixels = 120f;
    /// <summary>How far the mouse moves (pixels) with ALT held before the camera takes the point: a quick ALT for a menu key does not move the view.</summary>
    public const float CommitPixels = 4f;

    /// <summary>Whether a press of ALT starts the inspection camera. Not while typing, not with CTRL or SHIFT (those are the menu's keys and the older gestures),
    /// not in the middle of a drag (ALT then belongs to the tool: moving without steps), not over a window, not through the person's own eyes or with the detached camera.</summary>
    public static bool CanStart(in InspectGate g) =>
        g.Enabled && g.AppFocused && !g.Typing && !g.Ctrl && !g.Shift && !g.ButtonHeld && !g.OverInterface && !g.FirstPerson && !g.Detached && !g.ToolDragging;

    /// <summary>A mouse movement cut to <see cref="MaxStepPixels"/>, keeping its direction.</summary>
    public static (float X, float Y) Limit(float dx, float dy)
    {
        if (!float.IsFinite(dx) || !float.IsFinite(dy)) return (0f, 0f);
        var length = MathF.Sqrt(dx * dx + dy * dy); if (length <= MaxStepPixels) return (dx, dy);
        var k = MaxStepPixels / length; return (dx * k, dy * k);
    }

    /// <summary>One turn around the point (degrees). <paramref name="degreesPerPixel"/> is the game's mouse sensitivity. Moving right turns the camera to the right around the point,
    /// moving up looks from lower down (the same as turning with the right button); the pitch never passes <see cref="PitchLimit"/>.</summary>
    /// <param name="invertY">The game's own "Inverter o eixo Y" (it adds to the inversion of this camera).</param>
    public static (float Yaw, float Pitch) Orbit(float yaw, float pitch, float dx, float dy, float degreesPerPixel, InspectOptions o, bool invertY = false)
    {
        var (x, y) = Limit(dx, dy); var k = degreesPerPixel * o.Sensitivity;
        yaw += x * k * (o.InvertH ? -1f : 1f);
        pitch = Math.Clamp(pitch - y * k * (o.InvertV != invertY ? -1f : 1f), -PitchLimit, PitchLimit);
        return (NormalizeYaw(yaw), pitch);
    }

    /// <summary>Keeps the yaw between -180 and 180 so a long session of turning never loses precision.</summary>
    public static float NormalizeYaw(float yaw) { if (!float.IsFinite(yaw)) return 0f; yaw %= 360f; if (yaw > 180f) yaw -= 360f; else if (yaw < -180f) yaw += 360f; return yaw; }

    /// <summary>A wheel movement (notches; positive comes closer). Proportional: the same notch feels the same a few centimetres or many metres away.</summary>
    public static float Zoom(float distance, float notches, InspectOptions o)
    {
        if (!float.IsFinite(notches)) return Math.Clamp(distance, o.MinDistance, o.MaxDistance);
        return Math.Clamp(distance * MathF.Pow(.85f, notches * o.ZoomSpeed), o.MinDistance, o.MaxDistance);
    }

    /// <summary>A vertical drag with ALT and the left button (the Second Life gesture): dragging down brings the camera closer.</summary>
    public static float Dolly(float distance, float dy, InspectOptions o)
    {
        var (_, y) = Limit(0f, dy); return Math.Clamp(distance * MathF.Exp(-y * .01f * o.ZoomSpeed), o.MinDistance, o.MaxDistance);
    }

    /// <summary>How quickly the shown camera catches up (per second) for a smoothing from 0 (instant) to 1 (soft).</summary>
    public static float Rate(float smoothing) => smoothing <= 0f ? 1000f : 40f + (6f - 40f) * Math.Clamp(smoothing, 0f, 1f);

    /// <summary>One step of a glide: never past the target, nothing with no time, all of it with a huge step.</summary>
    public static float Glide(float current, float target, float dt, float rate) => current + (target - current) * (1f - MathF.Exp(-Math.Max(rate, 0f) * Math.Max(dt, 0f)));

    /// <summary>The glide of an angle (degrees): it goes the short way round.</summary>
    public static float GlideAngle(float current, float target, float dt, float rate)
    {
        var delta = (target - current) % 360f; if (delta > 180f) delta -= 360f; else if (delta < -180f) delta += 360f;
        return NormalizeYaw(current + delta * (1f - MathF.Exp(-Math.Max(rate, 0f) * Math.Max(dt, 0f))));
    }

    /// <summary>The size of the sphere swept from the point to the camera: smaller close up, so a small thing can still be looked at from a few centimetres.</summary>
    public static float ProbeRadius(float distance) => Math.Clamp(distance * .2f, .02f, .2f);

    /// <summary>How far the camera may stand when something is in the way at <paramref name="hit"/> (metres from the point): just in front of it, never farther than asked
    /// and never closer than the least distance allowed (a wall right at the point still leaves the point visible).</summary>
    public static float SafeDistance(float desired, float? hit, float margin, float minimum)
    {
        if (hit is not { } at || !float.IsFinite(at)) return desired;
        return Math.Clamp(at - margin, Math.Min(minimum, desired), desired);
    }

    /// <summary>The shown distance follows a wall at once when coming closer and glides back out (no shaking as the camera passes along a surface).</summary>
    public static float FollowObstruction(float shown, float safe, float dt, float rate) => safe < shown ? safe : Glide(shown, safe, dt, rate * .5f);
}
