using System;
using System.Collections.Generic;
using System.Text.Json;

namespace LifeVerse.Unity.UI
{
    /// <summary>One step of a gesture of the inventory: an animation of the game, a line to say, or a wait.</summary>
    public readonly struct GestureStep
    {
        public readonly string Type, Value; public readonly float Seconds;
        public GestureStep(string type, string value, float seconds) { Type = type; Value = value; Seconds = seconds; }
    }

    /// <summary>Reads the JSON of a gesture item (the server already checked it) into steps, and the JSON of a landmark into a place. Anything unreadable gives an empty result.</summary>
    public static class GestureScript
    {
        public static List<GestureStep> Steps(string json)
        {
            var steps = new List<GestureStep>();
            try
            {
                using var document = JsonDocument.Parse(json ?? ""); if (!document.RootElement.TryGetProperty("steps", out var list) || list.ValueKind != JsonValueKind.Array) return steps;
                foreach (var step in list.EnumerateArray())
                {
                    var type = step.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : "";
                    switch (type)
                    {
                        case "animation": if (step.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String) steps.Add(new GestureStep(type, id.GetString(), 0f)); break;
                        case "chat": if (step.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String) steps.Add(new GestureStep(type, text.GetString(), 0f)); break;
                        case "wait": if (step.TryGetProperty("seconds", out var s) && s.TryGetSingle(out var seconds) && seconds > 0f) steps.Add(new GestureStep(type, "", Math.Min(10f, seconds))); break;
                    }
                }
            }
            catch (JsonException) { steps.Clear(); }
            return steps;
        }

        /// <summary>The chat trigger of a gesture ("/oi"), or "" when it has none.</summary>
        public static string Trigger(string json)
        {
            try { using var document = JsonDocument.Parse(json ?? ""); return document.RootElement.TryGetProperty("trigger", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() ?? "" : ""; }
            catch (JsonException) { return ""; }
        }

        /// <summary>Whether a text is a trigger the server accepts: a slash and 2 to 16 lower-case letters or digits.</summary>
        public static bool ValidTrigger(string trigger) => trigger != null && System.Text.RegularExpressions.Regex.IsMatch(trigger, "^/[a-z0-9]{2,16}$");

        /// <summary>The gesture with another trigger ("" takes it away); null when the text is not a valid trigger or the gesture is unreadable.</summary>
        public static string WithTrigger(string json, string trigger)
        {
            trigger = (trigger ?? "").Trim().ToLowerInvariant(); if (trigger.Length > 0 && !ValidTrigger(trigger)) return null;
            try
            {
                using var document = JsonDocument.Parse(json ?? ""); if (document.RootElement.ValueKind != JsonValueKind.Object) return null;
                var fields = new Dictionary<string, JsonElement>(); foreach (var p in document.RootElement.EnumerateObject()) if (p.Name != "trigger") fields[p.Name] = p.Value.Clone();
                using var stream = new System.IO.MemoryStream(); using (var writer = new Utf8JsonWriter(stream))
                {
                    writer.WriteStartObject(); if (trigger.Length > 0) writer.WriteString("trigger", trigger); foreach (var f in fields) { writer.WritePropertyName(f.Key); f.Value.WriteTo(writer); } writer.WriteEndObject();
                }
                return System.Text.Encoding.UTF8.GetString(stream.ToArray());
            }
            catch (JsonException) { return null; }
        }

        /// <summary>The place of a landmark (island, meters from the centre), or false when the text is not one.</summary>
        public static bool Place(string json, out Guid island, out float x, out float z)
        {
            island = Guid.Empty; x = z = 0f;
            try
            {
                using var document = JsonDocument.Parse(json ?? ""); var root = document.RootElement;
                return root.TryGetProperty("islandId", out var i) && Guid.TryParse(i.GetString(), out island) && root.TryGetProperty("x", out var px) && px.TryGetSingle(out x) && root.TryGetProperty("z", out var pz) && pz.TryGetSingle(out z);
            }
            catch (JsonException) { return false; }
        }
    }
}
