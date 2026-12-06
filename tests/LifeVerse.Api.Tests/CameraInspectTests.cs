using LifeVerse.Shared.Camera;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>The rules of the ALT camera (the inspection camera of the Second Life viewer): when ALT is the camera's, how the mouse turns around the point, how the wheel comes closer,
/// the glide and how a wall lets the camera stand.</summary>
public sealed class CameraInspectTests
{
    private static readonly InspectOptions O = new();
    private static InspectGate Gate(bool typing = false, bool ctrl = false, bool shift = false, bool button = false, bool over = false, bool first = false, bool detached = false, bool focused = true, bool tool = false, bool enabled = true) =>
        new(enabled, typing, ctrl, shift, button, over, first, detached, focused, tool);

    [Fact]
    public void AltAloneOverTheWorldStartsTheCamera() => Assert.True(CameraInspectRules.CanStart(Gate()));

    [Fact]
    public void AltIsNotTheCamerasWhileTypingWithOtherModifiersInADragOverAWindowOrInTheOtherViews()
    {
        Assert.False(CameraInspectRules.CanStart(Gate(typing: true)));     // typing in the chat or a field
        Assert.False(CameraInspectRules.CanStart(Gate(ctrl: true)));       // CTRL+ALT: the older gesture and the menu keys
        Assert.False(CameraInspectRules.CanStart(Gate(shift: true)));      // ALT+SHIFT+S and the other keys of the menu
        Assert.False(CameraInspectRules.CanStart(Gate(button: true)));     // a drag already going on: ALT then moves a handle without steps
        Assert.False(CameraInspectRules.CanStart(Gate(over: true)));       // over a window
        Assert.False(CameraInspectRules.CanStart(Gate(first: true)));      // through the person's own eyes
        Assert.False(CameraInspectRules.CanStart(Gate(detached: true)));   // the detached camera (ALT + V)
        Assert.False(CameraInspectRules.CanStart(Gate(focused: false)));   // the game is not in front
        Assert.False(CameraInspectRules.CanStart(Gate(tool: true)));
        Assert.False(CameraInspectRules.CanStart(Gate(enabled: false)));   // turned off in the settings
    }

    [Fact]
    public void MovingTheMouseTurnsBothWaysAroundThePointAtTheGamesSensitivity()
    {
        var (yaw, pitch) = CameraInspectRules.Orbit(10f, 5f, 20f, 0f, .15f, O); Assert.Equal(13f, yaw, 3); Assert.Equal(5f, pitch, 3);   // right: around to the right
        (yaw, pitch) = CameraInspectRules.Orbit(10f, 5f, 0f, 20f, .15f, O); Assert.Equal(10f, yaw, 3); Assert.Equal(2f, pitch, 3);   // up: from lower down
        (yaw, pitch) = CameraInspectRules.Orbit(10f, 5f, 20f, 20f, .15f, O with { Sensitivity = 2f }); Assert.Equal(16f, yaw, 3); Assert.Equal(-1f, pitch, 3);
    }

    [Fact]
    public void BothDirectionsCanBeInvertedAndTheGamesInvertYAddsToIt()
    {
        var (yaw, _) = CameraInspectRules.Orbit(0f, 0f, 20f, 0f, .15f, O with { InvertH = true }); Assert.Equal(-3f, yaw, 3);
        var (_, pitch) = CameraInspectRules.Orbit(0f, 0f, 0f, 20f, .15f, O with { InvertV = true }); Assert.Equal(3f, pitch, 3);
        (_, pitch) = CameraInspectRules.Orbit(0f, 0f, 0f, 20f, .15f, O, invertY: true); Assert.Equal(3f, pitch, 3);
        (_, pitch) = CameraInspectRules.Orbit(0f, 0f, 0f, 20f, .15f, O with { InvertV = true }, invertY: true); Assert.Equal(-3f, pitch, 3);   // both: back to normal
    }

    [Fact]
    public void ThePitchNeverPassesOverTheTopAndTheYawStaysWithinATurn()
    {
        var (_, pitch) = CameraInspectRules.Orbit(0f, 80f, 0f, -1000f, .15f, O); Assert.Equal(CameraInspectRules.PitchLimit, pitch);
        (_, pitch) = CameraInspectRules.Orbit(0f, -80f, 0f, 1000f, .15f, O); Assert.Equal(-CameraInspectRules.PitchLimit, pitch);
        var (yaw, _) = CameraInspectRules.Orbit(175f, 0f, 100f, 0f, .15f, O); Assert.Equal(-170f, yaw, 3);
        Assert.Equal(0f, CameraInspectRules.NormalizeYaw(float.NaN));
    }

