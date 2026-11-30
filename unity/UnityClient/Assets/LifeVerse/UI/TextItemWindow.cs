using System;
using System.Text.Json;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// A notecard or a script of the inventory open for reading and writing (the Second Life viewer's notecard and script windows):
    /// the name, the text and Salvar. Saving makes a new version for this item only (what was given away or put in objects keeps the
    /// text it had), and needs the Modify right; without it a notecard opens read only and a script does not open. A notecard inside
    /// an object's contents opens through <see cref="ForContent"/>: saving it writes a new notecard and the object points at it.
    /// </summary>
    public sealed class TextItemWindow : FloatingWindow
    {
        public const string Route = "/api/v1/inventory/text-items";
        private readonly ApiContext _c; private readonly TextField _name, _text; private readonly Label _note; private readonly Button _save;
        private Guid _item; private Guid _asset; private string _kind = "notecard"; private bool _canModify;
        private Action<Guid, string> _savedAsAsset;
        public Guid ItemId => _item;
        public Guid AssetId => _asset;
        public string Text { get => _text.value; set => _text.value = value; }
        public string NameText { get => _name.value; set => _name.value = value; }
        public string Note => _note.text;
        public bool CanSave => _save.enabledSelf;
        public bool Loaded { get; private set; }

        private TextItemWindow(ApiContext context, string id, string title) : base(context.Ui, id, title, 620f, 520f, new Vector2(300, 90))
        {
            _c = context;
            _name = UiKit.Field("Nome", false, 120); Body.Add(_name);
            _text = UiKit.Field("", false, LifeVerse.Unity.UI.TextItemWindow.MaxChars); _text.multiline = true; _text.style.flexGrow = 1; _text.style.minHeight = 260; _text.AddToClassList("lv-mono"); _text.verticalScrollerVisibility = ScrollerVisibility.Auto; Body.Add(_text);
            _note = UiKit.Text("Carregando…", "lv-small", "lv-muted"); _note.style.whiteSpace = WhiteSpace.Normal; Body.Add(_note);
            _save = UiKit.Button("Salvar", Save, "lv-btn-primary"); _save.SetEnabled(false); Body.Add(UiKit.Row(_save, UiKit.Button("Fechar", Close)));
        }

        public const int MaxChars = 64 * 1024;

        /// <summary>Opens an item of the inventory (a notecard or a script).</summary>
        public static TextItemWindow ForItem(ApiContext context, Guid itemId, string name)
        {
            var window = new TextItemWindow(context, "text-item-" + itemId, name) { _item = itemId }; window.Load(Route + "/" + itemId); return window;
        }

        /// <summary>Opens a notecard inside an object's contents. <paramref name="saved"/> gets the new notecard when it is saved (the object is then pointed at it).</summary>
        public static TextItemWindow ForContent(ApiContext context, Guid island, Guid obj, Guid asset, string name, Action<Guid, string> saved)
        {
            var window = new TextItemWindow(context, "text-asset-" + asset, name) { _asset = asset, _savedAsAsset = saved };
            window.Load("/api/v1/inventory/text-assets/" + asset + "?islandId=" + island + "&objectId=" + obj, contentOfObject: true); return window;
        }

        private void Load(string path, bool contentOfObject = false) => this.Then(_c.Api.ApiAsync("GET", path), r =>
        {
            if (r.Status == 403) { _note.text = "Este script não pode ser modificado, então o código dele fica fechado."; return; }
            if (r.Status != 200) { _note.text = "Não foi possível abrir (" + UiTasks.Explain(r.Status, r.Body) + ")."; return; }
            var row = Json.One(r.Body); _kind = row.Text("kind", "notecard"); _asset = row.Id("assetId"); _canModify = row.Flag("canModify") || contentOfObject;
            _name.SetValueWithoutNotify(row.Text("name")); _text.SetValueWithoutNotify(row.Text("text")); _name.isReadOnly = _text.isReadOnly = !_canModify; _save.SetEnabled(_canModify); Loaded = true;
            _note.text = !_canModify ? "Só leitura: você não tem o direito de modificar este item." : _kind == "script" ? "Script em Lua. Para ele rodar, arraste-o do inventário para um objeto: o objeto ganha um script com este código." : contentOfObject ? "Nota dentro do objeto. Salvar troca a nota do objeto por esta versão." : "Salvar guarda uma versão nova só deste item.";
        });

        /// <summary>Saves the name and the text.</summary>
        public void Save()
        {
            if (!_canModify) return; var name = _name.value.Trim(); if (name.Length == 0) { _note.text = "Dê um nome."; return; }
            _save.SetEnabled(false); _note.text = "Salvando…";
            if (_savedAsAsset != null)
            {
                var body = JsonSerializer.Serialize(new { kind = _kind, name, text = _text.value, inInventory = false });
                this.Then(_c.Api.ApiAsync("POST", Route, body), r => { _save.SetEnabled(true); if (r.Status != 201 && r.Status != 200) { _note.text = Refusal(r.Status, r.Body); return; } var made = Json.One(r.Body).Id("assetId"); _savedAsAsset(made, name); _asset = made; _note.text = "Salvo. O objeto agora leva esta versão."; });
                return;
            }
            this.Then(_c.Api.ApiAsync("PUT", Route + "/" + _item, JsonSerializer.Serialize(new { name, text = _text.value })), r =>
            {
                _save.SetEnabled(true); if (r.Status != 200) { _note.text = Refusal(r.Status, r.Body); return; }
                _asset = Json.One(r.Body).Id("assetId"); _note.text = "Salvo."; _c.Notices.Show("«" + name + "» salvo.", NoticeKind.Good);
            });
        }

        /// <summary>A refusal of a script or notecard in words.</summary>
        public static string Refusal(int status, string body)
        {
            var text = body ?? "";
            if (text.Contains("text_too_long")) return "O texto passou do limite de 64 KB.";
            if (text.Contains("invalid_name")) return "Use um nome de até 120 letras, sem quebra de linha.";
            if (text.Contains("no_modify")) return "Você não tem o direito de modificar este item.";
            if (text.Contains("no_copy")) return "Este script não pode ser copiado, então não entra num objeto.";
            if (text.Contains("storage_full")) return "Seu espaço de arquivos acabou.";
            if (text.Contains("inventory_full")) return "O inventário está cheio.";
            return UiTasks.Explain(status, body);
        }
    }
}
