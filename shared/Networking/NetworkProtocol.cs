namespace LifeVerse.Shared.Networking;

public static class NetworkProtocol
{
    // v2 adds authoritative terrain editing (full map, edit replication, resync request).
    // v3 adds per-island sea level, terrain undo/redo patches and heightmap import.
    // v4 adds touching scripted objects.
    // v5 adds server-driven vehicles (enter, exit, drive input, vehicle snapshots).
    // v6 adds proximity voice chat (Opus packets relayed by the island server).
    // v9 moves the flight state change to an idempotent reliable RPC; continuous
    // movement inputs remain unreliable/ordered so packet loss cannot toggle flight.
    // v10 adds answers to dialogs and permission requests that scripts show to players (ScriptDialogResponse).
    // v11 adds the extra gestures (applaud, point, greet, laugh, sit on the floor): Gesture / GestureChanged.
    // The game itself talks LifeVerse Wire (see WireProtocol.Version). Wire 13 adds crouching, the way the body faces, the posture of everybody and sitting on objects; this number, which the API
    // stamps on entry tickets, did not change, so the API does not need to be published with it.
    public const int Version = 11;
    public const int MaxVehicles = 64;
    public const int MaxTerrainEditsPerSecond = 20;
    public const int MaxTerrainImportBytes = 300_000;
    public const int MaxSnapshotBytes = 32 * 1024;
    public const int MaxPlayersPerSnapshot = 256;
    public const int MaxChatCharacters = 256;
    public const float PositionScale = 100f;
    public const float VelocityScale = 100f;
}

[Flags]
public enum InputFlags : ushort
{
    None = 0,
    Run = 1,
    Jump = 2,
    Fly = 4,
    Descend = 8,
    Sit = 16,
    Wave = 32,
    Dance = 64,
    /// <summary>The person is typing in the chat: standing still, the avatar types on a keyboard for everybody to see.</summary>
    Typing = 128,
    /// <summary>Held: crouching, on the ground. The island keeps the person down while something low is over them.</summary>
    Crouch = 256
}

/// <summary>
/// How the body is held, apart from what moves it (<see cref="NetworkMotionState"/>) and from what the person asks (<see cref="InputFlags"/>): standing, crouched, sitting on the ground, sitting on an
/// object or at the wheel. The island decides it.
/// </summary>
public enum NetworkPosture : byte { Standing, Crouching, SeatedGround, SeatedObject, Driving }

public enum NetworkMotionState : byte
{
    Idle,
    Walk,
    Run,
    Jump,
    Fall,
    Fly,
    Sit,
    Wave,
    Dance,
    Swim,
    /// <summary>Standing and typing a message (everybody sees and hears it).</summary>
    Typing
}

/// <summary><c>Facing</c> is the way the body looks (radians, forward is (sin, 0, -cos)); outside −2π..2π (the default) the body looks where it walks.</summary>
public readonly record struct MovementInput(uint Sequence, float X, float Z, InputFlags Flags, float Facing = MovementInput.NoFacing)
{
    public const float NoFacing = 100f;
}

public readonly record struct PlayerSnapshot(
    int PeerId,
    float X,
    float Y,
    float Z,
    float VelocityX,
    float VelocityY,
    float VelocityZ,
    float Yaw,
    NetworkMotionState Motion,
    uint LastProcessedInput,
    NetworkPosture Posture = NetworkPosture.Standing);

public sealed record WorldSnapshot(uint ServerTick, IReadOnlyList<PlayerSnapshot> Players);
