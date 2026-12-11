using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using LeagueCompanion.App.Theming;
using LeagueCompanion.Core.Settings;
using Microsoft.Extensions.Logging;

namespace LeagueCompanion.App.Audio;

/// <summary>
/// Plays the app's sounds in the active theme's timbre, honouring the sound level and volume settings.
/// Safe to call from any thread.
/// </summary>
public sealed class SoundService
{
    // Headroom: at full volume the loudest cues sit comfortably under game audio.
    private const double MasterGain = 0.8;

    private readonly ISettingsStore _settings;
    private readonly ILogger<SoundService> _logger;
    private readonly WaveOutPlayer _player = new();
    private readonly Dictionary<SoundCue, float[]> _rendered = [];
    private readonly Dictionary<SoundCue, long> _lastPlayed = [];
    private readonly Lock _lock = new();
    private SoundTimbre _timbre;

    public SoundService(ISettingsStore settings, ThemeService themes, ILogger<SoundService> logger)
    {
        _settings = settings;
        _logger = logger;
        _timbre = SoundTimbre.For(themes.Current.Motion);
        themes.Changed += theme =>
        {
            lock (_lock)
            {
                _timbre = SoundTimbre.For(theme.Motion);
                _rendered.Clear();
            }
            Prewarm();
        };
        Sfx.Service = this;
        Prewarm();
    }

    /// <summary>
    /// Renders every cue on a background thread, so the first hover or click after launch or a theme change
    /// doesn't synthesize its sound on the UI thread and stutter.
    /// </summary>
    private void Prewarm() => _ = Task.Run(() =>
    {
        try
        {
            SoundTimbre timbre;
            lock (_lock)
                timbre = _timbre;

            foreach (var cue in Enum.GetValues<SoundCue>())
            {
                lock (_lock)
                {
                    if (_rendered.ContainsKey(cue))
                        continue;
                }

                var samples = Synth.Render(cue, timbre);
                lock (_lock)
                {
                    // Drop it if the theme changed while rendering: it's in the old timbre.
                    if (timbre == _timbre)
                        _rendered.TryAdd(cue, samples);
                }
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _logger.LogDebug("Couldn't pre-render sounds: {Message}", ex.Message);
        }
    });

    /// <summary>Plays a cue if the sound level allows it.</summary>
    public void Play(SoundCue cue)
    {
        var settings = _settings.Current;
        if (settings.Sounds == SoundLevel.Off || (settings.Sounds == SoundLevel.Moments && !cue.IsMoment()))
            return;

        PlayAt(cue, settings.SoundVolume);
    }

    /// <summary>Plays a cue whatever the sound level, e.g. to try the volume. Still silent at volume 0.</summary>
    public void Preview(SoundCue cue) => PlayAt(cue, _settings.Current.SoundVolume);

    private void PlayAt(SoundCue cue, double volume)
    {
        if (volume <= 0)
            return;

        float[] samples;
        lock (_lock)
        {
            var now = Environment.TickCount64;
            if (_lastPlayed.TryGetValue(cue, out var last) && now - last < cue.MinInterval().TotalMilliseconds)
                return;
            _lastPlayed[cue] = now;

            if (_rendered.TryGetValue(cue, out var cached))
            {
                samples = cached;
            }
            else
            {
                samples = Synth.Render(cue, _timbre);
                _rendered[cue] = samples;
            }
        }

        try
        {
            _player.Play(samples, Math.Clamp(volume, 0, 1) * MasterGain);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _logger.LogWarning("Couldn't play {Cue}: {Message}", cue, ex.Message);
        }
    }

    /// <summary>
    /// Hooks hover and click sounds onto every button and list item in the app. Call once at startup.
    /// Hero buttons (Accept, Lock in...) skip the click: what they do has its own, bigger sound.
    /// </summary>
    public static void HookInterfaceSounds()
    {
        InputElement.PointerEnteredEvent.AddClassHandler<Button>((button, _) =>
        {
            if (button.IsEffectivelyEnabled)
                Sfx.Play(SoundCue.Hover);
        });
        InputElement.PointerEnteredEvent.AddClassHandler<ListBoxItem>((_, _) => Sfx.Play(SoundCue.Hover));

        Button.ClickEvent.AddClassHandler<Button>((button, e) =>
        {
            if (!ReferenceEquals(e.Source, button) || button.Classes.Contains("hero"))
                return;
            Sfx.Play(button is ToggleButton ? SoundCue.Toggle : SoundCue.Click);
        }, RoutingStrategies.Bubble, true);

        InputElement.PointerPressedEvent.AddClassHandler<ListBoxItem>(
            (_, _) => Sfx.Play(SoundCue.Click), RoutingStrategies.Bubble, true);
    }
}
