using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// The tab Sobre: the cover as a large square with the person's face over it and pictures of the gallery under it, and beside it who the person is. One's own profile has its form on a page of its own
    /// ("Editar perfil"), where the cover and the photo are changed too.
    /// </summary>
    public sealed partial class ProfileHubWindow
    {
        /// <summary>The height of the page from which pictures of the gallery stand under the cover.</summary>
        public const float StripFrom = 520f;
        private bool _editing;
        // what was typed and not saved yet, kept while a picture is changed and the page is read again
        private Dictionary<string, string> _typed; private Dictionary<string, bool> _ticked;
        /// <summary>Whether the form of one's own profile is on screen (or being read).</summary>
        public bool Editing => _editing;

        /// <summary>Opens the form of one's own profile, or goes back to the profile leaving what was typed.</summary>
        public void Edit(bool on) { _editing = on; _typed = null; _ticked = null; Show("sobre"); }

        public static string PresenceMark(string presence) => presence switch { "online" => "online", "away" => "away", "busy" => "busy", _ => "invisible" };

        private void About(JsonElement p) { HideSummary(); if (_editing && IsSelf) Form(p); else Card(p); }

        private SquarePhoto Cover(JsonElement p)
        {
            var has = Flag(p, "hasCover");
            var cover = has ? new SquarePhoto("image") : IsSelf ? new SquarePhoto("image", 54f, "Você ainda não tem capa", "Ela é mostrada num quadrado, cortado no centro da imagem.") : new SquarePhoto("image", 54f, "Sem capa");
            if (has) LoadPicture(cover, U + "/profile/cover", null, cover.Show);
            return cover;
        }

        private VisualElement Face(JsonElement p, string size)
        {
            var face = Faces.Make(S(p, "displayName"), size, "lv-presence-" + PresenceMark(S(p, "presence")));
            if (Flag(p, "hasPhoto")) LoadPicture(face, U + "/profile/photo", null, texture => { face.style.backgroundImage = new StyleBackground(texture); face.style.unityBackgroundScaleMode = ScaleMode.ScaleAndCrop; face[0].style.display = DisplayStyle.None; });
            return face;
        }

        // ---- the profile ----

        private void Card(JsonElement p)
        {
            var cover = Cover(p); var columns = new PhotoColumns(cover); Stage().Add(columns); cover.Add(Face(p, "lv-profile-face"));
            if (IsSelf) { var change = UiKit.WithIcon(Btn("Trocar a capa", () => Edit(true)), "image", 15f); change.AddToClassList("lv-photo-corner"); cover.Add(change); }
            var strip = new VisualElement { name = "profile-gallery" }; strip.AddToClassList("lv-gallery");
            foreach (var picture in Arr(p, "gallery").Select(g => G(g, "id")).Where(id => id != Guid.Empty).Take(4))
            {
                var thumb = UiKit.Button("", () => Show("galeria"), "lv-gallery-photo"); thumb.tooltip = "Ver a galeria"; thumb.style.width = 80; thumb.style.height = 80; thumb.style.marginRight = 8;
                LoadPicture(thumb, U + "/profile/gallery/" + picture, null, texture => { thumb.style.backgroundImage = new StyleBackground(texture); thumb.style.unityBackgroundScaleMode = ScaleMode.ScaleAndCrop; });
                strip.Add(thumb);
            }
            if (strip.childCount > 0) columns.Below.Add(strip);
            columns.Arranged = (height, side) =>
            {
                strip.style.display = height >= StripFrom ? DisplayStyle.Flex : DisplayStyle.None; var one = Mathf.Min(110f, Mathf.Floor((side - 24f) / 4f)); var between = Mathf.Floor((side - 4f * one) / 3f);
                for (var i = 0; i < strip.childCount; i++) { strip[i].style.width = one; strip[i].style.height = one; strip[i].style.marginRight = i < 3 ? between : 0f; }
            };
            var form = columns.Form;
            In(form, () =>
            {
                form.Add(UiKit.Text(S(p, "displayName"), "lv-profile-name"));
                var dot = new VisualElement(); dot.AddToClassList("lv-dot"); dot.AddToClassList("lv-dot-" + PresenceMark(S(p, "presence")));
                var state = PresenceWords(S(p, "presence")) + (S(p, "accountType").Length > 0 && S(p, "accountType") != "standard" ? "  ·  " + S(p, "accountType") : "") + (Flag(p, "privateProfile") ? "  ·  perfil privado" : "");
                var who = UiKit.Row(UiKit.Text("@" + S(p, "username"), "lv-muted", "lv-one-line"), dot, UiKit.Text(state, "lv-small", "lv-one-line")); who.style.marginBottom = 10; who.style.flexShrink = 0; form.Add(who);
                var age = I(p, "characterAgeYears");
                form.Add(Tags(new[] { Date(p, "joinedAt") is { } joined ? "No LifeVerse desde " + joined.ToLocalTime().ToString("dd/MM/yyyy", Pt) : "", Has(p, "characterAgeYears") ? age + (age == 1 ? " ano" : " anos") + " de personagem" : "", S(p, "birthday").Length > 0 ? "aniversário " + S(p, "birthday") : "", Flag(p, "married") ? "casado(a)" : "" }));
                if (S(p, "bio").Length > 0) Line(S(p, "bio"), "lv-bio");
                var stats = Obj(p, "stats");
                if (stats.ValueKind == JsonValueKind.Object)
                {
                    var numbers = new VisualElement { name = "profile-numbers" }; numbers.AddToClassList("lv-stats");
                    foreach (var (key, words) in new[] { ("groups", "grupos"), ("parcels", "terrenos"), ("creations", "à venda"), ("pictures", "fotos") })
                    { var one = new VisualElement(); one.AddToClassList("lv-stat"); one.Add(UiKit.Text(I(stats, key).ToString("N0", Pt), "lv-stat-number")); one.Add(UiKit.Text(words, "lv-small", "lv-muted")); numbers.Add(one); }
                    form.Add(numbers);
                }
                if (S(p, "interests").Length > 0) { Title("Interesses"); form.Add(Tags(S(p, "interests").Split(','))); }
                if (S(p, "firstLifeBio").Length > 0) { Title("Fora do jogo"); Line(S(p, "firstLifeBio")); }
            });
            if (IsSelf) { var edit = UiKit.WithIcon(Btn("Editar perfil", () => Edit(true), "lv-btn-primary"), "settings", 15f); edit.AddToClassList("lv-wide"); columns.Footer.Add(edit); return; }
            var name = S(p, "displayName");
            columns.Footer.Add(UiKit.WithIcon(Btn("Amizade, teleporte…", () => new PersonActionsWindow(_c, _user, name).Open()), "people", 15f));
            columns.Footer.Add(UiKit.WithIcon(Btn("Enviar presente", () => Show("acoes")), "bag", 15f));
            columns.Footer.Add(UiKit.WithIcon(Btn("Mandar mensagem", () => Message(name), "lv-btn-primary"), "chat-dots", 15f));
        }

        private static VisualElement Tags(IEnumerable<string> words)
        {
            var row = new VisualElement(); row.AddToClassList("lv-wrap");
            foreach (var word in words.Select(w => w.Trim()).Where(w => w.Length > 0)) row.Add(UiKit.Text(word, "lv-tag"));
            return row;
        }

        private void Message(string name)
        {
            if (_c.OpenConversation != null) { _c.OpenConversation(_user, name, false); return; } var social = new SocialWindow(_c); social.Open(); social.Talk(_user, name);
        }

        // ---- the form of one's own profile ----

        private void Form(JsonElement p)
        {
            var cover = Cover(p); var columns = new PhotoColumns(cover); Stage().Add(columns);
            Button Named(string key, string text, Action run, string kind = "lv-btn") { Actions[key] = run; var button = UiKit.Button(text, run, kind); button.tooltip = PictureChooser.Formats; return button; }
            In(columns.Below, () =>
            {
                var choose = new List<VisualElement>
                {
                    UiKit.WithIcon(Named("Capa: do computador", "Enviar do computador…", () => PictureChooser.FromComputer(_c, "Escolha a capa do perfil", UseCover, why => Say(why, true)), "lv-btn-primary"), "image", 15f),
                    UiKit.WithIcon(Named("Capa: do inventário", "Do inventário…", () => PictureChooser.FromInventory(_c, "Capa do perfil", UseCover)), "bag", 15f),
                };
                if (Flag(p, "hasCover")) choose.Add(UiKit.WithIcon(Named("Capa: tirar", "Tirar", () => Send("PUT", Me + "/cover", new { assetId = (Guid?)null }, "Capa retirada.", () => PicturesChanged("sobre"))), "trash", 15f));
                columns.Below.style.paddingTop = 4; Buttons(choose.ToArray());
                var photo = new VisualElement { name = "profile-photo" }; photo.AddToClassList("lv-mini"); photo.style.marginTop = 6; var face = Face(p, "lv-face-big"); face.style.marginRight = 12; photo.Add(face);
                var words = new VisualElement(); words.style.flexGrow = 1; words.style.flexShrink = 1; words.style.minWidth = 0; words.Add(UiKit.Text("Foto do perfil", "lv-bold", "lv-one-line")); photo.Add(words);
                In(words, () => Buttons(Named("Foto: do computador", "Enviar foto…", () => PictureChooser.FromComputer(_c, "Escolha a foto do perfil", UsePhoto, why => Say(why, true))),
                    Named("Foto: do inventário", "Do inventário…", () => PictureChooser.FromInventory(_c, "Foto do perfil", UsePhoto))));
                columns.Below.Add(photo);
            });
            string Kept(string label, string field) => _typed != null && _typed.TryGetValue(label, out var typed) ? typed : S(p, field);
            var settings = Obj(p, "settings"); bool Ticked(string label, string field) => _ticked != null && _ticked.TryGetValue(label, out var ticked) ? ticked : Flag(settings, field);
            In(columns.Form, () =>
            {
                Title("Sobre você"); columns.Form.contentContainer[0].style.marginTop = 0;
                var bio = Field("Sobre você", Kept("Sobre você", "bio"), 1000); bio.multiline = true; bio.AddToClassList("lv-multi");
                var outside = Field("Fora do jogo", Kept("Fora do jogo", "firstLifeBio"), 1000); outside.multiline = true; outside.AddToClassList("lv-multi");
                var interests = Field("Interesses", Kept("Interesses", "interests"), 300);
                Title("Quem vê");
                var privateProfile = Check("Perfil privado", Ticked("Perfil privado", "privateProfile")); var hideStats = Check("Esconder as estatísticas", Ticked("Esconder as estatísticas", "hideStats"));
                var hideAchievements = Check("Esconder as conquistas", Ticked("Esconder as conquistas", "hideAchievements")); var showFavorites = Check("Mostrar os favoritos", Ticked("Mostrar os favoritos", "showFavorites"));
                columns.Footer.Add(Btn("Cancelar", () => Edit(false)));
                var save = Btn("Salvar o perfil", () => Send("PUT", Me + "/details", new { bio = bio.value, firstLifeBio = outside.value, interests = interests.value, privateProfile = privateProfile.value, hideStats = hideStats.value, hideAchievements = hideAchievements.value, showFavorites = showFavorites.value }, "Perfil salvo.", () => Edit(false)), "lv-btn-primary");
                save.AddToClassList("lv-wide"); columns.Footer.Add(save);
            });
        }

        /// <summary>Makes an image of the person the cover of their profile.</summary>
        public void UseCover(Guid asset)
        {
            Say("Guardando a capa…", false); Send("PUT", Me + "/cover", new { assetId = (Guid?)asset }, "Capa salva.", () => PicturesChanged("sobre"));
        }

        private void KeepTyped()
        {
            if (!_editing || !Fields.ContainsKey("Sobre você")) return;
            _typed = Fields.ToDictionary(f => f.Key, f => f.Value.value); _ticked = Toggles.ToDictionary(t => t.Key, t => t.Value.value);
        }
    }
}
