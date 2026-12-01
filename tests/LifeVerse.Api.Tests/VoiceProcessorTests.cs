using LifeVerse.Shared.Voice;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>The preparation of the microphone's voice: gain, automatic gain, noise reduction, the low-cut filter and the limiter, with synthetic sound.</summary>
public sealed class VoiceProcessorTests
{
    private const int N = VoiceSettings.FrameSamples;
    private static readonly Random Noise = new(7);

    private static short[] Frame(float toneDbfs, float noiseDbfs, ref int t, float freq = 300f)
    {
        var a = MathF.Pow(10f, toneDbfs / 20f) * MathF.Sqrt(2f); var n = MathF.Pow(10f, noiseDbfs / 20f) * MathF.Sqrt(3f); var f = new short[N];
        for (var i = 0; i < N; i++, t++) { var v = (toneDbfs > -120 ? a * MathF.Sin(2f * MathF.PI * freq * t / 16000f) : 0f) + (noiseDbfs > -120 ? n * (float)(Noise.NextDouble() * 2 - 1) : 0f); f[i] = (short)Math.Clamp(v * 32767f, short.MinValue, short.MaxValue); }
        return f;
    }

    private static float DbOf(short[] f) { var x = new float[f.Length]; for (var i = 0; i < f.Length; i++) x[i] = f[i] / 32768f; return VoiceProcessor.Db(VoiceProcessor.Rms(x)); }

    private static float Run(VoiceProcessor p, float tone, float noise, int frames, float freq = 300f)
    {
        var t = 0; short[] last = [];
        for (var i = 0; i < frames; i++) last = p.Process(Frame(tone, noise, ref t, freq));
        return DbOf(last);
    }

    [Fact]
    public void AQuietVoiceIsBroughtUpByTheAutomaticGain()
    {
        var p = new VoiceProcessor { Tuning = new VoiceTuning(AutoGain: true, NoiseSuppression: 0) };
        Run(p, -120, -70, 25);   // half a second of quiet background first
        var after = Run(p, -45f, -70f, 200);   // four seconds of a soft voice
        Assert.True(after > -30f, $"a voice at -45 dBFS comes out around -20 dBFS, not {after:0.0}");
        Assert.True(p.AutoGainDb > 10f);
    }

    [Fact]
    public void WithoutAutomaticGainTheManualGainIsExact()
    {
        var p = new VoiceProcessor { Tuning = new VoiceTuning(GainDb: 12f, AutoGain: false, NoiseSuppression: 0, HighPass: false) };
        Assert.Equal(-28f, Run(p, -40f, -120, 10), 1);
        p.Tuning = new VoiceTuning(GainDb: -6f, AutoGain: false, NoiseSuppression: 0, HighPass: false);
        Assert.Equal(-46f, Run(p, -40f, -120, 10), 1);
    }

    [Theory]
    [InlineData(1, -8f)] [InlineData(2, -14f)] [InlineData(3, -22f)]
    public void BackgroundNoiseIsTurnedDownByTheChosenAmount(int level, float depth)
    {
        var p = new VoiceProcessor { Tuning = new VoiceTuning(AutoGain: false, NoiseSuppression: level, HighPass: false) };
        var before = -55f; var after = Run(p, -120, before, 150);
        Assert.InRange(after - before, depth - 2.5f, depth + 2.5f);
    }

    [Fact]
    public void AVoiceOverTheBackgroundIsNotTurnedDown()
    {
        var p = new VoiceProcessor { Tuning = new VoiceTuning(AutoGain: false, NoiseSuppression: 3, HighPass: false) };
        Run(p, -120, -60f, 100);   // the processor learns the background
        var voice = Run(p, -35f, -60f, 30);
        Assert.InRange(voice, -36.5f, -33.5f);
        Assert.True(p.ReductionDb > -1f);
    }

    [Fact]
    public void TheLowCutFilterTakesAwayHumButNotTheVoice()
    {
        var p = new VoiceProcessor { Tuning = new VoiceTuning(AutoGain: false, NoiseSuppression: 0, HighPass: true) };
        var hum = Run(p, -30f, -120, 50, freq: 30f); p.Reset();
        var voice = Run(p, -30f, -120, 50, freq: 400f);
        Assert.True(hum < -38f, $"a 30 Hz hum is cut: {hum:0.0}"); Assert.InRange(voice, -31.5f, -29f);
    }

    [Fact]
    public void AShoutDoesNotClip()
    {
        var p = new VoiceProcessor { Tuning = new VoiceTuning(GainDb: 24f, AutoGain: false, NoiseSuppression: 0) };
        var t = 0; var loud = p.Process(Frame(-3f, -120, ref t));
        Assert.All(loud, s => Assert.True(Math.Abs((int)s) < 32767));
    }

    [Fact]
    public void TuningOutsideTheLimitsIsClamped()
    {
        var t = new VoiceTuning(GainDb: 99f, NoiseSuppression: 9).Clamped();
        Assert.Equal(VoiceTuning.MaxGainDb, t.GainDb); Assert.Equal(VoiceTuning.MaxNoiseSuppression, t.NoiseSuppression);
    }
}
