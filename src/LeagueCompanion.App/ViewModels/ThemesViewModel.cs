using Avalonia;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LeagueCompanion.App.Audio;
using LeagueCompanion.App.Theming;
using LeagueCompanion.Core.Settings;

namespace LeagueCompanion.App.ViewModels;

/// <summary>The Themes screen: a live preview card per theme (clicking one switches to it), plus motion and sound settings.</summary>
public sealed partial class ThemesViewModel : ViewModelBase
{
    private readonly ThemeService _themes;
    private readonly ISettingsStore _settings;
    private readonly SoundService _sounds;
    private bool _loading;

    public ThemesViewModel(ThemeService themes, ISettingsStore settings, SoundService sounds)
    {
        _themes = themes;
        _settings = settings;
        _sounds = sounds;
        Cards = ThemeCatalog.All.Select(t => new ThemeCard(t)).ToList();
        Filters =
        [
            new ThemeFilterOption(ThemeFilter.All, "All"),
            new ThemeFilterOption(ThemeFilter.Basic, "Basic"),
            new ThemeFilterOption(ThemeFilter.Animated, "Animated"),
        ];
        _selectedFilter = Filters[0];
        VisibleCards = Cards;
        SoundLevels =
        [
            new SoundLevelOption(SoundLevel.Full, "Everything", "Hovers and clicks too"),
            new SoundLevelOption(SoundLevel.Moments, "Big moments", "Match found, lock-in, results..."),
            new SoundLevelOption(SoundLevel.Off, "Off", "Silence"),
        ];

        _loading = true;
        AnimatedBackground = settings.Current.AnimatedBackground;
        AutoUpdate = settings.Current.AutoUpdate;
        SelectedSoundLevel = SoundLevels.First(o => o.Level == settings.Current.Sounds);
        SoundVolume = Math.Round(settings.Current.SoundVolume * 100);
        UiScalePercent = ClampScale(settings.Current.UiScale <= 0 ? 100 : Math.Round(settings.Current.UiScale * 100));
        _loading = false;

        themes.Changed += theme =>
        {
            SyncActive();
            ThemeChanged?.Invoke(theme);
        };
        SyncActive();
    }

    public IReadOnlyList<ThemeCard> Cards { get; }

    public IReadOnlyList<SoundLevelOption> SoundLevels { get; }

    public IReadOnlyList<ThemeFilterOption> Filters { get; }

    /// <summary>The cards that pass the Basic / Animated filter.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ThemeCard> VisibleCards { get; set; }

    private ThemeFilterOption _selectedFilter;

    public ThemeFilterOption SelectedFilter
    {
        get => _selectedFilter;
        set
        {
            // A ListBox clears its selection while it rebuilds; keep the last real choice.
            if (value is null || value == _selectedFilter)
                return;

            _selectedFilter = value;
            VisibleCards = Cards.Where(c => value.Filter switch
            {
                ThemeFilter.Basic => !c.Theme.IsAnimated,
                ThemeFilter.Animated => c.Theme.IsAnimated,
                _ => true,
            }).ToList();
            OnPropertyChanged();
        }
    }

    public ThemePalette Current => _themes.Current;

    /// <summary>Raised after a theme is applied, for the window's own theme-dependent settings.</summary>
    public event Action<ThemePalette>? ThemeChanged;

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    /// <summary>The active theme, for bindings (the animated backdrop).</summary>
    [ObservableProperty]
    public partial ThemePalette? CurrentTheme { get; set; }

    [ObservableProperty]
    public partial bool AnimatedBackground { get; set; }

    /// <summary>Check for new versions and download them in the background.</summary>
    [ObservableProperty]
    public partial bool AutoUpdate { get; set; }

    [ObservableProperty]
    public partial SoundLevelOption? SelectedSoundLevel { get; set; }

    /// <summary>0 to 100.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VolumeText))]
    public partial double SoundVolume { get; set; }

    public string VolumeText => $"{SoundVolume:0}%";

    public const double MinScalePercent = 75;
    public const double MaxScalePercent = 150;

    private static double ClampScale(double percent) => Math.Clamp(Math.Round(percent / 5) * 5, MinScalePercent, MaxScalePercent);

    /// <summary>The interface size, 75 to 150 (100 is normal).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UiScaleText), nameof(UiTransform))]
    public partial double UiScalePercent { get; set; } = 100;

    public string UiScaleText => $"{UiScalePercent:0}%";

    /// <summary>What the window applies to its whole content.</summary>
    public ScaleTransform UiTransform => new(UiScalePercent / 100, UiScalePercent / 100);

    partial void OnUiScalePercentChanged(double value)
    {
        var scale = ClampScale(value) / 100;
        if (!_loading && Math.Abs(scale - _settings.Current.UiScale) > 0.001)
            _settings.Update(s => s with { UiScale = scale });
    }

    [RelayCommand]
    private void ResetScale() => UiScalePercent = 100;

    /// <summary>Ctrl and + or -: one step bigger or smaller.</summary>
    public void StepScale(int direction) => UiScalePercent = ClampScale(UiScalePercent + direction * 5);

    partial void OnAnimatedBackgroundChanged(bool value)
    {
        if (!_loading && value != _settings.Current.AnimatedBackground)
            _settings.Update(s => s with { AnimatedBackground = value });
    }

    partial void OnAutoUpdateChanged(bool value)
    {
        if (!_loading && value != _settings.Current.AutoUpdate)
            _settings.Update(s => s with { AutoUpdate = value });
    }

