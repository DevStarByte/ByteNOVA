using System;
using Godot;

namespace ByteNOVA.Presentation.Audio;

/// <summary>
/// Placeholder cockpit sound cues synthesised at startup into 16-bit mono PCM (no audio assets yet).
/// Deterministic: the same code always produces the same samples.
/// </summary>
public static class ProceduralSounds
{
    public const int MixRate = 44100;

    /// <summary>Short punchy report: noise crack over a low thump.</summary>
    public static AudioStreamWav Autocannon() => Render(0.11f, (t, rng) =>
        rng.Noise() * MathF.Exp(-t * 55f) * 0.7f + MathF.Sin(Tau * 85f * t) * MathF.Exp(-t * 28f));

    /// <summary>Electric zap sweeping down, with a slight detuned shimmer.</summary>
    public static AudioStreamWav ShieldHit() => Render(0.28f, (t, rng) =>
    {
        float f = 1500f - 3200f * t;
        return (MathF.Sin(Tau * f * t) + 0.5f * MathF.Sin(Tau * f * 1.013f * t)) * MathF.Exp(-t * 11f) * 0.6f + rng.Noise() * MathF.Exp(-t * 40f) * 0.2f;
    });

    /// <summary>Metallic clang: noise burst plus inharmonic ringing partials.</summary>
    public static AudioStreamWav HullHit() => Render(0.45f, (t, rng) =>
        rng.Noise() * MathF.Exp(-t * 30f) * 0.8f
        + (MathF.Sin(Tau * 523f * t) + 0.7f * MathF.Sin(Tau * 1271f * t) + 0.45f * MathF.Sin(Tau * 2213f * t)) * MathF.Exp(-t * 8f) * 0.35f);

    public static AudioStreamWav LockTick() => Render(0.045f, (t, _) => MathF.Sin(Tau * 1800f * t) * Envelope(t, 0.045f));

    public static AudioStreamWav LockComplete() => Render(0.34f, (t, _) =>
        t < 0.15f ? MathF.Sin(Tau * 1500f * t) * Envelope(t, 0.15f) : MathF.Sin(Tau * 2000f * t) * Envelope(t - 0.17f, 0.17f));

    /// <summary>Two-tone warning beep (brownout, shields down).</summary>
    public static AudioStreamWav WarningBeep() => Render(0.5f, (t, _) =>
        t < 0.13f ? MathF.Sin(Tau * 880f * t) * Envelope(t, 0.13f) * 0.6f :
        t is > 0.2f and < 0.33f ? MathF.Sin(Tau * 660f * t) * Envelope(t - 0.2f, 0.13f) * 0.6f : 0f);

    /// <summary>Rocket whoosh: low-passed noise that opens up then fades, over a falling thump (missile leaving the rack).</summary>
    public static AudioStreamWav MissileLaunch()
    {
        float lowpassed = 0f;
        return Render(0.9f, (t, rng) =>
        {
            lowpassed += (rng.Noise() - lowpassed) * (0.05f + 0.25f * MathF.Exp(-t * 4f));
            return lowpassed * 2.5f * MathF.Min(1f, t * 30f) * MathF.Exp(-t * 3.5f) + MathF.Sin(Tau * (120f - 60f * t) * t) * MathF.Exp(-t * 9f) * 0.6f;
        });
    }

    /// <summary>Fast high-pitched chirp: missile homing on you.</summary>
    public static AudioStreamWav MissileWarning() => Render(0.09f, (t, _) => MathF.Sin(Tau * 2600f * t) * Envelope(t, 0.09f) * 0.7f);

    /// <summary>Low rumble: one-pole low-passed noise with a sub thump, long decay.</summary>
    public static AudioStreamWav Explosion()
    {
        float lowpassed = 0f;
        return Render(1.8f, (t, rng) =>
        {
            lowpassed += (rng.Noise() - lowpassed) * 0.06f;
            return lowpassed * 4f * MathF.Exp(-t * 2.2f) + MathF.Sin(Tau * 42f * t) * MathF.Exp(-t * 4f) * 0.8f;
        });
    }

    /// <summary>Looping electrical hum (integer cycles in 1 s, so the loop is seamless).</summary>
    public static AudioStreamWav BrownoutHum()
    {
        var wav = Render(1f, (t, _) => MathF.Tanh(2.5f * MathF.Sin(Tau * 100f * t)) * 0.25f + MathF.Sin(Tau * 200f * t) * 0.08f, normalize: false);
        wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
        wav.LoopBegin = 0;
        wav.LoopEnd = MixRate;
        return wav;
    }

    /// <summary>Looping venting hiss: high-passed white noise (noise minus its slow average). Noise loops without a seam.</summary>
    public static AudioStreamWav Hiss()
    {
        float slow = 0f;
        var wav = Render(1f, (_, rng) =>
        {
            float n = rng.Noise();
            slow += (n - slow) * 0.15f;
            return (n - slow) * 0.5f;
        });
        wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
        wav.LoopBegin = 0;
        wav.LoopEnd = MixRate;
        return wav;
    }

    const float Tau = MathF.PI * 2f;

    /// <summary>Short attack/release so tones don't click.</summary>
    static float Envelope(float t, float length)
    {
        if (t < 0f || t > length) return 0f;
        const float edge = 0.005f;
        return MathF.Min(1f, MathF.Min(t / edge, (length - t) / edge));
    }

    static AudioStreamWav Render(float seconds, Func<float, Rng, float> sample, bool normalize = true)
    {
        int frames = (int)(seconds * MixRate);
        var buffer = new float[frames];
        var rng = new Rng(0x9E3779B9u);
        float peak = 1e-6f;
        for (int i = 0; i < frames; i++)
        {
            buffer[i] = sample(i / (float)MixRate, rng);
            peak = MathF.Max(peak, MathF.Abs(buffer[i]));
        }
        float gain = normalize ? 0.9f / peak : 1f;
        var data = new byte[frames * 2];
        for (int i = 0; i < frames; i++)
        {
            short v = (short)Math.Clamp(buffer[i] * gain * short.MaxValue, short.MinValue, short.MaxValue);
            data[i * 2] = (byte)(v & 0xFF);
            data[i * 2 + 1] = (byte)((v >> 8) & 0xFF);
        }
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = MixRate, Stereo = false, Data = data };
    }

    /// <summary>xorshift32 white noise in [-1, 1].</summary>
    sealed class Rng(uint state)
    {
        uint _state = state;

        public float Noise()
        {
            _state ^= _state << 13;
            _state ^= _state >> 17;
            _state ^= _state << 5;
            return _state / (float)uint.MaxValue * 2f - 1f;
        }
    }
}
