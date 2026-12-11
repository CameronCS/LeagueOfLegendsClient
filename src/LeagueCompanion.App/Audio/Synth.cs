using LeagueCompanion.App.Theming;

namespace LeagueCompanion.App.Audio;

/// <summary>A theme's sound: the same cues played on a different instrument.</summary>
public sealed record SoundTimbre
{
    /// <summary>Multiplies every note's pitch.</summary>
    public required double Pitch { get; init; }
    public required double Attack { get; init; }

    /// <summary>How fast a note dies away, per second.</summary>
    public required double Decay { get; init; }

    // FM: a modulator at FmRatio × the note, with a brightness (index) that fades at FmDecay per second. Metallic and bell-like.
    public required double FmRatio { get; init; }
    public required double FmIndex { get; init; }
    public required double FmDecay { get; init; }

    // Mix of square and saw into the sine body (the rest is sine): buzzier, more synth.
    public required double Square { get; init; }
    public required double Saw { get; init; }

    /// <summary>Level of the octave above.</summary>
    public required double Overtone { get; init; }

    /// <summary>A second voice this many cents off, for width. 0 for one voice.</summary>
    public required double DetuneCents { get; init; }

    /// <summary>Low-pass amount, 0..1: lower is darker.</summary>
    public required double Brightness { get; init; }

    /// <summary>Bit-crush levels, or 0 for clean.</summary>
    public required int Crush { get; init; }

    public required double EchoMs { get; init; }
    public required double EchoFeedback { get; init; }
    public required double EchoMix { get; init; }

    /// <summary>Extra seconds rendered after a cue for its echoes to ring out.</summary>
    public required double Tail { get; init; }

    public static SoundTimbre For(ThemeMotion motion) => motion switch
    {
        // Luxe: warm, soft bells, a touch lower, long and gentle echo.
        ThemeMotion.Elegant => new()
        {
            Pitch = 0.84, Attack = 0.006, Decay = 3.0, FmRatio = 2, FmIndex = 1.1, FmDecay = 4, Square = 0, Saw = 0,
            Overtone = 0.25, DetuneCents = 3, Brightness = 0.3, Crush = 0, EchoMs = 150, EchoFeedback = 0.35, EchoMix = 0.3, Tail = 0.8,
        },

        // Neon: detuned square-saw synth, crushed, bouncing echo.
        ThemeMotion.Bouncy => new()
        {
            Pitch = 1.12, Attack = 0.001, Decay = 6.5, FmRatio = 1, FmIndex = 0, FmDecay = 1, Square = 0.55, Saw = 0.25,
            Overtone = 0, DetuneCents = 14, Brightness = 0.5, Crush = 28, EchoMs = 115, EchoFeedback = 0.42, EchoMix = 0.32, Tail = 0.7,
        },

        // Frost: high glassy sines with a long shimmering echo.
        ThemeMotion.Fluid => new()
        {
            Pitch = 1.33, Attack = 0.01, Decay = 2.6, FmRatio = 4, FmIndex = 0.5, FmDecay = 3, Square = 0, Saw = 0,
            Overtone = 0.3, DetuneCents = 5, Brightness = 0.65, Crush = 0, EchoMs = 190, EchoFeedback = 0.5, EchoMix = 0.42, Tail = 1.2,
        },

        // Hextech: crystalline metallic FM chimes, tight echo.
        _ => new()
        {
            Pitch = 1.0, Attack = 0.002, Decay = 5.5, FmRatio = 3.5, FmIndex = 2.2, FmDecay = 6, Square = 0, Saw = 0,
            Overtone = 0.15, DetuneCents = 0, Brightness = 0.55, Crush = 0, EchoMs = 95, EchoFeedback = 0.32, EchoMix = 0.28, Tail = 0.5,
        },
    };
}

/// <summary>
/// Renders cues into mono samples (-1..1) at <see cref="Rate"/>. Everything is generated from maths, so no sound
/// files ship with the app.
/// </summary>
public sealed class Synth
{
    public const int Rate = 44_100;

    private readonly SoundTimbre _timbre;
    private readonly float[] _buffer;
    private readonly Random _random = new(5);

    private Synth(SoundTimbre timbre, double seconds)
    {
        _timbre = timbre;
        _buffer = new float[(int)(Rate * (seconds + timbre.Tail))];
    }