    partial void OnSelectedSoundLevelChanged(SoundLevelOption? value)
    {
        if (_loading || value is null || value.Level == _settings.Current.Sounds)
            return;

        _settings.Update(s => s with { Sounds = value.Level });
        _sounds.Play(SoundCue.Toggle);
    }

    partial void OnSoundVolumeChanged(double value)
    {
        var volume = Math.Clamp(value / 100, 0, 1);
        if (!_loading && Math.Abs(volume - _settings.Current.SoundVolume) > 0.001)
            _settings.Update(s => s with { SoundVolume = volume });
    }

    [RelayCommand]
    private void Open() => IsOpen = true;

    [RelayCommand]
    private void Close() => IsOpen = false;

    [RelayCommand]
    private void Select(ThemeCard? card)
    {
        if (card is not null)
            _themes.Select(card.Theme.Id);
    }

    /// <summary>Plays the match-found fanfare at the current volume, whatever the sound level.</summary>
    [RelayCommand]
    private void TestSound() => _sounds.Preview(SoundCue.MatchFound);

    private void SyncActive()
    {
        foreach (var card in Cards)
            card.IsActive = card.Theme.Id == _themes.Current.Id;
        CurrentTheme = _themes.Current;
    }
}

public sealed record SoundLevelOption(SoundLevel Level, string Name, string Detail);

public enum ThemeFilter { All, Basic, Animated }

public sealed record ThemeFilterOption(ThemeFilter Filter, string Name);

/// <summary>
/// One theme on the Themes screen. Its brushes are built from that theme's palette (not the app's resources),
/// so every card previews its own look whatever theme is active.
/// </summary>
public sealed partial class ThemeCard : ObservableObject
{
    public ThemeCard(ThemePalette theme)
    {
        Theme = theme;
        Window = new SolidColorBrush(theme.Ink);
        Header = ThemeResources.Header(theme);
        Rule = ThemeResources.AccentRule(theme);
        Card = ThemeResources.CardSheen(theme);
        Hairline = new SolidColorBrush(theme.Hairline);
        Accent = new SolidColorBrush(theme.Accent);
        AccentFill = ThemeResources.AccentFill(theme);
        OnAccent = new SolidColorBrush(theme.OnAccent);
        Energy = new SolidColorBrush(theme.Energy);
        Text = new SolidColorBrush(theme.Text);
        Muted = new SolidColorBrush(theme.Muted);
        Faint = new SolidColorBrush(theme.Faint);
        Caption = new SolidColorBrush(theme.Surface);
        GlowA = ThemeResources.BackdropGlow(theme.GlowA, theme.GlowStrength * 1.6);
        GlowB = ThemeResources.BackdropGlow(theme.GlowB, theme.GlowStrength * 1.6);
        ButtonGlow = ThemeResources.Glow(theme, theme.Accent, 4, 18, 0, 45);
        ActiveGlow = ThemeResources.Glow(theme, theme.Accent, 0, 28, 0, 45);
        DisplayFont = ThemeResources.DisplayFont(theme);
        CardRadius = new CornerRadius(theme.CardRadius);
        ControlRadius = new CornerRadius(theme.ControlRadius);
        Swatches =
        [
            new SolidColorBrush(theme.Accent),
            new SolidColorBrush(theme.Energy),
            new SolidColorBrush(theme.Azure),
            new SolidColorBrush(theme.Crimson),
            new SolidColorBrush(theme.SurfaceRaised),
        ];
    }

    public ThemePalette Theme { get; }

    public string Name => Theme.Name;

    public string Tagline => Theme.Tagline;

    public string MotionText => Theme.Motion switch
    {
        ThemeMotion.Sharp => "Sharp motion",
        ThemeMotion.Elegant => "Elegant motion",
        ThemeMotion.Bouncy => "Bouncy motion",
        _ => "Fluid motion",
    };

    public bool IsSeeThrough => Theme.WindowOpacity < 1;

    public string KindText => Theme.IsAnimated ? "animated" : "basic";

    public IBrush Window { get; }
    public IBrush Header { get; }
    public IBrush Rule { get; }
    public IBrush Card { get; }
    public IBrush Hairline { get; }
    public IBrush Accent { get; }
    public IBrush AccentFill { get; }
    public IBrush OnAccent { get; }
    public IBrush Energy { get; }
    public IBrush Text { get; }
    public IBrush Muted { get; }
    public IBrush Faint { get; }
    public IBrush Caption { get; }
    public IBrush GlowA { get; }
    public IBrush GlowB { get; }
    public BoxShadows ButtonGlow { get; }
    public BoxShadows ActiveGlow { get; }
    public FontFamily DisplayFont { get; }
    public FontWeight DisplayWeight => Theme.DisplayWeight;
    public double DisplayTracking => Theme.DisplayTracking;
    public double EyebrowTracking => Theme.EyebrowTracking;
    public CornerRadius CardRadius { get; }
    public CornerRadius ControlRadius { get; }
    public IReadOnlyList<IBrush> Swatches { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Frame), nameof(Shadow))]
    public partial bool IsActive { get; set; }

    /// <summary>The card's outline: the theme's own accent when it's the active one.</summary>
    public IBrush Frame => IsActive ? Accent : Hairline;

    public BoxShadows Shadow => IsActive ? ActiveGlow : default;
}
