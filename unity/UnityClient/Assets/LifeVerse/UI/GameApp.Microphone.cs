using System;
using System.Collections.Generic;
using System.Linq;
using LifeVerse.Shared.Voice;
using LifeVerse.Unity.Audio;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// ⋮ › Comunicar › «Microfone…»: everything about how the person is heard, in one place, with a live meter of the voice exactly as it is sent (after the gain, the automatic gain, the
    /// noise reduction and the low-cut) and the mark of the sensitivity on it: the microphone to use, holding the key or an open microphone, the sensitivity, the gain, the automatic gain,
    /// the noise reduction (off, low, medium, high), the low-cut filter and the echo guard; «Ajustar sozinho» listens to the room for two seconds and puts the sensitivity just above its
    /// noise; «Gravar 3 s e ouvir» plays the person's own prepared voice back to them. Every change is saved and applied at once (the same settings as Configurações › Voz).
    /// </summary>
    public sealed partial class GameApp
    {
        public FloatingWindow MicrophoneWindow() => MicrophonePanel.Build(Ui, Settings, Store, _micTest ??= gameObject.AddComponent<MicTest>(), () => { ApplySettingsToWorld(); Settings.Save(SettingsPath); }, () => ShowWindow("microphone", MicrophoneWindow));
    }

    /// <summary>The window itself, apart from the game so the interface checks can draw it too.</summary>
    public static class MicrophonePanel
    {
        public static FloatingWindow Build(UiRoot Ui, UserSettings Settings, SettingsStore Store, MicTest mic, Action saved, Action reopen)
        {
            var window = new FloatingWindow(Ui, "microphone", "Microfone", 460f, -1f, new Vector2(420, 90));
            void Set(string key, string value) { Store?.Set(key, value); saved?.Invoke(); Tune(); }
            void Tune() { mic.Processor.Tuning = Settings.VoiceTuning(); mic.Gate = Settings.VoiceSensitivity; }
            string Get(string key) => Store?.Get(key) ?? "";

            // the microphone and how one speaks
            var choices = MicDevices.Choices(); if (!choices.Contains(Settings.InputDevice)) choices.Add(Settings.InputDevice);
            var device = new DropdownField("Microfone", choices.Select(MicDevices.Label).ToList(), Mathf.Max(0, choices.IndexOf(Settings.InputDevice)));
            device.RegisterValueChangedCallback(_ => { var at = device.index; if (at < 0 || at >= choices.Count) return; Set("voice.input_device", choices[at]); if (mic.Active) { mic.End(); mic.Begin(); } });
            window.Body.Add(device);
            var mode = new DropdownField("Como falar", new List<string> { "Segurando a tecla Falar", "Microfone aberto (fala quando passa da marca)" }, Get("voice.open_mic") == "true" ? 1 : 0);
            mode.RegisterValueChangedCallback(_ => Set("voice.open_mic", mode.index == 1 ? "true" : "false")); window.Body.Add(mode);

            // the live meter: the voice as it is sent, the mark of the sensitivity and what is going on
            window.Body.Add(UiKit.Text("Nível da sua voz (como os outros vão ouvir)", "lv-small", "lv-bold"));
            var meter = new VisualElement { name = "mic-meter" }; meter.style.height = 22; meter.style.backgroundColor = new Color(0f, 0f, 0f, .12f); meter.style.borderTopLeftRadius = meter.style.borderTopRightRadius = meter.style.borderBottomLeftRadius = meter.style.borderBottomRightRadius = 6; meter.style.overflow = Overflow.Hidden; meter.style.marginTop = 4; meter.style.marginBottom = 2;
            var fill = new VisualElement(); fill.style.position = Position.Absolute; fill.style.left = 0; fill.style.top = 0; fill.style.bottom = 0; meter.Add(fill);
            var mark = new VisualElement(); mark.style.position = Position.Absolute; mark.style.top = 0; mark.style.bottom = 0; mark.style.width = 3; mark.style.backgroundColor = new Color(.85f, .35f, .2f); meter.Add(mark);
            window.Body.Add(meter);
            var reading = UiKit.Text("Aperte «Testar» e fale normalmente.", "lv-small"); reading.style.whiteSpace = WhiteSpace.Normal; window.Body.Add(reading);
            static float Fraction(float db) => Mathf.Clamp01((db + 60f) / 60f);   // the meter goes from -60 dBFS (left) to 0 dBFS (right)

            // the sliders and the switches
            string SensWords(float v) => "Sensibilidade: " + Mathf.RoundToInt(v) + "% (mais alto ouve uma voz mais baixa)"; string GainWords(float v) => "Ganho: " + Mathf.RoundToInt(v).ToString("+0;-0;0") + " dB";
            Slider sensitivity = null, gain = null;
            sensitivity = UiKit.Slide(SensWords(SettingsStore.SensitivityOf(Settings.VoiceSensitivity)), 0f, 100f, SettingsStore.SensitivityOf(Settings.VoiceSensitivity), v => { Set("voice.sensitivity", Mathf.RoundToInt(v).ToString()); sensitivity.label = SensWords(v); });
            gain = UiKit.Slide(GainWords(Settings.MicGainDb), VoiceTuning.MinGainDb, VoiceTuning.MaxGainDb, Settings.MicGainDb, v => { Set("voice.input_gain", Mathf.RoundToInt(v).ToString()); gain.label = GainWords(v); });
            window.Body.Add(sensitivity); window.Body.Add(gain);
            window.Body.Add(UiKit.Check("Ganho automático (sobe uma voz baixa ou distante)", Settings.MicAutoGain, v => Set("voice.auto_gain", v ? "true" : "false")));
            window.Body.Add(UiKit.Check("Filtro de graves (tira zumbido, vento e batidas)", Settings.MicLowCut, v => Set("voice.low_cut", v ? "true" : "false")));
            window.Body.Add(UiKit.Check("Cancelamento de eco (não envia enquanto você ouve outra pessoa; com fone, pode desligar)", Settings.EchoGuard, v => Set("voice.echo_cancel", v ? "true" : "false")));
            window.Body.Add(UiKit.Text("Redução de ruído", "lv-small", "lv-bold"));
            var noiseRow = UiKit.Row(); var noiseButtons = new List<Button>();
            for (var i = 0; i <= VoiceTuning.MaxNoiseSuppression; i++)
            {
                var level = i; var b = UiKit.Button(VoiceTuning.NoiseNames[i], () => { Set("voice.noise_suppression", level.ToString()); for (var k = 0; k < noiseButtons.Count; k++) noiseButtons[k].EnableInClassList("lv-btn-selected", k == level); }, "lv-btn");
                b.EnableInClassList("lv-btn-selected", i == Settings.MicNoiseReduction); noiseButtons.Add(b); noiseRow.Add(b);
            }
            window.Body.Add(noiseRow);

            // test, record, automatic adjustment, defaults
            Button test = null; test = UiKit.Button("Testar", () => { if (mic.Active) { mic.End(); test.text = "Testar"; reading.text = "Teste parado."; } else if (mic.Begin()) { Tune(); test.text = "Parar o teste"; } else reading.text = mic.Problem; }, "lv-btn-primary");
            var record = UiKit.Button("Gravar 3 s e ouvir", () => { Tune(); if (mic.Record()) { test.text = "Parar o teste"; reading.text = "Gravando 3 segundos… fale normalmente; depois você ouve como os outros vão te ouvir."; } else reading.text = mic.Problem; });
            var calibrate = UiKit.Button("Ajustar sozinho", () =>
            {
                if (!mic.Active && !mic.Begin()) { reading.text = mic.Problem; return; }
                Tune(); test.text = "Parar o teste"; reading.text = "Fique em silêncio por 2 segundos: ouvindo o ruído do ambiente…";
                window.schedule.Execute(() =>
                {
                    var floor = mic.Processor.NoiseFloorDb; var gateDb = Mathf.Clamp(floor + 12f, -60f, -25f);   // just above the room: the voice passes, the background does not
                    var percent = SettingsStore.SensitivityOf(SettingsStore.LevelOfDb(gateDb)); Set("voice.sensitivity", percent.ToString()); sensitivity.SetValueWithoutNotify(percent); sensitivity.label = SensWords(percent);
                    reading.text = "Pronto: o ruído do ambiente está em " + floor.ToString("0") + " dB; a marca foi para " + gateDb.ToString("0") + " dB (sensibilidade " + percent + "%).";
                }).ExecuteLater(2000);
            });
            var defaults = UiKit.Button("Restaurar o padrão", () =>
            {
                foreach (var (k, v) in new[] { ("voice.sensitivity", "83"), ("voice.input_gain", "0"), ("voice.auto_gain", "true"), ("voice.low_cut", "true"), ("voice.noise_suppression", "2") }) Set(k, v);
                window.Close(); reopen?.Invoke();
            });
            window.Body.Add(UiKit.Row(test, record)); window.Body.Add(UiKit.Row(calibrate, defaults));

            // the meter follows the voice twenty times a second while the window is open
            var tick = window.schedule.Execute(() =>
            {
                var gateDb = SettingsStore.DbOfLevel(Settings.VoiceSensitivity); mark.style.left = Length.Percent(Fraction(gateDb) * 100f);
                if (!mic.Active) { fill.style.width = 0; return; }
                var db = mic.Level > 0f ? SettingsStore.DbOfLevel(mic.Level) : -90f; var clip = VoiceMeter.IsClipping(mic.Peak);
                fill.style.width = Length.Percent(Fraction(db) * 100f); fill.style.backgroundColor = clip ? new Color(.85f, .25f, .2f) : mic.Passing ? new Color(.2f, .65f, .45f) : new Color(.55f, .6f, .62f);
                if (mic.Recording) return; if (mic.Playing) { reading.text = "Tocando a gravação: é assim que os outros te ouvem."; return; }
                reading.text = (clip ? "Alto demais: diminua o ganho. " : mic.Passing ? "Sua voz passa da marca e é enviada. " : "Abaixo da marca: não é enviada (fale mais perto, aumente o ganho ou a sensibilidade). ")
                    + "Voz " + Mathf.Max(db, -90f).ToString("0") + " dB · marca " + gateDb.ToString("0") + " dB · ruído " + mic.Processor.NoiseFloorDb.ToString("0") + " dB" + (Settings.MicAutoGain ? " · ganho automático " + mic.Processor.AutoGainDb.ToString("+0;-0;0") + " dB" : "") + ".";
            }).Every(50);
            window.Closed += () => { tick.Pause(); mic.End(); };
            Tune(); window.Open(); return window;
        }
    }
}
