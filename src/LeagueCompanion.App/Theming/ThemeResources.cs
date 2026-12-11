using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace LeagueCompanion.App.Theming;

/// <summary>
/// Turns a <see cref="ThemePalette"/> into the resources the views use. Views must reference these keys with
/// DynamicResource (not StaticResource), or they won't follow a theme switch.
/// </summary>
/// <remarks>
/// Keys:
/// <list type="bullet">
/// <item>Solid colours: {Name}Color and {Name}Brush, e.g. AccentBrush, SurfaceRaisedColor.</item>
/// <item>See-through steps of the main colour families: {Family}{Percent} (brush) and {Family}{Percent}Color,
/// e.g. Accent15 is the accent at 15% opacity. Families: Ink, Surface, Accent, Energy, Azure, Crimson, Jade.</item>
/// <item>Glows: {Family}Glow_{y}_{blur}_{spread}_{percent} (BoxShadows), scaled by the theme's glow strength.</item>
/// </list>
/// </remarks>
public static class ThemeResources
{
    /// <summary>The opacity steps, in percent, each colour family is offered in.</summary>
    public static IReadOnlyList<int> Steps { get; } = [0, 3, 5, 8, 10, 13, 15, 18, 20, 23, 25, 30, 35, 40, 50, 60, 65, 70, 80, 85, 90, 95];

    // The glows the views use, as (y offset, blur, spread, opacity %).
    private static readonly (int Y, int Blur, int Spread, int Percent)[] AccentGlows =
    [
        (0, 10, 0, 40), (0, 14, 0, 25), (0, 16, 0, 25), (0, 18, 0, 40), (0, 20, 0, 40), (0, 22, 0, 40),
        (0, 22, 0, 50), (0, 24, 0, 30), (0, 30, 0, 30), (0, 80, 8, 40), (8, 26, 0, 18), (8, 28, 0, 35),
        (10, 34, 0, 23), (10, 36, 0, 50), (12, 40, 0, 18),
    ];

    private static readonly (int Y, int Blur, int Spread, int Percent)[] AzureGlows = [(0, 24, 0, 25)];

    public static ResourceDictionary Build(ThemePalette p)
    {
        var d = new ResourceDictionary();

        void Solid(string name, Color color)
        {
            d[name + "Color"] = color;
            d[name + "Brush"] = new SolidColorBrush(color);
        }

        Solid("Ink", p.Ink);
        Solid("SurfaceDeep", p.SurfaceDeep);
        Solid("Surface", p.Surface);
        Solid("SurfaceRaised", p.SurfaceRaised);
        Solid("SurfaceHover", p.SurfaceHover);
        Solid("Hairline", p.Hairline);
        Solid("EdgeHover", p.EdgeHover);
        Solid("EdgeStrong", p.EdgeStrong);
        Solid("Text", p.Text);
        Solid("TextSoft", p.TextSoft);
        Solid("Muted", p.Muted);
        Solid("Dim", p.Dim);
        Solid("Faint", p.Faint);
        Solid("Accent", p.Accent);
        Solid("AccentDeep", p.AccentDeep);
        Solid("AccentPressed", p.AccentPressed);
        Solid("OnAccent", p.OnAccent);
        Solid("Energy", p.Energy);
        Solid("Azure", p.Azure);
        Solid("Crimson", p.Crimson);
        Solid("Jade", p.Jade);

        (string Name, Color Color)[] families =
        [
            ("Ink", p.Ink), ("Surface", p.Surface), ("Accent", p.Accent), ("Energy", p.Energy),
            ("Azure", p.Azure), ("Crimson", p.Crimson), ("Jade", p.Jade),
        ];
        foreach (var (name, color) in families)
        {
            foreach (var step in Steps)
            {
                var stepColor = WithAlpha(color, step / 100.0);
                d[$"{name}{step}Color"] = stepColor;
                d[$"{name}{step}"] = new SolidColorBrush(stepColor);
            }
        }

        var glass = GlassScale(p);
        d["AccentTintBrush"] = new SolidColorBrush(WithAlpha(p.Accent, 0.13));
        d["GlassBrush"] = new SolidColorBrush(WithAlpha(p.SurfaceDeep, 0.85 * glass));
        d["GlassColor"] = WithAlpha(p.SurfaceDeep, 0.85 * glass);
        d["ScrimBrush"] = new SolidColorBrush(WithAlpha(p.Ink, 0.84));
        // Drawers and floating panels: nearly solid, so the screen behind doesn't read through the text.
        d["PanelBrush"] = new SolidColorBrush(WithAlpha(p.SurfaceDeep, 0.97));

        // Fluent's scroll bars read these keys: a faint thumb that warms to the accent, no track.
        var thumb = new SolidColorBrush(WithAlpha(p.Text, 0.16));
        d["ScrollBarPanningThumbBackground"] = thumb;
        d["ScrollBarThumbFill"] = thumb;
        d["ScrollBarThumbFillPointerOver"] = new SolidColorBrush(WithAlpha(p.Accent, 0.7));
        d["ScrollBarThumbFillPressed"] = new SolidColorBrush(p.Accent);
        d["ScrollBarBackground"] = Brushes.Transparent;
        d["ScrollBarBackgroundPointerOver"] = Brushes.Transparent;
        d["ScrollBarTrackFill"] = Brushes.Transparent;
        d["ScrollBarTrackFillPointerOver"] = Brushes.Transparent;
        d["WindowBrush"] = new SolidColorBrush(WithAlpha(p.Ink, p.WindowOpacity));
        d["HeaderBrush"] = Header(p);
        d["AccentRuleBrush"] = AccentRule(p);
        d["AccentFillBrush"] = AccentFill(p);
        d["AccentFillHoverBrush"] = Vertical(p.AccentFillHoverTop, p.AccentFillHoverBottom);
        d["CardSheenBrush"] = CardSheen(p);
        d["TileBrush"] = Linear(new RelativePoint(0, 0, RelativeUnit.Relative), new RelativePoint(1, 1, RelativeUnit.Relative),
            (0, Mix(p.SurfaceRaised, p.SurfaceHover, 0.3)), (1, p.SurfaceDeep));
        d["BackdropGlowABrush"] = BackdropGlow(p.GlowA, p.GlowStrength);
        d["BackdropGlowBBrush"] = BackdropGlow(p.GlowB, p.GlowStrength);

        foreach (var (y, blur, spread, percent) in AccentGlows)
            d[$"AccentGlow_{y}_{blur}_{spread}_{percent}"] = Glow(p, p.Accent, y, blur, spread, percent);
        foreach (var (y, blur, spread, percent) in AzureGlows)
            d[$"AzureGlow_{y}_{blur}_{spread}_{percent}"] = Glow(p, p.Azure, y, blur, spread, percent);

        // Fluent reads these two itself, so its own controls (text boxes, combo boxes...) follow the theme's shape.
        d["ControlCornerRadius"] = new CornerRadius(p.ControlRadius);
        d["OverlayCornerRadius"] = new CornerRadius(p.OverlayRadius);
        d["CardCornerRadius"] = new CornerRadius(p.CardRadius);
        d["ProgressBarForeground"] = new SolidColorBrush(p.Accent);

        d["DisplayFont"] = DisplayFont(p);
        d["DisplayWeight"] = p.DisplayWeight;
        d["EyebrowWeight"] = p.EyebrowWeight;
        d["DisplayTracking"] = p.DisplayTracking;
        d["TitleTracking"] = p.TitleTracking;
        d["EyebrowTracking"] = p.EyebrowTracking;

        return d;
    }

