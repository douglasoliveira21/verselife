using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// What a person keeps about one friend: favourite, the list they are in and silenced notifications, and what that friend may see and do (be told when you are online, where you
    /// are, which island, go to you, message you, invite you to groups, call you). The server enforces every one of these; this only edits them.
    /// </summary>
    public sealed class FriendSettingsWindow : FloatingWindow
    {
        public static readonly (string Key, string Text)[] Grants =
        {
            ("online", "Ver quando estou online"), ("location", "Ver onde estou na ilha"), ("island", "Ver em que ilha estou"), ("teleport", "Teleportar até mim"),
            ("messages", "Me mandar mensagens"), ("invites", "Me convidar para grupos"), ("calls", "Me chamar por voz"),
        };
        /// <summary>The lists offered at a touch (any other name can be typed).</summary>
        public static readonly string[] Lists = { "Família", "Amigos", "Conhecidos", "Trabalho" };

        private readonly ApiContext _c; private readonly Guid _friend; private readonly Action _saved; private readonly Toggle _favorite, _mute; private readonly TextField _category; private readonly Label _status;
        public readonly Dictionary<string, Toggle> GrantToggles = new Dictionary<string, Toggle>();
        public TextField CategoryField => _category;
        public Toggle FavoriteToggle => _favorite;
        public string Status => _status.text;

        public FriendSettingsWindow(ApiContext context, Guid friend, string name, bool favorite, string category, bool mute, Func<string, bool> granted, Action saved)
            : base(context.Ui, "friend-" + friend.ToString("N").Substring(0, 8), name, 400f, -1f, new Vector2(520, 110))
        {
            _c = context; _friend = friend; _saved = saved;
            Body.Add(UiKit.Text("Organizar", "lv-bold")); _favorite = new Toggle("Favorito") { value = favorite }; Body.Add(_favorite);
            _category = UiKit.Field("Lista (Família, Trabalho…)", false, 40, category ?? ""); Body.Add(_category);
            var quick = UiKit.Row(); foreach (var list in Lists) { var captured = list; quick.Add(UiKit.Button(list, () => _category.value = captured, "lv-btn-flat")); } quick.Add(UiKit.Button("Sem lista", () => _category.value = "", "lv-btn-flat")); quick.style.flexWrap = Wrap.Wrap; Body.Add(quick);
            _mute = new Toggle("Silenciar os avisos desta pessoa") { value = mute }; Body.Add(_mute);
            var title = UiKit.Text("O que esta pessoa pode fazer", "lv-bold"); title.style.marginTop = 10; Body.Add(title);
            Body.Add(UiKit.Text("Só vale para ela: quem não é seu amigo segue as escolhas gerais de privacidade.", "lv-small", "lv-muted"));
            foreach (var (key, text) in Grants) { var toggle = new Toggle(text) { value = granted(key) }; GrantToggles[key] = toggle; Body.Add(toggle); }
            _status = UiKit.Text("", "lv-small", "lv-muted"); _status.style.whiteSpace = WhiteSpace.Normal; Body.Add(_status);
            Body.Add(UiKit.Row(UiKit.Button("Salvar", Save, "lv-btn-primary"), UiKit.Button("Fechar", Close)));
        }

        /// <summary>The body sent to the API for what is on the window.</summary>
        public string Request() => JsonSerializer.Serialize(new { favorite = _favorite.value, category = _category.value.Trim(), muteNotifications = _mute.value, grants = GrantToggles.ToDictionary(p => p.Key, p => p.Value.value) });

        public void Save()
        {
            _status.text = "Salvando…";
            this.Then(_c.Api.ApiAsync("PUT", "/api/v1/social/friends/" + _friend + "/settings", Request()), r =>
            {
                if (r.Status == 204 || r.Status == 200) { _status.text = "Salvo."; _saved?.Invoke(); return; }
                _status.text = r.Body != null && r.Body.Contains("too_many_categories") ? "Você já tem 20 listas: use uma delas." : UiTasks.Explain(r.Status, r.Body);
            });
        }
    }
}
