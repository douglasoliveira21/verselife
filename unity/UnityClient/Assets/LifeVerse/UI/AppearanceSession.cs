using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using LifeVerse.Shared.Avatar;
using UnityEngine;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// What the appearance editor holds while the person edits: the avatar as the platform has it (a <see cref="CharacterDraft"/>), what it was when the editor opened (Cancelar goes back to it),
    /// the steps to undo and redo, and the body part of the inventory being edited when the editor was opened from one. Every change is local until <c>Salvar</c>; the window draws it on the
    /// avatar at once and sends nothing. The JSON of a part is the same the inventory keeps (<c>{"part":"shape","body":{…},"face":{…}}</c>, <c>{"part":"skin","color":"#…"}</c>) and the
    /// platform checks it with the same rules as the avatar.
    /// </summary>
    public sealed class AppearanceSession
    {
        /// <summary>One moment of the edit (what undo goes back to).</summary>
        public sealed class State
        {
            public Dictionary<string, float> Body, Face; public string Skin, Eyes, Hair, HairStyle, BeardStyle, SkinJson;
            public bool Same(State other) => other != null && Skin == other.Skin && (SkinJson ?? "{}") == (other.SkinJson ?? "{}") && Eyes == other.Eyes && Hair == other.Hair && HairStyle == other.HairStyle && BeardStyle == other.BeardStyle && Equal(Body, other.Body) && Equal(Face, other.Face);
            private static bool Equal(Dictionary<string, float> a, Dictionary<string, float> b) => a.Count == b.Count && a.All(kv => b.TryGetValue(kv.Key, out var v) && Mathf.Abs(v - kv.Value) < 1e-5f);
        }

        public CharacterDraft Draft { get; }
        public State Original { get; private set; }
        /// <summary>The body part of the inventory open in the editor ("shape" or "skin"), when there is one: Salvar writes it too.</summary>
        public Guid? Item { get; private set; }
        public string ItemName { get; private set; } = "";
        public string ItemPart { get; private set; } = "";
        public bool ItemWritable { get; private set; } = true;
        private readonly Stack<State> _undo = new Stack<State>(), _redo = new Stack<State>();
        private string _lastKey = ""; private float _lastAt = -10f;
        /// <summary>The clock that joins the steps of one drag into one undo (seconds; the tests move it).</summary>
        public Func<float> Clock = () => Time.unscaledTime;

        public AppearanceSession(CharacterDraft draft) { Draft = draft; Original = Capture(); }

        public bool CanUndo => _undo.Count > 0;
        public bool CanRedo => _redo.Count > 0;
        /// <summary>Whether something differs from what was saved.</summary>
        public bool Dirty => !Capture().Same(Original);

        public State Capture() => new State
        {
            Body = new Dictionary<string, float>(Draft.Body), Face = new Dictionary<string, float>(Draft.Face), Skin = Draft.SkinColor, Eyes = Draft.EyeColor, Hair = Draft.HairColor, HairStyle = Draft.HairStyle, BeardStyle = Draft.BeardStyle, SkinJson = Draft.SkinSettingsJson,
        };

        public void Restore(State state)
        {
            Draft.Body = new Dictionary<string, float>(state.Body); Draft.Face = new Dictionary<string, float>(state.Face); Draft.SkinColor = state.Skin; Draft.EyeColor = state.Eyes; Draft.HairColor = state.Hair; Draft.HairStyle = state.HairStyle; Draft.BeardStyle = state.BeardStyle; Draft.SkinSettingsJson = state.SkinJson;
        }

        /// <summary>The skin beyond its colour as it is now.</summary>
        public SkinSettings SkinSettings => SkinRules.Read(Draft.SkinSettingsJson);

        /// <summary>Changes the gloss or the pictures of the skin (<paramref name="what"/> joins the steps of one drag into one undo).</summary>
        public void SetSkin(SkinSettings skin, string what) { Remember("skin:" + what); Draft.SkinSettingsJson = SkinRules.Write(skin); }

        /// <summary>A picture (or its relief) of a region, or none; the pictures are then for the body worn now (<paramref name="uv"/>).</summary>
        public void SetSkinPicture(string region, bool relief, Guid? picture, string uv)
        {
            var skin = SkinSettings; var regions = new Dictionary<string, SkinLayer>(skin.Regions); regions.TryGetValue(region, out var layer); layer ??= new SkinLayer(null, null);
            regions[region] = relief ? layer with { Normal = picture } : layer with { Texture = picture };
            SetSkin(skin with { Regions = regions, Uv = uv }, "picture:" + region + relief + Guid.NewGuid());
        }

        /// <summary>Keeps the moment before a change for Desfazer: the steps of one slider dragged without a pause make one step.</summary>
        public void Remember(string key)
        {
            var now = Clock(); if (key == _lastKey && now - _lastAt < .8f) { _lastAt = now; return; }
            _undo.Push(Capture()); _redo.Clear(); _lastKey = key; _lastAt = now;
            if (_undo.Count > 200) { var keep = _undo.Take(150).Reverse().ToList(); _undo.Clear(); foreach (var s in keep) _undo.Push(s); }
        }

        public bool Undo() { if (_undo.Count == 0) return false; _redo.Push(Capture()); Restore(_undo.Pop()); _lastKey = ""; return true; }
        public bool Redo() { if (_redo.Count == 0) return false; _undo.Push(Capture()); Restore(_redo.Pop()); _lastKey = ""; return true; }

        /// <summary>What the editor shows (0 to 100) for a control.</summary>
        public float Shown(ShapeParameter p) => p.Shown(ShapeCatalog.ValueOf(Draft.Body, Draft.Face, p));

        /// <summary>Moves a control to what the editor shows (0 to 100).</summary>
        public void Set(ShapeParameter p, float shown) { Remember(p.Key); (p.Body ? Draft.Body : Draft.Face)[p.Key] = p.Saved(shown); }

        public void ResetControl(ShapeParameter p) { Remember("reset:" + p.Key); (p.Body ? Draft.Body : Draft.Face)[p.Key] = p.Range.Default; }

        public void ResetGroup(string group) { Remember("group:" + group); foreach (var p in ShapeCatalog.InGroup(group)) (p.Body ? Draft.Body : Draft.Face)[p.Key] = p.Range.Default; }

        public void ResetShape()
        {
            Remember("all"); Draft.Body = AvatarRules.ReadSettings("{}", AvatarRules.BodyRanges); Draft.Face = AvatarRules.ReadSettings("{}", AvatarRules.FaceRanges);
        }

        public void SetColour(string which, string value)
        {
            if (!LifeVerse.Unity.UI.Controls.IsColour(value)) return; Remember("colour:" + which);
            switch (which) { case "skin": Draft.SkinColor = value; break; case "eyes": Draft.EyeColor = value; break; case "hair": Draft.HairColor = value; break; }
        }

        public void SetStyle(string which, string value)
        {
            Remember("style:" + which); if (which == "hair" && AvatarRules.HairStyles.Contains(value)) Draft.HairStyle = value; else if (which == "beard" && AvatarRules.BeardStyles.Contains(value)) Draft.BeardStyle = value;
        }

        /// <summary>Back to what was saved (Cancelar).</summary>
        public void Revert() { Restore(Original); _undo.Clear(); _redo.Clear(); }

        /// <summary>What is now becomes what Cancelar goes back to (after Salvar).</summary>
        public void Saved() { Original = Capture(); }

        // ---- body parts of the inventory ----

        /// <summary>The shape as a body part of the inventory: every control, so wearing it later gives exactly this shape whatever was worn before.</summary>
        public string ShapePart() => "{\"part\":\"shape\",\"complete\":true,\"body\":" + Draft.BodyJson + ",\"face\":" + Draft.FaceJson + "}";

        /// <summary>The skin as a body part of the inventory.</summary>
        public string SkinPart()
        {
            var settings = SkinRules.Write(SkinSettings); var head = JsonSerializer.Serialize(new Dictionary<string, object> { ["part"] = "skin", ["color"] = Draft.SkinColor });
            return settings == "{}" ? head : head.Substring(0, head.Length - 1) + ",\"settings\":" + settings + "}";
        }

        public string PartJson(string part) => part == "skin" ? SkinPart() : ShapePart();

        /// <summary>
        /// Opens a body part of the inventory in the editor: its values go over the avatar's (a shape sets the controls it has, a skin its colour), and Salvar will write it back unless the
        /// owner may not change it (<paramref name="writable"/>). False when the JSON is not a shape or a skin.
        /// </summary>
        public bool OpenPart(Guid item, string name, string json, bool writable)
        {
            try
            {
                using var document = JsonDocument.Parse(json ?? ""); var root = document.RootElement; if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("part", out var kind) || kind.ValueKind != JsonValueKind.String) return false;
                switch (kind.GetString())
                {
                    case "shape":
                        foreach (var (name2, store, ranges) in new[] { ("body", Draft.Body, AvatarRules.BodyRanges), ("face", Draft.Face, AvatarRules.FaceRanges) })
                            if (root.TryGetProperty(name2, out var values) && values.ValueKind == JsonValueKind.Object)
                                foreach (var v in values.EnumerateObject()) if (ranges.TryGetValue(v.Name, out var range) && v.Value.ValueKind == JsonValueKind.Number && v.Value.TryGetSingle(out var f) && float.IsFinite(f)) store[v.Name] = Mathf.Clamp(f, range.Min, range.Max);
                        ItemPart = "shape"; break;
                    case "skin":
                        if (root.TryGetProperty("color", out var colour) && colour.ValueKind == JsonValueKind.String && LifeVerse.Unity.UI.Controls.IsColour(colour.GetString())) Draft.SkinColor = colour.GetString();
                        Draft.SkinSettingsJson = root.TryGetProperty("settings", out var settings) && settings.ValueKind == JsonValueKind.Object && SkinRules.Check(settings.GetRawText()) == null ? SkinRules.Write(SkinRules.Read(settings.GetRawText())) : "{}";
                        ItemPart = "skin"; break;
                    default: return false;
                }
                Item = item; ItemName = name ?? ""; ItemWritable = writable; return true;
            }
            catch (JsonException) { return false; }
        }
    }
}
