using System.Text.Json;

namespace LifeVerse.Shared.Building;

/// <summary>What the walking keys do for somebody seated on an object.</summary>
public enum SeatControlMode
{
    /// <summary>Chairs, sofas, benches (the default, and every script written before the modes): the keys move the camera.</summary>
    Camera,
    /// <summary>Cars, boats, aircraft made of objects: every walking key goes to the object's script (W accelerates, S brakes, A and D steer); the mouse still moves the camera.</summary>
    Vehicle,
    /// <summary>The object's creator chose: the keys the script registered go to it, the others still move the camera.</summary>
    Custom
}

/// <summary>The controls one seat object asked for: its mode and the keys its script registered (key → action name).</summary>
public sealed record SeatControlSet(SeatControlMode Mode, IReadOnlyDictionary<string, string> Inputs)
{
    public static readonly SeatControlSet Default = new(SeatControlMode.Camera, new Dictionary<string, string>());
}

/// <summary>
/// The rules of the seat controls, the same for the island (which decides what reaches a script) and the game (which decides what the camera keeps).
/// The order for each key: getting up is the system's and never goes anywhere else (X and the "Levantar" button); then a key the script registered; then the default of the mode (a vehicle
/// takes every walking key); then the camera. A key goes to one place only.
/// </summary>
public static class SeatControls
{
    /// <summary>The walking keys a seat can take, by what they do (the person may have moved them to other keys): W forward, S back, A left, D right, UP jump (Space), DOWN descend (C).</summary>
    public static readonly string[] Keys = ["W", "S", "A", "D", "UP", "DOWN"];
    public const int MaxActionLength = 32, MaxInputsPerSecond = 40;

    /// <summary>What a vehicle seat does with each key when its script registered nothing for it.</summary>
    public static readonly IReadOnlyDictionary<string, string> VehicleDefaults = new Dictionary<string, string>
    {
        ["W"] = "ACCELERATE", ["S"] = "BRAKE", ["A"] = "STEER_LEFT", ["D"] = "STEER_RIGHT", ["UP"] = "UP", ["DOWN"] = "DOWN"
    };

    /// <summary>The mode a script names: camera, vehicle or custom, also as SEATED_CAMERA, VEHICLE_CONTROL, CUSTOM_CONTROL (any case).</summary>
    public static bool TryParseMode(string? text, out SeatControlMode mode)
    {
        switch ((text ?? "").Trim().ToUpperInvariant())
        {
            case "CAMERA": case "SEATED_CAMERA": mode = SeatControlMode.Camera; return true;
            case "VEHICLE": case "VEHICLE_CONTROL": mode = SeatControlMode.Vehicle; return true;
            case "CUSTOM": case "CUSTOM_CONTROL": mode = SeatControlMode.Custom; return true;
            default: mode = SeatControlMode.Camera; return false;
        }
    }

    public static string NameOf(SeatControlMode mode) => mode switch { SeatControlMode.Vehicle => "VEHICLE_CONTROL", SeatControlMode.Custom => "CUSTOM_CONTROL", _ => "SEATED_CAMERA" };

    /// <summary>A key as a script may write it: W, S, A, D, UP, DOWN, also SPACE (UP), C (DOWN) and the arrows (ARROW_UP is W, ARROW_LEFT is A...). Null for anything else (X and Esc are never a seat's).</summary>
    public static string? KeyOf(string? text) => (text ?? "").Trim().ToUpperInvariant() switch
    {
        "W" or "FORWARD" or "ARROW_UP" => "W",
        "S" or "BACK" or "ARROW_DOWN" => "S",
        "A" or "LEFT" or "ARROW_LEFT" => "A",
        "D" or "RIGHT" or "ARROW_RIGHT" => "D",
        "UP" or "SPACE" or "JUMP" => "UP",
        "DOWN" or "C" or "DESCEND" => "DOWN",
        _ => null
    };

    /// <summary>An action name a script gives a key: letters, digits and _ - . up to <see cref="MaxActionLength"/>, kept as written.</summary>
    public static bool IsAction(string? action) => !string.IsNullOrEmpty(action) && action!.Length <= MaxActionLength && action.All(c => char.IsLetterOrDigit(c) || c is '_' or '-' or '.');

    /// <summary>Where a key goes: the action the script hears, or null when it stays with the camera.</summary>
    public static string? ActionFor(SeatControlSet set, string key)
    {
        if (set.Inputs.TryGetValue(key, out var registered)) return registered;
        return set.Mode == SeatControlMode.Vehicle && VehicleDefaults.TryGetValue(key, out var fallback) ? fallback : null;
    }

    /// <summary>What the island tells the seated person's game (as a script operation): the object, the mode and where each key goes.</summary>
    public static string Json(Guid? objectId, SeatControlSet set) => JsonSerializer.Serialize(new
    {
        operation = "seat_controls", objectId = objectId?.ToString(), mode = NameOf(set.Mode),
        keys = Keys.Select(k => (k, a: ActionFor(set, k))).Where(p => p.a is not null).ToDictionary(p => p.k, p => p.a)
    });

    /// <summary>Reads what <see cref="Json"/> wrote; null when it is not a seat_controls operation. Unknown keys and bad actions are dropped.</summary>
    public static (Guid? ObjectId, SeatControlSet Set)? Parse(string? json)
    {
        try
        {
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json!); var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("operation", out var op) || op.ValueKind != JsonValueKind.String || op.GetString() != "seat_controls") return null;
            Guid? id = root.TryGetProperty("objectId", out var o) && o.ValueKind == JsonValueKind.String && Guid.TryParse(o.GetString(), out var g) ? g : null;
            var mode = root.TryGetProperty("mode", out var m) && m.ValueKind == JsonValueKind.String && TryParseMode(m.GetString(), out var parsed) ? parsed : SeatControlMode.Camera;
            var inputs = new Dictionary<string, string>();
            if (root.TryGetProperty("keys", out var keys) && keys.ValueKind == JsonValueKind.Object)
                foreach (var pair in keys.EnumerateObject())
                    if (KeyOf(pair.Name) is { } key && pair.Value.ValueKind == JsonValueKind.String && pair.Value.GetString() is { } action && IsAction(action)) inputs[key] = action;
            return (id, new SeatControlSet(mode, inputs));
        }
        catch (JsonException) { return null; }
    }
}
