using System;
using System.Collections.Generic;
using System.Linq;
using LifeVerse.Shared.Gameplay;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// The menu of the right button on another person, from the real relation the platform keeps (friend, request, block on either side, silenced, followed), and the two relations that act
    /// in the world: «Silenciar» (their voice is dropped and their lines are kept out of the chat, on every device, read again after reconnecting) and «Seguir» (the avatar walks after them
    /// while both are on the island). The island only knows people by name, so a name is turned into the person once (the platform's search, then kept).
    /// </summary>
    public sealed partial class GameApp
    {
        private readonly Dictionary<string, Guid> _peopleByName = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<Guid, string> _namesById = new Dictionary<Guid, string>();
        /// <summary>The people silenced and followed, as the platform keeps them (read when the game starts and after every change).</summary>
        public readonly HashSet<Guid> Muted = new HashSet<Guid>(), Followed = new HashSet<Guid>();
        public int ChatLinesSilenced { get; private set; }

        /// <summary>Reads who is silenced and followed (on entering, and so after reconnecting), and learns their names so voice and chat can be matched.</summary>
        public void LoadRelations()
        {
            void Read(string path, HashSet<Guid> into) => Ui.ScreenLayer.Then(Api.ApiAsync("GET", path), r =>
            {
                if (r.Status != 200) return; into.Clear();
                try { using var d = System.Text.Json.JsonDocument.Parse(r.Body); foreach (var e in d.RootElement.EnumerateArray()) if (Guid.TryParse(e.GetString(), out var id)) { into.Add(id); LearnName(id); } }
                catch (System.Text.Json.JsonException) { }
            });
            Read("/api/v1/social/mutes", Muted); Read("/api/v1/social/follows", Followed);
        }

        private void LearnName(Guid id)
        {
            if (_namesById.ContainsKey(id)) return;
            Ui.ScreenLayer.Then(Api.ApiAsync("GET", "/api/v1/users/" + id + "/profile"), r => { if (r.Status != 200) return; var name = Json.One(r.Body).Text("displayName"); if (name.Length == 0) return; _namesById[id] = name; _peopleByName[name] = id; });
        }

        /// <summary>Whether a name of the island belongs to somebody silenced (for the chat and the voice).</summary>
        public bool IsSilenced(string displayName) => !string.IsNullOrEmpty(displayName) && _peopleByName.TryGetValue(displayName, out var id) && Muted.Contains(id);
        public bool IsSilencedPeer(int peer) => PeopleViews?.ViewOf(peer) is { } view && IsSilenced(view.DisplayName);

        /// <summary>A chat line of the island, unless it is from somebody silenced.</summary>
        public bool ShowChatFrom(string displayName) { if (!IsSilenced(displayName)) return true; ChatLinesSilenced++; return false; }

        /// <summary>The person behind a name of the island (the platform's search, then kept).</summary>
        public void PersonByName(string displayName, Action<Guid> found)
        {
            if (_peopleByName.TryGetValue(displayName, out var known)) { found(known); return; }
            Ui.ScreenLayer.Then(Api.ApiAsync("GET", "/api/v1/social/people?q=" + Uri.EscapeDataString(displayName)), r =>
            {
                var match = r.Status == 200 ? Json.Rows(r.Body).FirstOrDefault(p => string.Equals(p.First("displayName", "username"), displayName, StringComparison.OrdinalIgnoreCase) || string.Equals(p.Text("username"), displayName, StringComparison.OrdinalIgnoreCase)) : default;
                if (r.Status != 200 || match.Id() == Guid.Empty) { Notices.Show("Não achei " + displayName + " na plataforma.", NoticeKind.Warn); return; }
                _peopleByName[displayName] = match.Id(); _namesById[match.Id()] = displayName; found(match.Id());
            });
        }

        /// <summary>The relation with a person, read from the platform.</summary>
        public void RelationWith(Guid user, Action<PersonFacts> done) => Ui.ScreenLayer.Then(Api.ApiAsync("GET", "/api/v1/social/relation/" + user), r =>
        {
            if (r.Status != 200) { done(new PersonFacts(Known: false)); return; }
            var v = Json.One(r.Body); var muted = v.Flag("muted"); var following = v.Flag("following");
            if (muted) Muted.Add(user); else Muted.Remove(user); if (following) Followed.Add(user); else Followed.Remove(user);
            done(new PersonFacts(v.Text("friendship", "none"), v.Flag("blockedByMe"), v.Flag("blockedMe"), muted, following, true, true, true, v.Flag("favorite"), v.Flag("canGoTo")));
        });

        /// <summary>The ring for another person: what the relation allows now, then «Mais…» for every action.</summary>
        public List<RadialItem> PersonRadial(string displayName, Vector3 head, Vector2 screen)
        {
            var items = new List<RadialItem>
            {
                new RadialItem("Ver perfil", () => PersonByName(displayName, id => new ProfileHubWindow(Context, id).Open()), displayName.Length > 0),
                new RadialItem("Enviar mensagem", () => PersonByName(displayName, id => OpenChatWith(id, displayName)), displayName.Length > 0),
                new RadialItem("Dar zoom", () => { if (Follow == null) return; Follow.ZoomTarget = head; Follow.ZoomDistance = 2.5f; }),
                new RadialItem("Pagar…", () => PayPerson(displayName), displayName.Length > 0, "Mandar moedas pela carteira (você confirma o valor)."),
                new RadialItem("Mais…", () => OpenPersonMenu(displayName, UiPoint(screen)), displayName.Length > 0, "Amizade, teletransporte, seguir, silenciar, bloquear e denunciar, conforme a relação de vocês."),
            };
            return items;
        }

        /// <summary>The full menu for another person, built from the relation as the platform tells it now.</summary>
        public void OpenPersonMenu(string displayName, Vector2 at) => PersonByName(displayName, id => RelationWith(id, facts =>
        {
            var menu = new FloatingWindow(Ui, "person-menu", displayName, 260f, -1f, at); menu.MoveTo(at);
            var status = facts.BlockedByMe ? "Você bloqueou esta pessoa." : facts.BlockedMe ? "Esta pessoa não aceita contato seu." : facts.Friendship == "friend" ? "Amigo(a)" : facts.Friendship == "pending_out" ? "Pedido de amizade enviado" : facts.Friendship == "pending_in" ? "Quer ser seu amigo(a)" : "";
            if (facts.Muted) status += (status.Length > 0 ? " · " : "") + "silenciado(a)"; if (facts.Following) status += (status.Length > 0 ? " · " : "") + "você segue";
            if (status.Length > 0) menu.Body.Add(UiKit.Text(status, "lv-small"));
            foreach (var choice in PersonContextActions.For(facts))
            {
                var action = choice.Action; var button = UiKit.Button(choice.Label, () => { menu.Close(); RunPersonAction(action, id, displayName, at); }, choice.Order == 0 ? "lv-btn-primary" : "lv-btn");
                button.SetEnabled(choice.Enabled); if (!string.IsNullOrEmpty(choice.Hint)) button.tooltip = choice.Hint; button.name = "person-" + action; menu.Body.Add(button);
            }
            menu.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Escape) { menu.Close(); e.StopPropagation(); } }, TrickleDown.TrickleDown);
            menu.Open(); menu.Body.Q<Button>()?.Focus();
        }));

        private void OpenChatWith(Guid id, string name) { if (Context.OpenConversation != null) { Context.OpenConversation(id, name, false); return; } var social = new SocialWindow(Context); social.Open(); social.Talk(id, name); }

        /// <summary>Does one action on a person; the platform decides, and the answer is said in words.</summary>
        public void RunPersonAction(PersonAction action, Guid id, string name, Vector2 at)
        {
            void Call(string method, string path, string json, string done, Action after = null) => Ui.ScreenLayer.Then(Api.ApiAsync(method, path, json), r =>
            {
                if (r.Status >= 200 && r.Status < 300) { Notices.Show(done, NoticeKind.Good); after?.Invoke(); }
                else Notices.Show(Json.One(r.Body).Text("code") switch { "blocked" => "Não dá: há um bloqueio entre vocês.", "follow_limit" => "Você já segue o máximo de pessoas.", "mute_limit" => "Você já silenciou o máximo de pessoas.", _ => UiTasks.Explain(r.Status, r.Body) }, NoticeKind.Warn);
            });
            var actions = new PersonActionsWindow(Context, id, name, user => new ProfileHubWindow(Context, user).Open(), OpenChatWith); // the same requests as the person's window (teleport, block, report)
            switch (action)
            {
                case PersonAction.Profile: new ProfileHubWindow(Context, id).Open(); break;
                case PersonAction.Message: OpenChatWith(id, name); break;
                case PersonAction.AddFriend: Call("POST", "/api/v1/social/friends/requests", System.Text.Json.JsonSerializer.Serialize(new { userId = id }), "Pedido de amizade enviado a " + name + "."); break;
                case PersonAction.AcceptFriend: Call("POST", "/api/v1/social/friends/" + id + "/accept", "{}", "Agora vocês são amigos."); break;
                case PersonAction.CancelRequest: Call("DELETE", "/api/v1/social/friends/requests/" + id, null, "Pedido de amizade cancelado."); break;
                case PersonAction.GoToFriend: FriendActions.GoTo(Context, id, name, (text, bad) => Notices.Show(text, bad ? NoticeKind.Warn : NoticeKind.Good)); break;
                case PersonAction.Favorite: FriendActions.SetFavorite(Context, id, name, true, (text, bad) => Notices.Show(text, bad ? NoticeKind.Warn : NoticeKind.Good)); break;
                case PersonAction.Unfavorite: FriendActions.SetFavorite(Context, id, name, false, (text, bad) => Notices.Show(text, bad ? NoticeKind.Warn : NoticeKind.Good)); break;
                case PersonAction.FriendSettings: FriendActions.OpenSettings(Context, id, name, (text, bad) => Notices.Show(text, NoticeKind.Warn)); break;
                case PersonAction.RemoveFriend: Call("DELETE", "/api/v1/social/friends/" + id, null, name + " não é mais seu amigo(a)."); break;
                case PersonAction.OfferTeleport: actions.Invite("offer"); break;
                case PersonAction.RequestTeleport: actions.Invite("request"); break;
                case PersonAction.Follow: Call("POST", "/api/v1/social/follows/" + id, "{}", "Seguindo " + name + ".", () => Followed.Add(id)); break;
                case PersonAction.Unfollow: Call("DELETE", "/api/v1/social/follows/" + id, null, "Você parou de seguir " + name + ".", () => Followed.Remove(id)); break;
                case PersonAction.Mute: Call("POST", "/api/v1/social/mutes/" + id, "{}", name + " silenciado(a): voz e chat.", () => Muted.Add(id)); break;
                case PersonAction.Unmute: Call("DELETE", "/api/v1/social/mutes/" + id, null, "Silêncio removido: você volta a ouvir " + name + ".", () => Muted.Remove(id)); break;
                case PersonAction.Block: Call("POST", "/api/v1/social/blocks/" + id, null, name + " bloqueado(a).", () => Followed.Remove(id)); break;
                case PersonAction.Unblock: Call("DELETE", "/api/v1/social/blocks/" + id, null, name + " desbloqueado(a)."); break;
                case PersonAction.Pay: PayPerson(name); break;
                case PersonAction.InviteToGroup: InviteToGroup(id, name, at); break;
                case PersonAction.Report: actions.Open(); actions.ReasonField.Focus(); break;
                case PersonAction.Zoom: break;
            }
        }

        /// <summary>«Convidar para grupo»: the groups the person belongs to, one press sends the invitation (the group decides whether they may invite).</summary>
        private void InviteToGroup(Guid user, string name, Vector2 at) => Ui.ScreenLayer.Then(Api.ApiAsync("GET", "/api/v1/social/groups"), r =>
        {
            var groups = r.Status == 200 ? Json.Rows(r.Body).ToList() : new List<Row>(); if (groups.Count == 0) { Notices.Show("Você não participa de nenhum grupo.", NoticeKind.Info); return; }
            var window = new FloatingWindow(Ui, "group-invite", "Convidar " + name + " para…", 300f, -1f, at); window.MoveTo(at);
            foreach (var g in groups)
            {
                var groupId = g.Id(); var title = g.Text("name");
                window.Body.Add(UiKit.Button(title, () => { window.Close(); Ui.ScreenLayer.Then(Api.ApiAsync("POST", "/api/v1/social/groups/" + groupId + "/invites", System.Text.Json.JsonSerializer.Serialize(new { userId = user })), a => Notices.Show(a.Status >= 200 && a.Status < 300 ? "Convite para «" + title + "» enviado." : "O grupo não aceitou o convite (" + UiTasks.Explain(a.Status, a.Body) + ").", a.Status >= 200 && a.Status < 300 ? NoticeKind.Good : NoticeKind.Warn)); }));
            }
            window.Open();
        });

        /// <summary>⋮ › Comunicar › «Silenciados e seguidos…»: everybody silenced or followed, each with the way back (read from the platform each time it opens).</summary>
        private FloatingWindow MutedAndFollowedWindow()
        {
            var window = new FloatingWindow(Ui, "muted-followed", "Silenciados e seguidos", 360f, 420f, new Vector2(460, 140)); var list = new ScrollView(); list.style.flexGrow = 1; window.Body.Add(list);
            void Section(string title, string path, string undo, string undone, HashSet<Guid> set) => Ui.ScreenLayer.Then(Api.ApiAsync("GET", path), r =>
            {
                list.Add(UiKit.Text(title, "lv-bold")); var ids = new List<Guid>();
                if (r.Status == 200) try { using var d = System.Text.Json.JsonDocument.Parse(r.Body); foreach (var e in d.RootElement.EnumerateArray()) if (Guid.TryParse(e.GetString(), out var g)) ids.Add(g); } catch (System.Text.Json.JsonException) { }
                if (ids.Count == 0) list.Add(UiKit.Text("Ninguém.", "lv-small"));
                foreach (var id in ids)
                {
                    var label = UiKit.Text(_namesById.TryGetValue(id, out var known) ? known : "…", "lv-body"); var row = UiKit.Row(label, UiKit.Spacer());
                    row.Add(UiKit.Button(undo, () => Ui.ScreenLayer.Then(Api.ApiAsync("DELETE", path + "/" + id, null), a => { if (a.Status >= 200 && a.Status < 300) { set.Remove(id); row.RemoveFromHierarchy(); Notices.Show(undone, NoticeKind.Good); } else Notices.Show(UiTasks.Explain(a.Status, a.Body), NoticeKind.Warn); })));
                    list.Add(row);
                    if (!_namesById.ContainsKey(id)) Ui.ScreenLayer.Then(Api.ApiAsync("GET", "/api/v1/users/" + id + "/profile"), p => { var name = p.Status == 200 ? Json.One(p.Body).Text("displayName") : ""; if (name.Length > 0) { label.text = name; _namesById[id] = name; _peopleByName[name] = id; } });
                }
            });
            Section("Silenciados (você não ouve a voz nem vê o chat)", "/api/v1/social/mutes", "Remover silêncio", "Silêncio removido.", Muted);
            Section("Seguindo (seu avatar anda atrás)", "/api/v1/social/follows", "Parar de seguir", "Você parou de seguir.", Followed);
            return window;
        }

        // ---- «Seguir»: walk after the people followed while they are on the island ----

        private float _followAt;
        /// <summary>Called every frame while playing: about twice a second, the avatar walks towards the nearest person followed when more than three metres away.</summary>
        private void FollowTick()
        {
            if (Followed.Count == 0 || Player == null || PeopleViews == null || Time.unscaledTime < _followAt) return; _followAt = Time.unscaledTime + .5f;
            if ((Builder != null && Builder.Active) || Hud.Radial.IsOpen) return;
            Vector3? target = null; var best = float.MaxValue;
            foreach (var peer in PeopleViews.Peers)
            {
                var view = PeopleViews.ViewOf(peer); if (view == null || peer == Client?.SelfPeerId || !_peopleByName.TryGetValue(view.DisplayName ?? "", out var id) || !Followed.Contains(id)) continue;
                var d = (view.GamePosition - Player.GamePosition).magnitude; if (d < best) { best = d; target = view.GamePosition; }
            }
            if (target is { } t && best > 3f) { var towards = (Player.GamePosition - t).normalized * 2f; Player.WalkTo(t + new Vector3(towards.x, 0f, towards.z)); }
        }
    }
}
