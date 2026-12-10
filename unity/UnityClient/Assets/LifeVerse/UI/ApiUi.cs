using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>What the windows that talk to the platform need: the interface, the signed-in API client, the notices, and how to go to another island.</summary>
    public sealed class ApiContext
    {
        public UiRoot Ui; public LifeVerse.Unity.World.IslandEntryClient Api; public NotificationCenter Notices;
        public Func<Guid> CurrentIsland = () => Guid.Empty;
        /// <summary>Where the person stands now (island and position), for a landmark made from the inventory; null outside an island.</summary>
        public Func<(Guid Island, Vector3 Position)?> Here = () => null;
        /// <summary>Makes a gesture of the game on the avatar (false when it cannot now), stops the gestures, and says a line in the chat of the island.</summary>
        public Func<string, bool> PlayGesture = _ => false; public Action StopGestures = () => { }; public Func<string, bool> SayInChat = _ => false;
        /// <summary>An item of the inventory let go outside every window (the world under the cursor); the bool is Ctrl held. False when the cursor was not over the world (null outside the game).</summary>
        public Func<DroppedItem, bool, bool> DropInWorld;
        /// <summary>An item of the inventory let go on the Conteúdo tab of the Construir window (set while that tab exists).</summary>
        public Action<DroppedItem> DropOnContent;
        /// <summary>"Colocar no mundo" from the menu of the right button of the inventory: the item goes where the camera looks (false when there is no island or nowhere to put it).</summary>
        public Func<DroppedItem, bool> PlaceItem;
        /// <summary>"Aplicar no objeto escolhido": a picture of the inventory on the object chosen in the building tools; <see cref="ObjectChosen"/> says whether there is one.</summary>
        public Func<DroppedItem, bool> ApplyTexture; public Func<bool> ObjectChosen = () => false;
        /// <summary>Whether the cursor is over the own avatar in the world now (an item let go there is worn or attached).</summary>
        public Func<bool> OverOwnAvatar = () => false;
        /// <summary>Opens one more window of the inventory and gives its number (0 when no more fit).</summary>
        public Func<int> OpenAnotherInventory;
        /// <summary>Whether the live link with the platform is up (null: not known), shown at the bottom of the inventory.</summary>
        public Func<bool?> LiveConnected;
        /// <summary>Puts a material of the inventory (its JSON) on the objects chosen in Construir; false when none is chosen. Null outside the game.</summary>
        public Func<string, string, bool> ApplyMaterial;
        /// <summary>Inventário › Tocar no mundo: plays an animation of the inventory on the own avatar for everyone nearby (once or over and over); null when it plays, otherwise why not.</summary>
        public Func<Guid, bool, System.Threading.Tasks.Task<string>> PlayInWorld;
        /// <summary>Opens the world map on an island and a spot of it (meters from its centre). Null outside the game.</summary>
        public Action<Guid, float, float> ShowOnMap;
        /// <summary>The sky of the island the person is on (for the hour and weather only for them); null outside an island.</summary>
        public Func<LifeVerse.Unity.World.IslandEnvironment> Sky;
        /// <summary>The attachments of the body changed outside its window (the avatar shown is brought up to date); and opening that window.</summary>
        public Action AttachmentsChanged, OpenAttachments;
        /// <summary>"Anexar à HUD" on an item of the inventory: asks for the point of the screen and wears it there (item id, name).</summary>
        public Action<Guid, string> AttachToHud;
        /// <summary>Opens a shape or a skin of the inventory in the appearance editor (set by the game inside an island).</summary>
        public Action<Guid> OpenAppearance;
        /// <summary>Opens a private or group conversation as a tab of the chat (null outside the game).</summary>
        public Action<Guid, string, bool> OpenConversation;
        /// <summary>Leaves the island and enters another one.</summary>
        /// <summary>Travels to a spot of an island (meters from its centre; null: where the island spawns people).</summary>
        public Action<Guid, float?, float?> TravelTo;
        public Action<Guid> EnterIsland = _ => { };
        /// <summary>Sends a message to the island the person is in (false without a connection); what the scripts of the island send back comes through <see cref="IslandScript"/>.</summary>
        public Func<string, bool> SendToIsland;
        public event Action<string> IslandScript;
        public void RaiseIslandScript(string json) => IslandScript?.Invoke(json);
        /// <summary>An event of the live channel (type, data and the raw JSON), for windows that update themselves (group chat, private messages, the wallet).</summary>
        public event Action<string, JsonElement, string> Live;
        public void RaiseLive(string type, JsonElement data, string json) => Live?.Invoke(type, data, json);
        /// <summary>Something changed that may change the group the person shows over their name (null outside the game).</summary>
        public Action OwnGroupChanged;

        /// <summary>Whether a change sent to the platform may change the group shown over the name: wearing one or none, entering or leaving, cargos and titles. What is only written in a group does not.</summary>
        public static bool MayChangeOwnGroup(string method, string path)
        {
            if (method == "GET" || path == null || !path.StartsWith("/api/v1/groups", StringComparison.Ordinal)) return false;
            foreach (var other in new[] { "/chat", "/announcements", "/events", "/proposals", "/treasury", "/notifications", "/lands" }) if (path.Contains(other)) return false;
            return true;
        }

        /// <summary>Listens to the live channel only while <paramref name="host"/> is on screen (a closed window stops listening).</summary>
        public void FollowWhileShown(VisualElement host, Action<string, JsonElement> handler)
        {
            Action<string, JsonElement, string> relay = (type, data, _) => handler(type, data); var on = false;
            void Start() { if (!on) { Live += relay; on = true; } } void Stop() { if (on) { Live -= relay; on = false; } }
            host.RegisterCallback<AttachToPanelEvent>(_ => Start()); host.RegisterCallback<DetachFromPanelEvent>(_ => Stop()); if (host.panel != null) Start();
        }

        /// <summary>A text field of a live event's data ("" when it is not there).</summary>
        public static string Field(JsonElement data, string name) => data.ValueKind == JsonValueKind.Object && data.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    }

    /// <summary>One element of a JSON list the API sent, with tolerant readers (the API is camelCase; a field that is not there gives the fallback).</summary>
    public readonly struct Row
    {
        private readonly JsonElement _e;
        public Row(JsonElement element) { _e = element; }
        public bool Has(string name) => _e.ValueKind == JsonValueKind.Object && _e.TryGetProperty(name, out _);
        public string Text(string name, string fallback = "") => _e.ValueKind == JsonValueKind.Object && _e.TryGetProperty(name, out var v) ? v.ValueKind == JsonValueKind.String ? v.GetString() ?? fallback : v.ValueKind == JsonValueKind.Null ? fallback : v.ToString() : fallback;
        public string First(params string[] names) { foreach (var name in names) { var text = Text(name); if (text.Length > 0) return text; } return ""; }
        public long Number(string name, long fallback = 0) => _e.ValueKind == JsonValueKind.Object && _e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : fallback;
        public bool Flag(string name) => _e.ValueKind == JsonValueKind.Object && _e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
        public Guid Id(params string[] names) { foreach (var name in names.Length == 0 ? new[] { "id" } : names) if (Guid.TryParse(Text(name), out var id)) return id; return Guid.Empty; }
        public JsonElement Element => _e;
        /// <summary>A nested object (empty when it is not there).</summary>
        public Row Child(string name) => _e.ValueKind == JsonValueKind.Object && _e.TryGetProperty(name, out var v) ? new Row(v) : new Row(default);
    }

    public static class Json
    {
        /// <summary>The rows of an answer that is a list, or an object holding one (items, data, results, messages, entries). Empty when it is neither.</summary>
        public static List<Row> Rows(string body)
        {
            var rows = new List<Row>();
            try
            {
                using var document = JsonDocument.Parse(body); var root = document.RootElement; JsonElement list = default; var found = false;
                if (root.ValueKind == JsonValueKind.Array) { list = root; found = true; }
                else if (root.ValueKind == JsonValueKind.Object) foreach (var name in new[] { "items", "data", "results", "messages", "entries", "transactions", "islands", "people", "friends", "groups", "requests", "parcels", "gallery", "versions" }) if (root.TryGetProperty(name, out list) && list.ValueKind == JsonValueKind.Array) { found = true; break; }
                if (found) foreach (var item in list.EnumerateArray()) rows.Add(new Row(item.Clone()));
            }
            catch (JsonException) { }
            return rows;
        }

        public static Row One(string body) { try { using var document = JsonDocument.Parse(body); return new Row(document.RootElement.Clone()); } catch (JsonException) { return new Row(default); } }
    }

    /// <summary>Lets a window wait for a call to the API without blocking: the callback runs on the interface thread when the task is done.</summary>
    public static class UiTasks
    {
        public static void Then<T>(this VisualElement host, Task<T> task, Action<T> done)
        {
            IVisualElementScheduledItem item = null;
            item = host.schedule.Execute(() => { if (!task.IsCompleted) return; item.Pause(); if (task.IsFaulted || task.IsCanceled) return; done(task.Result); }).Every(40);
        }

        /// <summary>The words for what the API answered when it was not a success.</summary>
        /// <summary>The generic sentence for the status, but when the API said why (message, detail or title of its answer) that reason is used.</summary>
        public static string Explain(int status, string body)
        {
            if (status >= 400 && status < 500 && status != 401 && !string.IsNullOrEmpty(body))
            {
                var row = Json.One(body); var why = row.First("message", "detail", "error", "title");
                if (why.Length > 0 && why.Length < 240) return why;
            }
            return Explain(status);
        }

        public static string Explain(int status) => status switch
        {
            0 => "Sem resposta da API.", 401 => "Sua sessão acabou. Entre de novo.", 403 => "Você não tem permissão para isso.", 404 => "Não encontrado.", 409 => "O pedido conflita com o que já existe.", 429 => "Muitos pedidos. Espere um pouco.", >= 500 => "A API está com problemas (" + status + ").", _ => "A API recusou o pedido (" + status + ").",
        };
    }
}
