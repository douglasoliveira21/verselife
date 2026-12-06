using System;
using System.Collections.Generic;
using System.Linq;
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
                var skin = Text("skinColor"); var hairColor = Text("hairColor"); var hairStyle = Text("hairStyle"); var eye = Text("eyeColor"); var body = Text("bodySettingsJson", "{}"); var face = Text("faceSettingsJson", "{}"); var skinSettings = a.TryGetProperty("skinSettingsJson", out var ss) && ss.ValueKind == JsonValueKind.String ? ss.GetString() : null;
                string Color() => part.TryGetProperty("color", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
                switch (part.TryGetProperty("part", out var kind) && kind.ValueKind == JsonValueKind.String ? kind.GetString() : "")
                {
                    case "skin": skin = Color() ?? skin; skinSettings = part.TryGetProperty("settings", out var settings) && settings.ValueKind == JsonValueKind.Object ? settings.GetRawText() : "{}"; break;   // a skin is whole: without pictures it takes them off
                    case "eyes": eye = Color() ?? eye; break;
                    case "hair": hairStyle = part.TryGetProperty("style", out var style) && style.ValueKind == JsonValueKind.String ? style.GetString() : hairStyle; hairColor = Color() ?? hairColor; break;
                    case "shape":
                        // a whole shape (saved by the appearance editor, "complete") takes the place of the one worn, as in Second Life; an older part only changes the controls it names
                        var whole = part.TryGetProperty("complete", out var complete) && complete.ValueKind == JsonValueKind.True; if (whole) { body = "{}"; face = "{}"; }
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
                    bodySettingsJson = body, faceSettingsJson = face, outfitsJson = Text("outfitsJson", "[]"), attachmentsJson = Text("attachmentsJson", "[]"), skinSettingsJson = skinSettings,
                });
            }
            catch (JsonException) { error = "invalid"; return null; }
        }

        /// <summary>
        /// The request that saves the avatar with a slot emptied: an optional slot (hat, glasses, jacket…) gets «none»; a slot the avatar must always fill (top, bottom, shoes) goes back to the plain
        /// item of its body. Null with the reason when the slot is unknown or already plain.
        /// </summary>
        public static string TakeOff(string avatarJson, string slot, out string error)
        {
            error = "";
            try
            {
                using var document = JsonDocument.Parse(avatarJson ?? ""); var a = document.RootElement; if (a.ValueKind != JsonValueKind.Object) { error = "invalid"; return null; }
                string Text(string name, string fallback = "") => a.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? fallback : fallback;
                var baseModel = Text("baseModel"); string key; var tint = "#FFFFFF";
                if (Array.IndexOf(LifeVerse.Shared.Avatar.AvatarRules.RequiredSlots, slot) >= 0)
                {
                    var plain = LifeVerse.Shared.Avatar.AvatarRules.StarterOutfit(baseModel).FirstOrDefault(x => x.Slot == slot); if (plain.Key == null) { error = "invalid_slot"; return null; } key = plain.Key; tint = plain.Tint;
                }
                else if (LifeVerse.Shared.Avatar.AvatarRules.Find(slot, "none") != null) key = "none"; else { error = "invalid_slot"; return null; }
                var equipped = new List<object>(); var found = false;
                if (a.TryGetProperty("equippedItems", out var items) && items.ValueKind == JsonValueKind.Array)
                    foreach (var i in items.EnumerateArray())
                    {
                        if (Str(i, "slot") == slot) { found = true; if (Str(i, "itemKey") == key) { error = "already_plain"; return null; } equipped.Add(new { slot, itemKey = key, tintColor = tint }); }
                        else equipped.Add(new { slot = Str(i, "slot"), itemKey = Str(i, "itemKey"), tintColor = Str(i, "tintColor") });
                    }
                if (!found) { error = "invalid_slot"; return null; }
                float Num(string name, float fallback) => a.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetSingle(out var n) ? n : fallback;
                return JsonSerializer.Serialize(new
                {
                    displayName = Text("displayName"), baseModel, skinColor = Text("skinColor"), hairColor = Text("hairColor"), hairStyle = Text("hairStyle"), cameraSensitivity = Num("cameraSensitivity", 1f),
                    invertCameraY = a.TryGetProperty("invertCameraY", out var inv) && inv.ValueKind == JsonValueKind.True, equippedItems = equipped, eyeColor = Text("eyeColor"), beardStyle = Text("beardStyle", "none"),
                    bodySettingsJson = Text("bodySettingsJson", "{}"), faceSettingsJson = Text("faceSettingsJson", "{}"), outfitsJson = Text("outfitsJson", "[]"), attachmentsJson = Text("attachmentsJson", "[]"),
                    skinSettingsJson = a.TryGetProperty("skinSettingsJson", out var skinSettings) && skinSettings.ValueKind == JsonValueKind.String ? skinSettings.GetString() : null,
                });
            }
            catch (JsonException) { error = "invalid"; return null; }
        }

        /// <summary>Whether a slot holds something that can be taken off (not «none», not already the plain item of a required slot).</summary>
        public static bool CanTakeOff(string slot, string key, string baseModel)
        {
            if (string.IsNullOrEmpty(key) || key == "none") return false;
            if (Array.IndexOf(LifeVerse.Shared.Avatar.AvatarRules.RequiredSlots, slot) >= 0) return !LifeVerse.Shared.Avatar.AvatarRules.StarterOutfit(baseModel).Any(x => x.Slot == slot && x.Key == key);
            return LifeVerse.Shared.Avatar.AvatarRules.Find(slot, "none") != null;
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
