using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// People and conversations: Amigos (the friends, with a message and a remove button each, and a way to ask someone by their identifier), Pedidos (friend requests to accept or
    /// decline), Mensagens (the private conversation with a friend: the last 50 messages, a field to answer) and Grupos (the groups the person belongs to, with a leave button).
    /// Everything is the platform's own social API (/api/v1/social/...); the server decides who may do what and rate-limits the messages.
    /// </summary>
    public sealed class SocialWindow : FloatingWindow
    {
        private readonly ApiContext _c; private readonly Dictionary<string, VisualElement> _tabs = new Dictionary<string, VisualElement>(); private readonly Dictionary<string, Button> _buttons = new Dictionary<string, Button>();
        private readonly ScrollView _friends, _requests, _groups, _log; private readonly TextField _chatInput, _addId; private readonly Label _talkingTo, _status;
        private Guid _with;
        public string CurrentTab { get; private set; }
        public ConversationPane IslandChat { get; }
        public Guid Conversation => _with;
        public int LiveMessages { get; private set; }
        public int FriendCount => FriendsShown;
        public int MessageCount => _log.contentContainer.childCount;

        public SocialWindow(ApiContext context) : base(context.Ui, "social", "Social", 440f, 590f, new Vector2(460, 90))
        {
            _c = context; var bar = UiKit.Row(); bar.style.marginBottom = 6;
            foreach (var name in new[] { "Amigos", "Pedidos", "Mensagens", "Grupos", "Ilha" }) { var captured = name; var button = UiKit.Button(name, () => Show(captured)); _buttons[name] = button; bar.AddToClassList("lv-tabs"); bar.Add(button); var tab = new VisualElement(); tab.style.flexGrow = 1; tab.style.display = DisplayStyle.None; _tabs[name] = tab; }
            Body.Add(bar); _status = UiKit.Text("", "lv-small", "lv-muted"); Body.Add(_status);
            _friends = new ScrollView(); _friends.style.flexGrow = 1; _addId = UiKit.Field("Pedir amizade (identificador da pessoa)", false, 40); var ask = UiKit.Button("Pedir amizade", AskFriend); _tabs["Amigos"].Add(_friends); _tabs["Amigos"].Add(_addId); _tabs["Amigos"].Add(ask);
            _requests = new ScrollView(); _requests.style.flexGrow = 1; _tabs["Pedidos"].Add(_requests);
            _talkingTo = UiKit.Text("Escolha um amigo na aba Amigos.", "lv-muted"); _log = new ScrollView(); _log.style.flexGrow = 1; _chatInput = UiKit.Field("", false, 600); _chatInput.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) SendMessage(); }, TrickleDown.TrickleDown);
            _tabs["Mensagens"].Add(_talkingTo); _tabs["Mensagens"].Add(_log); _tabs["Mensagens"].Add(_chatInput);
            _groups = new ScrollView(); _groups.style.flexGrow = 1; _tabs["Grupos"].Add(_groups);
            IslandChat = new ConversationPane(context, () => "/api/v1/social/messages?channel=local&page=1&pageSize=50", text => JsonSerializer.Serialize(new { content = text, islandId = context.CurrentIsland(), clientMessageId = Guid.NewGuid().ToString("N") }));
            _tabs["Ilha"].Add(UiKit.Text("As mensagens da ilha na plataforma (o histórico fica guardado; o chat ao vivo é o da barra de baixo).", "lv-muted", "lv-small")); _tabs["Ilha"].Add(IslandChat);
            foreach (var tab in _tabs.Values) Body.Add(tab);
            Show("Amigos");
            // live: a message from the person on screen shows at once; a new or accepted friendship refreshes the lists
            _c.FollowWhileShown(this, (type, data) => { if (type == "message" && _with != Guid.Empty && ApiContext.Field(data, "from") == _with.ToString()) { LiveMessages++; LoadMessages(); } else if (type == "friend_request" || type == "friend_declined") LoadRequests(); else if (type == "friend_accepted") { LoadFriends(); LoadRequests(); } });
        }

        public void Show(string tab)
        {
            CurrentTab = tab; foreach (var pair in _tabs) pair.Value.style.display = pair.Key == tab ? DisplayStyle.Flex : DisplayStyle.None; foreach (var pair in _buttons) pair.Value.EnableInClassList("lv-btn-selected", pair.Key == tab);
            if (tab == "Amigos") LoadFriends(); else if (tab == "Pedidos") LoadRequests(); else if (tab == "Mensagens") LoadMessages(); else LoadGroups();
        }

        private void Say(string text, bool error = false) { _status.text = text; _status.EnableInClassList("lv-bad", error); }

        private void Call(string method, string path, string json, Action<int, string> done) => this.Then(_c.Api.ApiAsync(method, path, json), r => done(r.Status, r.Body));

        /// <summary>The friends, with their state: favourites first, then each list, then the rest. A friend who lets you see where they are shows the island; "Ir" takes you there when they allow it.</summary>
        public void LoadFriends() => Call("GET", "/api/v1/social/friends/detailed", null, (status, body) =>
        {
            _friends.Clear(); if (status != 200) { Say(UiTasks.Explain(status), true); return; }
            var rows = Json.Rows(body); Say(rows.Count == 0 ? "Você ainda não tem amigos." : ""); FriendsShown = rows.Count;
            foreach (var (title, group) in FriendGroups(rows))
            {
                var head = UiKit.Text(title + " (" + group.Count + ")", "lv-small", "lv-bold"); head.style.marginTop = 6; _friends.Add(head);
                foreach (var row in group) _friends.Add(FriendRow(row));
            }
        });

        /// <summary>The friends in the order shown: "Favoritos", each list by name, then "Amigos" (the ones in no list).</summary>
        public static List<(string Title, List<Row> Rows)> FriendGroups(List<Row> rows)
        {
            var result = new List<(string, List<Row>)>(); var favorites = rows.Where(r => r.Flag("favorite")).ToList(); if (favorites.Count > 0) result.Add(("Favoritos", favorites));
            var others = rows.Where(r => !r.Flag("favorite")).ToList(); /* a favourite is shown once, on top */ foreach (var list in others.Where(r => r.Text("category").Length > 0).GroupBy(r => r.Text("category"), StringComparer.CurrentCultureIgnoreCase).OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)) result.Add((list.Select(r => r.Text("category")).OrderBy(t => t, StringComparer.Ordinal).First(), list.ToList())); // written the same way whatever the order they came in
            var rest = others.Where(r => r.Text("category").Length == 0).ToList(); if (rest.Count > 0) result.Add(("Amigos", rest));
            return result;
        }

        public int FriendsShown { get; private set; }

        public static string StatusWords(string status) => status switch { "online" => "disponível", "away" => "ausente", "busy" => "ocupado", "invisible" => "offline", _ => "offline" };

        private VisualElement FriendRow(Row row)
        {
            var id = row.Id("id"); var name = row.First("displayName", "username"); var status = row.Text("status", "offline"); var online = status != "offline" && status != "invisible";
            var dot = UiKit.Text("●", online ? "lv-good" : "lv-muted"); dot.style.marginRight = 6;
            var where = row.Text("islandName").Length > 0 ? " · " + row.Text("islandName") : ""; var seen = !online && row.Text("lastSeen").Length > 0 && DateTimeOffset.TryParse(row.Text("lastSeen"), out var at) ? " · visto " + When(at) : "";
            var info = new VisualElement(); info.style.flexGrow = 1; info.style.flexShrink = 1; info.Add(UiKit.Text(name, "lv-bold")); var sub = UiKit.Text(StatusWords(status) + where + seen, "lv-small", "lv-muted"); sub.style.whiteSpace = WhiteSpace.Normal; info.Add(sub);
            var line = UiKit.Row(dot, info);
            line.Add(UiKit.Button("Mensagem", () => { if (_c.OpenConversation != null) _c.OpenConversation(id, name, false); else Talk(id, name); }));
            if (row.Flag("canTeleport")) line.Add(UiKit.Button("Ir", () => GoTo(id, name)));
            line.Add(UiKit.Button("Ajustes", () => OpenSettings(row)));
            line.AddToClassList("lv-row"); line.style.minHeight = 60; line.style.alignItems = Align.Center; line.userData = id; return line;
        }

        private static float? Coordinate(string text) => float.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : (float?)null;

        private static string When(DateTimeOffset at) { var ago = DateTimeOffset.UtcNow - at; return ago.TotalMinutes < 1 ? "agora" : ago.TotalMinutes < 60 ? "há " + (int)ago.TotalMinutes + " min" : ago.TotalHours < 24 ? "há " + (int)ago.TotalHours + " h" : "há " + (int)ago.TotalDays + " d"; }

        /// <summary>The window of the friend's settings opened last (for the checks).</summary>
        public FriendSettingsWindow Settings { get; private set; }

        public void OpenSettings(Row row)
        {
            var grants = row.Child("grants"); Settings = new FriendSettingsWindow(_c, row.Id("id"), row.First("displayName", "username"), row.Flag("favorite"), row.Text("category"), row.Flag("muteNotifications"), key => grants.Flag(key), LoadFriends); Settings.Open();
        }

        /// <summary>"Ir": asks where the friend lets you go and travels there (the server says no when they have not allowed it).</summary>
        public void GoTo(Guid id, string name) => Call("GET", "/api/v1/social/friends/" + id + "/teleport-target", null, (status, body) =>
        {
            if (status != 200) { Say(body != null && body.Contains("friend_permission") ? name + " não deixa ninguém ir até ela ou ele." : body != null && body.Contains("offline") ? name + " não está em nenhuma ilha agora." : UiTasks.Explain(status, body), true); return; }
            var place = Json.One(body); if (Guid.TryParse(place.Text("islandId"), out var island) && _c.TravelTo != null) { _c.Notices.Show("Indo até " + name + "…", NoticeKind.Good); _c.TravelTo(island, Coordinate(place.Text("x")), Coordinate(place.Text("z"))); }
        });

        private void Remove(Guid id) => Call("DELETE", "/api/v1/social/friends/" + id, null, (status, _) => { if (status >= 200 && status < 300) { _c.Notices.Show("Amizade desfeita.", NoticeKind.Info); LoadFriends(); } else Say(UiTasks.Explain(status), true); });

        private void AskFriend()
        {
            if (!Guid.TryParse(_addId.value.Trim(), out var id)) { Say("Digite o identificador da pessoa (um código como 3f2b…).", true); return; }
            Call("POST", "/api/v1/social/friends/requests", JsonSerializer.Serialize(new { userId = id }), (status, _) => { if (status >= 200 && status < 300) { _c.Notices.Show("Pedido de amizade enviado.", NoticeKind.Good); _addId.value = ""; Say(""); } else Say(UiTasks.Explain(status), true); });
        }

        public void LoadRequests() => Call("GET", "/api/v1/social/friends/requests", null, (status, body) =>
        {
            _requests.Clear(); if (status != 200) { Say(UiTasks.Explain(status), true); return; }
            var rows = Json.Rows(body); Say(rows.Count == 0 ? "Nenhum pedido de amizade." : "");
            foreach (var row in rows)
            {
                var id = row.Id("userId", "fromUserId", "requesterId", "id"); var name = row.First("username", "displayName", "name", "fromUsername");
                var label = name.Length > 0 ? name : id.ToString().Substring(0, 8);
                var line = row.Text("direction") == "out"
                    ? UiKit.Row(UiKit.Text(label, "lv-bold"), UiKit.Text("pedido enviado", "lv-small", "lv-muted"), UiKit.Spacer(), UiKit.Button("Cancelar", () => CancelRequest(id)))
                    : UiKit.Row(UiKit.Text(label, "lv-bold"), UiKit.Spacer(),
                        UiKit.Button("Aceitar", () => Call("POST", "/api/v1/social/friends/" + id + "/accept", null, (s, _) => { if (s >= 200 && s < 300) { _c.Notices.Show("Vocês agora são amigos.", NoticeKind.Good); LoadRequests(); LoadFriends(); } else Say(UiTasks.Explain(s), true); }), "lv-btn-primary"),
                        UiKit.Button("Recusar", () => Call("POST", "/api/v1/social/friends/" + id + "/decline", null, (s, _) => LoadRequests())));
                line.AddToClassList("lv-row"); _requests.Add(line);
            }
        });

        /// <summary>Takes back a request that was sent and not answered.</summary>
        public void CancelRequest(Guid id) => Call("DELETE", "/api/v1/social/friends/requests/" + id, null, (s, _) => { if (s >= 200 && s < 300) { _c.Notices.Show("Pedido cancelado.", NoticeKind.Info); LoadRequests(); } else Say(UiTasks.Explain(s), true); });

        /// <summary>Opens the conversation with a friend.</summary>
        public void Talk(Guid id, string name) { _with = id; _talkingTo.text = "Conversa com " + name; Show("Mensagens"); }

        public void LoadMessages()
        {
            _log.Clear(); if (_with == Guid.Empty) return;
            Call("GET", "/api/v1/social/messages?channel=private&conversationWith=" + _with + "&page=1&pageSize=50", null, (status, body) =>
            {
                _log.Clear(); if (status != 200) { Say(UiTasks.Explain(status), true); return; }
                var mine = _c.Api.UserId;
                foreach (var row in Json.Rows(body).OrderBy(r => r.Text("createdAt")))
                {
                    var fromMe = Guid.TryParse(row.Text("senderUserId"), out var sender) && sender == mine; var line = UiKit.Text((fromMe ? "Você: " : "") + row.Text("content"), fromMe ? "lv-accent" : "lv-bold"); line.style.whiteSpace = WhiteSpace.Normal; line.style.marginBottom = 3; _log.Add(line);
                }
                _log.schedule.Execute(() => _log.scrollOffset = new Vector2(0, float.MaxValue / 2f)).StartingIn(30);
            });
        }

        public bool SendMessage()
        {
            var text = ChatPanel.Clean(_chatInput.value); if (text == null || _with == Guid.Empty) return false;
            Call("POST", "/api/v1/social/messages", JsonSerializer.Serialize(new { content = text, recipientUserId = _with, clientMessageId = Guid.NewGuid().ToString("N") }), (status, _) => { if (status >= 200 && status < 300) { _chatInput.value = ""; LoadMessages(); } else Say(UiTasks.Explain(status), true); });
            return true;
        }

        public TextField MessageField => _chatInput;

        public void LoadGroups() => Call("GET", "/api/v1/social/groups", null, (status, body) =>
        {
            _groups.Clear(); if (status != 200) { Say(UiTasks.Explain(status), true); return; }
            var rows = Json.Rows(body); Say(rows.Count == 0 ? "Você não está em nenhum grupo." : "");
            foreach (var row in rows)
            {
                var id = row.Id("groupId", "id"); var line = UiKit.Row(UiKit.Text(row.First("name", "title"), "lv-bold"), UiKit.Spacer(), UiKit.Text(row.First("role", "memberRole"), "lv-muted"), UiKit.Button("Sair", () => Call("POST", "/api/v1/social/groups/" + id + "/leave", null, (s, _) => { if (s >= 200 && s < 300) LoadGroups(); else Say(UiTasks.Explain(s), true); })));
                line.AddToClassList("lv-row"); _groups.Add(line);
            }
        });
    }
}