    // Building blocks, shared with the theme previews.

    public static FontFamily DisplayFont(ThemePalette p) => new(p.DisplayFont);

    public static IBrush Header(ThemePalette p)
    {
        var glass = GlassScale(p);
        return Vertical(WithAlpha(p.Surface, 0.94 * glass), WithAlpha(p.SurfaceDeep, 0.88 * glass));
    }

    public static IBrush AccentRule(ThemePalette p) =>
        Linear(new RelativePoint(0, 0, RelativeUnit.Relative), new RelativePoint(1, 0, RelativeUnit.Relative),
            (0, WithAlpha(p.Accent, 0)), (0.5, WithAlpha(p.Accent, 0.7)), (1, WithAlpha(p.Accent, 0)));

    public static IBrush AccentFill(ThemePalette p) => Vertical(p.AccentFillTop, p.AccentFillBottom);

    public static IBrush CardSheen(ThemePalette p) =>
        Vertical(Mix(p.Surface, p.SurfaceRaised, 0.5), Mix(p.SurfaceDeep, p.Surface, 0.4));

    public static IBrush BackdropGlow(Color color, double strength)
    {
        var brush = new RadialGradientBrush();
        brush.GradientStops.Add(new GradientStop(WithAlpha(color, Math.Min(1, 0.15 * strength)), 0));
        brush.GradientStops.Add(new GradientStop(WithAlpha(color, Math.Min(1, 0.05 * strength)), 0.45));
        brush.GradientStops.Add(new GradientStop(WithAlpha(color, 0), 1));
        return brush;
    }

    public static BoxShadows Glow(ThemePalette p, Color color, double y, double blur, double spread, double percent) =>
        new(new BoxShadow
        {
            OffsetY = y,
            Blur = blur,
            Spread = spread,
            Color = WithAlpha(color, Math.Min(1, percent / 100.0 * p.GlowStrength)),
        });

    public static Color WithAlpha(Color c, double alpha) =>
        new((byte)Math.Round(Math.Clamp(alpha, 0, 1) * 255), c.R, c.G, c.B);

    public static Color Mix(Color a, Color b, double t) =>
        new(255, Lerp(a.R, b.R, t), Lerp(a.G, b.G, t), Lerp(a.B, b.B, t));

    // See-through themes get lighter glass, so the blurred desktop shows through.
    private static double GlassScale(ThemePalette p) => p.WindowOpacity < 1 ? 0.75 : 1;

    private static byte Lerp(byte a, byte b, double t) => (byte)Math.Round(a + (b - a) * t);

    private static LinearGradientBrush Vertical(Color top, Color bottom) =>
        Linear(new RelativePoint(0, 0, RelativeUnit.Relative), new RelativePoint(0, 1, RelativeUnit.Relative), (0, top), (1, bottom));

    private static LinearGradientBrush Linear(RelativePoint start, RelativePoint end, params (double Offset, Color Color)[] stops)
    {
        var brush = new LinearGradientBrush { StartPoint = start, EndPoint = end };
        foreach (var (offset, color) in stops)
            brush.GradientStops.Add(new GradientStop(color, offset));
        return brush;
    }
}
