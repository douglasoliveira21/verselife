using MoonSharp.Interpreter;

namespace LifeVerse.Scripting;

/// <summary>
/// The controls of a seat: what the walking keys do for whoever sits on the object of the script. By default (and for every script written before this) they move the person's camera;
/// a vehicle takes them all; a custom seat takes the keys it registers and leaves the rest to the camera. The script hears the keys it takes as on_seat_input. Getting up is never a seat's.
/// </summary>
public sealed partial class ScriptHost
{
    private void InstallSeatApi(Instance instance)
    {
        var script = instance.Sandbox.Script; var seat = new Table(script); script.Globals["seat"] = seat;
        DynValue Fn(Func<CallbackArguments, DynValue> body) => DynValue.NewCallback((_, args) => { instance.Metrics.ApiCalls++; return body(args); });
        string Text(CallbackArguments args, int index, string what) => args.Count > index && args[index].Type == DataType.String ? args[index].String : throw new ScriptRuntimeException("expected " + what);
        seat["setControlMode"] = Fn(args =>
        {
            var refused = world.SetSeatControlMode(instance.Definition, Text(args, 0, "a mode: 'SEATED_CAMERA', 'VEHICLE_CONTROL' or 'CUSTOM_CONTROL'"));
            if (refused == "unknown_mode") throw new ScriptRuntimeException("unknown seat mode (valid: SEATED_CAMERA, VEHICLE_CONTROL, CUSTOM_CONTROL)");
            return DynValue.NewBoolean(refused is null);
        });
        seat["registerInput"] = Fn(args =>
        {
            var refused = world.RegisterSeatInput(instance.Definition, Text(args, 0, "a key: W, A, S, D, UP (Space) or DOWN (C)"), Text(args, 1, "an action name"));
            if (refused == "unknown_key") throw new ScriptRuntimeException("a seat can take W, A, S, D, UP (Space) and DOWN (C), also written as the arrows (ARROW_UP...); X and Esc are the person's");
            if (refused == "bad_action") throw new ScriptRuntimeException("an action name has letters, digits, _ - . and at most 32 characters");
            return DynValue.NewBoolean(refused is null);
        });
        seat["clearInputs"] = Fn(_ => { world.ClearSeatInputs(instance.Definition); return DynValue.Nil; });
        seat["getControlMode"] = Fn(_ => DynValue.NewString(world.SeatControlModeOf(instance.Definition)));
    }

    /// <summary>The seat of a script goes back to the camera when the script ends, stops, restarts or is suspended (a stopped vehicle script never keeps somebody's keys).</summary>
    private void CloseSeat(Instance instance) => world.ClearSeatControls(instance.Definition);

    /// <summary>A key the seat took was pressed or let go by the person seated on it: its scripts hear on_seat_input.</summary>
    public void SeatInput(Guid objectId, Guid avatarId, string name, string key, string action, bool pressed)
    {
        Enqueue(new ScriptEvent(objectId, "seat_input", new Dictionary<string, object?>
        {
            ["avatar_id"] = avatarId, ["avatar_name"] = name, ["avatar"] = new Dictionary<string, object?> { ["id"] = avatarId, ["name"] = name },
            ["key"] = key, ["action"] = action, ["pressed"] = pressed
        }));
    }
}
