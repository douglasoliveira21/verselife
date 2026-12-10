using System;
using System.Collections.Generic;
using System.Text.Json;
using LifeVerse.Shared.Avatar;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// Edits a tattoo, an alpha mask or a universal layer of the inventory, region by region (face and head, body and arms, legs and feet): the image painted there (one of the
    /// inventory), its colour and how opaque it is; an alpha mask can also hide the whole region. Saving keeps it in the item; a worn layer changes on the avatar at once.
    /// The images are made for the body worn now (the man of LifeVerse or the person's own), as the pictures of the skin.
    /// </summary>
    public sealed class BodyLayerWindow : FloatingWindow
    {
        private readonly ApiContext _c; private readonly Guid _item; private readonly TextField _name; private readonly Label _note, _body; private readonly Button _save;
        private readonly Dictionary<string, (Label Picture, TextField Tint, Slider Opacity, Toggle Hide, VisualElement Swatch)> _rows = new Dictionary<string, (Label, TextField, Slider, Toggle, VisualElement)>();
        private readonly Dictionary<string, Guid?> _pictures = new Dictionary<string, Guid?>();
        private string _kind = BodyLayerRules.Tattoo; private string _uv = SkinRules.DefaultUv; private bool _canModify;
        public bool Loaded { get; private set; }
        /// <summary>The layer as it would be saved now.</summary>
        public string LayerJson => BodyLayerRules.Write(Current());

        public BodyLayerWindow(ApiContext context, Guid item, string name) : base(context.Ui, "body-layer-" + item, name, 560f, 600f, new Vector2(320, 60))
        {
            _c = context; _item = item;
            _name = UiKit.Field("Nome", false, 120); Body.Add(_name);
            _body = UiKit.Text("", "lv-small", "lv-muted"); _body.style.whiteSpace = WhiteSpace.Normal; Body.Add(_body);
            foreach (var region in SkinRules.Regions)
            {
                var captured = region; _pictures[region] = null;
                var title = UiKit.Text(SkinRules.RegionLabel(region), "lv-bold"); title.style.marginTop = 8;
                var picture = UiKit.Text("Sem imagem", "lv-small"); picture.style.flexGrow = 1; picture.style.overflow = Overflow.Hidden; picture.style.textOverflow = TextOverflow.Ellipsis;
                var choose = UiKit.Button("Imagem…", () => PictureChooser.FromInventory(_c, "Imagem para " + SkinRules.RegionLabel(captured).ToLowerInvariant(), asset => { _pictures[captured] = asset; Show(captured); })); choose.name = "layer-pick-" + region;
                var clear = UiKit.Button("Tirar imagem", () => { _pictures[captured] = null; Show(captured); }); clear.name = "layer-clear-" + region;
                var swatch = new VisualElement(); swatch.style.width = 22; swatch.style.height = 22; swatch.style.borderTopLeftRadius = swatch.style.borderTopRightRadius = swatch.style.borderBottomLeftRadius = swatch.style.borderBottomRightRadius = 4; swatch.style.marginLeft = 6; swatch.style.marginRight = 6;
                var tint = UiKit.Field("Cor", false, 7, "#FFFFFF"); tint.style.width = 150; tint.name = "layer-tint-" + region;
                tint.RegisterValueChangedCallback(e => Paint(swatch, e.newValue));
                var opacity = UiKit.Slide("Opacidade", 0f, 1f, 1f, _ => { }, true); opacity.style.flexGrow = 1; opacity.name = "layer-opacity-" + region;
                var hide = UiKit.Check("Esconder esta parte do corpo", false, on => SetHidden(captured, on)); hide.name = "layer-hide-" + region;
                Body.Add(title); Body.Add(UiKit.Row(picture, choose, clear)); Body.Add(UiKit.Row(tint, swatch, opacity)); Body.Add(hide);
                _rows[region] = (picture, tint, opacity, hide, swatch); Paint(swatch, "#FFFFFF");
            }
            _note = UiKit.Text("Carregando…", "lv-small", "lv-muted"); _note.style.whiteSpace = WhiteSpace.Normal; _note.style.marginTop = 8; Body.Add(_note);
            _save = UiKit.Button("Salvar", Save, "lv-btn-primary"); _save.SetEnabled(false); _save.name = "layer-save"; Body.Add(UiKit.Row(_save, UiKit.Button("Fechar", Close)));
            foreach (var child in Body.Children()) child.style.flexShrink = 0;   // a long explanation keeps its lines instead of being squeezed
            Load();
        }

        private static void Paint(VisualElement swatch, string hex) => swatch.style.backgroundColor = ColorUtility.TryParseHtmlString(hex ?? "", out var c) ? c : new Color(1f, 1f, 1f, .15f);
        private void Show(string region)
        {
            var id = _pictures[region]; _rows[region].Picture.text = id is { } a ? "Imagem do inventário (" + a.ToString("N").Substring(0, 8) + ")" : "Sem imagem";
            foreach (var b in Body.Query<Button>().Where(b => b.name == "layer-clear-" + region).ToList()) b.SetEnabled(_canModify && id != null);   // nothing to take off without an image
        }
        private void SetHidden(string region, bool on) { var row = _rows[region]; row.Tint.SetEnabled(!on && _canModify); row.Opacity.SetEnabled(!on && _canModify); }

        private void Load() => this.Then(_c.Api.ApiAsync("GET", TextItemWindow.Route + "/" + _item), r =>
        {
            if (r.Status != 200) { _note.text = "Não foi possível abrir (" + UiTasks.Explain(r.Status, r.Body) + ")."; return; }
            var row = Json.One(r.Body); _canModify = row.Flag("canModify"); _name.SetValueWithoutNotify(row.Text("name"));
            var layer = BodyLayerRules.Read(row.Text("text")) ?? new BodyLayer(BodyLayerRules.KindOfCategory(row.Text("category")) ?? BodyLayerRules.Tattoo, SkinRules.DefaultUv, new Dictionary<string, BodyLayerRegion>());
            _kind = layer.Kind; _uv = layer.Uv; Title.text = row.Text("name") + " — " + BodyLayerRules.KindLabel(_kind);
            foreach (var region in SkinRules.Regions)
            {
                var (picture, tint, opacity, hide, swatch) = _rows[region]; layer.Regions.TryGetValue(region, out var settings);
                _pictures[region] = settings?.Texture; Show(region);
                tint.SetValueWithoutNotify(settings?.Tint ?? "#FFFFFF"); Paint(swatch, tint.value); opacity.SetValueWithoutNotify(settings?.Opacity ?? 1f);
                hide.style.display = _kind == BodyLayerRules.Alpha ? DisplayStyle.Flex : DisplayStyle.None; hide.SetValueWithoutNotify(settings?.Hide == true);
                tint.style.display = _kind == BodyLayerRules.Alpha ? DisplayStyle.None : DisplayStyle.Flex; swatch.style.display = tint.style.display; opacity.style.display = tint.style.display;
                foreach (var b in Body.Query<Button>().Where(b => b.name == "layer-pick-" + region).ToList()) b.SetEnabled(_canModify);
                Show(region);
                tint.isReadOnly = !_canModify; opacity.SetEnabled(_canModify); hide.SetEnabled(_canModify); SetHidden(region, hide.value);
            }
            _name.isReadOnly = !_canModify; _save.SetEnabled(_canModify); Loaded = true;
            _note.text = !_canModify ? "Só leitura: você não tem o direito de modificar este item." : "As imagens são salvas para o corpo que você veste agora.";   // made precise below when the avatar is read
            _body.text = _kind == BodyLayerRules.Alpha
                ? "Uma máscara alfa esconde partes do seu corpo: marque a parte inteira, ou escolha uma imagem com transparência (o que for transparente some). Serve para roupas que atravessariam a pele."
                : "As imagens vão sobre a pele, na ordem em que as camadas foram vestidas" + (_kind == BodyLayerRules.Universal ? " (as universais por cima das tatuagens)" : "") + ". Use imagens com transparência, feitas no molde de UV do corpo.";
            this.Then(_c.Api.ApiAsync("GET", "/api/v1/users/me/avatar"), a =>
            {
                if (a.Status != 200) return; Guid? model = null;
                using (var d = JsonDocument.Parse(a.Body)) if (d.RootElement.TryGetProperty("customModelId", out var m) && m.ValueKind == JsonValueKind.String && Guid.TryParse(m.GetString(), out var id)) model = id;
                var now = SkinRules.UvOf(model); var had = _uv; _uv = now;
                _note.text = !_canModify ? "Só leitura: você não tem o direito de modificar este item."
                    : (model == null ? "As imagens serão salvas para o corpo do jogo." : "As imagens serão salvas para o seu corpo importado.") + (had != now && HasPictures() ? " Elas foram feitas para outro corpo: em outro corpo só aparece o que a máscara esconde inteiro." : "");
            });
        });

        private bool HasPictures() { foreach (var p in _pictures.Values) if (p != null) return true; return false; }

        private BodyLayer Current()
        {
            var regions = new Dictionary<string, BodyLayerRegion>();
            foreach (var region in SkinRules.Regions)
            {
                var row = _rows[region]; var hide = _kind == BodyLayerRules.Alpha && row.Hide.value; var tint = row.Tint.value.Trim().ToUpperInvariant(); if (!tint.StartsWith("#")) tint = "#" + tint;
                if (_pictures[region] == null && !hide) continue;
                regions[region] = new BodyLayerRegion(_pictures[region], _kind == BodyLayerRules.Alpha ? "#FFFFFF" : tint, _kind == BodyLayerRules.Alpha ? 1f : row.Opacity.value, hide);
            }
            return new BodyLayer(_kind, _uv, regions);
        }

        /// <summary>Saves the layer in the item (the platform checks the images are yours or the maker's); the avatar shows a worn layer changed.</summary>
        public void Save()
        {
            if (!_canModify) return; var name = _name.value.Trim(); if (name.Length == 0) { _note.text = "Dê um nome."; return; }
            var text = LayerJson; if (BodyLayerRules.Check(text, _kind) is { } bad) { _note.text = bad.StartsWith("bad_tint") ? "A cor é um código como #FF8800." : "A camada não está certa (" + bad + ")."; return; }
            _save.SetEnabled(false); _note.text = "Salvando…";
            this.Then(_c.Api.ApiAsync("PUT", TextItemWindow.Route + "/" + _item, JsonSerializer.Serialize(new { name, text })), r =>
            {
                _save.SetEnabled(true); if (r.Status != 200) { _note.text = Refusal(r.Status, r.Body); return; }
                _note.text = "Salvo."; Title.text = name + " — " + BodyLayerRules.KindLabel(_kind); _c.Notices.Show("«" + name + "» salvo.", NoticeKind.Good); _c.AttachmentsChanged?.Invoke();
            });
        }

        /// <summary>A refusal of the platform in words.</summary>
        public static string Refusal(int status, string body)
        {
            var code = ""; try { using var d = JsonDocument.Parse(body ?? "{}"); if (d.RootElement.ValueKind == JsonValueKind.Object && d.RootElement.TryGetProperty("error", out var e)) code = e.GetString() ?? ""; } catch (JsonException) { }
            return code switch
            {
                "skin_picture_not_yours" => "Uma das imagens não é sua: use imagens do seu inventário.",
                "skin_picture_not_image" => "Um dos itens escolhidos não é uma imagem.",
                "too_many_layers" => "Você já veste " + BodyLayerRules.MaxWorn + " camadas: tire uma antes.",
                "not_a_layer" => "Este item não é uma tatuagem, máscara alfa ou camada universal.",
                "no_modify" => "Você não tem o direito de modificar este item.",
                _ => TextItemWindow.Refusal(status, body),
            };
        }
    }
}
