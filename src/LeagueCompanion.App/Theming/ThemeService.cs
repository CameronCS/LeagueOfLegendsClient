using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using LeagueCompanion.App.Audio;
using LeagueCompanion.App.Effects;
using LeagueCompanion.Core.Settings;
using Microsoft.Extensions.Logging;

namespace LeagueCompanion.App.Theming;

/// <summary>
/// Applies and remembers the chosen theme. The theme's resources live in one dictionary merged into the
/// application's resources; switching swaps that dictionary in one go, so every DynamicResource updates at once.
/// UI thread only.
/// </summary>
public sealed class ThemeService(ISettingsStore settings, ILogger<ThemeService> logger)
{
    private ResourceDictionary? _applied;

    public ThemePalette Current { get; private set; } = ThemeCatalog.Default;

    /// <summary>Raised after a theme is applied.</summary>
    public event Action<ThemePalette>? Changed;

    /// <summary>Applies the saved theme. Call once at startup, before the main window is created.</summary>
    public void ApplySaved() => Apply(ThemeCatalog.Find(settings.Current.Theme));

    /// <summary>Switches to the theme with this id and remembers it for next time.</summary>
    public void Select(string id)
    {
        var theme = ThemeCatalog.Find(id);
        if (theme.Id == Current.Id && _applied is not null)
            return;

        Apply(theme);
        Sfx.Play(SoundCue.ThemeSwitch); // after Apply, so it's already in the new theme's sound
        if (settings.Current.Theme != theme.Id)
            settings.Update(s => s with { Theme = theme.Id });
    }

    private void Apply(ThemePalette theme)
    {
        var app = Application.Current ?? throw new InvalidOperationException("Themes need a running Avalonia application.");

        var resources = ThemeResources.Build(theme);
        var merged = app.Resources.MergedDictionaries;
        var index = _applied is null ? -1 : merged.IndexOf(_applied);
        if (index >= 0)
            merged[index] = resources;
        else
            merged.Add(resources);
        _applied = resources;

        // Fluent's own controls (combo box drop-downs, scroll bars, text selection) read its palette, not our keys.
        if (app.Styles.OfType<FluentTheme>().FirstOrDefault() is { } fluent
            && fluent.Palettes.TryGetValue(ThemeVariant.Dark, out var palette))
        {
            var lowBase = ThemeResources.Mix(theme.SurfaceHover, theme.EdgeHover, 0.4);
            palette.Accent = theme.Accent;
            palette.AltHigh = palette.AltLow = palette.AltMedium = palette.AltMediumHigh = palette.AltMediumLow = theme.Ink;
            palette.RegionColor = theme.Ink;
            palette.BaseHigh = theme.Text;
            palette.BaseMediumHigh = theme.TextSoft;
            palette.BaseMedium = theme.Muted;
            palette.BaseMediumLow = theme.Faint;
            palette.BaseLow = lowBase;
            palette.ChromeAltLow = palette.ChromeBlackLow = theme.TextSoft;
            palette.ChromeDisabledHigh = lowBase;
            palette.ChromeDisabledLow = theme.Muted;
            palette.ChromeGray = palette.ChromeHigh = theme.Dim;
            palette.ChromeLow = theme.SurfaceDeep;
            palette.ChromeMedium = theme.Surface;
            palette.ChromeMediumLow = ThemeResources.Mix(theme.Surface, theme.SurfaceRaised, 0.3);
            palette.ChromeWhite = theme.Text;
            palette.ListLow = theme.SurfaceRaised;
            palette.ListMedium = theme.SurfaceHover;
        }

        MotionProfile.Current = MotionProfile.For(theme.Motion);
        Current = theme;
        logger.LogInformation("Theme: {Theme}", theme.Name);
        Changed?.Invoke(theme);
    }
}
