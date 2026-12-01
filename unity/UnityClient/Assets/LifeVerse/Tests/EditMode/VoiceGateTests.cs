using LifeVerse.Unity.Audio;
using LifeVerse.Unity.UI;
using NUnit.Framework;
using UnityEngine;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>The open microphone sends an ordinary (not only a loud) voice, does not cut the pauses between words, and keeps the first syllable.</summary>
    public sealed class VoiceGateTests
    {
        private GameObject _host; private VoiceChat _voice;
        [SetUp] public void Make() { _host = new GameObject("voice"); _voice = _host.AddComponent<VoiceChat>(); _voice.ManualInput = true; _voice.Locked = true; _voice.Gate = SettingsStore.ThresholdOf(83); }
        [TearDown] public void Drop() => Object.DestroyImmediate(_host);

        /// <summary>A tone at a loudness in dBFS, as the microphone gives it (16 kHz, one second = 50 frames of 20 ms).</summary>
        private static float[] Tone(float dbfs, float seconds)
        {
            var amplitude = Mathf.Pow(10f, dbfs / 20f) * Mathf.Sqrt(2f); var n = (int)(16000 * seconds); var s = new float[n];
            for (var i = 0; i < n; i++) s[i] = amplitude * Mathf.Sin(2f * Mathf.PI * 220f * i / 16000f);
            return s;
        }

        [Test]
        public void TheSensitivityIsInDecibelsAndTheDefaultHearsAnOrdinaryVoice()
        {
            Assert.AreEqual(-53.2f, SettingsStore.DbOfLevel(SettingsStore.ThresholdOf(83)), .2f);
            Assert.AreEqual(-20f, SettingsStore.DbOfLevel(SettingsStore.ThresholdOf(0)), .2f);
            Assert.AreEqual(83, SettingsStore.SensitivityOf(SettingsStore.ThresholdOf(83)));
            Assert.Less(SettingsStore.ThresholdOf(90), SettingsStore.ThresholdOf(50));
        }

        [Test]
        public void AnOrdinaryVoiceIsSentAndSilenceIsNot()
        {
            _voice.SendSamples(new float[16000], 16000); Assert.AreEqual(0, _voice.Encoded, "silence stays off the network");
            _voice.SendSamples(Tone(-40f, 1f), 16000); Assert.Greater(_voice.Encoded, 45, "a voice at -40 dBFS (ordinary speech on a laptop) is sent, not only a shout");
        }

        [Test]
        public void APauseBetweenWordsIsNotCut()
        {
            _voice.SendSamples(Tone(-40f, .5f), 16000); var before = _voice.Encoded;
            _voice.SendSamples(new float[16000 * 4 / 10], 16000);   // 400 ms of pause
            Assert.AreEqual(before + 20, _voice.Encoded, "the 400 ms pause keeps going (it is shorter than the 600 ms the microphone stays open)");
            _voice.SendSamples(new float[16000], 16000); Assert.IsFalse(_voice.Talking, "a long silence closes it");
        }

        [Test]
        public void ASoftEndingOfAWordIsNotCutAndTheFirstSyllableIsKept()
        {
            _voice.SendSamples(new float[16000], 16000); var quiet = _voice.Encoded;
            _voice.SendSamples(Tone(-40f, .2f), 16000);
            Assert.AreEqual(quiet + 10 + VoiceChat.PreRollFrames, _voice.Encoded, "the 60 ms before the gate opened go with the voice");
            var gateDb = SettingsStore.DbOfLevel(_voice.Gate); var talking = _voice.Encoded;
            _voice.SendSamples(Tone(gateDb - 4f, 2f), 16000);   // under the gate, over half of it: still the same words
            Assert.AreEqual(talking + 100, _voice.Encoded, "once talking, a voice that drops a little is not cut");
        }
    }
}
