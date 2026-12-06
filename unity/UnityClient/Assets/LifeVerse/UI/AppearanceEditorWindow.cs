using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using LifeVerse.Shared.Avatar;
using LifeVerse.Unity.Avatar;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>What the appearance editor needs from the game: the person's own avatar, the mirror camera and what to do once the platform kept the change.</summary>
    public sealed class AppearanceHost
    {
        public Func<AvatarView> Self = () => null;
        public Action<bool> Mirror = _ => { };
        /// <summary>The point the mirror looks at and from how far (null: the usual view).</summary>
        public Action<Vector3?, float> Look = (_, __) => { };
        /// <summary>The avatar was saved: draw it as the platform has it and tell the island, so the others see it.</summary>
        public Action Saved = () => { };
    }

    /// <summary>
    /// "Aparência", the Edit Appearance of the Second Life viewer: on the left the groups of the shape (Corpo, Cabeça, Olhos, Orelhas, Nariz, Boca, Queixo, Tronco, Braços, Pernas), the skin and
    /// the eyes and hair; on the right the controls of the group, from 0 to 100 with the words of each end, the number and "padrão". Every change shows on the person's own avatar at once (the
    /// camera is the mirror, near the face for the groups of the head) and nothing is sent until Salvar. Desfazer and Refazer step through the changes, Cancelar puts back what was saved, and
    /// "Salvar como" keeps the shape or the skin as a body part of the inventory. Opened from a body part of the inventory, Salvar also writes that part (when its owner may change it).
    /// A control the body cannot show (a simple body, a region not found on an imported one) is greyed with "sem efeito neste corpo".
    /// </summary>
    public sealed class AppearanceEditorWindow : SectionWindow
    {
        public const string AvatarRoute = "/api/v1/users/me/avatar";
        public static readonly string[] FaceSections = { "cabeca", "olhos", "orelhas", "nariz", "boca", "queixo" };
        /// <summary>The controls a body made of simple shapes shows (<see cref="AvatarView.ApplyAppearance"/>).</summary>
        public static readonly HashSet<string> SimpleBodyKeys = new HashSet<string> { "arms", "head", "legs", "eyeScale", "eyeSpacing", "browHeight", "headWidth", "jawWidth", "mouthWidth", "noseSize" };

        public static string SectionOf(string group) => group switch
        {
            "Corpo" => "corpo", "Cabeça" => "cabeca", "Olhos" => "olhos", "Orelhas" => "orelhas", "Nariz" => "nariz", "Boca" => "boca", "Queixo" => "queixo", "Tronco" => "tronco", "Braços" => "bracos", "Pernas" => "pernas", _ => "corpo",
        };
        public static string GroupOf(string section) => ShapeCatalog.Groups.FirstOrDefault(g => SectionOf(g) == section);
        private static (string, string)[] AllSections() => ShapeCatalog.Groups.Select(g => (SectionOf(g), g == "Queixo" ? "Queixo e mandíbula" : g)).Concat(new[] { ("pele", "Pele"), ("cabelo", "Olhos e cabelo"), ("compat", "Compatibilidade do corpo") }).ToArray();

        private readonly AppearanceHost _host; private readonly string _first; private readonly Guid? _openItem;
        private readonly Button _undo, _redo, _save; private readonly Label _editing;
        public AppearanceSession Session { get; private set; }
        /// <summary>The body part of the inventory this editor was opened for (null: the avatar itself).</summary>
        public Guid? OpenedItem => _openItem;
        /// <summary>The sliders on the page now, by key (for the tests and the pictures).</summary>
        public readonly Dictionary<string, Slider> Sliders = new Dictionary<string, Slider>();
        /// <summary>Times the edit was drawn on the avatar.</summary>
        public int Drawn { get; private set; }
        public bool IsSaving { get; private set; }
        private string _tinted, _skinned; private IVisualElementScheduledItem _follow;

        public AppearanceEditorWindow(ApiContext context, AppearanceHost host, string section = "corpo", Guid? item = null)
            : base(context, "appearance", "Aparência", AllSections(), 760f, 660f, new Vector2(24, 96), 180f)
        {
            _host = host ?? new AppearanceHost(); _first = section; _openItem = item; SetIcon("avatar"); _summary.style.flexShrink = 0;
            _editing = UiKit.Text("", "lv-small", "lv-accent"); _editing.style.whiteSpace = WhiteSpace.Normal; Body.Insert(0, _editing); _editing.style.display = DisplayStyle.None;
            var bar = new VisualElement { name = "appearance-bar" }; bar.AddToClassList("lv-appearance-bar"); Body.Add(bar);
            _undo = UiKit.WithIcon(UiKit.Button("Desfazer", () => Step(Session?.Undo() == true), "lv-btn-flat"), "undo", 14); _redo = UiKit.Button("Refazer", () => Step(Session?.Redo() == true), "lv-btn-flat");
            bar.Add(_undo); bar.Add(_redo); bar.Add(UiKit.Button("Restaurar tudo", () => { if (Session == null) return; Session.ResetShape(); Step(true); }, "lv-btn-flat")); bar.Add(UiKit.Spacer());
            bar.Add(UiKit.Button("Cancelar", Cancel)); bar.Add(UiKit.Button("Salvar como…", () => AskSaveAs(Section == "pele" ? "skin" : "shape")));
            _save = UiKit.Button("Salvar", Save, "lv-btn-primary"); bar.Add(_save);
            foreach (var b in new[] { _undo, _redo }) b.SetEnabled(false);
            _summary.text = "Carregando o seu avatar…"; Closed += Leave;
            Load();
        }

        private void Load()
        {
            this.Then(_c.Api.ApiAsync("GET", AvatarRoute), r =>
            {
                if (Session != null) return;   // already shown (the preview of the interface)
                if (r.Status != 200) { _summary.text = "Não deu para ler o avatar (" + UiTasks.Explain(r.Status, r.Body) + ")."; return; }
                Session = new AppearanceSession(CharacterDraft.FromResponse(r.Body));
                if (_openItem is { } id)
                    this.Then(_c.Api.ApiAsync("GET", TextItemWindow.Route + "/" + id), part =>
                    {
                        var view = part.Status == 200 ? Parse(part.Body) : default;
                        if (part.Status != 200 || !Session.OpenPart(id, S(view, "name"), S(view, "text"), Flag(view, "canModify"))) Say("Esta parte do corpo não abre aqui (só forma e pele).", true);
                        Begin();
                    });
                else Begin();
            });
        }

        /// <summary>Opens the editor on an avatar given here instead of the platform's (the photographs of the interface).</summary>
        public void Preview(string avatarJson) { Session = new AppearanceSession(CharacterDraft.FromResponse(avatarJson)); Begin(); }

        private void Begin()
        {
            _host.Mirror(true); Draw();
            if (Session.Item != null)
            {
                _editing.text = (Session.ItemPart == "skin" ? "Editando a pele «" : "Editando a forma «") + Session.ItemName + "»" + (Session.ItemWritable ? ": Salvar grava no item e no avatar." : ": este item não pode ser modificado; Salvar grava só no avatar (use Salvar como para uma cópia sua).");
                _editing.style.display = DisplayStyle.Flex;
            }
            _follow = schedule.Execute(Aim).Every(250);
            Show(Session.ItemPart == "skin" ? "pele" : _first);
        }

        protected override void Fill(string section)
        {
            Sliders.Clear(); Aim(); if (Session == null) { _summary.text = "Carregando o seu avatar…"; return; }
            if (section == "pele") { SkinPage(); return; }
            if (section == "cabelo") { EyesAndHair(); return; }
            if (section == "compat") { CompatibilityPage(); return; }
            var group = GroupOf(section) ?? "Corpo"; var controls = ShapeCatalog.InGroup(group).ToList(); var shown = controls.Count(Supports);
            _summary.text = group + ": " + controls.Count + " controles" + (shown < controls.Count ? ", " + (controls.Count - shown) + " sem efeito neste corpo" : "") + ". Arraste e veja no espelho.";
            var head = UiKit.Row(UiKit.Text(group == "Queixo" ? "Queixo e mandíbula" : group, "lv-bold"), UiKit.Spacer(), UiKit.Button("Restaurar o grupo", () => { Session.ResetGroup(group); Step(true); }, "lv-btn-flat"));
            head.AddToClassList("lv-shape-group"); _page.Add(head);
            foreach (var p in controls) _page.Add(Control(p));
        }

        /// <summary>One control: its name, the number, "padrão", the bar and the words of each end.</summary>
        private VisualElement Control(ShapeParameter p)
        {
            var row = new VisualElement { name = "shape-" + p.Key }; row.AddToClassList("lv-shape-row"); var on = Supports(p);
            var number = UiKit.Text(ShapeCatalog.Number(Session.Shown(p)), "lv-shape-number");
            var slider = new Slider(0f, 100f) { value = Session.Shown(p), showInputField = false, name = "slider-" + p.Key }; slider.AddToClassList("lv-slider"); slider.AddToClassList("lv-shape-slider");
            var reset = UiKit.Button("padrão", () => { Session.ResetControl(p); var v = Session.Shown(p); slider.SetValueWithoutNotify(v); number.text = ShapeCatalog.Number(v); Changed(); }, "lv-btn-flat"); reset.AddToClassList("lv-shape-reset"); reset.tooltip = "Volta ao padrão (" + ShapeCatalog.Number(p.Shown(p.Range.Default)) + ")";
            var head = UiKit.Row(UiKit.Text(p.Label, "lv-shape-label"), UiKit.Spacer(), number, reset); row.Add(head); row.Add(slider);
            row.Add(UiKit.Row(UiKit.Text(p.Low, "lv-small", "lv-muted"), UiKit.Spacer(), UiKit.Text(on ? p.High : "sem efeito neste corpo", "lv-small", "lv-muted")));
            if (!on) { row.AddToClassList("lv-shape-off"); slider.SetEnabled(false); reset.SetEnabled(false); row.tooltip = "Este corpo não tem onde aplicar este controle."; }
            else slider.RegisterValueChangedCallback(e => { Session.Set(p, e.newValue); number.text = ShapeCatalog.Number(e.newValue); Changed(); });
            Sliders[p.Key] = slider; return row;
        }

        /// <summary>The UV profile of the body worn now (what a picture of the skin must be made for).</summary>
        private string BodyUv() => SkinRules.UvOf(_host.Self()?.Appearance?.CustomModelId);

        /// <summary>What the body worn now does with the shape: the adapter, each control and how it acts, and what was not found on the body (the profile of an imported body).</summary>
        public ShapeCompatibility Compatibility()
        {
            var view = _host.Self(); if (view == null) return null;
            if (view.Skeleton != null) return ShapeDeformer.For(view.Skeleton).Compatibility(view.Appearance.CustomModelId == null);
            var simple = new ShapeCompatibility { Adapter = ShapeAdapters.Simple, Detail = "O corpo simples do jogo (sem esqueleto importado): mostra as proporções principais." };
            foreach (var p in ShapeCatalog.All) simple.Routes[p.Key] = SimpleBodyKeys.Contains(p.Key) ? ShapeRoute.Bone : ShapeRoute.None;
            return simple;
        }

        private static string RouteWords(ShapeRoute route) => route switch
        {
            ShapeRoute.Bone => "esqueleto", ShapeRoute.Field => "superfície", ShapeRoute.BlendShape => "blend shape do corpo", ShapeRoute.Offset => "posição", _ => "sem efeito",
        };

        private void CompatibilityPage()
        {
            var report = Compatibility(); if (report == null) { _summary.text = "O seu avatar ainda não apareceu."; return; }
            _summary.text = report.Adapter + ": " + report.Shown + " de " + report.Total + " controles agem neste corpo.";
            void Note(string words) { var t = UiKit.Text(words, "lv-muted"); t.style.whiteSpace = WhiteSpace.Normal; _page.Add(t); }
            Note(report.Detail);
            if (report.MissingBones.Count > 0) Note("Ossos não encontrados: " + string.Join(", ", report.MissingBones) + ".");
            if (report.MissingLandmarks.Count > 0) Note("Partes do corpo não localizadas na malha: " + string.Join(", ", report.MissingLandmarks) + ".");
            if (report.BlendShapes.Count > 0) Note("Blend shapes do corpo: " + string.Join(", ", report.BlendShapes.Take(24)) + (report.BlendShapes.Count > 24 ? "…" : "") + ".");
            foreach (var group in ShapeCatalog.Groups)
            {
                var head = UiKit.Row(UiKit.Text(group, "lv-bold")); head.AddToClassList("lv-shape-group"); _page.Add(head);
                foreach (var p in ShapeCatalog.InGroup(group))
                {
                    var route = report.Routes.TryGetValue(p.Key, out var r) ? r : ShapeRoute.None;
                    var row = UiKit.Row(UiKit.Text(p.Label), UiKit.Spacer(), UiKit.Text(RouteWords(route), route == ShapeRoute.None ? "lv-muted" : "lv-bold")); row.name = "compat-" + p.Key; row.AddToClassList("lv-shape-row"); if (route == ShapeRoute.None) row.AddToClassList("lv-shape-off");
                    _page.Add(row);
                }
            }
        }

        private void SkinPage()
        {
            var view = _host.Self(); var skeletal = view == null || view.Skeleton != null; var skin = Session.SkinSettings; var uv = BodyUv();
            _summary.text = skeletal ? "Cor, brilho e imagens por região (PNG, JPG ou TGA), para o corpo que você usa agora." : "Este corpo simples mostra só a cor da pele; o brilho e as imagens precisam de um corpo com esqueleto (o homem do LifeVerse ou um corpo próprio).";
            _page.Add(Controls.ColourField("Cor da pele", Session.Draft.SkinColor, v => { Session.SetColour("skin", v); Changed(); }, CharacterDraft.SkinPresets));
            Fields["skin"] = _page.Q<TextField>();
            var gloss = new Slider(0f, 100f) { value = skin.Gloss, showInputField = false, name = "slider-gloss" }; gloss.AddToClassList("lv-slider"); gloss.SetEnabled(skeletal);
            var glossNumber = UiKit.Text(ShapeCatalog.Number(skin.Gloss), "lv-shape-number");
            gloss.RegisterValueChangedCallback(e => { Session.SetSkin(Session.SkinSettings with { Gloss = e.newValue }, "gloss"); glossNumber.text = ShapeCatalog.Number(e.newValue); Changed(); });
            var glossRow = new VisualElement(); glossRow.AddToClassList("lv-shape-row"); glossRow.Add(UiKit.Row(UiKit.Text("Brilho", "lv-shape-label"), UiKit.Spacer(), glossNumber)); glossRow.Add(gloss); glossRow.Add(UiKit.Row(UiKit.Text("Fosca", "lv-small", "lv-muted"), UiKit.Spacer(), UiKit.Text("Brilhante", "lv-small", "lv-muted")));
            if (!skeletal) glossRow.AddToClassList("lv-shape-off"); _page.Add(glossRow); Sliders["gloss"] = gloss;
            if (skin.HasPictures && skin.Uv != uv) _page.Add(UiKit.Text("Estas imagens foram feitas para outro corpo: neste só a cor e o brilho aparecem. Escolha imagens de novo para usá-las neste corpo.", "lv-small", "lv-warn"));
            foreach (var region in SkinRules.Regions) _page.Add(SkinRegion(region, skin, uv, skeletal));
        }

        /// <summary>One region of the skin: its picture and its relief, each chosen from the inventory, sent from the computer, or taken off.</summary>
        private VisualElement SkinRegion(string region, SkinSettings skin, string uv, bool enabled)
        {
            var row = new VisualElement { name = "skin-" + region }; row.AddToClassList("lv-shape-row"); row.Add(UiKit.Text(SkinRules.RegionLabel(region), "lv-shape-label"));
            skin.Regions.TryGetValue(region, out var layer);
            foreach (var relief in new[] { false, true })
            {
                var picture = relief ? layer?.Normal : layer?.Texture; var what = relief ? "Relevo (normal map)" : "Imagem";
                var state = UiKit.Text(picture is { } p ? what + ": " + p.ToString("D").Substring(0, 8) + "…" : what + ": nenhuma", "lv-small", picture != null ? "lv-accent" : "lv-muted");
                var r = region; var n = relief;
                var choose = UiKit.Button("Do inventário…", () => new TexturePickerWindow(_c, (builtin, id) => { if (!builtin && Guid.TryParse(id, out var asset)) { Session.SetSkinPicture(r, n, asset, BodyUv()); Step(true); } }, "Imagem para " + SkinRules.RegionLabel(r).ToLowerInvariant(), false).Open(), "lv-btn-flat");
                var send = UiKit.Button("Do computador…", () => FileChooser.Open(_c.Ui, "Escolha a imagem (PNG, JPG ou TGA)", Uploads.SkinFilter, path => Uploads.SendPicture(_c, path, result =>
                {
                    if (!result.Ok) { Say(result.Message, true); return; }
                    Session.SetSkinPicture(r, n, result.AssetId, BodyUv()); Step(true); Say("Imagem enviada ao inventário e posta na pele (salve para guardar).", false);
                })), "lv-btn-flat");
                var off = UiKit.Button("Tirar", () => { Session.SetSkinPicture(r, n, null, BodyUv()); Step(true); }, "lv-btn-flat"); off.SetEnabled(picture != null);
                foreach (var b in new[] { choose, send }) b.SetEnabled(enabled);
                // the state on its own line and the three buttons under it, each whole (side by side they were squeezed into broken words)
                row.Add(state); var buttons = UiKit.Row(choose, send, off); buttons.AddToClassList("lv-skin-buttons"); row.Add(buttons);
            }
            return row;
        }

        private void EyesAndHair()
        {
            _summary.text = "Cor dos olhos, cor e estilo do cabelo e a barba (o corpo simples mostra todos; o homem do LifeVerse tem o cabelo e os olhos do modelo).";
            _page.Add(Controls.ColourField("Olhos", Session.Draft.EyeColor, v => { Session.SetColour("eyes", v); Changed(); }));
            _page.Add(Controls.ColourField("Cabelo", Session.Draft.HairColor, v => { Session.SetColour("hair", v); Changed(); }, CharacterDraft.HairPresets));
            var hair = new DropdownField("Estilo do cabelo", AvatarRules.HairStyles.ToList(), Math.Max(0, Array.IndexOf(AvatarRules.HairStyles, Session.Draft.HairStyle))); hair.RegisterValueChangedCallback(e => { Session.SetStyle("hair", e.newValue); Changed(); }); _page.Add(hair); Choices["hair"] = hair;
            var beard = new DropdownField("Barba", AvatarRules.BeardStyles.ToList(), Math.Max(0, Array.IndexOf(AvatarRules.BeardStyles, Session.Draft.BeardStyle))); beard.RegisterValueChangedCallback(e => { Session.SetStyle("beard", e.newValue); Changed(); }); _page.Add(beard); Choices["beard"] = beard;
        }

        /// <summary>Whether the person's body can show a control (see <see cref="ShapeDeformer.CanShow"/>).</summary>
        public bool Supports(ShapeParameter p)
        {
            var view = _host.Self(); if (view == null) return true;
            if (view.Skeleton != null) return p.Effect is ShapeEffect.Bone or ShapeEffect.Offset || ShapeDeformer.For(view.Skeleton).CanShow(p.Key);
            return SimpleBodyKeys.Contains(p.Key);
        }

        /// <summary>Draws the edit on the avatar (only on this screen) and updates the buttons.</summary>
        private void Changed() { Draw(); _undo.SetEnabled(Session.CanUndo); _redo.SetEnabled(Session.CanRedo); Say(Session.Dirty ? "Alterações ainda não salvas." : "", false); }

        private void Step(bool moved) { if (!moved) return; Show(Section); Changed(); }

        private void Draw()
        {
            var view = _host.Self(); if (view == null || Session == null) return; Drawn++; var d = Session.Draft;
            if (view.Skeleton != null)
            {
                view.Skeleton.ApplyShape(d.Body, d.Face);
                if (view.Appearance.CustomModelId == null && _tinted != d.SkinColor) { view.Skeleton.TintSkin(AvatarAppearance.Hex(d.SkinColor, Color.white)); _tinted = d.SkinColor; }
                var skin = d.SkinSettingsJson ?? "{}"; if (_skinned != skin) { view.Skeleton.ApplySkin(SkinRules.Read(skin), view.Appearance.CustomModelId); _skinned = skin; }
            }
            else
            {
                var a = view.Appearance; a.Body = new Dictionary<string, float>(d.Body); a.Face = new Dictionary<string, float>(d.Face); a.Skin = AvatarAppearance.Hex(d.SkinColor, a.Skin); a.Eyes = AvatarAppearance.Hex(d.EyeColor, a.Eyes); a.Hair = AvatarAppearance.Hex(d.HairColor, a.Hair);
                a.HairStyle = d.HairStyle; a.BeardStyle = d.BeardStyle; view.ApplyAppearance(a);
            }
        }

        /// <summary>The mirror looks at the face for the groups of the head, at the chest, the legs or the whole body for the others.</summary>
        private void Aim()
        {
            var view = _host.Self(); if (view == null || !IsOpen) return;
            var root = view.transform.position; var skeleton = view.Skeleton;
            Vector3 At(string bone, float fallback) => skeleton != null && skeleton.BoneOf(bone) is { } t ? t.position : root + Vector3.up * fallback;
            switch (FaceSections.Contains(Section) ? "face" : Section)
            {
                case "face": _host.Look(At("head", 1.62f) + Vector3.up * .06f, .95f); break;
                case "tronco": _host.Look(At("chest", 1.3f), 1.9f); break;
                case "bracos": _host.Look(At("chest", 1.25f), 2.6f); break;
                case "pernas": _host.Look((At("hips", .95f) + root) / 2f, 2.4f); break;
                case "cabelo": _host.Look(At("head", 1.62f) + Vector3.up * .08f, 1.2f); break;
                default: _host.Look(root + Vector3.up * .95f, 3.4f); break;
            }
        }

        public void Cancel() { if (Session != null) { Session.Revert(); Draw(); } Close(); }

        private void Leave()
        {
            _follow?.Pause(); if (Session != null && Session.Dirty) { Session.Revert(); Draw(); }
            _host.Look(null, 0f); _host.Mirror(false);
        }

        /// <summary>Saves the avatar (and the open body part, when there is one and it may be changed); the platform checks the limits again and the island tells the others.</summary>
        public void Save()
        {
            if (Session == null || IsSaving) return; var problems = Session.Draft.Problems(); if (problems.Count > 0) { Say(string.Join(" ", problems.Take(2)), true); return; }
            IsSaving = true; Say("Salvando…", false);
            void Avatar() => this.Then(_c.Api.ApiAsync("PUT", AvatarRoute, Session.Draft.ToRequest()), r =>
            {
                IsSaving = false;
                if (r.Status < 200 || r.Status >= 300) { Say("A plataforma não aceitou: " + Explain(r.Status, r.Body), true); return; }
                Session.Saved(); Changed(); _host.Saved(); Say(Session.Item != null && Session.ItemWritable ? "Salvo no avatar e em «" + Session.ItemName + "»." : "Aparência salva.", false); _c.Notices.Show("Aparência salva.", NoticeKind.Good);
            });
            if (Session.Item is { } item && Session.ItemWritable)
                this.Then(_c.Api.ApiAsync("PUT", TextItemWindow.Route + "/" + item, JsonSerializer.Serialize(new { name = Session.ItemName, text = Session.PartJson(Session.ItemPart) })), r =>
                {
                    if (r.Status < 200 || r.Status >= 300) { IsSaving = false; Say("O item não foi gravado: " + Explain(r.Status, r.Body), true); return; }
                    Avatar();
                });
            else Avatar();
        }

        /// <summary>"Salvar como": a new shape or skin in the inventory (the folder of body parts), with the name the person gives.</summary>
        public void AskSaveAs(string part)
        {
            if (Session == null) return;
            var window = new FloatingWindow(_c.Ui, "appearance-save-as", "Salvar como", 340f, -1f, new Vector2(300, 200));
            var kind = new DropdownField("Guardar", new List<string> { "Forma (shape)", "Pele (skin)" }, part == "skin" ? 1 : 0); window.Body.Add(kind);
            var field = UiKit.Field("Nome no inventário", false, 120, part == "skin" ? "Minha pele" : "Minha forma"); window.Body.Add(field);
            void Go() { var name = (field.value ?? "").Trim(); if (name.Length == 0) return; window.Close(); SaveAs(kind.index == 1 ? "skin" : "shape", name); }
            field.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { Go(); e.StopPropagation(); } });
            window.Body.Add(UiKit.Row(UiKit.Spacer(), UiKit.Button("Cancelar", window.Close), UiKit.Button("Salvar", Go, "lv-btn-primary"))); window.Open(); field.Focus();
        }

        public void SaveAs(string part, string name)
        {
            if (Session == null) return; Say("Guardando «" + name + "» no inventário…", false);
            var body = JsonSerializer.Serialize(new { kind = "bodypart", name, text = Session.PartJson(part) });
            this.Then(_c.Api.ApiAsync("POST", TextItemWindow.Route, body), r =>
            {
                if (r.Status < 200 || r.Status >= 300) { Say("Não deu para guardar: " + Explain(r.Status, r.Body), true); return; }
                LastSavedAs = Parse(r.Body); Say((part == "skin" ? "Pele" : "Forma") + " «" + name + "» guardada em Partes do corpo.", false); _c.Notices.Show("«" + name + "» guardada no inventário.", NoticeKind.Good);
            });
        }

        /// <summary>What the platform answered to the last "Salvar como" (for the tests).</summary>
        public JsonElement LastSavedAs { get; private set; }

        private static JsonElement Parse(string body) { try { using var d = JsonDocument.Parse(body ?? ""); return d.RootElement.Clone(); } catch (JsonException) { return default; } }

        private static string Explain(int status, string body)
        {
            if ((body ?? "").Contains("unknown_setting")) return "a plataforma ainda não conhece alguns controles novos (a API precisa ser atualizada).";
            var code = ""; try { using var d = JsonDocument.Parse(body ?? ""); if (d.RootElement.ValueKind == JsonValueKind.Object && d.RootElement.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String) code = e.GetString() ?? ""; } catch (JsonException) { }
            return code switch
            {
                "not_allowed" or "forbidden" or "no_modify" => "você não pode modificar este item.", "quota" or "quota_exceeded" => "o seu espaço acabou.", _ => UiTasks.Explain(status, body),
            };
        }
    }
}