    [Fact]
    public void AJumpOfTheCursorIsCutDownSoTheViewDoesNotLeap()
    {
        var (x, y) = CameraInspectRules.Limit(3000f, 4000f); Assert.Equal(CameraInspectRules.MaxStepPixels * .6f, x, 3); Assert.Equal(CameraInspectRules.MaxStepPixels * .8f, y, 3);
        Assert.Equal((5f, -7f), CameraInspectRules.Limit(5f, -7f)); Assert.Equal((0f, 0f), CameraInspectRules.Limit(float.NaN, 1f));
    }

    [Fact]
    public void TheWheelComesCloserInProportionWithinTheLimits()
    {
        var near = CameraInspectRules.Zoom(10f, 1f, O); Assert.True(near < 10f && near > 8f);
        Assert.Equal(near / 10f, CameraInspectRules.Zoom(1f, 1f, O) / 1f, 3);   // the same notch feels the same far and close
        Assert.True(CameraInspectRules.Zoom(10f, -1f, O) > 10f);
        Assert.Equal(O.MinDistance, CameraInspectRules.Zoom(.3f, 50f, O)); Assert.Equal(O.MaxDistance, CameraInspectRules.Zoom(50f, -50f, O));
        Assert.True(CameraInspectRules.Zoom(10f, 1f, O with { ZoomSpeed = 3f }) < near);
        Assert.True(CameraInspectRules.Dolly(10f, 50f, O) < 10f && CameraInspectRules.Dolly(10f, -50f, O) > 10f);   // dragging down comes closer
    }

    [Fact]
    public void TheGlideNeverOvershootsAndGoesTheShortWayRound()
    {
        Assert.Equal(0f, CameraInspectRules.Glide(0f, 10f, 0f, 20f)); Assert.Equal(10f, CameraInspectRules.Glide(0f, 10f, 100f, 20f), 3);
        var step = CameraInspectRules.Glide(0f, 10f, .016f, 20f); Assert.True(step > 0f && step < 10f);
        var angle = CameraInspectRules.GlideAngle(170f, -170f, .016f, 20f); Assert.True(angle > 170f || angle < -170f);   // through 180, not back through 0
        Assert.True(CameraInspectRules.Rate(0f) > CameraInspectRules.Rate(.5f) && CameraInspectRules.Rate(.5f) > CameraInspectRules.Rate(1f));
    }

    [Fact]
    public void AWallBringsTheCameraInFrontOfItAtOnceAndLetsItGoBackSlowly()
    {
        Assert.Equal(5f, CameraInspectRules.SafeDistance(5f, null, .02f, .1f));
        Assert.Equal(2.98f, CameraInspectRules.SafeDistance(5f, 3f, .02f, .1f), 3);
        Assert.Equal(.1f, CameraInspectRules.SafeDistance(5f, .05f, .02f, .1f), 3);    // a wall right at the point: the point still shows
        Assert.Equal(5f, CameraInspectRules.SafeDistance(5f, 9f, .02f, .1f));           // behind the camera: nothing changes
        Assert.Equal(2f, CameraInspectRules.FollowObstruction(5f, 2f, .016f, 20f));     // closer: at once (never inside the wall)
        var back = CameraInspectRules.FollowObstruction(2f, 5f, .016f, 20f); Assert.True(back > 2f && back < 5f);   // farther: gliding (no shaking along a surface)
    }

    [Fact]
    public void TheProbeIsSmallCloseUpSoSmallThingsCanBeInspected()
    {
        Assert.Equal(.02f, CameraInspectRules.ProbeRadius(.05f), 3); Assert.Equal(.06f, CameraInspectRules.ProbeRadius(.3f), 3); Assert.Equal(.2f, CameraInspectRules.ProbeRadius(30f), 3);
    }

    [Fact]
    public void BadSettingsAreBroughtWithinLimits()
    {
        var o = new InspectOptions { Sensitivity = 99f, ZoomSpeed = float.NaN, Smoothing = -3f, MinDistance = 0f, MaxDistance = 1f }.Clamped();
        Assert.Equal(5f, o.Sensitivity); Assert.Equal(1f, o.ZoomSpeed); Assert.Equal(0f, o.Smoothing); Assert.Equal(.05f, o.MinDistance); Assert.True(o.MaxDistance >= o.MinDistance + 1f);
    }
}
