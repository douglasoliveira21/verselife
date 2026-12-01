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
        [SetUp] public void Make() { _host = new GameObject("voice"); _voice = _host.AddComponent<VoiceChat>(); _voice.ManualInput = true; _voice.Locked = true; _voice.Gate = SettingsStore.ThresholdOf(83); _voice.Tuning = new LifeVerse.Shared.Voice.VoiceTuning(0f, false, 0, false); }   // the gate alone: the preparation of the voice has its own tests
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
        public void ASensitivitySavedOnTheOldScaleIsResetOnceAndLowValuesAreKept()
        {
            var old = UserSettings.FromJson("{\"VoiceSensitivity\":0.12}");   // saved by an earlier version: 83% meant a loud voice there
            Assert.AreEqual(SettingsStore.ThresholdOf(83), old.VoiceSensitivity, .0005f); Assert.AreEqual(2, old.VoiceSettingsVersion);
            var chosen = UserSettings.FromJson("{\"VoiceSensitivity\":0.005,\"VoiceSettingsVersion\":2}");   // a very sensitive choice on the new scale stays as it is
            Assert.AreEqual(.005f, chosen.VoiceSensitivity, .0001f);
            var tuned = UserSettings.FromJson("{\"MicGainDb\":99,\"MicNoiseReduction\":7,\"VoiceSettingsVersion\":2}");
            Assert.AreEqual(24f, tuned.MicGainDb); Assert.AreEqual(3, tuned.MicNoiseReduction);
        }

        [Test]
        public void TheMicrophoneTestMeasuresTheVoiceAsItIsSent()
        {
            var host = new GameObject("test"); var test = host.AddComponent<MicTest>();
            try
            {
                test.Processor.Tuning = new LifeVerse.Shared.Voice.VoiceTuning(12f, false, 0, false); test.Hear(Tone(-40f, .2f));
                Assert.AreEqual(-28f, SettingsStore.DbOfLevel(test.Level), 1.5f, "the meter shows the voice after the gain, on the gate's scale");
                test.Gate = SettingsStore.ThresholdOf(83); Assert.IsTrue(test.Passing);
            }
            finally { Object.DestroyImmediate(host); }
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
