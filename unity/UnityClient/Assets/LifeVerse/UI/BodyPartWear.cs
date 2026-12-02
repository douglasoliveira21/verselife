using System;
using System.Collections.Generic;
using System.Text.Json;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// Puts a body part of the inventory (the shape, the hair, the skin or the eyes) on the avatar: takes the avatar as the platform has it and gives back the request that saves it with the part applied.
    /// Nothing else about the avatar changes. The platform checks the request again (limits of the sliders, colours, styles).
    /// </summary>
    public static class BodyPartWear
    {
        /// <summary>The request that saves the avatar with the part on, or null with the reason in <paramref name="error"/>.</summary>
        public static string Apply(string avatarJson, string partJson, out string error)
        {
            error = "";
            try
            {
                using var avatarDoc = JsonDocument.Parse(avatarJson ?? ""); using var partDoc = JsonDocument.Parse(partJson ?? "");
                var a = avatarDoc.RootElement; var part = partDoc.RootElement; if (a.ValueKind != JsonValueKind.Object || part.ValueKind != JsonValueKind.Object) { error = "invalid"; return null; }
                string Text(string name, string fallback = "") => a.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? fallback : fallback;
                var skin = Text("skinColor"); var hairColor = Text("hairColor"); var hairStyle = Text("hairStyle"); var eye = Text("eyeColor"); var body = Text("bodySettingsJson", "{}"); var face = Text("faceSettingsJson", "{}");
                string Color() => part.TryGetProperty("color", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
                switch (part.TryGetProperty("part", out var kind) && kind.ValueKind == JsonValueKind.String ? kind.GetString() : "")
                {
                    case "skin": skin = Color() ?? skin; break;
                    case "eyes": eye = Color() ?? eye; break;
                    case "hair": hairStyle = part.TryGetProperty("style", out var style) && style.ValueKind == JsonValueKind.String ? style.GetString() : hairStyle; hairColor = Color() ?? hairColor; break;
                    case "shape":
                        if (part.TryGetProperty("body", out var b) && b.ValueKind == JsonValueKind.Object) body = Overlay(body, b);
                        if (part.TryGetProperty("face", out var f) && f.ValueKind == JsonValueKind.Object) face = Overlay(face, f);
                        break;
                    default: error = "invalid_part"; return null;
                }
                var equipped = new List<object>();
                if (a.TryGetProperty("equippedItems", out var items) && items.ValueKind == JsonValueKind.Array)
                    foreach (var i in items.EnumerateArray()) equipped.Add(new { slot = Str(i, "slot"), itemKey = Str(i, "itemKey"), tintColor = Str(i, "tintColor") });
                float Num(string name, float fallback) => a.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetSingle(out var n) ? n : fallback;
                return JsonSerializer.Serialize(new
                {
                    displayName = Text("displayName"), baseModel = Text("baseModel"), skinColor = skin, hairColor, hairStyle, cameraSensitivity = Num("cameraSensitivity", 1f),
                    invertCameraY = a.TryGetProperty("invertCameraY", out var inv) && inv.ValueKind == JsonValueKind.True, equippedItems = equipped, eyeColor = eye, beardStyle = Text("beardStyle", "none"),
                    bodySettingsJson = body, faceSettingsJson = face, outfitsJson = Text("outfitsJson", "[]"), attachmentsJson = Text("attachmentsJson", "[]"),
                });
            }
            catch (JsonException) { error = "invalid"; return null; }
        }

        private static string Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

        /// <summary>The sliders already set, with the ones of the part over them.</summary>
        public static string Overlay(string existing, JsonElement over)
        {
            var values = new SortedDictionary<string, double>(StringComparer.Ordinal);
            try { using var d = JsonDocument.Parse(string.IsNullOrWhiteSpace(existing) ? "{}" : existing); if (d.RootElement.ValueKind == JsonValueKind.Object) foreach (var p in d.RootElement.EnumerateObject()) if (p.Value.ValueKind == JsonValueKind.Number) values[p.Name] = p.Value.GetDouble(); }
            catch (JsonException) { }
            foreach (var p in over.EnumerateObject()) if (p.Value.ValueKind == JsonValueKind.Number) values[p.Name] = p.Value.GetDouble();
            return JsonSerializer.Serialize(values);
        }
    }
}
