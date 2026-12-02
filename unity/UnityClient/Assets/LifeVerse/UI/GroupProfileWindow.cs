using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using LifeVerse.Shared.Groups;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// The profile of a group, as in the Godot client, in ten tabs: Geral (who leads, how one enters, join or leave), Membros (requests, invites, role, mute, kick, ban), Cargos (ranks and titles), Permissões (what each
    /// role may do), Avisos (pinned notices with a deadline), Chat, Terrenos (land given to the group, give one, give one back), Economia (the chest: give, take out, freeze, statement), Propostas (votes) and
    /// Configurações (the profile of the group, notifications, the bans, the history, passing the leadership and dissolving). What a member sees and may do follows their role (the API decides).
    /// </summary>
    public sealed class GroupProfileWindow : SectionWindow
    {
        public static readonly (string Id, string Text)[] Sections =
        {
            ("geral", "Geral"), ("membros", "Membros"), ("cargos", "Cargos"), ("permissoes", "Permissões"), ("avisos", "Avisos"), ("chat", "Chat"), ("terrenos", "Terrenos"), ("economia", "Economia"), ("propostas", "Propostas"), ("eventos", "Eventos"), ("loja", "Loja"), ("configuracoes", "Configurações"),
        };
        public static readonly (string Id, string Text)[] Criteria = { ("majority", "Maioria simples"), ("absolute", "Maioria absoluta (mais da metade de quem pode votar)"), ("two_thirds", "Dois terços") };
        private readonly Guid _group; private JsonElement _view;
        public Guid Group => _group;
        private string P => "/api/v1/groups/" + _group;

        public GroupProfileWindow(ApiContext context, Guid group) : base(context, "group-" + group.ToString("N").Substring(0, 8), "Grupo", Sections, 800f, 560f, new Vector2(300, 60), 150f) { _group = group; Show("geral");
            // the chat of this group on screen follows what arrives: a message, or the chat opened, restricted or locked
            _c.FollowWhileShown(this, (type, data) => { if ((type == "group_message" || type == "group_chat_mode") && Section == "chat" && ApiContext.Field(data, "groupId") == _group.ToString()) { if (Fields.TryGetValue("Mensagem", out var typing)) _chatDraft = typing.value; Show("chat"); } });
        }

        protected override void Fill(string section) => Get(P, view =>
        {
            _view = view.Clone(); var card = Obj(view, "card");
            _summary.text = S(card, "name") + (S(card, "tag").Length > 0 ? " [" + S(card, "tag") + "]" : "") + "  ·  " + I(card, "members") + " membros  ·  " + (Flag(card, "isMember") ? "você é " + S(view, "myRole") : "você não é membro");
            switch (section)
            {
                case "geral": General(view, card); break; case "membros": Members(); break; case "cargos": Roles(false); break; case "permissoes": Roles(true); break; case "avisos": Announcements(); break;
                case "chat": Chat(); break; case "terrenos": Lands(); break; case "economia": Economy(); break; case "propostas": Proposals(); break; case "eventos": Events(); break; case "loja": Store(); break; case "configuracoes": Settings(view, card); break;
            }
        });

        // ---- what the person may do ----
        public bool Can(string permission) => Flag(_view, "isLeader") || Arr(_view, "myPermissions").Any(p => p.ValueKind == JsonValueKind.String && p.GetString() == permission);
        private bool IsMember => Flag(Obj(_view, "card"), "isMember");
        private void Change(string method, string path, object body, string done, string reload) => Send(method, path, body, done, () => Show(reload), GroupsHubWindow.Words);

        // ---- Geral ----

        private void General(JsonElement view, JsonElement card)
        {
            if (S(card, "imageUrl").StartsWith("asset://", StringComparison.OrdinalIgnoreCase)) ShowPicture(_page, P + "/image", 120f);
            Title(S(card, "name")); if (S(card, "description").Length > 0) Line(S(card, "description"));
            if (S(view, "founderName").Length > 0 && S(view, "founderName") != S(view, "leaderName")) Line("Fundado por " + S(view, "founderName") + " (o líder agora é " + S(view, "leaderName") + ")", "lv-small", "lv-muted");
            Line("Líder: " + S(view, "leaderName") + " · criado em " + When(Date(view, "createdAt")) + " · " + GroupsHubWindow.CategoryWords(S(card, "category")) + " · " + (S(card, "privacy") == "private" ? "privado" : "público") + " · " + GroupsHubWindow.PolicyWords(S(card, "joinPolicy")).ToLowerInvariant() + (I(card, "joinFee") > 0 ? " · taxa " + Coins(I(card, "joinFee")) : ""), "lv-small", "lv-muted");
            if (S(view, "rules").Length > 0) { Title("Regras do grupo"); var rules = UiKit.Text(S(view, "rules"), "lv-small"); rules.style.whiteSpace = WhiteSpace.Normal; rules.selection.isSelectable = true; _page.Add(rules); }
            Line(I(card, "members") + " de " + I(card, "memberLimit") + " membros" + (S(card, "title").Length > 0 ? " · seu título: " + S(card, "title") : ""), "lv-small");
            if (IsMember)
            {
                Line("Seu cargo: " + S(view, "myRole") + (Date(view, "mutedUntil") is { } m && m > DateTimeOffset.UtcNow ? " · silenciado até " + When(m) : ""), "lv-small");
                Buttons(Btn(Flag(card, "isFavorite") ? "Tirar dos favoritos" : "Pôr nos favoritos", () => Change("PUT", P + "/favorite", new { favorite = !Flag(card, "isFavorite") }, Flag(card, "isFavorite") ? "Tirado dos favoritos." : S(card, "name") + " entrou nos favoritos.", "geral")));
                Buttons(Flag(card, "isActive") ? Btn("Deixar de usar como ativo", () => Change("DELETE", "/api/v1/groups/active", null, "Nenhum grupo ativo agora.", "geral")) : Btn("Usar como grupo ativo", () => Change("POST", P + "/activate", "{}", S(card, "name") + " é o seu grupo ativo.", "geral"), "lv-btn-primary"),
                    Sure("Sair do grupo", () => "Sair de " + S(card, "name") + "?", () => Change("POST", P + "/leave", "{}", "Você saiu do grupo.", "geral")));
            }
            else if (Flag(card, "requestPending")) Buttons(Btn("Cancelar o pedido", () => Change("DELETE", P + "/join", null, "Pedido cancelado.", "geral")));
            else if (!Flag(card, "banned") && S(card, "joinPolicy") != "invite") Buttons(Btn(S(card, "joinPolicy") == "open" ? "Entrar" : "Pedir para entrar", () => Change("POST", P + "/join", new { message = "", confirmFee = I(card, "joinFee") > 0 ? I(card, "joinFee") : (long?)null }, "Pedido feito.", "geral"), "lv-btn-primary"));
        }

        // ---- Membros ----

        /// <summary>The search text and the page of the member list (25 a page).</summary>
        private string _memberQuery = ""; private int _memberPage;
        public const int MemberPageSize = 25;
        public static string MembersPath(string group, string query, int page) => group + "/members?pageSize=" + MemberPageSize + "&page=" + Math.Max(0, page) + (string.IsNullOrWhiteSpace(query) ? "" : "&q=" + Uri.EscapeDataString(query.Trim()));

        private void Members() => Get(MembersPath(P, _memberQuery, _memberPage), members =>
        {
            var list = Items(members); Title(list.Count == 0 ? "Nenhum membro encontrado" : (_memberPage * MemberPageSize + 1) + " a " + (_memberPage * MemberPageSize + list.Count));
            { var find = Field("Buscar membro pelo nome", _memberQuery, 32); find.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { _memberQuery = find.value.Trim(); _memberPage = 0; Show("membros"); } }, TrickleDown.TrickleDown);
              Buttons(Btn("Buscar", () => { _memberQuery = find.value.Trim(); _memberPage = 0; Show("membros"); }), Btn("Limpar", () => { _memberQuery = ""; _memberPage = 0; Show("membros"); }), Btn("Anterior", () => { if (_memberPage > 0) { _memberPage--; Show("membros"); } }), Btn("Próxima", () => { if (list.Count == MemberPageSize) { _memberPage++; Show("membros"); } })); }
            if (Can(GroupPermissions.Invite)) { var who = Field("Convidar pelo nome", "", 32); Buttons(Btn("Convidar", () => { if (who.value.Trim().Length == 0) { Say("Digite o nome da pessoa.", true); return; } Change("POST", P + "/invites", new { username = who.value.Trim(), message = "", roleId = (Guid?)null }, "Convite enviado a " + who.value.Trim() + ".", "membros"); }, "lv-btn-primary")); }
            var roles = new List<(string Id, string Text)>();
            foreach (var m in list)
            {
                var user = G(m, "userId"); var name = S(m, "username"); var cells = new List<VisualElement> { UiKit.Text(name, "lv-bold"), UiKit.Text(S(m, "roleName") + " · desde " + When(Date(m, "joinedAt")) + (Date(m, "mutedUntil") is { } mu && mu > DateTimeOffset.UtcNow ? " · silenciado" : ""), "lv-small", "lv-muted"), UiKit.Spacer() };
                cells.Add(Btn("Perfil", () => new ProfileHubWindow(_c, user).Open()));
                if (user != _c.Api.UserId)
                {
                    if (Can(GroupPermissions.Mute)) cells.Add(Btn("Silenciar " + name, () => Change("POST", P + "/members/" + user + "/mute", new { minutes = 60, reason = "" }, name + " silenciado por 1 hora.", "membros")));
                    if (Can(GroupPermissions.Kick)) cells.Add(Sure("Expulsar " + name, () => "Expulsar " + name + "?", () => Change("POST", P + "/members/" + user + "/kick", new { reason = "" }, name + " saiu do grupo.", "membros")));
                    if (Can(GroupPermissions.Ban)) cells.Add(Sure("Banir " + name, () => "Banir " + name + "?", () => Change("POST", P + "/members/" + user + "/ban", new { reason = "", days = (int?)null }, name + " foi banido.", "membros")));
                }
                Row(user, cells.ToArray());
            }
            if (Can(GroupPermissions.AssignRoles)) Get(P + "/roles", rolesRoot =>
            {
                Title("Mudar o cargo de alguém"); var options = Items(rolesRoot).Where(r => S(r, "systemKey") != "leader").Select(r => (S(r, "id"), S(r, "name"))).ToList(); if (options.Count == 0 || list.Count == 0) return;
                var person = Choice("Pessoa", list.Select(m => (S(m, "userId"), S(m, "username"))).ToList(), S(list[0], "userId")); var role = Choice("Cargo", options, options[0].Item1);
                Buttons(Btn("Dar o cargo", () => Change("PUT", P + "/members/" + IdOf(person) + "/role", new { roleId = Guid.Parse(IdOf(role)) }, "Cargo mudado.", "membros")));
            });
            if (Can(GroupPermissions.ApproveRequests)) Get(P + "/requests", requests =>
            {
                var items = Items(requests); if (items.Count == 0) return; Title("Pedidos para entrar (" + items.Count + ")");
                foreach (var r in items) { var id = G(r, "id"); var name = S(r, "username"); Row(id, UiKit.Text(name, "lv-bold"), UiKit.Text(S(r, "message"), "lv-small", "lv-muted"), UiKit.Spacer(), Btn("Aprovar " + name, () => Change("POST", P + "/requests/" + id + "/approve", "{}", name + " entrou.", "membros"), "lv-btn-primary"), Btn("Recusar " + name, () => Change("POST", P + "/requests/" + id + "/deny", "{}", "Pedido recusado.", "membros"))); }
            });
        });

        // ---- Cargos and Permissões ----

        private void Roles(bool permissions) => Get(P + "/roles", root =>
        {
            var roles = Items(root).OrderByDescending(r => I(r, "rank")).ToList(); var manage = Can(GroupPermissions.ManageRoles);
            if (!permissions)
            {
                foreach (var r in roles)
                {
                    var id = G(r, "id"); var name = S(r, "name"); var cells = new List<VisualElement> { UiKit.Text(name, "lv-bold"), UiKit.Text("nível " + I(r, "rank") + " · " + I(r, "members") + " pessoa(s)" + (S(r, "title").Length > 0 ? " · título " + S(r, "title") : ""), "lv-small", "lv-muted"), UiKit.Spacer() };
                    if (manage && Flag(r, "canEdit") && S(r, "systemKey").Length == 0) cells.Add(Sure("Apagar o cargo " + name, () => "Apagar o cargo " + name + "?", () => Change("DELETE", P + "/roles/" + id, null, "Cargo apagado.", "cargos")));
                    Row(id, cells.ToArray());
                }
                if (!manage) return;
                Title("Novo cargo"); var newName = Field("Nome do cargo", "", 32); var rank = Field("Nível (1 a 99; maior manda mais)", "10", 2);
                Buttons(Btn("Criar o cargo", () => { if (!GroupRules.ValidRoleName(newName.value, out var clean)) { Say("O nome do cargo tem de 2 a 32 letras.", true); return; } if (!int.TryParse(rank.value, out var n) || n < 1 || n > GroupRules.MaxCustomRank) { Say("Nível de 1 a 99.", true); return; } Change("POST", P + "/roles", new { name = clean, rank = n, permissions = new string[0] }, "Cargo criado.", "cargos"); }, "lv-btn-primary"));
                Title("Título de um cargo"); var which = Choice("Cargo", roles.Select(r => (S(r, "id"), S(r, "name"))).ToList(), roles.Count > 0 ? S(roles[0], "id") : ""); var title = Field("Título (até 24 letras, aparece ao lado do nome)", "", GroupRules.MaxRoleTitle);
                Buttons(Btn("Salvar o título", () => Change("PUT", P + "/roles/" + IdOf(which) + "/title", new { title = title.value.Trim() }, "Título salvo.", "cargos")));
                return;
            }
            Line("O que cada cargo pode fazer. O líder pode tudo.", "lv-small", "lv-muted");
            foreach (var r in roles)
            {
                var id = G(r, "id"); var name = S(r, "name"); var has = Arr(r, "permissions").Select(p => p.GetString()).ToHashSet(); var editable = manage && Flag(r, "canEdit") && S(r, "systemKey") != "leader";
                Title(name + " (nível " + I(r, "rank") + ")");
                var boxes = new List<(string Key, Toggle Box)>(); var grid = new VisualElement(); grid.style.flexDirection = FlexDirection.Row; grid.style.flexWrap = Wrap.Wrap; _page.Add(grid);
                foreach (var (key, label, help) in GroupPermissions.All) { var t = new Toggle(label) { value = has.Contains(key), tooltip = help }; t.style.width = 260; t.SetEnabled(editable); grid.Add(t); boxes.Add((key, t)); Toggles[name + ":" + key] = t; }
                if (editable) Buttons(Btn("Salvar as permissões de " + name, () => Change("PUT", P + "/roles/" + id, new { name, rank = I(r, "rank"), permissions = boxes.Where(b => b.Box.value).Select(b => b.Key).ToArray(), color = S(r, "color") }, "Permissões de " + name + " salvas.", "permissoes")));
            }
        });

        // ---- Avisos ----

        private void Announcements() => Get(P + "/announcements", root =>
        {
            if (Can(GroupPermissions.Announce))
            {
                var title = Field("Título do aviso", "", GroupRules.MaxAnnouncementTitle); var body = Field("Texto", "", GroupRules.MaxAnnouncementBody); var days = Field("Some depois de quantos dias (vazio = nunca)", "", 3); var pinned = Check("Fixar no alto", false);
                Buttons(Btn("Publicar o aviso", () =>
                {
                    if (title.value.Trim().Length == 0 || body.value.Trim().Length == 0) { Say("Escreva o título e o texto.", true); return; }
                    var until = IslandManagementWindow.ExpiryIn(days.value, DateTimeOffset.UtcNow, out var ok); if (!ok) { Say("Dias: um número de 1 a 3650, ou vazio.", true); return; }
                    Change("POST", P + "/announcements", new { title = title.value.Trim(), body = body.value.Trim(), pinned = pinned.value, expiresAt = until, attachmentUrl = "" }, "Aviso publicado.", "avisos");
                }, "lv-btn-primary"));
            }
            var items = Items(root);
            foreach (var a in items)
            {
                var id = G(a, "id"); var cells = new List<VisualElement> { UiKit.Text((Flag(a, "pinned") ? "📌 " : "") + S(a, "title"), "lv-bold"), UiKit.Text(S(a, "body") + " · " + S(a, "author") + " · " + When(Date(a, "at")) + (Date(a, "expiresAt") is { } e ? " · até " + When(e) : ""), "lv-small", "lv-muted"), UiKit.Spacer() };
                if (Can(GroupPermissions.Announce)) cells.Add(Sure("Apagar o aviso", () => "Apagar este aviso?", () => Change("DELETE", P + "/announcements/" + id, null, "Aviso apagado.", "avisos")));
                Row(id, cells.ToArray());
            }
            if (items.Count == 0) Line("Nenhum aviso.", "lv-small", "lv-muted");
        });

        // ---- Chat ----

        // ---- Chat ----

        private readonly List<JsonElement> _chatOlder = new List<JsonElement>(); private string _chatDraft = ""; private bool _chatMoreAvailable = true, _keepOlder;
        public const int ChatPage = 50;

        /// <summary>The address of a page of the chat: the newest, or the ones before a moment.</summary>
        public static string ChatPath(string group, string before) => group + "/chat?take=" + ChatPage + (string.IsNullOrEmpty(before) ? "" : "&before=" + Uri.EscapeDataString(before));

        /// <summary>The line above the chat that says who may write now.</summary>
        public static string ModeWords(string mode, string lockedUntil, bool canWrite, string mutedUntil)
        {
            if (mutedUntil.Length > 0) return "Você está silenciado neste grupo e não pode escrever agora.";
            return mode switch
            {
                "locked" => "Chat bloqueado" + (lockedUntil.Length > 0 && DateTimeOffset.TryParse(lockedUntil, out var end) ? " até " + end.ToLocalTime().ToString("dd/MM HH:mm") : " até um moderador abrir") + ".",
                "staff" => canWrite ? "Chat restrito: só a equipe escreve, e você está nela." : "Chat restrito: só quem modera o grupo ou publica avisos escreve.",
                _ => "",
            };
        }

        private void Chat()
        {
            if (!IsMember) { Line("Só quem é do grupo vê o chat.", "lv-small", "lv-muted"); return; }
            if (!_keepOlder) { _chatOlder.Clear(); _chatMoreAvailable = true; } _keepOlder = false; // a reload starts from the newest again, so no gap can open between what is shown and what came after
            Get(P + "/chat-info", info => Get(ChatPath(P, null), root => Get(P + "/online", online => DrawChat(info, Items(root), Items(online)))));
        }

        private void DrawChat(JsonElement info, List<JsonElement> newest, List<JsonElement> online)
        {
            ChatTop = _chatOlder.Count > 0 ? S(_chatOlder[0], "at") : newest.Count > 0 ? S(newest[0], "at") : null; if (_chatOlder.Count == 0) _chatMoreAvailable = newest.Count >= ChatPage;
            var mode = S(info, "mode"); var canWrite = Flag(info, "canWrite"); var canModerate = Flag(info, "canModerate"); var me = _c.Api.UserId;
            var words = ModeWords(mode, S(info, "lockedUntil"), canWrite, S(info, "mutedUntil")); if (words.Length > 0) Line(words, "lv-small", "lv-bold");
            if (online.Count > 0) { Title("Online agora (" + online.Count + ")"); Line(string.Join(", ", online.Take(20).Select(o => S(o, "displayName"))) + (online.Count > 20 ? " e mais " + (online.Count - 20) : ""), "lv-small", "lv-muted"); }
            if (canModerate) Buttons(Btn("Abrir o chat", () => Change("PUT", P + "/chat-settings", new { mode = "open", minutes = (int?)null }, "Chat aberto para todos.", "chat")), Btn("Só a equipe", () => Change("PUT", P + "/chat-settings", new { mode = "staff", minutes = (int?)null }, "Chat restrito à equipe.", "chat")),
                Btn("Bloquear por 15 min", () => Change("PUT", P + "/chat-settings", new { mode = "locked", minutes = 15 }, "Chat bloqueado por 15 minutos.", "chat")), Btn("Bloquear por 1 hora", () => Change("PUT", P + "/chat-settings", new { mode = "locked", minutes = 60 }, "Chat bloqueado por 1 hora.", "chat")),
                Btn("Bloquear até abrir", () => Change("PUT", P + "/chat-settings", new { mode = "locked", minutes = (int?)null }, "Chat bloqueado.", "chat")));
            var pinned = Arr(info, "pinned"); if (pinned.Count > 0)
            {
                Title("Fixadas (" + pinned.Count + ")");
                foreach (var m in pinned) { var id = G(m, "id"); var cells = new List<VisualElement> { UiKit.Text("📌 " + S(m, "username") + ":", "lv-bold"), UiKit.Text(S(m, "content"), "lv-small"), UiKit.Spacer() }; if (canModerate) cells.Add(Btn("Desafixar", () => Change("DELETE", P + "/chat/" + id + "/pin", null, "Mensagem desafixada.", "chat"))); Row(id, cells.ToArray()); }
            }
            Title("Conversa");
            if (_chatMoreAvailable) Buttons(Btn("Mensagens anteriores", LoadOlderChat, "lv-btn-flat"));
            foreach (var m in _chatOlder.Concat(newest)) Row(G(m, "id"), ChatCells(m, me, canModerate).ToArray());
            if (newest.Count == 0 && _chatOlder.Count == 0) Line("Ninguém escreveu ainda.", "lv-small", "lv-muted");
            var text = Field("Mensagem", _chatDraft, GroupRules.MaxChatLength); text.SetEnabled(canWrite); text.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { SendChat(text.value); e.StopPropagation(); } }, TrickleDown.TrickleDown);
            var send = Btn("Enviar", () => SendChat(text.value), "lv-btn-primary"); send.SetEnabled(canWrite); Buttons(send, Btn("Histórico de moderação", ModerationHistory, "lv-btn-flat"));
        }

        private List<VisualElement> ChatCells(JsonElement m, Guid me, bool canModerate)
        {
            var id = G(m, "id"); var author = G(m, "userId"); var mine = author == me; var name = S(m, "username");
            var cells = new List<VisualElement> { UiKit.Text(name + ":", mine ? "lv-accent" : "lv-bold"), UiKit.Text(S(m, "content"), "lv-small"), UiKit.Spacer(), UiKit.Text(When(Date(m, "at")), "lv-small", "lv-muted") };
            if (mine || canModerate) cells.Add(Btn("Apagar", () => Change("DELETE", P + "/chat/" + id, null, "Mensagem apagada.", "chat"), "lv-btn-flat"));
            if (canModerate && !Flag(m, "pinned")) cells.Add(Btn("Fixar", () => Change("POST", P + "/chat/" + id + "/pin", "{}", "Mensagem fixada.", "chat"), "lv-btn-flat"));
            if (!mine && Can(GroupPermissions.Mute)) cells.Add(Btn("Silenciar " + name, () => Change("POST", P + "/members/" + author + "/mute", new { minutes = 60, reason = "" }, name + " silenciado por 1 hora.", "chat"), "lv-btn-flat"));
            if (!mine) cells.Add(Btn("Denunciar", () => Report(id, author, name), "lv-btn-flat"));
            return cells;
        }

        public void SendChat(string typed)
        {
            var text = ChatPanel.Clean(typed); if (text == null) return; _chatDraft = "";
            Send("POST", P + "/chat", new { content = text, clientMessageId = Guid.NewGuid().ToString("N") }, null, () => Show("chat"), GroupsHubWindow.Words);
        }

        private void LoadOlderChat()
        {
            var before = ChatTop; if (before == null) return;
            Get(ChatPath(P, before), root => { var older = Items(root); _chatMoreAvailable = older.Count >= ChatPage; _chatOlder.InsertRange(0, older.Select(o => o.Clone())); _keepOlder = true; Show("chat"); });
        }

        /// <summary>The moment of the oldest message on screen (the newest page's first line), kept to ask for what came before.</summary>
        private string ChatTop { get; set; }

        public void Report(Guid message, Guid author, string name) => Send("POST", "/api/v1/social/reports", new { reportedUserId = author, messageId = message, reason = "Mensagem denunciada no chat do grupo" }, "Denúncia sobre " + name + " enviada.", null, GroupsHubWindow.Words);

        private void ModerationHistory()
        {
            if (!Can(GroupPermissions.ViewAudit)) { Say("O histórico de moderação é de quem pode ver o histórico do grupo.", true); return; }
            Get(P + "/audit?take=100", audit =>
            {
                Title("Moderação do chat"); var shown = 0;
                foreach (var a in Items(audit).Where(a => ModerationActions.Contains(S(a, "action")))) { shown++; Line(When(Date(a, "at")) + " · " + S(a, "actor") + " · " + ActionWords(S(a, "action")) + (S(a, "target").Length > 0 ? " → " + S(a, "target") : ""), "lv-small"); }
                if (shown == 0) Line("Nada de moderação do chat ainda.", "lv-small", "lv-muted");
            });
        }

        public static readonly string[] ModerationActions = { "message_deleted", "member_muted", "chat_mode", "message_pinned", "message_unpinned" };
        public static string ActionWords(string action) => action switch { "message_deleted" => "apagou uma mensagem", "member_muted" => "silenciou", "chat_mode" => "mudou quem pode escrever", "message_pinned" => "fixou uma mensagem", "message_unpinned" => "desafixou uma mensagem", _ => action };

        // ---- Terrenos ----

        private void Lands() => Get(P + "/lands", root =>
        {
            var lands = Items(root); Title("Terrenos do grupo (" + lands.Count + ")");
            foreach (var l in lands)
            {
                var id = G(l, "parcelId"); var name = S(l, "name"); var cells = new List<VisualElement> { UiKit.Text(name, "lv-bold"), UiKit.Text(S(l, "islandName") + " · " + D(l, "area").ToString("N0", Pt) + " m² · até " + I(l, "maxObjects") + " objetos · constrói: " + LandManagementWindow.BuildWords(S(l, "buildMode")), "lv-small", "lv-muted"), UiKit.Spacer(),
                    Btn("Sobre " + name, () => new ParcelInfoWindow(_c, G(l, "islandId"), id).Open()) };
                if (Can(GroupPermissions.ReleaseLand)) cells.Add(Sure("Devolver " + name, () => "Devolver " + name + " para você?", () => Change("POST", P + "/lands/" + id + "/release", new { userId = (Guid?)null }, name + " deixou de ser do grupo.", "terrenos")));
                Row(id, cells.ToArray());
            }
            if (lands.Count == 0) Line("O grupo ainda não tem terrenos.", "lv-small", "lv-muted");
            if (IsMember) Get(P + "/lands/available", available =>
            {
                var mine = Items(available); if (mine.Count == 0) return; Title("Dar um terreno seu ao grupo");
                var pick = Choice("Terreno", mine.Select(l => (S(l, "parcelId"), S(l, "name") + " (" + S(l, "islandName") + ")")).ToList(), S(mine[0], "parcelId"));
                Buttons(Sure("Dar ao grupo", () => "O terreno passa a ser do grupo. Confirmar?", () => Change("POST", P + "/lands", new { parcelId = Guid.Parse(IdOf(pick)) }, "Terreno dado ao grupo.", "terrenos"), "lv-btn-primary"));
            });
        });

        // ---- Economia ----

        /// <summary>A number of VerseCoin typed in a field: whole, from 1 to the most one operation may move. Null when it is not.</summary>
        public static long? AmountOf(string text) => long.TryParse((text ?? "").Trim().Replace(".", ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n >= 1 && n <= GroupRules.MaxCoinsPerOperation ? n : (long?)null;

        /// <summary>The icon of a line of the statement: money in, money out, the product sold, the parcel paid, or a coin.</summary>
        public static string LedgerIcon(string type, long amount) => type switch
        {
            "contribution" => "coins", "withdrawal" => "download", "sale" or "product_sale" => "bag", "land" or "parcel" or "rent" => "home", "fee" or "join_fee" => "user-add", _ => amount >= 0 ? "plus" : "minus",
        };

        // ---- Eventos ----

        /// <summary>A date and hour typed as "dd/mm/aaaa hh:mm" (Brasília time is the person's own clock), or null.</summary>
        public static DateTimeOffset? ParseWhen(string text) => DateTime.TryParseExact((text ?? "").Trim(), new[] { "dd/MM/yyyy HH:mm", "d/M/yyyy H:mm", "dd/MM/yyyy" }, new System.Globalization.CultureInfo("pt-BR"), System.Globalization.DateTimeStyles.AssumeLocal, out var d) ? new DateTimeOffset(d) : (DateTimeOffset?)null;

        private void Events() => Get(P + "/events", list =>
        {
            var events = Items(list); Title("Próximos eventos (" + events.Count + ")");
            foreach (var e in events)
            {
                var id = G(e, "id"); var name = S(e, "name"); var joined = Flag(e, "joined");
                var cells = new List<VisualElement> { UiKit.Text(name, "lv-bold"), UiKit.Text(When(Date(e, "startsAt")) + " · " + S(e, "islandName") + " · " + I(e, "attending") + (I(e, "capacity") > 0 ? " de " + I(e, "capacity") : "") + " vão · por " + S(e, "organizer"), "lv-small", "lv-muted"), UiKit.Spacer() };
                cells.Add(joined ? Btn("Não vou mais", () => Change("DELETE", P + "/events/" + id + "/join", null, "Você saiu de " + name + ".", "eventos")) : Btn("Vou", () => Change("POST", P + "/events/" + id + "/join", "{}", "Você vai a " + name + ".", "eventos")));
                if (Can(GroupPermissions.ManageEvents) || G(e, "organizerUserId") == _c.Api.UserId) cells.Add(Sure("Cancelar", () => "Cancelar " + name + "?", () => Change("DELETE", P + "/events/" + id, null, name + " foi cancelado.", "eventos")));
                Row(id, cells.ToArray());
            }
            if (events.Count == 0) Line("Nenhum evento marcado.", "lv-small", "lv-muted");
            if (!Can(GroupPermissions.ManageEvents)) return;
            Title("Marcar um evento"); var eventName = Field("Nome do evento", "", 80); var about = Field("Descrição", "", 1000); var island = Field("Ilha (identificador; vazio = a ilha onde você está)", "", 40);
            var start = Field("Começa (dd/mm/aaaa hh:mm)", DateTime.Now.AddDays(1).ToString("dd/MM/yyyy 20:00"), 20); var end = Field("Termina (dd/mm/aaaa hh:mm)", DateTime.Now.AddDays(1).ToString("dd/MM/yyyy 22:00"), 20); var capacity = Field("Vagas (vazio = sem limite)", "", 5);
            Buttons(Btn("Marcar", () =>
            {
                var at = ParseWhen(start.value); var until = ParseWhen(end.value); var where = Guid.TryParse(island.value.Trim(), out var g) ? g : _c.CurrentIsland();
                if (eventName.value.Trim().Length < 3) { Say("Dê um nome ao evento (3 letras ou mais).", true); return; } if (at == null || until == null || until <= at) { Say("Datas: dd/mm/aaaa hh:mm, e o fim depois do começo.", true); return; }
                if (where == Guid.Empty) { Say("Diga a ilha do evento.", true); return; }
                int? cap = int.TryParse(capacity.value.Trim(), out var c) && c > 0 ? c : (int?)null;
                Change("POST", P + "/events", new { name = eventName.value.Trim(), description = about.value, islandId = where, startsAt = at, endsAt = until, capacity = cap }, "Evento marcado.", "eventos");
            }, "lv-btn-primary"));
        });

        // ---- Loja: os produtos do grupo e onde estão à venda ----

        private void Store() => Get(P + "/products", productList => Get(P + "/stores", storeList =>
        {
            var products = Items(productList); var stores = Items(storeList); var manage = Can(GroupPermissions.ManageStore);
            Title("Produtos (" + products.Count + ")");
            foreach (var x in products)
            {
                var id = G(x, "id"); var name = S(x, "name");
                var cells = new List<VisualElement> { UiKit.Text(name, "lv-bold"), UiKit.Text(I(x, "priceCoins").ToString("N0", new System.Globalization.CultureInfo("pt-BR")) + " VC · " + S(x, "category") + " · " + I(x, "sold") + " vendido(s) · " + (S(x, "status") == "active" ? "à venda" : S(x, "status")), "lv-small", "lv-muted"), UiKit.Spacer() };
                if (manage) cells.Add(Sure("Tirar", () => "Tirar " + name + " da loja do grupo?", () => Change("DELETE", P + "/products/" + id, null, name + " saiu da loja.", "loja")));
                Row(id, cells.ToArray());
            }
            if (products.Count == 0) Line("O grupo ainda não vende nada.", "lv-small", "lv-muted");
            Title("Lojas no mundo (" + stores.Count + ")");
            foreach (var x in stores)
            {
                var id = G(x, "id"); var island = G(x, "islandId");
                var cells = new List<VisualElement> { UiKit.Text(S(x, "displayName").Length > 0 ? S(x, "displayName") : S(x, "productName"), "lv-bold"), UiKit.Text(S(x, "productName") + " · em " + S(x, "islandName"), "lv-small", "lv-muted"), UiKit.Spacer(), Btn("Visitar", () => _c.EnterIsland(island)) };
                if (manage) cells.Add(Sure("Fechar", () => "Fechar esta loja?", () => Change("DELETE", P + "/stores/" + id, null, "Loja fechada.", "loja")));
                Row(id, cells.ToArray());
            }
            if (stores.Count == 0) Line("Nenhuma loja posta no mundo.", "lv-small", "lv-muted");
            if (!manage) return;
            Title("Pôr um produto à venda"); var asset = Field("Item do inventário (identificador)", "", 40); var pname = Field("Nome do produto", "", 80); var pabout = Field("Descrição", "", 1000); var category = Field("Categoria", "outros", 40); var price = Field("Preço (VC)", "0", 9);
            Buttons(Btn("Escolher no inventário…", () => new InventoryPickWindow(_c, (assetId, label) => { asset.value = assetId.ToString(); if (pname.value.Trim().Length == 0) pname.value = label; }).Open()),
                Btn("Pôr à venda", () =>
                {
                    if (!Guid.TryParse(asset.value.Trim(), out var a)) { Say("Escolha o item do inventário.", true); return; } if (!long.TryParse(price.value.Trim(), out var coins) || coins < 0) { Say("Preço: um número de moedas (0 ou mais).", true); return; }
                    Change("POST", P + "/products", new { assetId = a, name = pname.value.Trim(), description = pabout.value, category = category.value.Trim(), priceCoins = coins }, "Produto posto à venda.", "loja");
                }, "lv-btn-primary"));
            if (products.Count == 0) return;
            Title("Abrir uma loja no mundo"); var product = Choice("Produto", products.Select(x => (S(x, "id"), S(x, "name"))).ToList(), S(products[0], "id")); var where = Field("Ilha (identificador; vazio = a ilha onde você está)", "", 40); var shelf = Field("Objeto que vira a vitrine (identificador)", "", 40); var label2 = Field("Nome da loja", "", 60);
            Buttons(Btn("Abrir a loja", () =>
            {
                var island = Guid.TryParse(where.value.Trim(), out var g) ? g : _c.CurrentIsland(); if (island == Guid.Empty) { Say("Diga a ilha da loja.", true); return; }
                Guid? obj = Guid.TryParse(shelf.value.Trim(), out var o) ? o : (Guid?)null;
                Change("POST", P + "/stores", new { islandId = island, productId = Guid.Parse(IdOf(product)), objectId = obj, displayName = label2.value.Trim() }, "Loja aberta.", "loja");
            }, "lv-btn-primary"));
        }));

        private void Economy() => Get(P + "/treasury", t =>
        {
            Title("Baú do grupo");
            if (Flag(t, "canView")) Line("Saldo " + Coins(I(t, "balance")) + " · entrou " + Coins(I(t, "totalIn")) + " · saiu " + Coins(I(t, "totalOut")) + (Flag(t, "frozen") ? " · CONGELADO" : ""), "lv-bold");
            else Line("Seu cargo não vê o saldo do baú." + (Flag(t, "frozen") ? " O baú está congelado." : ""), "lv-small", "lv-muted");
            Line("Você já deu " + Coins(I(t, "myContributed")) + ".", "lv-small");
            foreach (var g in Arr(t, "top")) Line("• " + S(g, "name") + ": " + Coins(I(g, "total")), "lv-small", "lv-muted");
            if (IsMember) { var amount = Field("Quanto dar (VC)", "", 12); var note = Field("Recado", "", 120); Buttons(Sure("Dar ao baú", () => "Dar " + amount.value + " VC ao baú do grupo?", () => { if (AmountOf(amount.value) is not { } n) { Say("Digite um valor em VC.", true); return; } Change("POST", P + "/treasury/contribute", new { amount = n, note = note.value.Trim(), idempotencyKey = Guid.NewGuid().ToString() }, Coins(n) + " dados ao baú.", "economia"); }, "lv-btn-primary")); }
            if (Flag(t, "canTake")) { var take = Field("Quanto retirar (VC)", "", 12); var why = Field("Motivo", "", 120); Buttons(Sure("Retirar do baú", () => "Retirar " + take.value + " VC do baú?", () => { if (AmountOf(take.value) is not { } n) { Say("Digite um valor em VC.", true); return; } if (why.value.Trim().Length == 0) { Say("Diga o motivo.", true); return; } Change("POST", P + "/treasury/withdraw", new { amount = n, userId = (Guid?)null, reason = why.value.Trim(), idempotencyKey = Guid.NewGuid().ToString() }, Coins(n) + " retirados.", "economia"); })); }
            if (Flag(t, "canFreeze")) Buttons(Sure(Flag(t, "frozen") ? "Descongelar o baú" : "Congelar o baú", () => "Confirmar?", () => Change("PUT", P + "/treasury/frozen", new { frozen = !Flag(t, "frozen") }, Flag(t, "frozen") ? "Baú descongelado." : "Baú congelado.", "economia")));
            if (Flag(t, "canView")) Get(P + "/treasury/ledger?take=30", ledger =>
            {
                Title("Extrato"); foreach (var e in Items(ledger)) Row(G(e, "id"), new Icon(LedgerIcon(S(e, "type"), I(e, "amount")), 18) { name = "ledger-icon" }, UiKit.Text(When(Date(e, "at")), "lv-small", "lv-muted"), UiKit.Text((I(e, "amount") >= 0 ? "+" : "") + Coins(I(e, "amount")), "lv-bold"), UiKit.Text(S(e, "type") + " · " + S(e, "actor") + (S(e, "target").Length > 0 ? " → " + S(e, "target") : "") + (S(e, "note").Length > 0 ? " · " + S(e, "note") : "") + " · saldo " + Coins(I(e, "balanceAfter")), "lv-small"));
                if (Items(ledger).Count == 0) Line("Nada no extrato ainda.", "lv-small", "lv-muted");
            });
        });

        // ---- Propostas ----

        /// <summary>The checks of a new proposal: title, two to eight options, a deadline of 1 hour to 30 days. Null when fine.</summary>
        public static string ProposalProblem(string title, string[] options, int hours)
        {
            if ((title ?? "").Trim().Length == 0 || title.Length > GroupRules.MaxProposalTitle) return "O título vai de 1 a " + GroupRules.MaxProposalTitle + " letras.";
            var clean = (options ?? new string[0]).Select(o => o.Trim()).Where(o => o.Length > 0).ToArray(); if (clean.Length < GroupRules.MinProposalOptions || clean.Length > GroupRules.MaxProposalOptions) return "Uma proposta precisa de 2 a 8 opções.";
            if (clean.Any(o => o.Length > GroupRules.MaxOptionLength)) return "Cada opção tem até 80 letras."; if (clean.Distinct(StringComparer.OrdinalIgnoreCase).Count() != clean.Length) return "As opções não podem se repetir.";
            if (hours < 1 || hours > GroupRules.MaxProposalDays * 24) return "O prazo vai de 1 hora a 30 dias."; return null;
        }

        private void Proposals() => Get(P + "/proposals?take=50", root =>
        {
            foreach (var p in Items(root))
            {
                var id = G(p, "id"); var options = Arr(p, "options").Select(o => o.GetString()).ToList(); var counts = Arr(p, "counts").Select(c => c.ValueKind == JsonValueKind.Number ? c.GetInt32() : 0).ToList(); var open = S(p, "status") == "open";
                Title(S(p, "title")); Line((S(p, "description").Length > 0 ? S(p, "description") + " · " : "") + "por " + S(p, "author") + " · " + (open ? "aberta até " + When(Date(p, "endsAt")) : "encerrada") + " · " + I(p, "votes") + " de " + I(p, "eligible") + " votaram · " + (Criteria.FirstOrDefault(c => c.Id == S(p, "criterion")).Text ?? S(p, "criterion")), "lv-small", "lv-muted");
                var cells = new List<VisualElement>();
                for (var i = 0; i < options.Count; i++)
                {
                    var option = i; var label = options[i] + (counts.Count > i ? " (" + counts[i] + ")" : "") + (Has(p, "myVote") && I(p, "myVote") == i ? " ✓" : "") + (Has(p, "winningOption") && I(p, "winningOption") == i ? " 🏆" : "");
                    cells.Add(open && Flag(p, "canVote") && !Has(p, "myVote") ? Btn("Votar: " + options[i], () => Change("POST", P + "/proposals/" + id + "/vote", new { option }, "Voto dado.", "propostas")) : (VisualElement)UiKit.Text(label, "lv-small"));
                }
                if (open && Flag(p, "canManage")) { cells.Add(Sure("Encerrar a votação", () => "Encerrar agora?", () => Change("POST", P + "/proposals/" + id + "/close", "{}", "Votação encerrada.", "propostas"))); cells.Add(Sure("Cancelar a proposta", () => "Cancelar a proposta?", () => Change("DELETE", P + "/proposals/" + id, null, "Proposta cancelada.", "propostas"))); }
                Buttons(cells.ToArray()); RowIds.Add(id);
            }
            if (Items(root).Count == 0) Line("Nenhuma proposta.", "lv-small", "lv-muted");
            if (!Can(GroupPermissions.ManageProposals)) return;
            Title("Nova proposta"); var title = Field("Título", "", GroupRules.MaxProposalTitle); var about = Field("Descrição", "", GroupRules.MaxProposalBody); var optionsField = Field("Opções (uma por vírgula)", "Sim, Não", 600);
            var hoursField = Field("Prazo em horas", "72", 3); var criterion = Choice("Como se decide", Criteria.ToList(), "majority");
            Buttons(Btn("Abrir a votação", () =>
            {
                var options = optionsField.value.Split(',').Select(o => o.Trim()).Where(o => o.Length > 0).ToArray(); var hours = int.TryParse(hoursField.value, out var h) ? h : 0;
                var problem = ProposalProblem(title.value, options, hours); if (problem != null) { Say(problem, true); return; }
                Change("POST", P + "/proposals", new { title = title.value.Trim(), description = about.value.Trim(), options, endsAt = DateTimeOffset.UtcNow.AddHours(hours), minRank = 0, quorumPercent = 0, criterion = IdOf(criterion) }, "Votação aberta.", "propostas");
            }, "lv-btn-primary"));
        });

        // ---- Configurações ----

        /// <summary>Changes only the picture of the group (null takes it away): the rest of the profile goes back as it was last read.</summary>
        public void SetImage(Guid? asset)
        {
            var card = Obj(_view, "card");
            Change("PUT", P, new { name = S(card, "name"), description = S(card, "description"), imageUrl = asset is { } chosen ? "asset://" + chosen.ToString("D") : "", privacy = S(card, "privacy"), joinPolicy = S(card, "joinPolicy"), accentColor = S(card, "accentColor"), emblem = S(card, "emblem"), tag = S(card, "tag"), memberLimit = I(card, "memberLimit"), category = S(card, "category"), language = S(card, "language"), contentRating = S(card, "contentRating"), coverUrl = S(card, "coverUrl"), joinFee = I(card, "joinFee") }, asset == null ? "Imagem do grupo tirada." : "Imagem do grupo mudada.", "configuracoes");
            GlobalSearchWindow.ForgetPictures();
        }

        private void Settings(JsonElement view, JsonElement card)
        {
            if (IsMember) { var muted = Check("Silenciar os avisos deste grupo", Flag(view, "notificationsMuted")); Buttons(Btn("Salvar os avisos", () => Change("PUT", P + "/notification-settings", new { muted = muted.value }, muted.value ? "Avisos do grupo silenciados." : "Avisos do grupo ligados.", "configuracoes"))); }
            if (Can(GroupPermissions.EditProfile))
            {
                var has = S(card, "imageUrl").StartsWith("asset://", StringComparison.OrdinalIgnoreCase);
                Title("Imagem do grupo"); Line((has ? "Troque a imagem do grupo." : "O grupo ainda não tem imagem.") + " Ela aparece no grupo e na busca. " + PictureChooser.Formats, "lv-small", "lv-muted");
                if (has) ShowPicture(_page, P + "/image", 120f);
                var choose = new List<VisualElement>
                {
                    Btn("Enviar uma imagem do computador…", () => PictureChooser.FromComputer(_c, "Escolha a imagem do grupo", asset => SetImage(asset), why => Say(why, true)), "lv-btn-primary"),
                    Btn("Escolher uma imagem do inventário…", () => PictureChooser.FromInventory(_c, "Imagem do grupo", asset => SetImage(asset))),
                };
                if (has) choose.Add(Btn("Tirar a imagem", () => SetImage(null)));
                Buttons(choose.ToArray());
                Title("Perfil do grupo"); var name = Field("Nome", S(card, "name"), 40); var about = Field("Descrição", S(card, "description"), 1000); var rulesField = Field("Regras do grupo", S(view, "rules"), 2000); rulesField.multiline = true; rulesField.style.minHeight = 110; var tag = Field("Etiqueta", S(card, "tag"), 5);
                var policy = Choice("Como se entra", GroupsHubWindow.Policies.ToList(), S(card, "joinPolicy")); var category = Choice("Categoria", GroupsHubWindow.Categories.ToList(), S(card, "category")); var limit = Field("Limite de membros", I(card, "memberLimit").ToString(), 5); var color = Field("Cor (#RRGGBB)", S(card, "accentColor"), 7);
                Buttons(Btn("Salvar o perfil", () =>
                {
                    if (!GroupRules.ValidName(name.value, out var clean)) { Say("O nome precisa ter de 3 a 40 letras.", true); return; } if (!GroupRules.ValidTag(tag.value.Trim().ToUpperInvariant())) { Say("A etiqueta tem de 2 a 5 letras ou números.", true); return; } if (!GroupRules.ValidColour(color.value.Trim())) { Say("A cor é #RRGGBB.", true); return; }
                    if (!int.TryParse(limit.value, out var l) || l < 2 || l > GroupRules.MaxMemberLimit) { Say("Limite de 2 a " + GroupRules.MaxMemberLimit + ".", true); return; }
                    Change("PUT", P, new { name = clean, description = about.value, rules = rulesField.value, imageUrl = S(card, "imageUrl"), privacy = S(card, "privacy"), joinPolicy = IdOf(policy), accentColor = color.value.Trim(), emblem = S(card, "emblem"), tag = tag.value.Trim().ToUpperInvariant(), memberLimit = l, category = IdOf(category), language = S(card, "language"), contentRating = S(card, "contentRating"), coverUrl = S(card, "coverUrl"), joinFee = I(card, "joinFee") }, "Perfil do grupo salvo.", "configuracoes");
                }, "lv-btn-primary"));
            }
            if (Can(GroupPermissions.Ban)) Get(P + "/bans", bans =>
            {
                var list = Items(bans); if (list.Count == 0) return; Title("Banidos (" + list.Count + ")");
                foreach (var b in list) { var user = G(b, "userId"); var who = S(b, "username"); Row(user, UiKit.Text(who, "lv-bold"), UiKit.Text(S(b, "reason") + " · " + When(Date(b, "at")) + (Date(b, "expiresAt") is { } e ? " · até " + When(e) : ""), "lv-small", "lv-muted"), UiKit.Spacer(), Btn("Tirar o banimento de " + who, () => Change("DELETE", P + "/bans/" + user, null, "Banimento retirado.", "configuracoes"))); }
            });
            if (Can(GroupPermissions.ViewAudit)) Get(P + "/audit?take=30", audit =>
            {
                Title("Histórico do grupo"); foreach (var a in Items(audit)) Line(When(Date(a, "at")) + " · " + S(a, "actor") + " · " + S(a, "action") + (S(a, "target").Length > 0 ? " → " + S(a, "target") : ""), "lv-small");
            });
            if (!Flag(view, "isLeader")) return;
            Title("Liderança"); Line("Para passar a liderança ou desfazer o grupo, digite o nome do grupo exatamente.", "lv-small", "lv-muted");
            var confirm = Field("Nome do grupo (para confirmar)", "", 40); var heir = Field("Novo líder (nome da pessoa, para passar a liderança)", "", 32);
            Buttons(Sure("Passar a liderança", () => "Passar a liderança para " + heir.value.Trim() + "?", () => Get(P + "/members", members =>
            {
                var m = Items(members).FirstOrDefault(x => string.Equals(S(x, "username"), heir.value.Trim(), StringComparison.OrdinalIgnoreCase)); if (m.ValueKind != JsonValueKind.Object) { Say("Essa pessoa não é membro do grupo.", true); return; }
                Change("POST", P + "/transfer", new { userId = G(m, "userId"), confirm = confirm.value }, "Liderança passada.", "geral");
            })), Sure("Desfazer o grupo", () => "Desfazer o grupo para sempre?", () => Change("POST", P + "/dissolve", new { userId = (Guid?)null, confirm = confirm.value }, "Grupo desfeito.", "geral")));
        }
    }
}