    public static float[] Render(SoundCue cue, SoundTimbre timbre)
    {
        Synth s;
        switch (cue)
        {
            case SoundCue.Hover:
                s = new Synth(timbre, 0.15).Tone(0, 19, 0.03, 0.1);
                break;
            case SoundCue.Click:
                s = new Synth(timbre, 0.25).Tick(0, 0.12).Tone(0, 12, 0.05, 0.2);
                break;
            case SoundCue.Toggle:
                s = new Synth(timbre, 0.3).Tone(0, 12, 0.04, 0.18).Tone(0.05, 19, 0.05, 0.18);
                break;
            case SoundCue.Open:
                s = new Synth(timbre, 0.45).Whoosh(0, 0.22, 0.16, rising: true).Tone(0.08, 7, 0.12, 0.12);
                break;
            case SoundCue.Close:
                s = new Synth(timbre, 0.3).Whoosh(0, 0.18, 0.13, rising: false);
                break;
            case SoundCue.Navigate:
                s = new Synth(timbre, 0.35).Whoosh(0, 0.26, 0.12, rising: true);
                break;
            case SoundCue.ThemeSwitch:
                s = new Synth(timbre, 0.9).Arpeggio(0, 0.07, 0.12, 0.22, 0, 4, 7, 12).Tone(0.28, 24, 0.4, 0.12);
                break;
            case SoundCue.QueueStart:
                s = new Synth(timbre, 0.6).Tone(0, 0, 0.12, 0.3).Tone(0.12, 7, 0.3, 0.3);
                break;
            case SoundCue.MatchFound:
                s = new Synth(timbre, 1.8).Whoosh(0, 0.4, 0.12, rising: true)
                    .Arpeggio(0, 0.08, 0.2, 0.38, 0, 4, 7, 12, 16)
                    .Chord(0.44, 1.0, 0.3, 12, 16, 19);
                break;
            case SoundCue.Accept:
                s = new Synth(timbre, 0.7).Arpeggio(0, 0.07, 0.08, 0.3, 7, 12).Tone(0.14, 19, 0.35, 0.3);
                break;
            case SoundCue.Decline:
                s = new Synth(timbre, 0.7).Arpeggio(0, 0.1, 0.1, 0.28, 7, 0).Tone(0.2, -5, 0.35, 0.28);
                break;
            case SoundCue.YourTurn:
                s = new Synth(timbre, 0.6).Tone(0, 12, 0.12, 0.3).Tone(0.16, 12, 0.25, 0.3);
                break;
            case SoundCue.LockIn:
                s = new Synth(timbre, 1.0).Boom(0, 0.6).Tick(0, 0.3).Chord(0.01, 0.5, 0.26, 0, 7, 12);
                break;
            case SoundCue.Ban:
                s = new Synth(timbre, 0.9).Boom(0, 0.65).Tick(0, 0.35).Chord(0, 0.35, 0.22, -12, -11, -6);
                break;
            case SoundCue.GameStart:
                s = new Synth(timbre, 2.0).Whoosh(0, 0.5, 0.16, rising: true).Boom(0.45, 0.4)
                    .Chord(0.45, 1.2, 0.2, 0, 7, 12, 16, 19);
                break;
            case SoundCue.Victory:
                s = new Synth(timbre, 2.2).Arpeggio(0, 0.09, 0.18, 0.3, 0, 4, 7, 12, 16, 19, 24)
                    .Chord(0.7, 1.2, 0.22, 12, 16, 19, 24);
                break;
            case SoundCue.Defeat:
                s = new Synth(timbre, 1.8).Arpeggio(0, 0.22, 0.3, 0.28, 7, 3, 0).Tone(0.66, -5, 0.9, 0.28);
                break;
            case SoundCue.Message:
                s = new Synth(timbre, 0.5).Tone(0, 16, 0.08, 0.2).Tone(0.09, 21, 0.2, 0.2);
                break;
            case SoundCue.Invite:
                s = new Synth(timbre, 0.7).Arpeggio(0, 0.1, 0.1, 0.26, 7, 12).Tone(0.2, 16, 0.35, 0.26);
                break;
            default:
                s = new Synth(timbre, 0.5).Tone(0, -5, 0.12, 0.25).Tone(0.13, -6, 0.25, 0.25);
                break;
        }
        return s.Finish();
    }

    /// <summary>One note, <paramref name="semitone"/> steps from A4, held for <paramref name="length"/> seconds.</summary>
    private Synth Tone(double at, double semitone, double length, double velocity)
    {
        var frequency = 440 * Math.Pow(2, semitone / 12) * _timbre.Pitch;
        var detuned = frequency * Math.Pow(2, _timbre.DetuneCents / 1200);
        var start = (int)(at * Rate);
        for (var i = start; i < _buffer.Length; i++)
        {
            var tau = (double)(i - start) / Rate;
            var envelope = Math.Min(1, tau / _timbre.Attack) * Math.Exp(-tau * _timbre.Decay);
            if (tau > length)
                envelope *= Math.Exp(-(tau - length) * 18);
            if (envelope < 0.0005 && tau > _timbre.Attack)
                break;

            var sample = Voice(frequency, tau);
            if (_timbre.DetuneCents != 0)
                sample = (sample + Voice(detuned, tau)) * 0.6;
            _buffer[i] += (float)(sample * envelope * velocity);
        }
        return this;
    }

