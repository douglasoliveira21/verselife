using System.Collections.Generic;
using LifeVerse.Shared.Voice;
using UnityEngine;

namespace LifeVerse.Unity.Audio
{
    /// <summary>
    /// "Testar microfone": reads the microphone only while the person asked for the test and prepares the sound exactly as the voice is prepared before it is sent (gain, automatic gain,
    /// noise reduction, low-cut), so the meter shows what the others would hear, on the scale of the open-microphone gate. "Gravar 3 s e ouvir" keeps three seconds of that prepared voice
    /// and plays it back to the person alone. Nothing is sent anywhere, and the microphone stops when the test stops.
    /// </summary>
    public sealed class MicTest : MonoBehaviour
    {
        private AudioClip _clip; private string _device; private int _readAt; private VoiceFramer _framer; private AudioSource _player;
        public readonly VoiceProcessor Processor = new VoiceProcessor();
        public bool Active { get; private set; }
        /// <summary>Smoothed loudness 0 to 1 of the prepared voice (the scale of the gate: 1 is an RMS of 8000) and the loudest recent sample (0 to 1).</summary>
        public float Level { get; private set; }
        public float Peak { get; private set; }
        public string Problem { get; private set; } = "";
        /// <summary>The gate chosen now (the meter marks it), and whether the prepared voice passes it.</summary>
        public float Gate { get; set; } = .01f;
        public bool Passing => Level >= Gate;
        /// <summary>The microphone that is open for the test.</summary>
        public string Device => _device ?? "";

        private readonly List<float> _recording = new List<float>(); private bool _recordingOn;
        public const int RecordSeconds = 3;
        public bool Recording => _recordingOn;
        public bool Playing => _player != null && _player.isPlaying;

        public bool Begin()
        {
            Problem = ""; if (Active && _device == MicDevices.Pick()) return true; if (Active) End();
            if (MicDevices.Names().Length == 0) { Problem = "Nenhum microfone foi encontrado."; return false; }
            _device = MicDevices.Pick(); _clip = Microphone.Start(_device, true, 1, VoiceSettings.SampleRate); if (_clip == null) { Problem = "Não foi possível abrir o microfone."; return false; }
            _framer = new VoiceFramer(_clip.frequency); Processor.Reset(); _readAt = 0; Active = true; return true;
        }

        public void End() { if (!Active) return; Microphone.End(_device); _clip = null; Active = false; Level = Peak = 0f; _recordingOn = false; }

        /// <summary>Starts keeping three seconds of the prepared voice; they play back by themselves at the end.</summary>
        public bool Record() { if (!Active && !Begin()) return false; _recording.Clear(); _recordingOn = true; return true; }

        /// <summary>One reading (loudness and the loudest sample of a batch). Tests feed readings directly.</summary>
        public void Feed(float level, float peak) { Level = Mathf.Max(Level, Mathf.Clamp01(level)); Peak = Mathf.Max(Peak, Mathf.Clamp01(peak)); }

        /// <summary>Prepares raw microphone samples as the voice is prepared and measures them (public so tests feed sound).</summary>
        public void Hear(float[] samples)
        {
            if (_framer == null) _framer = new VoiceFramer(VoiceSettings.SampleRate);
            foreach (var raw in _framer.Push(samples))
            {
                var frame = Processor.Process(raw); Feed(VoiceLevel.Of(frame), VoiceMeter.Peak(frame));
                if (!_recordingOn) continue;
                foreach (var s in frame) _recording.Add(s / 32768f);
                if (_recording.Count >= VoiceSettings.SampleRate * RecordSeconds) { _recordingOn = false; PlayBack(); }
            }
        }

        private void PlayBack()
        {
            if (_recording.Count == 0) return;
            var clip = AudioClip.Create("teste-microfone", _recording.Count, 1, VoiceSettings.SampleRate, false); clip.SetData(_recording.ToArray(), 0);
            if (_player == null) { _player = gameObject.AddComponent<AudioSource>(); _player.spatialBlend = 0f; _player.playOnAwake = false; }
            _player.clip = clip; _player.Play();
        }

        private void Update()
        {
            Level = Mathf.MoveTowards(Level, 0f, Time.unscaledDeltaTime * 1.2f); Peak = Mathf.MoveTowards(Peak, 0f, Time.unscaledDeltaTime * 1.5f);
            if (!Active || _clip == null) return; var at = Microphone.GetPosition(_device); if (at < 0 || at == _readAt) return;
            var count = at > _readAt ? at - _readAt : _clip.samples - _readAt + at; if (count <= 0) return; var data = new float[count * _clip.channels]; _clip.GetData(data, _readAt); _readAt = at;
            if (_clip.channels > 1) { var mono = new float[count]; for (var i = 0; i < count; i++) { var sum = 0f; for (var c = 0; c < _clip.channels; c++) sum += data[i * _clip.channels + c]; mono[i] = sum / _clip.channels; } data = mono; }
            Hear(data);
        }

        private void OnDestroy() => End();
    }
}
