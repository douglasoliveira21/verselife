using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// The private conversations: on the left the list (pinned first, with what is unread, and the archived ones), on the right the conversation with its messages. Each message can be
    /// answered, copied, edited (the sender, for fifteen minutes), deleted for oneself (the other person keeps it) and reported; the conversation can be searched, pinned, archived, silenced,
    /// the person's profile opened or the person blocked. Everything goes through <c>/api/v1/social</c>; the server keeps the history, the marks and who may do what.
    /// </summary>
    public sealed class ConversationsWindow : FloatingWindow
    {
        public const string Api = "/api/v1/social";
        public const int PageSize = 50;
        private readonly ApiContext _c; private readonly ScrollView _list, _log; private readonly Label _title, _status, _banner; private readonly TextField _field, _search;
        private readonly Button _send, _older; private readonly VisualElement _head, _replyBar; private readonly Label _replyText;
        private readonly List<JsonElement> _messages = new List<JsonElement>(); private Guid _with; private string _withName = ""; private int _page = 1; private bool _hasMore, _showArchived, _searching;
        private Guid _replyTo, _editing; private JsonElement _current; private string _confirm = "";

        public Guid With => _with;
        public int ListCount { get; private set; }
        public int MessageCount => _messages.Count;
        public string Status => _status.text;
        public string Banner => _banner.text;
        public TextField Field => _field;
        public IReadOnlyList<JsonElement> Messages => _messages;
        public bool Editing => _editing != Guid.Empty;
        public Guid Replying => _replyTo;

        public ConversationsWindow(ApiContext context) : base(context.Ui, "conversations", "Conversas", 680f, 500f, new Vector2(300, 80))
        {
            _c = context;
            var row = UiKit.Row(); row.style.flexGrow = 1; row.style.minHeight = 0;
            var left = new VisualElement(); left.style.width = 220; left.style.flexShrink = 0; left.style.marginRight = 8;
            var tabs = UiKit.Row(UiKit.Button("Conversas", () => { _showArchived = false; LoadList(); }), UiKit.Button("Arquivadas", () => { _showArchived = true; LoadList(); })); tabs.AddToClassList("lv-tabs"); left.Add(tabs);
            _list = new ScrollView(); _list.style.flexGrow = 1; left.Add(_list); row.Add(left);
            var right = new VisualElement(); right.style.flexGrow = 1; right.style.flexShrink = 1; right.style.minWidth = 0;
            _head = new VisualElement(); _head.style.minHeight = 56; _title = UiKit.Text("Escolha uma conversa", "lv-bold"); _head.Add(_title); right.Add(_head);
            _search = UiKit.Field("Buscar nesta conversa", false, 60); _search.style.display = DisplayStyle.None; _search.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) LoadMessages(); }, TrickleDown.TrickleDown); right.Add(_search);
            _older = UiKit.Button("Mensagens anteriores", LoadOlder, "lv-btn-flat"); _older.style.display = DisplayStyle.None; right.Add(_older);
            _log = new ScrollView(); _log.style.flexGrow = 1; right.Add(_log);
            _banner = UiKit.Text("", "lv-small", "lv-muted"); _banner.style.whiteSpace = WhiteSpace.Normal; right.Add(_banner);
            _replyBar = UiKit.Row(); _replyBar.style.display = DisplayStyle.None; _replyText = UiKit.Text("", "lv-small", "lv-muted"); _replyText.style.flexGrow = 1; _replyBar.Add(_replyText); _replyBar.Add(UiKit.Button("Cancelar", ClearComposer, "lv-btn-flat")); right.Add(_replyBar);
            _field = UiKit.Field("", false, 2000); _field.multiline = false; _field.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { Send(); e.StopPropagation(); } }, TrickleDown.TrickleDown);
            _send = UiKit.Button("Enviar", () => Send(), "lv-btn-primary"); var compose = UiKit.Row(_field, _send); _field.style.flexGrow = 1; compose.style.minHeight = 40; right.Add(compose);
            _status = UiKit.Text("", "lv-small", "lv-muted"); right.Add(_status); row.Add(right); Body.Add(row);
            _c.FollowWhileShown(this, OnLive); LoadList();
        }

        private void Say(string text, bool error = false) { _status.text = text; _status.EnableInClassList("lv-bad", error); }
        private void Call(string method, string path, string json, Action<int, string> done) => this.Then(_c.Api.ApiAsync(method, path, json), r => done(r.Status, r.Body));

        // ---- the list ----

        /// <summary>The words under a conversation in the list.</summary>
        public static string PreviewOf(JsonElement row) => (new Row(row).Flag("lastFromMe") ? "Você: " : "") + new Row(row).Text("preview");

        public void LoadList() => Call("GET", Api + "/conversations?archived=" + (_showArchived ? "true" : "false"), null, (status, body) =>
        {
            _list.Clear(); if (status != 200) { Say(UiTasks.Explain(status), true); return; }
            var rows = Json.Rows(body); ListCount = rows.Count;
            if (rows.Count == 0) _list.Add(UiKit.Text(_showArchived ? "Nenhuma conversa arquivada." : "Nenhuma conversa ainda: escolha um amigo e mande uma mensagem.", "lv-small", "lv-muted"));
            foreach (var row in rows) _list.Add(ListRow(row));
        });

        private VisualElement ListRow(Row row)
        {
            var id = row.Id("userId"); var name = row.First("displayName", "username"); var unread = (int)row.Number("unread");
            var title = UiKit.Text((row.Flag("pinned") ? "📌 " : "") + name + (row.Flag("muted") ? " (sem avisos)" : ""), unread > 0 ? "lv-bold" : "lv-text"); title.style.flexGrow = 1;
            var top = UiKit.Row(title); if (unread > 0) { var badge = UiKit.Text(unread > 99 ? "99+" : unread.ToString(), "lv-badge"); badge.style.position = Position.Relative; top.Add(badge); }
            var preview = UiKit.Text(PreviewOf(row.Element), "lv-small", "lv-muted"); preview.style.whiteSpace = WhiteSpace.NoWrap; preview.style.overflow = Overflow.Hidden; preview.style.textOverflow = TextOverflow.Ellipsis;
            var box = new Button(() => Talk(id, name)) { name = "conversation-" + id.ToString("N").Substring(0, 8) }; box.AddToClassList("lv-btn"); box.AddToClassList("bt-row"); box.EnableInClassList("bt-row-on", id == _with);
            box.style.flexDirection = FlexDirection.Column; box.style.alignItems = Align.Stretch; box.style.unityTextAlign = TextAnchor.MiddleLeft; box.Add(top); box.Add(preview); return box;
        }

        // ---- one conversation ----

        /// <summary>Opens the conversation with a person (a new one when there is none yet).</summary>
        public void Talk(Guid id, string name)
        {
            _with = id; _withName = name ?? ""; _page = 1; _messages.Clear(); _searching = false; _search.style.display = DisplayStyle.None; _search.value = ""; ClearComposer(); _confirm = ""; _settings = default; BuildHead(default);
            LoadMessages(); LoadList(); LoadHeadSettings();
        }

        private void BuildHead(JsonElement settings)
        {
            _head.Clear(); _title.text = _withName.Length > 0 ? _withName : "Conversa"; _head.Add(_title); if (_with == Guid.Empty) return;
            var row = new Row(settings); var pinned = row.Flag("pinned"); var archived = row.Flag("archived"); var muted = row.Flag("muted");
            var bar = UiKit.Row(UiKit.Button("Perfil", () => new ProfileHubWindow(_c, _with).Open(), "lv-btn-flat"), UiKit.Button(pinned ? "Desafixar" : "Fixar", () => Setting(new { pinned = !pinned }), "lv-btn-flat"),
                UiKit.Button(archived ? "Desarquivar" : "Arquivar", () => Setting(new { archived = !archived }), "lv-btn-flat"), UiKit.Button(muted ? "Ativar avisos" : "Silenciar", () => Setting(new { muted = !muted }), "lv-btn-flat"),
                UiKit.Button("Buscar", ToggleSearch, "lv-btn-flat"), UiKit.Button(_confirm == "block" ? "Confirmar bloqueio" : "Bloquear", () => { if (_confirm != "block") { _confirm = "block"; BuildHead(settings); return; } _confirm = ""; Block(); }, "lv-btn-flat")); bar.style.flexWrap = Wrap.Wrap; _head.Add(bar);
        }

        private JsonElement _settings;
        private void Setting(object body) => Call("PUT", Api + "/conversations/" + _with + "/settings", JsonSerializer.Serialize(body), (s, text) =>
        {
            if (s >= 200 && s < 300) { Say("Conversa atualizada."); LoadList(); LoadHeadSettings(); return; }
            Say(text != null && text.Contains("too_many_pinned") ? "Você já fixou 5 conversas." : UiTasks.Explain(s, text), true);
        });

        private void LoadHeadSettings() => Call("GET", Api + "/conversations?archived=false", null, (s, body) => { if (s == 200) FindSettings(body); Call("GET", Api + "/conversations?archived=true", null, (s2, b2) => { if (s2 == 200) FindSettings(b2); }); });
        private void FindSettings(string body) { foreach (var row in Json.Rows(body)) if (row.Id("userId") == _with) { _settings = row.Element; BuildHead(_settings); return; } }

        private void Block() => Call("POST", Api + "/blocks/" + _with, "{}", (s, body) => { if (s >= 200 && s < 300) { _c.Notices.Show(_withName + " foi bloqueado.", NoticeKind.Info); Say(_withName + " foi bloqueado."); LoadList(); } else Say(UiTasks.Explain(s, body), true); });

        private void ToggleSearch() { _searching = !_searching; _search.style.display = _searching ? DisplayStyle.Flex : DisplayStyle.None; if (!_searching) { _search.value = ""; LoadMessages(); } else _search.Focus(); }

        /// <summary>The address of a page of the conversation, with the search text when there is one.</summary>
        public static string MessagesPath(Guid with, int page, string query) => Api + "/conversations/" + with + "/messages?page=" + Math.Max(1, page) + "&pageSize=" + PageSize + (string.IsNullOrWhiteSpace(query) ? "" : "&q=" + Uri.EscapeDataString(query.Trim()));

        public void LoadMessages()
        {
            if (_with == Guid.Empty) return; var with = _with; _page = 1;
            Call("GET", MessagesPath(with, 1, _search.value), null, (status, body) =>
            {
                if (with != _with) return; if (status != 200) { Say(UiTasks.Explain(status), true); return; }
                _messages.Clear(); _messages.AddRange(ItemsOf(body, out _hasMore)); Draw(true); if (string.IsNullOrWhiteSpace(_search.value)) MarkRead();
            });
        }

        private void LoadOlder()
        {
            if (_with == Guid.Empty || !_hasMore) return; var with = _with; var next = _page + 1;
            Call("GET", MessagesPath(with, next, _search.value), null, (status, body) =>
            {
                if (with != _with || status != 200) return; _page = next; var older = ItemsOf(body, out _hasMore); _messages.InsertRange(0, older); Draw(false);
            });
        }

        private static List<JsonElement> ItemsOf(string body, out bool hasMore)
        {
            hasMore = false; try { using var d = JsonDocument.Parse(body); hasMore = d.RootElement.TryGetProperty("hasMore", out var h) && h.ValueKind == JsonValueKind.True; return d.RootElement.GetProperty("items").EnumerateArray().Select(e => e.Clone()).ToList(); }
            catch (Exception e) when (e is JsonException || e is KeyNotFoundException || e is InvalidOperationException) { return new List<JsonElement>(); }
        }

        private void MarkRead() => Call("POST", Api + "/conversations/" + _with + "/read", "{}", (s, _) => { if (s == 200) LoadList(); });

        // ---- drawing the messages ----

        /// <summary>The state of a message of one's own, in words.</summary>
        public static string MarkOf(Row message) => !message.Flag("fromMe") ? "" : message.Text("readAt").Length > 0 ? "lida" : message.Text("deliveredAt").Length > 0 ? "entregue" : "enviada";

        private void Draw(bool toEnd)
        {
            _log.Clear(); _older.style.display = _hasMore ? DisplayStyle.Flex : DisplayStyle.None;
            if (_messages.Count == 0) _log.Add(UiKit.Text(string.IsNullOrWhiteSpace(_search.value) ? "Nenhuma mensagem ainda. Escreva a primeira." : "Nada com esse texto.", "lv-small", "lv-muted"));
            foreach (var message in _messages) _log.Add(Bubble(new Row(message)));
            if (toEnd) _log.schedule.Execute(() => _log.scrollOffset = new Vector2(0, float.MaxValue / 2f)).StartingIn(30);
        }

        private VisualElement Bubble(Row m)
        {
            var id = m.Id("id"); var mine = m.Flag("fromMe"); var box = new VisualElement { name = "message-" + id.ToString("N").Substring(0, 8) }; box.style.marginBottom = 6; box.style.alignItems = mine ? Align.FlexEnd : Align.FlexStart;
            var inner = new VisualElement(); inner.AddToClassList("lv-paper"); inner.style.maxWidth = Length.Percent(88); inner.style.paddingLeft = inner.style.paddingRight = 10; inner.style.paddingTop = inner.style.paddingBottom = 6;
            var reply = m.Child("replyTo"); if (reply.Has("id")) { var quote = UiKit.Text((reply.Flag("fromMe") ? "Você" : _withName) + ": " + reply.Text("preview"), "lv-small", "lv-muted"); quote.style.whiteSpace = WhiteSpace.Normal; inner.Add(quote); }
            var text = UiKit.Text(m.Text("content"), mine ? "lv-accent" : "lv-text"); text.style.whiteSpace = WhiteSpace.Normal; text.selection.isSelectable = true; inner.Add(text);
            var when = DateTimeOffset.TryParse(m.Text("createdAt"), out var at) ? at.ToLocalTime().ToString("HH:mm") : ""; var meta = when + (m.Text("editedAt").Length > 0 ? " · editada" : "") + (mine && MarkOf(m).Length > 0 ? " · " + MarkOf(m) : "");
            var line = UiKit.Row(UiKit.Text(meta, "lv-small", "lv-muted")); var more = UiKit.Button("⋯", () => ToggleActions(box, m), "lv-btn-flat"); more.name = "more-" + id.ToString("N").Substring(0, 8); line.Add(more); inner.Add(line); box.Add(inner); return box;
        }

        private void ToggleActions(VisualElement box, Row m)
        {
            var existing = box.Q<VisualElement>("actions"); if (existing != null) { existing.RemoveFromHierarchy(); return; }
            var id = m.Id("id"); var actions = UiKit.Row(UiKit.Button("Responder", () => Reply(m), "lv-btn-flat"), UiKit.Button("Copiar", () => Copy(m.Text("content")), "lv-btn-flat")); actions.name = "actions"; actions.style.flexWrap = Wrap.Wrap;
            if (m.Flag("canEdit")) actions.Add(UiKit.Button("Editar", () => Edit(m), "lv-btn-flat"));
            actions.Add(UiKit.Button("Excluir para mim", () => HideMessage(id), "lv-btn-flat")); if (!m.Flag("fromMe")) actions.Add(UiKit.Button("Denunciar", () => Report(id), "lv-btn-flat")); box.Add(actions);
        }

        // ---- what can be done with a message ----

        public void Reply(Row m) { _editing = Guid.Empty; _replyTo = m.Id("id"); _replyText.text = "Respondendo: " + m.Text("content"); _replyBar.style.display = DisplayStyle.Flex; _field.Focus(); }
        public static void Copy(string text) { GUIUtility.systemCopyBuffer = text ?? ""; }
        public void Edit(Row m) { _replyTo = Guid.Empty; _editing = m.Id("id"); _replyText.text = "Editando a mensagem"; _replyBar.style.display = DisplayStyle.Flex; _field.value = m.Text("content"); _field.Focus(); }
        public void ClearComposer() { _replyTo = Guid.Empty; _editing = Guid.Empty; _replyBar.style.display = DisplayStyle.None; _field.value = ""; }

        public void HideMessage(Guid id) => Call("DELETE", Api + "/messages/" + id + "/mine", null, (s, body) => { if (s >= 200 && s < 300) { Say("Mensagem excluída só para você."); LoadMessages(); LoadList(); } else Say(UiTasks.Explain(s, body), true); });

        public void Report(Guid id) => Call("POST", Api + "/reports", JsonSerializer.Serialize(new { reportedUserId = _with, messageId = id, reason = "Mensagem denunciada na conversa privada" }), (s, body) => { if (s >= 200 && s < 300) { _c.Notices.Show("Denúncia enviada.", NoticeKind.Good); Say("Denúncia enviada."); } else Say(UiTasks.Explain(s, body), true); });

        /// <summary>Sends what is in the box: a new message, an answer, or the new text of a message being edited. False when there is nothing to send.</summary>
        public bool Send()
        {
            var text = ChatPanel.Clean(_field.value); if (text == null || _with == Guid.Empty) return false;
            if (_editing != Guid.Empty)
            {
                var editing = _editing; Call("PUT", Api + "/messages/" + editing, JsonSerializer.Serialize(new { content = text }), (s, body) => { if (s >= 200 && s < 300) { ClearComposer(); LoadMessages(); LoadList(); } else Say(Words(s, body), true); }); return true;
            }
            var request = JsonSerializer.Serialize(new { content = text, recipientUserId = _with, replyToMessageId = _replyTo == Guid.Empty ? (Guid?)null : _replyTo, clientMessageId = Guid.NewGuid().ToString("N") });
            Call("POST", Api + "/messages", request, (s, body) => { if (s >= 200 && s < 300) { ClearComposer(); Say(""); LoadMessages(); LoadList(); } else Say(Words(s, body), true); }); return true;
        }

        /// <summary>A refusal in words.</summary>
        public static string Words(int status, string body)
        {
            var text = body ?? "";
            if (text.Contains("friend_permission")) return "Essa pessoa não está recebendo mensagens suas.";
            if (text.Contains("privacy_messages")) return "Essa pessoa não recebe suas mensagens (privacidade).";
            if (text.Contains("edit_window_closed")) return "Só dá para editar nos 15 minutos depois de enviar.";
            if (text.Contains("bad_reply")) return "Não dá para responder a essa mensagem.";
            return status == 403 ? "Não foi possível enviar: a conversa está bloqueada." : status == 429 ? "Devagar: muitas mensagens seguidas." : UiTasks.Explain(status, body);
        }

        // ---- live ----

        private void OnLive(string type, JsonElement data)
        {
            var from = ApiContext.Field(data, type == "messages_read" ? "by" : "from");
            if (type is "message" or "message_edited" or "messages_read") { if (from == _with.ToString()) LoadMessages(); LoadList(); }
        }
    }
}
