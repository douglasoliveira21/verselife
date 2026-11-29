using System.Collections.Generic;
using System.Linq;
using LifeVerse.Unity.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.Prototypes.ProfileIsland
{
    /// <summary>
    /// The proposed screens, drawn with the game's own theme, icons and controls. Nothing here talks to the platform: names, numbers and texts are examples, and the pictures are
    /// renders of the game's own scenery. The buttons do nothing yet.
    /// </summary>
    public sealed class Screens
    {
        public static readonly (string Id, string Title)[] All =
        {
            ("ilha-geral", "Gerenciamento da ilha · Geral"), ("ilha-sem-foto", "Gerenciamento da ilha · sem foto"), ("busca-lugares", "Busca · Lugares"),
            ("perfil", "Perfil · o seu"), ("perfil-editar", "Perfil · editando"), ("perfil-outro", "Perfil · de outra pessoa"),
        };

        private readonly Texture2D[] _photos;
        public Screens(Texture2D[] photos) { _photos = photos; }

        private sealed class Place { public string Name, Category; public int Photo; public bool Favorite; }
        private static readonly Place[] Places =
        {
            new Place { Name = "Praia do Sol", Category = "social", Photo = 0, Favorite = true }, new Place { Name = "Recanto das Palmeiras", Category = "natureza", Photo = 1 },
            new Place { Name = "Mirante da Praia", Category = "natureza", Photo = 2 }, new Place { Name = "Deck da Manhã", Category = "social", Photo = 3 },
            new Place { Name = "Vila do Entardecer", Category = "residencial", Photo = 4 }, new Place { Name = "Praia Nova", Category = "social", Photo = -1 },
        };

        // ---- the window, as the game draws it ----------------------------------------------------------------------------------------

        /// <summary>A window of the size wanted, never taller than the room between the bars of the screen nor wider than it.</summary>
        private static VisualElement Window(Vector2 panel, string name, string title, string icon, Vector2 wanted, out VisualElement body, out Vector2 room)
        {
            var width = Mathf.Min(wanted.x, panel.x - 24f); var height = Mathf.Min(wanted.y, panel.y - FloatingWindow.TopInset - FloatingWindow.BottomInset + 24f);
            var frame = new VisualElement { name = name }; frame.AddToClassList("lv-window"); frame.AddToClassList("lv-window-front"); frame.style.width = width; frame.style.height = height;
            var shadow = new VisualElement(); shadow.AddToClassList("lv-window-shadow"); frame.Add(shadow);
            var bar = new VisualElement(); bar.AddToClassList("lv-window-title"); var mark = new Icon(icon, 17); mark.style.marginRight = 8; bar.Add(mark); bar.Add(UiKit.Text(title, "lv-title-text"));
            foreach (var glyph in new[] { "minus", "close" }) { var b = new Button(); b.AddToClassList("lv-btn"); b.AddToClassList(glyph == "close" ? "lv-close" : "lv-window-button"); b.Add(new Icon(glyph, 13)); bar.Add(b); }
            frame.Add(bar);
            body = new VisualElement(); body.AddToClassList("lv-window-body"); body.style.flexDirection = FlexDirection.Row; body.style.minHeight = 0; body.style.overflow = Overflow.Hidden; frame.Add(body);
            room = new Vector2(width - 30f, height - 40f - 28f);
            return frame;
        }

        private static void Sidebar(VisualElement body, (string Id, string Text)[] sections, string selected, float width)
        {
            var menu = new ScrollView(); menu.AddToClassList("lv-sidebar"); menu.style.width = width; menu.style.marginRight = 14; menu.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            foreach (var (id, text) in sections)
            {
                var b = UiKit.Button(text, () => { }, "lv-btn-flat"); b.AddToClassList("lv-tab"); UiKit.WithIcon(b, SectionWindow.IconOfSection(id), 15); b.style.whiteSpace = WhiteSpace.Normal; if (id == selected) b.AddToClassList("lv-btn-selected"); menu.Add(b);
            }
            body.Add(menu);
        }

        // ---- small pieces ------------------------------------------------------------------------------------------------------------

        private static VisualElement Box(params string[] classes) { var e = new VisualElement(); foreach (var c in classes) e.AddToClassList(c); return e; }
        private static VisualElement Line(params VisualElement[] children) { var e = Box("pi-line"); foreach (var c in children) e.Add(c); return e; }
        private static Label Text(string text, params string[] classes) { var l = UiKit.Text(text, classes); if (!l.ClassListContains("pi-one") && !l.ClassListContains("pi-chip") && !l.ClassListContains("lv-summary")) l.AddToClassList("pi-text"); if (l.ClassListContains("lv-summary")) l.style.whiteSpace = WhiteSpace.Normal; return l; }
        private static Label Heading(string text) => UiKit.Text(text, "lv-heading");
        private static Button Btn(string text, string kind = "lv-btn", string icon = null) { var b = UiKit.Button(text, () => { }, kind); if (icon != null) UiKit.WithIcon(b, icon, 15); b.style.flexShrink = 0; return b; }

        private static VisualElement Picture(Texture2D picture, float side, string kind = "pi-photo")
        {
            var e = Box(kind); e.style.width = side; e.style.height = side; if (picture != null) { e.style.backgroundImage = new StyleBackground(picture); e.style.unityBackgroundScaleMode = ScaleMode.ScaleAndCrop; }
            return e;
        }

        private static VisualElement Caption(string name, string note)
        {
            var c = Box("pi-caption"); c.Add(Text(name, "pi-caption-name", "pi-one")); if (note != null) c.Add(Text(note, "pi-caption-note", "pi-one")); return c;
        }

        private static TextField Field(string label, string value, float height = 0f)
        {
            var f = UiKit.Field(label, false, 1000, value);
            if (height > 0f) { f.multiline = true; f.AddToClassList("pi-multi"); f.Q(className: "unity-base-text-field__input").style.height = height; }
            return f;
        }

        private static DropdownField Choice(string label, string value) => new DropdownField(label, new List<string> { value }, 0);

        // ---- Gerenciamento da ilha · Geral -------------------------------------------------------------------------------------------

        public VisualElement Island(Vector2 panel, bool withPhoto)
        {
            var frame = Window(panel, "ilha", "Gerenciamento da ilha", "settings", new Vector2(1120, 768), out var body, out var room);
            Sidebar(body, IslandManagementWindow.Sections, "geral", 186f);
            var page = Box("pi-fill"); body.Add(page);
            var summary = Text("Praia do Sol  ·  no ar  ·  4/32 pessoas  ·  dono: Ana Lima  ·  120/5.000 objetos, 340/15.000 prims", "lv-small", "lv-summary"); page.Add(summary);
            var columns = Box("pi-fill"); columns.style.flexDirection = FlexDirection.Row; columns.style.marginTop = 4; page.Add(columns);

            var tall = room.y - 48f; var roomy = tall >= 580f; var width = room.x - 200f;
            var side = Mathf.Floor(Mathf.Min(width - 350f, tall - (roomy ? 168f : 48f), 480f));
            var left = Box("pi-column"); left.style.width = side; left.style.marginRight = 18; columns.Add(left);
            var photo = Picture(withPhoto ? _photos[0] : null, side); left.Add(photo);
            if (withPhoto) photo.Add(Caption("Praia do Sol", "Foto da ilha · é ela que aparece na busca"));
            else
            {
                photo.AddToClassList("pi-empty"); photo.Add(new Icon("image", 54)); photo.Add(Text("A ilha ainda não tem foto", "pi-empty-title"));
                photo.Add(Text("Ela aparece na busca de lugares. Escolha uma imagem; ela é mostrada em um quadrado, cortada no centro.", "lv-small", "lv-muted"));
                photo.Add(Text(PictureChooser.Formats, "lv-small", "lv-muted"));
            }
            var buttons = Box("pi-wrapline"); buttons.style.marginTop = 6; left.Add(buttons);
            buttons.Add(Btn("Enviar do computador…", "lv-btn-primary", "image")); buttons.Add(Btn("Do inventário…", "lv-btn", "bag")); if (withPhoto) buttons.Add(Btn("Tirar", "lv-btn", "trash"));
            if (roomy)
            {
                left.Add(Heading("Como aparece na busca"));
                var preview = Box("pi-preview"); var small = Picture(withPhoto ? _photos[0] : null, 64f, "pi-preview-photo"); if (!withPhoto) small.Add(new Icon("globe", 28)); preview.Add(small);
                var words = Box("pi-fill"); words.Add(Text("Praia do Sol", "lv-bold", "pi-one")); words.Add(Text("Ilha · social", "lv-small", "lv-muted", "pi-one")); preview.Add(words); left.Add(preview);
            }

            var right = Box("pi-fill"); columns.Add(right);
            var form = new ScrollView(); form.AddToClassList("pi-fill"); right.Add(form);
            var h1 = Heading("Identidade"); h1.style.marginTop = 0; form.Add(h1);
            form.Add(Field("Nome", "Praia do Sol")); form.Add(Field("Descrição", "Um deck na areia para conversar, ouvir música e ver o pôr do sol.", 62f));
            form.Add(Heading("Como aparece"));
            var choices = Box("pi-line", "pi-pair"); choices.Add(Choice("Categoria", "social")); choices.Add(Choice("Classificação", "livre")); choices.Add(Choice("Idioma", "pt-BR")); form.Add(choices);
            var toggles = Box("pi-wrapline"); var search = UiKit.Check("Aparecer no buscador", true, _ => { }); search.style.marginRight = 18; toggles.Add(search); toggles.Add(UiKit.Check("Aparecer no mapa", true, _ => { })); form.Add(toggles);
            form.Add(Heading("Lotação e chegada"));
            form.Add(Field("Pessoas ao mesmo tempo", "32"));
            var spawn = Box("pi-line", "pi-pair"); spawn.Add(Field("Ponto de chegada X", "0")); spawn.Add(Field("Ponto de chegada Z", "0")); form.Add(spawn);
            var made = Text("Criada em 12/03/2026 10:00  ·  1 administrador(es)  ·  tamanho 256 m", "lv-small", "lv-muted"); made.style.marginTop = 6; form.Add(made);
            var footer = Box("pi-footer"); footer.Add(Text("A foto é salva na hora.", "lv-small", "lv-muted", "pi-note")); var save = Btn("Salvar", "lv-btn-primary"); save.AddToClassList("pi-wide"); footer.Add(save); right.Add(footer);
            return frame;
        }

        // ---- Busca · Lugares ---------------------------------------------------------------------------------------------------------

        public VisualElement Search(Vector2 panel)
        {
            var frame = Window(panel, "busca", "Busca", "search", new Vector2(1180, 768), out var body, out var room);
            Sidebar(body, GlobalSearchWindow.Sections, "lugares", 150f);
            var page = Box("pi-fill"); body.Add(page);
            var bar = Box("pi-line"); bar.style.alignItems = Align.FlexEnd;
            var query = Field("Buscar", "praia"); query.style.flexGrow = 1; bar.Add(query);
            var order = Choice("Ordem", "Mais relevantes"); order.style.width = 180; bar.Add(order); bar.Add(Btn("Buscar", "lv-btn-primary", "search")); bar.Add(Btn("Limpar")); page.Add(bar);
            var summary = Text("6 resultados para “praia”", "lv-small", "lv-muted"); summary.style.marginTop = 4; summary.style.marginBottom = 8; page.Add(summary);
            var columns = Box("pi-fill"); columns.style.flexDirection = FlexDirection.Row; page.Add(columns);

            var width = room.x - 164f; var tall = room.y - 88f;
            var detail = Mathf.Floor(Mathf.Min(380f, tall - 222f, width - 420f)); var two = detail >= 240f;
            var gridWidth = width - (two ? detail + 12f : 0f) - 12f;
            var perRow = Mathf.Max(2, Mathf.FloorToInt(gridWidth / 180f)); var card = Mathf.Floor(gridWidth / perRow) - 10f;
            var grid = new ScrollView(); grid.AddToClassList("pi-fill"); grid.AddToClassList("pi-grid"); columns.Add(grid);
            for (var i = 0; i < Places.Length; i++)
            {
                var p = Places[i]; var tile = Box("pi-card"); tile.style.width = card; if (i == 0 && two) tile.AddToClassList("pi-selected");
                var picture = Picture(p.Photo >= 0 ? _photos[p.Photo] : null, card - 14f, "pi-card-photo"); tile.Add(picture);
                if (p.Photo < 0) { picture.Add(new Icon("globe", 46)); picture.Add(Text("sem foto", "lv-small", "lv-muted")); }
                if (p.Favorite) { var star = Box("pi-star"); star.Add(new Icon("star", 16)); picture.Add(star); }
                tile.Add(Text(p.Name, "lv-bold", "pi-one", "pi-card-name")); tile.Add(Text("Ilha · " + p.Category, "lv-small", "lv-muted", "pi-one", "pi-card-kind")); grid.Add(tile);
            }
            if (!two) return frame;

            var side = Box("pi-detail"); side.style.width = detail; columns.Add(side);
            var big = Picture(_photos[0], detail); side.Add(big);
            side.Add(Text("Praia do Sol", "pi-detail-name", "pi-one"));
            side.Add(Text("Ilha · social · classificação livre · pt-BR", "lv-small", "lv-muted", "pi-one"));
            side.Add(Text("4 visitantes agora (máximo 32)  ·  de Ana Lima", "lv-small", "pi-one"));
            var about = Text("Um deck na areia para conversar, ouvir música e ver o pôr do sol.", "lv-small"); about.style.marginTop = 4; about.style.maxHeight = 40; about.style.overflow = Overflow.Hidden; about.style.flexShrink = 0; side.Add(about);
            side.Add(UiKit.Spacer());
            var go = Btn("Ir até lá", "lv-btn-primary"); go.style.minHeight = 36; side.Add(go);
            var more = Box("pi-wrapline"); more.style.justifyContent = Justify.Center; more.Add(Btn("Favorito", "lv-btn", "star")); more.Add(Btn("Copiar link", "lv-btn", "link")); more.Add(Btn("Denunciar…", "lv-btn", "alert")); side.Add(more);
            return frame;
        }

        // ---- Perfil ------------------------------------------------------------------------------------------------------------------

        public VisualElement Profile(Vector2 panel, string state)
        {
            var other = state == "perfil-outro"; var editing = state == "perfil-editar";
            var frame = Window(panel, "perfil", "Perfil", "user", new Vector2(1100, 768), out var body, out var room);
            Sidebar(body, ProfileHubWindow.Sections, "sobre", 168f);
            var page = Box("pi-fill"); page.style.flexDirection = FlexDirection.Row; body.Add(page);

            var tall = room.y; var width = room.x - 182f;
            var under = editing ? 142f : 0f; var roomy = tall >= 560f;
            if (!editing && roomy) under = 8f + 110f;
            var side = Mathf.Floor(Mathf.Min(width - 370f, tall - under - 6f, 500f));
            var left = Box("pi-column"); left.style.width = side; left.style.marginRight = 20; page.Add(left);
            var name = other ? "Bia Rocha" : "Ana Lima";
            var cover = Picture(_photos[other ? 1 : 4], side); left.Add(cover);
            if (!editing)
            {
                var face = Faces.Make(name, "pi-avatar", "lv-presence-online"); cover.Add(face);
                if (!other) { var change = Btn("Trocar a capa", "lv-btn", "image"); change.AddToClassList("pi-corner"); cover.Add(change); }
                if (roomy)
                {
                    var strip = Box("pi-gallery"); var thumb = Mathf.Floor((side - 3 * 8f) / 4f); thumb = Mathf.Min(thumb, 110f);
                    var wide = (side - 4 * thumb) / 3f;
                    for (var i = 0; i < 4; i++) { var t = Picture(_photos[new[] { 3, 2, 5, 0 }[i]], thumb, "pi-small-photo"); if (i < 3) t.style.marginRight = wide; strip.Add(t); }
                    left.Add(strip);
                }
            }
            else
            {
                var row = Box("pi-wrapline"); row.style.marginTop = 6; row.Add(Btn("Enviar do computador…", "lv-btn-primary", "image")); row.Add(Btn("Do inventário…", "lv-btn", "bag")); row.Add(Btn("Tirar", "lv-btn", "trash")); left.Add(row);
                var photo = Box("pi-preview"); photo.style.marginTop = 8; var face = Faces.Make(name, "lv-face-big", "lv-presence-online"); face.style.marginRight = 12; photo.Add(face);
                var words = Box("pi-fill"); words.Add(Text("Foto do perfil", "lv-bold", "pi-one")); var two = Box("pi-wrapline"); two.Add(Btn("Enviar foto…")); two.Add(Btn("Do inventário…")); words.Add(two); photo.Add(words); left.Add(photo);
            }

            var right = Box("pi-fill"); page.Add(right);
            var scroll = new ScrollView(); scroll.AddToClassList("pi-fill"); right.Add(scroll);
            if (editing)
            {
                var h = Heading("Sobre você"); h.style.marginTop = 0; scroll.Add(h);
                scroll.Add(Field("Sobre você", "Construo casas na praia e gosto de receber visitas no fim da tarde.", 70f));
                scroll.Add(Field("Fora do jogo", "Desenho móveis. Moro perto do mar.", 54f));
                scroll.Add(Field("Interesses", "arte, música, construção"));
                scroll.Add(Heading("Quem vê"));
                foreach (var (text, on) in new[] { ("Perfil privado", false), ("Esconder as estatísticas", false), ("Esconder as conquistas", false), ("Mostrar os favoritos", true) }) scroll.Add(UiKit.Check(text, on, _ => { }));
                var footer = Box("pi-footer"); footer.Add(UiKit.Spacer()); footer.Add(Btn("Cancelar")); var save = Btn("Salvar o perfil", "lv-btn-primary"); save.AddToClassList("pi-wide"); footer.Add(save); right.Add(footer);
                return frame;
            }
            scroll.Add(Text(name, "pi-name", "pi-one"));
            var who = Line(Text(other ? "@biarocha" : "@analima", "lv-muted", "pi-one"), Box("pi-dot"), Text("online", "lv-small", "pi-one")); who.style.marginBottom = 10; scroll.Add(who);
            var chips = Box("pi-wrapline"); foreach (var c in new[] { "No LifeVerse desde 12/03/2026", "1 ano de personagem", "aniversário 04/09" }) chips.Add(Text(c, "pi-chip")); scroll.Add(chips);
            scroll.Add(Text(other ? "Fotógrafa de pôr do sol. Aceito convites para festas na praia." : "Construo casas na praia e gosto de receber visitas no fim da tarde.", "pi-bio"));
            var stats = Box("pi-stats"); foreach (var (number, label) in new[] { ("3", "grupos"), ("2", "terrenos"), ("5", "à venda"), ("12", "fotos") }) { var s = Box("pi-stat"); s.Add(Text(number, "pi-number", "pi-one")); s.Add(Text(label, "lv-small", "lv-muted", "pi-one")); stats.Add(s); } scroll.Add(stats);
            scroll.Add(Heading("Interesses"));
            var interests = Box("pi-wrapline"); foreach (var c in other ? new[] { "fotografia", "festas", "natureza" } : new[] { "arte", "música", "construção" }) interests.Add(Text(c, "pi-chip")); scroll.Add(interests);
            scroll.Add(Heading("Fora do jogo"));
            scroll.Add(Text(other ? "Trabalho com imagens e adoro viajar." : "Desenho móveis. Moro perto do mar.", "lv-small"));
            var actions = Box("pi-footer");
            if (other) { actions.Add(UiKit.Spacer()); actions.Add(Btn("Amizade, teleporte…", "lv-btn", "people")); actions.Add(Btn("Enviar presente", "lv-btn", "bag")); actions.Add(Btn("Mandar mensagem", "lv-btn-primary", "chat-dots")); }
            else { actions.Add(UiKit.Spacer()); var edit = Btn("Editar perfil", "lv-btn-primary", "settings"); edit.AddToClassList("pi-wide"); actions.Add(edit); }
            right.Add(actions);
            return frame;
        }

        public VisualElement Make(string id, Vector2 panel) => id switch
        {
            "ilha-geral" => Island(panel, true), "ilha-sem-foto" => Island(panel, false), "busca-lugares" => Search(panel), _ => Profile(panel, id),
        };
    }
}
