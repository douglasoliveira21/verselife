using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// The screen of a new version, over the entrance of the game: which version came out, what changed, the progress of the download and one button that brings it, installs it and opens the game again. When the
    /// platform requires the version there is no way past it but leaving the game; otherwise it can wait for another day.
    /// </summary>
    public sealed class UpdateScreen : VisualElement
    {
        public readonly Button Primary, Leave, Browser;
        private readonly Label _title, _versions, _rule, _notes, _status, _hint; private readonly VisualElement _notesBox, _meter, _fill;
        private Action _primary, _leave, _browser;
        public bool Required { get; private set; }
        /// <summary>Whether the new version is being downloaded or installed.</summary>
        public bool Busy { get; private set; }
        public string Latest { get; private set; } = "";
        public string TitleText => _title.text;
        public string Versions => _versions.text;
        public string Notes => _notes.text;
        public string Status => _status.text;
        public float Progress { get; private set; }

        public UpdateScreen(Texture2D background)
        {
            name = "update-screen"; AddToClassList("lv-update"); pickingMode = PickingMode.Position;
            if (background != null) { style.backgroundImage = background; style.unityBackgroundScaleMode = ScaleMode.ScaleAndCrop; }
            var veil = new VisualElement { pickingMode = PickingMode.Ignore }; veil.AddToClassList("lv-update-veil"); Add(veil);
            var card = new VisualElement { name = "update-card" }; card.AddToClassList("lv-update-card"); Add(card);
            var icon = new Icon("download", 30f); icon.AddToClassList("lv-update-icon"); _title = Words("lv-update-title"); var head = UiKit.Row(icon, _title); head.style.flexShrink = 0; card.Add(head);
            _versions = Words("lv-bold"); card.Add(_versions); _rule = Words("lv-small", "lv-muted"); card.Add(_rule);
            _notesBox = new VisualElement { name = "update-notes" }; _notesBox.style.flexShrink = 1; _notesBox.style.minHeight = 0; _notesBox.Add(UiKit.Text("O que mudou", "lv-heading"));
            var scroll = new ScrollView(); scroll.AddToClassList("lv-update-notes"); _notes = Words("lv-small"); scroll.Add(_notes); _notesBox.Add(scroll); card.Add(_notesBox);
            _meter = new VisualElement { name = "update-meter" }; _meter.AddToClassList("lv-meter"); _meter.AddToClassList("lv-update-meter"); _fill = new VisualElement(); _fill.AddToClassList("lv-meter-fill"); _meter.Add(_fill); card.Add(_meter);
            _status = Words("lv-small"); _status.name = "update-status"; card.Add(_status);
            var buttons = new VisualElement(); buttons.AddToClassList("lv-update-buttons"); card.Add(buttons);
            Leave = UiKit.Button("Sair do jogo", () => _leave?.Invoke()); Leave.name = "update-leave"; buttons.Add(Leave); buttons.Add(UiKit.Spacer());
            Browser = UiKit.Button("Baixar pelo navegador", () => _browser?.Invoke()); Browser.name = "update-browser"; buttons.Add(Browser);
            Primary = UiKit.Button("Atualizar agora", Press, "lv-btn-primary"); Primary.name = "update-now"; Primary.AddToClassList("lv-update-now"); buttons.Add(Primary);
            _hint = Words("lv-small", "lv-dim"); _hint.text = "O Windows pede a sua permissão para instalar. O jogo fecha e abre de novo sozinho."; card.Add(_hint);
            Show(_meter, false); Show(Browser, false); Show(_status, false);
        }

        private static Label Words(params string[] classes) { var label = UiKit.Text("", classes); label.style.whiteSpace = WhiteSpace.Normal; label.style.flexShrink = 0; return label; }
        private static void Show(VisualElement element, bool on) => element.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;

        /// <summary>Says which version is waiting; <paramref name="leave"/> is what the left button does (leaving the game when the version is required, closing the screen when it is not).</summary>
        public void Describe(bool required, string current, string latest, string notes, Action leave)
        {
            Required = required; Latest = latest ?? ""; _leave = leave; Busy = false;
            _title.text = required ? "Atualização obrigatória" : "Nova versão disponível";
            _versions.text = "LifeVerse " + Latest + "  ·  você tem a " + current;
            _rule.text = required ? "Para entrar no jogo é preciso atualizar." : "Você pode atualizar agora ou depois.";
            Leave.text = required ? "Sair do jogo" : "Depois"; Show(Leave, true);
            _notes.text = (notes ?? "").Trim(); Show(_notesBox, _notes.text.Length > 0);
            Show(_meter, false); SetStatus("", false); Show(Browser, false); Show(Primary, false); _primary = null; _browser = null;
        }

        private void SetStatus(string text, bool bad) { _status.text = text ?? ""; _status.EnableInClassList("lv-bad", bad); Show(_status, _status.text.Length > 0); }

        /// <summary>The main button, with what it does.</summary>
        public void Offer(string text, Action run) { Primary.text = text; _primary = run; Show(Primary, true); Primary.SetEnabled(true); Show(_hint, true); }

        /// <summary>A way to get the version outside the game, when the game cannot bring it (null: none).</summary>
        public void OfferBrowser(Action open) { _browser = open; Show(Browser, open != null); }

        public void Say(string text, bool bad = false) => SetStatus(text, bad);

        /// <summary>The download or the installation is under way: the buttons that would start it again wait.</summary>
        public void Working(string status, float progress)
        {
            Busy = true; Progress = Mathf.Clamp01(progress); SetStatus(status, false); Show(_meter, true); _fill.style.width = Length.Percent(Progress * 100f);
            Primary.SetEnabled(false); Primary.text = "Atualizando…"; Show(Browser, false); Show(Leave, Required);
        }

        /// <summary>Something went wrong: the person is told and may try again.</summary>
        public void Failed(string status) { Busy = false; SetStatus(status, true); Show(_meter, false); Show(Leave, true); }

        /// <summary>The download is done and waits for the person.</summary>
        public void Ready(string status) { Busy = false; SetStatus(status, false); Show(_meter, false); Show(Leave, true); }

        public void Press() { if (Primary.enabledSelf) _primary?.Invoke(); }
    }
}