    private Synth Arpeggio(double at, double step, double length, double velocity, params double[] semitones)
    {
        for (var i = 0; i < semitones.Length; i++)
            Tone(at + i * step, semitones[i], length, velocity);
        return this;
    }

    private Synth Chord(double at, double length, double velocity, params double[] semitones)
    {
        foreach (var semitone in semitones)
            Tone(at, semitone, length, velocity);
        return this;
    }

    /// <summary>Air rushing past: noise through a filter that opens (rising) or closes.</summary>
    private Synth Whoosh(double at, double length, double velocity, bool rising)
    {
        var start = (int)(at * Rate);
        var count = (int)(length * Rate);
        double low = 0, smooth = 0;
        for (var n = 0; n < count && start + n < _buffer.Length; n++)
        {
            var p = (double)n / count;
            var sweep = rising ? p : 1 - p;
            var cutoff = 0.02 + 0.3 * sweep * sweep;
            low += cutoff * (_random.NextDouble() * 2 - 1 - low);
            smooth += 0.5 * (low - smooth);
            var envelope = Math.Pow(Math.Sin(Math.PI * p), 1.5);
            _buffer[start + n] += (float)(smooth * envelope * velocity * 2.2);
        }
        return this;
    }

    /// <summary>A low impact: a thud that drops in pitch, with a burst of noise.</summary>
    private Synth Boom(double at, double velocity)
    {
        var start = (int)(at * Rate);
        double phase = 0, noise = 0;
        for (var i = start; i < _buffer.Length; i++)
        {
            var tau = (double)(i - start) / Rate;
            if (tau > 0.9)
                break;

            var frequency = 45 + 90 * Math.Exp(-tau * 14);
            phase += 2 * Math.PI * frequency / Rate;
            noise += 0.15 * (_random.NextDouble() * 2 - 1 - noise);
            var body = Math.Sin(phase) * Math.Exp(-tau * 7) * Math.Min(1, tau / 0.003);
            _buffer[i] += (float)((body + noise * 0.6 * Math.Exp(-tau * 40)) * velocity);
        }
        return this;
    }

    /// <summary>A short click of noise, for the "contact" at the start of a press or impact.</summary>
    private Synth Tick(double at, double velocity)
    {
        var start = (int)(at * Rate);
        var count = (int)(0.008 * Rate);
        for (var n = 0; n < count && start + n < _buffer.Length; n++)
            _buffer[start + n] += (float)((_random.NextDouble() * 2 - 1) * (1 - (double)n / count) * velocity);
        return this;
    }

    private double Voice(double frequency, double tau)
    {
        var phase = 2 * Math.PI * frequency * tau;
        var index = _timbre.FmIndex * Math.Exp(-tau * _timbre.FmDecay);
        var sine = Math.Sin(phase + index * Math.Sin(phase * _timbre.FmRatio));
        var square = Math.Tanh(Math.Sin(phase) * 4);
        var cycles = frequency * tau;
        var saw = 2 * (cycles - Math.Floor(cycles + 0.5));
        var body = sine * (1 - _timbre.Square - _timbre.Saw) + square * _timbre.Square + saw * _timbre.Saw;
        return body + _timbre.Overtone * Math.Sin(2 * phase);
    }

    /// <summary>Tone colour, crush and echo, then levels so loud chords don't clip.</summary>
    private float[] Finish()
    {
        double filtered = 0;
        for (var i = 0; i < _buffer.Length; i++)
        {
            filtered += _timbre.Brightness * (_buffer[i] - filtered);
            var value = filtered;
            if (_timbre.Crush > 0)
                value = Math.Round(value * _timbre.Crush) / _timbre.Crush;
            _buffer[i] = (float)value;
        }

        var delay = (int)(_timbre.EchoMs / 1000 * Rate);
        if (delay > 0 && _timbre.EchoMix > 0)
        {
            var wet = new float[_buffer.Length];
            for (var i = delay; i < _buffer.Length; i++)
                wet[i] = _buffer[i - delay] + wet[i - delay] * (float)_timbre.EchoFeedback;
            for (var i = 0; i < _buffer.Length; i++)
                _buffer[i] += wet[i] * (float)_timbre.EchoMix;
        }

        var peak = 0f;
        foreach (var sample in _buffer)
            peak = Math.Max(peak, Math.Abs(sample));
        var gain = peak > 0.9f ? 0.9f / peak : 1f;

        // Fade the last 10 ms so a cut-off tail never clicks.
        var fade = Math.Min(_buffer.Length, Rate / 100);
        for (var i = 0; i < _buffer.Length; i++)
        {
            var edge = _buffer.Length - i;
            _buffer[i] *= gain * (edge < fade ? (float)edge / fade : 1f);
        }
        return _buffer;
    }
}
