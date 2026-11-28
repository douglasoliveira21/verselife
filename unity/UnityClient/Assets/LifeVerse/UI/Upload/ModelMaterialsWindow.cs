#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using LifeVerse.Unity.Models;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// The materials of the model being imported (a panel of the LifeVerse beside the window of the original): each with the surfaces it covers and its pictures, with their size and
    /// weight, and what is wrong with them. A picture can be changed for another or taken out of the copy that is sent.
    /// </summary>
    public sealed class ModelMaterialsWindow : FloatingWindow
    {
        public const float Width = 300f;
        private readonly ScrollView _list; private readonly Func<int, string, bool> _replace; private readonly Action<int> _remove;
        private readonly List<Texture2D> _pictures = new List<Texture2D>();
        public int Shown { get; private set; }

        public ModelMaterialsWindow(UiRoot ui, Vector2 at, Func<int, string, bool> replace, Action<int> remove) : base(ui, "model-materials", "Materiais", Width, 620f, at)
        {
            _replace = replace; _remove = remove; SetIcon("texture"); if (Resources.Load<StyleSheet>("LifeVerse/UI/Upload") is { } own) styleSheets.Add(own);
            _list = new ScrollView { name = "materials-list", horizontalScrollerVisibility = ScrollerVisibility.Hidden }; _list.style.flexGrow = 1; _list.style.minHeight = 0; Body.style.flexGrow = 1; Body.style.minHeight = 0; Body.Add(_list);
            Closed += Free; schedule.Execute(FitScreen);
        }

        private void Free() { foreach (var picture in _pictures) UnityEngine.Object.Destroy(picture); _pictures.Clear(); }

        private Texture2D? Picture(SceneImage image)
        {
            if (image.Bytes.Length == 0 || (image.Format != "PNG" && image.Format != "JPEG") || image.Width > 8192 || image.Height > 8192) return null;
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false); if (!texture.LoadImage(image.Bytes, true)) { UnityEngine.Object.Destroy(texture); return null; }
            _pictures.Add(texture); return texture;
        }

        private static Label Line(string text, params string[] classes) { var label = new Label(text); label.AddToClassList("up-issue"); foreach (var c in classes) label.AddToClassList(c); return label; }

        /// <param name="original">The model as it came from the file.</param>
        /// <param name="sent">The copy that will be sent, with the changes.</param>
        public void Show(ModelScene? original, ModelScene? sent)
        {
            Free(); _list.Clear(); Shown = 0;
            if (original == null) { _list.Add(Line("Escolha um modelo.", "bt-soft")); return; }
            if (original.Materials.Count == 0) _list.Add(Line("O modelo não tem materiais: é desenhado com um material branco.", "bt-soft"));
            var thumbs = new Dictionary<int, Texture2D?>(); var portuguese = CultureInfo.CreateSpecificCulture("pt-BR");
            foreach (var material in original.Materials)
            {
                var card = new VisualElement { name = "material-" + material.Index }; card.AddToClassList("up-card"); _list.Add(card); Shown++;
                var head = new VisualElement(); head.AddToClassList("up-card-head"); card.Add(head);
                var swatch = new VisualElement(); swatch.AddToClassList("up-swatch"); swatch.style.backgroundColor = material.BaseColor.gamma; head.Add(swatch);
                var words = new VisualElement(); words.style.flexShrink = 1; head.Add(words); words.Add(Line(material.Name, "bt-title"));
                words.Add(Line(material.Surfaces + (material.Surfaces == 1 ? " superfície, " : " superfícies, ") + material.Triangles.ToString("N0", portuguese) + " triângulos", "bt-soft"));
                words.Add(Line((material.AlphaMode == "BLEND" ? "Transparente" : material.AlphaMode == "MASK" ? "Recortado em " + material.AlphaCutoff.ToString("0.##", portuguese) : "Opaco") + (material.DoubleSided ? ", dois lados" : "") + " · metal " + material.Metallic.ToString("0.##", portuguese) + ", aspereza " + material.Roughness.ToString("0.##", portuguese), "bt-soft"));
                if (material.Maps.Count == 0) card.Add(Line("Sem imagens.", "bt-soft"));
                foreach (var (slot, index) in material.Maps)
                {
                    // the sent copy tells whether this map is still there (it may have been taken out, or the pictures left behind)
                    var kept = sent == null || material.Index < sent.Materials.Count && sent.Materials[material.Index].Maps.Any(m => m.Slot == slot);
                    var picture = original.Images[index]; if (kept && sent != null) { var now = sent.Materials[material.Index].Maps.First(m => m.Slot == slot).Image; picture = sent.Images[now]; }
                    var row = new VisualElement(); row.AddToClassList("up-card-head"); card.Add(row);
                    var thumb = new VisualElement(); thumb.AddToClassList("up-thumb"); row.Add(thumb);
                    if (kept) { var key = picture.Bytes.GetHashCode(); if (!thumbs.TryGetValue(key, out var made)) thumbs[key] = made = Picture(picture); if (made != null) thumb.style.backgroundImage = new StyleBackground(made); }
                    var about = new VisualElement(); about.style.flexShrink = 1; row.Add(about);
                    about.Add(Line(slot + (kept ? "" : " — fora do envio"), kept ? "up-strong" : "bt-soft"));
                    about.Add(Line(picture.Name + " · " + picture.Format + (picture.Width > 0 ? " " + picture.Width + " × " + picture.Height : "") + " · " + (picture.Bytes.Length < 1024 ? picture.Bytes.Length + " B" : (picture.Bytes.Length / 1024f).ToString("N0", portuguese) + " KB"), "bt-soft"));
                    if (picture.Problem.Length > 0) about.Add(Line(picture.Problem, "up-bad"));
                    var buttons = new VisualElement(); buttons.AddToClassList("up-card-head"); card.Add(buttons);
                    var image = index;
                    var change = new Button(() => new FilePickerWindow(Ui, "Escolha a imagem", new[] { ".png", ".jpg", ".jpeg" }, path => _replace(image, path)).Open()) { text = "Trocar imagem…", name = "replace-" + image }; change.AddToClassList("lv-btn"); change.AddToClassList("up-small"); buttons.Add(change);
                    var take = new Button(() => _remove(image)) { text = "Tirar", name = "remove-" + image }; take.AddToClassList("lv-btn"); take.AddToClassList("up-small"); take.SetEnabled(kept); buttons.Add(take);
                }
            }
            var stored = new Button { text = "Material do inventário…", name = "from-inventory", tooltip = "Ainda não: materiais como itens do inventário chegam numa fase seguinte." }; stored.AddToClassList("lv-btn"); stored.AddToClassList("up-small"); stored.SetEnabled(false); _list.Add(stored);
        }
    }
}
