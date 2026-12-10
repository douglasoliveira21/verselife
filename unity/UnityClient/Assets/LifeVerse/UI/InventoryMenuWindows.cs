using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using LifeVerse.Shared.Avatar;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// "Dar a alguém…" of the inventory menu: the person is chosen among the friends (or found by name in the search of people), a note can go along, and the offer is sent
    /// to the platform (<c>POST /items/{id}/offers</c> for an item, <c>POST /folders/{id}/offers</c> for a whole folder). The other person accepts or refuses it.
    /// </summary>
    public sealed class GiveWindow : FloatingWindow
    {
        private readonly ApiContext _c; private readonly Guid _thing; private readonly bool _folder; private readonly string _name;
        private readonly TextField _find, _note; private readonly Toggle _keep; private readonly VisualElement _people; private readonly Label _chosenLine, _status; private readonly Button _send;
        /// <summary>The person chosen, and the people listed now (for the checks).</summary>
        public Guid Chosen { get; private set; }
        public List<(Guid Id, string Name)> People { get; } = new List<(Guid, string)>();
        public string Status => _status.text;
        public bool Sent { get; private set; }

        public GiveWindow(ApiContext context, Guid thing, string name, bool folder, bool canKeepCopy) : base(context.Ui, "inventory-give", (folder ? "Dar a pasta «" : "Dar «") + name + "»", 380f, 480f, new Vector2(460, 120))
        {
            _c = context; _thing = thing; _folder = folder; _name = name;
            var intro = UiKit.Text(folder ? "A pessoa recebe a pasta inteira, com a mesma organização, e aceita ou recusa. Os itens que não podem ser transferidos ficam com você." : "A pessoa recebe a oferta e aceita ou recusa. Até lá, o item fica reservado.", "lv-small", "lv-muted");
            intro.style.whiteSpace = WhiteSpace.Normal; Body.Add(intro);
            _find = UiKit.Field("Procurar pessoa pelo nome", false, 40); _find.name = "give-find"; Body.Add(_find);
            _find.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { Search(); e.StopPropagation(); } });
            Body.Add(UiKit.Row(UiKit.Button("Procurar", Search), UiKit.Button("Meus amigos", LoadFriends)));
            var scroll = new ScrollView(); scroll.style.flexGrow = 1; scroll.style.minHeight = 120; _people = scroll; Body.Add(scroll);
            _chosenLine = UiKit.Text("Ninguém escolhido.", "lv-small", "lv-bold"); Body.Add(_chosenLine);
            _note = UiKit.Field("Recado (opcional)", false, 200); Body.Add(_note);
            _keep = new Toggle("Ficar com uma cópia") { value = false }; _keep.style.display = canKeepCopy && !folder ? DisplayStyle.Flex : DisplayStyle.None; Body.Add(_keep);
            _status = UiKit.Text("", "lv-small", "lv-muted"); _status.style.whiteSpace = WhiteSpace.Normal; Body.Add(_status);
            _send = UiKit.Button("Dar", Send, "lv-btn-primary"); _send.name = "give-send"; _send.SetEnabled(false);
            Body.Add(UiKit.Row(_send, UiKit.Button("Fechar", Close)));
            foreach (var child in Body.Children()) if (child != scroll) child.style.flexShrink = 0;
            LoadFriends();
        }

        /// <summary>The friends of the person, favourites first (the platform's list).</summary>
        public void LoadFriends() => this.Then(_c.Api.ApiAsync("GET", FriendActions.Route + "/detailed"), r =>
        {
            if (r.Status != 200) { Say(UiTasks.Explain(r.Status, r.Body), true); return; }
            Fill(Json.Rows(r.Body).OrderByDescending(x => x.Flag("favorite")).ThenBy(x => x.First("displayName", "username")).Select(x => (x.Id("id"), x.First("displayName", "username"))), "Você ainda não tem amigos: procure a pessoa pelo nome.");
        });

        /// <summary>The people whose name has the words typed (the platform's search of people).</summary>
        public void Search()
        {
            var words = (_find.value ?? "").Trim(); if (words.Length < 2) { Say("Escreva pelo menos 2 letras do nome.", true); return; }
            this.Then(_c.Api.ApiAsync("GET", GlobalSearchWindow.SearchPath(words, new[] { "person" }, 1, "")), r =>
            {
                if (r.Status != 200) { Say(UiTasks.Explain(r.Status, r.Body), true); return; }
                Fill(Json.Rows(r.Body).Where(x => x.Text("kind") == "person" || x.Text("kind").Length == 0).Select(x => (x.Id("id"), x.First("title", "name", "displayName", "username"))), "Ninguém com esse nome.");
            });
        }

        private void Fill(IEnumerable<(Guid Id, string Name)> people, string empty)
        {
            People.Clear(); People.AddRange(people.Where(p => p.Id != Guid.Empty && p.Id != _c.Api.UserId)); _people.Clear(); Say("", false);
            if (People.Count == 0) { _people.Add(UiKit.Text(empty, "lv-small", "lv-muted")); return; }
            foreach (var (id, name) in People) { var b = UiKit.Button(name, () => Choose(id, name), "lv-btn-flat"); b.name = "give-person-" + id.ToString("N"); _people.Add(b); }
        }

        public void Choose(Guid id, string name)
        {
            Chosen = id; _chosenLine.text = "Para: " + name; _send.SetEnabled(true);
            foreach (var b in _people.Query<Button>().ToList()) b.EnableInClassList("lv-btn-selected", b.name == "give-person-" + id.ToString("N"));
        }

        public void Send()
        {
            if (Chosen == Guid.Empty) { Say("Escolha a pessoa primeiro.", true); return; }
            var path = "/api/v1/inventory/" + (_folder ? "folders/" : "items/") + _thing + "/offers"; _send.SetEnabled(false);
            this.Then(_c.Api.ApiAsync("POST", path, JsonSerializer.Serialize(new { toUserId = Chosen, kind = "gift", message = (_note.value ?? "").Trim(), keepCopy = _keep.value, idempotencyKey = Guid.NewGuid().ToString("N") })), r =>
            {
                if (r.Status < 200 || r.Status >= 300) { _send.SetEnabled(true); Say(Refusal(r.Status, r.Body), true); return; }
                Sent = true; var left = _folder ? (int)Json.One(r.Body).Number("leftOut") : 0;
                var text = "Oferta de «" + _name + "» enviada" + (left > 0 ? " (" + left + " item(ns) sem direito de transferência ficaram com você)" : "") + ".";
                _c.Notices.Show(text, NoticeKind.Good); Say(text, false); Close();
            });
        }

        private static string Refusal(int status, string body)
        {
            var error = Json.One(body).Text("error");
            return error switch
            {
                "system_folder" => "Pastas do sistema não podem ser dadas.", "nothing_to_give" => "Nada nesta pasta pode ser transferido.", "folder_too_big" => "A pasta tem itens demais para uma oferta só.",
                "recipient_not_found" => "Essa pessoa não pode receber ofertas suas.", "recipient_full" => "Essa pessoa tem ofertas demais esperando resposta.", "too_many_offers" => "Você tem ofertas demais esperando resposta.",
                "item_busy" => "O item está ocupado (numa oferta ou no mundo).", "item_in_use" => "O item faz parte de um objeto no mundo: recolha-o antes.", "keep_copy_needs_copy" => "Este item não pode ser copiado, então você não fica com uma cópia.",
                "to_self" => "Você não pode dar algo a si mesmo.", "not_allowed" or "no_rights" => "Você não tem o direito de transferir isto.",
                _ => UiTasks.Explain(status, body),
            };
        }

        private void Say(string text, bool bad) { _status.text = text; _status.EnableInClassList("lv-bad", bad); }
    }

    /// <summary>"Anexar em…": the points of the body, by region (the catalogue of attachment points); a click attaches the object there.</summary>
    public sealed class AttachPointWindow : FloatingWindow
    {
        /// <summary>The keys of the points offered (for the checks).</summary>
        public List<string> Points { get; } = new List<string>();

        public AttachPointWindow(UiRoot ui, string name, Action<string, string> chosen, Vector2 at) : base(ui, "inventory-attach-point", "Anexar «" + name + "» em…", 340f, 460f, at)
        {
            MoveTo(at); var scroll = new ScrollView(); scroll.style.flexGrow = 1; Body.Add(scroll);
            var words = new Dictionary<string, string> { [AttachmentPoints.Head] = "Cabeça", [AttachmentPoints.Torso] = "Tronco", [AttachmentPoints.Arms] = "Braços e mãos", [AttachmentPoints.Legs] = "Pernas e pés", [AttachmentPoints.Special] = "Outros" };
            foreach (var region in AttachmentPoints.Regions.Where(r => r != AttachmentPoints.Hud))
            {
                var points = AttachmentPoints.All.Where(p => p.Region == region && p.Profile == AttachmentPoints.Humanoid).ToList(); if (points.Count == 0) continue;
                scroll.Add(UiKit.Text(words.TryGetValue(region, out var w) ? w : region, "lv-small", "lv-bold"));
                var grid = new VisualElement(); grid.style.flexDirection = FlexDirection.Row; grid.style.flexWrap = Wrap.Wrap; scroll.Add(grid);
                foreach (var p in points) { var point = p; var b = UiKit.Button(point.Name, () => { Close(); chosen(point.Key, point.Name); }, "lv-btn-flat"); b.name = "attach-" + point.Key; grid.Add(b); Points.Add(point.Key); }
            }
            RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Escape) { Close(); e.StopPropagation(); } }, TrickleDown.TrickleDown);
        }
    }

    /// <summary>The properties of a folder of the inventory (read from <c>GET /folders/{id}</c>): where it is, what kind, dates and what it holds.</summary>
    public sealed class FolderPropertiesWindow : FloatingWindow
    {
        private readonly VisualElement _lines;
        public bool Loaded { get; private set; }
        /// <summary>The lines shown, as "label: value" (for the checks).</summary>
        public List<string> Lines { get; } = new List<string>();

        public FolderPropertiesWindow(ApiContext context, Guid folder, string name, Vector2 at) : base(context.Ui, "inventory-folder-properties", "Propriedades de «" + name + "»", 360f, -1f, at)
        {
            MoveTo(at); _lines = new VisualElement(); Body.Add(_lines); _lines.Add(UiKit.Text("Carregando…", "lv-small", "lv-muted"));
            this.Then(context.Api.ApiAsync("GET", "/api/v1/inventory/folders/" + folder), r =>
            {
                _lines.Clear(); if (r.Status != 200) { _lines.Add(UiKit.Text(UiTasks.Explain(r.Status, r.Body), "lv-small", "lv-bad")); return; }
                var p = Json.One(r.Body);
                string Date(string key) { var t = p.Text(key); return DateTimeOffset.TryParse(t, out var d) ? d.ToLocalTime().ToString("dd/MM/yyyy HH:mm") : "—"; }
                var kind = p.Flag("isSystem") ? "Pasta do sistema (não muda de nome nem de lugar)" : p.Flag("isOutfit") ? "Aparência (links para as peças e um visual salvo)" : "Pasta sua";
                Line("Onde fica", p.Text("path")); Line("Tipo", kind); Line("Criada em", Date("createdAt")); Line("Mudada em", Date("updatedAt"));
                Line("Itens aqui", p.Number("items").ToString("0")); Line("Itens com as subpastas", p.Number("itemsInside").ToString("0")); Line("Subpastas", p.Number("subfolders").ToString("0"));
                Line("Links", p.Number("links").ToString("0")); Line("Sem direito de cópia", p.Number("notCopyable").ToString("0")); Line("Tamanho dos arquivos", Size((long)p.Number("bytes")));
                Loaded = true;
            });
            Body.Add(UiKit.Button("Fechar", Close));
        }

        private void Line(string label, string value)
        {
            Lines.Add(label + ": " + value);
            var row = UiKit.Row(UiKit.Text(label, "lv-small", "lv-muted"), UiKit.Spacer(), UiKit.Text(value, "lv-small")); _lines.Add(row);
        }

        public static string Size(long bytes) => bytes >= 1 << 20 ? (bytes / 1048576.0).ToString("0.0") + " MB" : bytes >= 1024 ? (bytes / 1024.0).ToString("0") + " KB" : bytes + " B";
    }
}
