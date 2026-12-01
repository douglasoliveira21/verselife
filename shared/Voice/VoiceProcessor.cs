namespace LifeVerse.Shared.Voice;

/// <summary>How the microphone's sound is prepared before it is sent (Configurações › Microfone).</summary>
public sealed record VoiceTuning(float GainDb = 0f, bool AutoGain = true, int NoiseSuppression = 2, bool HighPass = true)
{
    public const float MinGainDb = -12f, MaxGainDb = 24f;
    public const int MaxNoiseSuppression = 3;
    public static readonly string[] NoiseNames = { "Desligada", "Baixa", "Média", "Alta" };
    public VoiceTuning Clamped() => this with { GainDb = float.IsFinite(GainDb) ? Math.Clamp(GainDb, MinGainDb, MaxGainDb) : 0f, NoiseSuppression = Math.Clamp(NoiseSuppression, 0, MaxNoiseSuppression) };
}

/// <summary>
/// The voice of the microphone made ready to send, one frame of 20 ms (16 kHz) at a time, in this order:
/// <list type="number">
/// <item>a gentle high-pass filter (about 100 Hz) takes away hum, wind and the bumps of the desk;</item>
/// <item>the gain chosen by the person (−12 to +24 dB) and, when on, an automatic gain that brings a quiet or distant voice up to an even level (up to +20 dB),
/// learning only from frames that are clearly voice, so the background is not pumped up;</item>
/// <item>noise reduction: the background noise floor is followed all the time (it falls at once to a quieter frame and rises slowly), and frames near it are
/// turned down (−8, −14 or −22 dB for low, medium, high), smoothly, so the hiss between words disappears without cutting the words;</item>
/// <item>a soft limiter keeps a shout from clipping.</item>
/// </list>
/// Pure arithmetic, the same on every platform and testable without a microphone.
/// </summary>
public sealed class VoiceProcessor
{
    public VoiceTuning Tuning { get; set; } = new();
    /// <summary>The background noise the processor hears now (dBFS), the gain the automatic gain is applying (dB), and the reduction applied to the last frame (dB, 0 = none).</summary>
    public float NoiseFloorDb { get; private set; } = -90f;
    public float AutoGainDb { get; private set; }
    public float ReductionDb { get; private set; }

    private float _hpX, _hpY;           // high-pass memory
    private float _floor = -1f;         // RMS of the background (full scale = 1)
    private float _suppress = 1f;       // smoothed gain of the noise reduction
    private const float Rate = VoiceSettings.SampleRate;
    private const float FrameSeconds = VoiceSettings.FrameSamples / Rate;

    public void Reset() { _hpX = _hpY = 0f; _floor = -1f; _suppress = 1f; AutoGainDb = 0f; ReductionDb = 0f; NoiseFloorDb = -90f; }

    public static float Db(float rms) => 20f * MathF.Log10(MathF.Max(rms, 1e-6f));
    public static float Rms(ReadOnlySpan<float> x) { double s = 0; foreach (var v in x) s += v * v; return x.Length == 0 ? 0f : (float)Math.Sqrt(s / x.Length); }

    /// <summary>Prepares one frame (16-bit samples at 16 kHz) and returns the prepared copy.</summary>
    public short[] Process(ReadOnlySpan<short> frame)
    {
        var t = Tuning.Clamped(); var x = new float[frame.Length];
        for (var i = 0; i < x.Length; i++) x[i] = frame[i] / 32768f;

        if (t.HighPass)
        {
            var a = MathF.Exp(-2f * MathF.PI * 100f / Rate);   // one-pole high-pass at about 100 Hz
            for (var i = 0; i < x.Length; i++) { var y = a * (_hpY + x[i] - _hpX); _hpX = x[i]; _hpY = y; x[i] = y; }
        }

        var raw = Rms(x);
        // the background: falls at once to a quieter frame, rises slowly (about 3 dB per second), so speech never counts as background
        if (_floor < 0f) _floor = MathF.Max(raw, 1e-5f);
        else if (raw < _floor) _floor = MathF.Max(raw, 1e-5f);
        else _floor *= MathF.Pow(10f, 3f / 20f * FrameSeconds);
        NoiseFloorDb = Db(_floor);

        var manual = MathF.Pow(10f, t.GainDb / 20f);
        if (t.AutoGain)
        {
            var speech = raw > _floor * 3.2f && raw > 1e-4f;   // at least 10 dB over the background: this is a voice
            if (speech)
            {
                var wanted = Math.Clamp(-20f - (Db(raw) + t.GainDb), -10f, 20f);   // bring the voice to about -20 dBFS
                var step = wanted > AutoGainDb ? 6f * FrameSeconds : 18f * FrameSeconds;   // rise slowly (6 dB/s), fall quickly (18 dB/s) so it never shouts
                AutoGainDb += Math.Clamp(wanted - AutoGainDb, -step, step);
            }
        }
        else AutoGainDb = 0f;
        var gain = manual * MathF.Pow(10f, AutoGainDb / 20f);

        var target = 1f;
        if (t.NoiseSuppression > 0)
        {
            var depthDb = t.NoiseSuppression switch { 1 => -8f, 2 => -14f, _ => -22f };
            var over = Db(raw) - Db(_floor);   // how far this frame is above the background
            var open = Math.Clamp((over - 3f) / 6f, 0f, 1f);   // 3 dB over the floor: still noise; 9 dB: surely voice
            target = MathF.Pow(10f, depthDb * (1f - open) / 20f);
        }
        var speed = target > _suppress ? .6f : .15f;   // opens fast for a word, closes gently after it
        _suppress += (target - _suppress) * speed;
        ReductionDb = Db(_suppress);

        var result = new short[x.Length];
        for (var i = 0; i < x.Length; i++)
        {
            var v = x[i] * gain * _suppress;
            v = MathF.Abs(v) < .7f ? v : MathF.Sign(v) * (.7f + .27f * MathF.Tanh((MathF.Abs(v) - .7f) / .27f));   // soft limit over -3 dBFS, never reaching full scale (at most -0.3 dBFS)
            result[i] = (short)Math.Clamp((int)MathF.Round(v * 32767f), short.MinValue, short.MaxValue);
        }
        return result;
    }
}
