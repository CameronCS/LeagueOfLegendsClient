using Avalonia.Media;

namespace LeagueCompanion.App.Theming;

/// <summary>How a theme moves. Animations pick their easing and timing from this.</summary>
public enum ThemeMotion
{
    /// <summary>Quick, precise, slight overshoot. Hextech.</summary>
    Sharp,

    /// <summary>Slow and smooth, never bouncy. Luxe.</summary>
    Elegant,

    /// <summary>Springy and punchy. Neon.</summary>
    Bouncy,

    /// <summary>Soft and liquid. Frost.</summary>
    Fluid,
}

/// <summary>The animated layer behind everything (see Controls/ThemeBackdrop).</summary>
public enum BackdropStyle
{
    /// <summary>Nothing: a plain, still background. These are the "basic" themes.</summary>
    None,

    /// <summary>A drifting hex grid with a scanning energy sweep and sparks.</summary>
    HexGrid,

    /// <summary>Film grain, light shafts, floating gold dust and a vignette.</summary>
    FilmGrain,

    /// <summary>A perspective neon floor, scanlines, twinkles and glitch bursts.</summary>
    NeonFloor,

    /// <summary>Drifting aurora light, bokeh and falling snow.</summary>
    Aurora,

    /// <summary>A glowing heat bed along the bottom with embers rising and flickering out.</summary>
    Embers,

    /// <summary>Soft light washes and tumbling blossom petals drifting down.</summary>
    Petals,
}

/// <summary>
/// Everything that differs between themes. Every member is required, so a theme can't forget one.
/// <see cref="ThemeResources"/> turns this into the resource keys the views use.
/// </summary>
public sealed record ThemePalette
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Tagline { get; init; }
    public required ThemeMotion Motion { get; init; }
    public required BackdropStyle Backdrop { get; init; }

    /// <summary>True for themes with a moving backdrop; false for the basic ones.</summary>
    public bool IsAnimated => Backdrop != BackdropStyle.None;

    // Surfaces, darkest first
    public required Color Ink { get; init; }
    public required Color SurfaceDeep { get; init; }
    public required Color Surface { get; init; }
    public required Color SurfaceRaised { get; init; }
    public required Color SurfaceHover { get; init; }
    public required Color Hairline { get; init; }
    public required Color EdgeHover { get; init; }
    public required Color EdgeStrong { get; init; }

    // Text, brightest first
    public required Color Text { get; init; }
    public required Color TextSoft { get; init; }
    public required Color Muted { get; init; }
    public required Color Dim { get; init; }
    public required Color Faint { get; init; }

    // The colour for anything you act on, and its filled-button gradient
    public required Color Accent { get; init; }
    public required Color AccentDeep { get; init; }
    public required Color AccentFillTop { get; init; }
    public required Color AccentFillBottom { get; init; }
    public required Color AccentFillHoverTop { get; init; }
    public required Color AccentFillHoverBottom { get; init; }
    public required Color AccentPressed { get; init; }

    /// <summary>Text on an accent fill.</summary>
    public required Color OnAccent { get; init; }

    /// <summary>The theme's second, "energy" colour: Hextech cyan, Neon cyan, Luxe champagne, Frost white-blue.</summary>
    public required Color Energy { get; init; }

    // Team sides and status
    public required Color Azure { get; init; }
    public required Color Crimson { get; init; }
    public required Color Jade { get; init; }

    // Backdrop
    public required Color GlowA { get; init; }
    public required Color GlowB { get; init; }

    /// <summary>Scales every glow's strength: below 1 is subtler, above 1 is louder.</summary>
    public required double GlowStrength { get; init; }

    /// <summary>1 for a solid window. Below 1, the window is see-through and Windows blurs what's behind it.</summary>
    public required double WindowOpacity { get; init; }

    // Shape
    public required double ControlRadius { get; init; }
    public required double CardRadius { get; init; }
    public required double OverlayRadius { get; init; }

    // Type: headings use the display font; body text is always Inter
    public required string DisplayFont { get; init; }
    public required FontWeight DisplayWeight { get; init; }
    public required FontWeight EyebrowWeight { get; init; }
    public required double DisplayTracking { get; init; }
    public required double TitleTracking { get; init; }
    public required double EyebrowTracking { get; init; }
}
