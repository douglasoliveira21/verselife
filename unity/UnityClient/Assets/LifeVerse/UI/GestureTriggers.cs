using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// The chat triggers of the gestures in the inventory: typing «/oi» in the chat does the gesture whose trigger is «/oi» instead of saying it. The gestures are read from the inventory the first time
    /// a slash line is typed (and again after the inventory changes); a line that is not a trigger goes on to the chat as usual.
    /// </summary>
    public sealed class GestureTriggers
    {
        private readonly ApiContext _c; private Dictionary<string, (Guid Item, string Name, List<GestureStep> Steps)> _known; private bool _loading;

        public GestureTriggers(ApiContext context) { _c = context; _c.Live += (type, _, _) => { if (type == "inventory_changed") _known = null; }; }

        /// <summary>True when the line was taken (a trigger, or while the gestures are being read); false when it is not a slash line. <paramref name="otherwise"/> sends a line that turns out not to be a trigger.</summary>
        public bool Handle(string line, Func<string, bool> otherwise)
        {
            var word = (line ?? "").Trim().ToLowerInvariant(); if (!GestureScript.ValidTrigger(word)) return false;
            if (_known != null) { if (!_known.TryGetValue(word, out var gesture)) return false; Do(gesture.Name, gesture.Steps); return true; }
            if (_loading) return true; _loading = true;
            Load(() => { _loading = false; if (_known.TryGetValue(word, out var found)) Do(found.Name, found.Steps); else otherwise(line); });
            return true;
        }

        private void Do(string name, List<GestureStep> steps) => GestureRunner.Run(_c, steps, _c.Ui.Root, (text, bad) => _c.Notices.Show(text, bad ? NoticeKind.Bad : NoticeKind.Info));

        private void Load(Action done)
        {
            var found = new Dictionary<string, (Guid, string, List<GestureStep>)>(); _known = found; var host = _c.Ui.Root;
            host.Then(_c.Api.ApiAsync("GET", "/api/v1/inventory/items?view=all&category=gestures&pageSize=100"), list =>
            {
                List<JsonElement> items = new List<JsonElement>();
                if (list.Status == 200) { try { using var d = JsonDocument.Parse(list.Body); items = d.RootElement.GetProperty("items").EnumerateArray().Select(e => e.Clone()).ToList(); } catch (Exception e) when (e is JsonException || e is KeyNotFoundException || e is InvalidOperationException) { } }
                items = items.Where(InventoryManagerWindow.IsActive).ToList();   // a gesture the person turned off (Desativar) keeps its word but does not answer it
                var pending = items.Count; if (pending == 0) { done(); return; }
                foreach (var item in items)
                {
                    var id = Guid.TryParse(item.GetProperty("itemId").GetString(), out var g) ? g : Guid.Empty; var name = item.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                    host.Then(_c.Api.ApiAsync("GET", TextItemWindow.Route + "/" + id), read =>
                    {
                        if (read.Status == 200) { var text = Json.One(read.Body).Text("text"); var trigger = GestureScript.Trigger(text); if (trigger.Length > 0 && !found.ContainsKey(trigger)) found[trigger] = (id, name, GestureScript.Steps(text)); }
                        if (--pending == 0) done();
                    });
                }
            });
        }
    }
}
