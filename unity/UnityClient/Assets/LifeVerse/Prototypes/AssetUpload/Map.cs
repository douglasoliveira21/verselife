using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using UnityEngine;

namespace LifeVerse.Unity.Prototypes.AssetUpload
{
    /// <summary>One component of an upload window of the original, as in docs/design/asset-upload-coordinate-map.json. Rectangles are relative to the window's top-left corner.</summary>
    public sealed class Widget
    {
        public string Id, Name, Type, Tab, Label, Window;
        /// <summary>Where it goes in LifeVerse (reference pixels at 1920×1080) and where it is in the original window.</summary>
        public Rect Lv, Original;
        public bool VisibleAtLoad, EnabledAtLoad;
        public string[] Items = System.Array.Empty<string>();
    }

    public sealed class MapWindow
    {
        public string Key, Title;
        public Vector2 Size, OriginalSize, At;
        /// <summary>The whole height of the contents; more than <c>Size.y</c> when the window scrolls.</summary>
        public float ContentHeight;
        public readonly List<Widget> Widgets = new List<Widget>();
        public Widget Find(string name) => Widgets.FirstOrDefault(w => w.Name == name);
    }

    /// <summary>The coordinate map, read from the documentation: the prototype is drawn from the same numbers the document lists, so the two cannot drift apart.</summary>
    public static class Map
    {
        public const float Scale = 1.45f;
        public static string DocsFolder => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "docs", "design"));

        public static Dictionary<string, MapWindow> Load()
        {
            using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(DocsFolder, "asset-upload-coordinate-map.json")));
            var result = new Dictionary<string, MapWindow>();
            foreach (var w in document.RootElement.GetProperty("windows").EnumerateArray())
            {
                var lv = w.GetProperty("lifeverse"); var original = w.GetProperty("original");
                var window = new MapWindow { Key = w.GetProperty("key").GetString(), Title = Text(w, "title"), At = new Vector2(Number(lv, "x"), Number(lv, "y")), Size = new Vector2(Number(lv, "w"), Number(lv, "h")), ContentHeight = Number(lv, "contentH"), OriginalSize = new Vector2(Number(original, "w"), Number(original, "h")) };
                foreach (var r in w.GetProperty("widgets").EnumerateArray())
                {
                    var widget = new Widget
                    {
                        Window = window.Key, Id = Text(r, "id"), Name = Text(r, "name"), Type = Text(r, "type"), Tab = Text(r, "tab"),
                        Label = First(Text(r, "label"), Text(r, "value"), Text(r, "text")), Lv = Box(r.GetProperty("lifeverse")), Original = Box(r.GetProperty("original")),
                        VisibleAtLoad = r.GetProperty("visibleAtLoad").GetBoolean(), EnabledAtLoad = r.GetProperty("enabledAtLoad").GetBoolean(),
                    };
                    if (r.TryGetProperty("items", out var items)) widget.Items = items.EnumerateArray().Select(i => Text(i, "label")).ToArray();
                    window.Widgets.Add(widget);
                }
                result[window.Key] = window;
            }
            return result;
        }

        private static string First(params string[] values) => values.FirstOrDefault(v => v.Length > 0) ?? "";
        private static string Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : "";
        private static float Number(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetSingle() : 0f;
        private static Rect Box(JsonElement e) => new Rect(Number(e, "x"), Number(e, "y"), Number(e, "w"), Number(e, "h"));
    }
}
