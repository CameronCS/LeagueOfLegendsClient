using Avalonia.Media;

namespace LeagueCompanion.App.Theming;

/// <summary>The built-in themes.</summary>
public static class ThemeCatalog
{
    private const string Fonts = "avares://LeagueCompanion.App/Assets/Fonts";

    public static ThemePalette HextechNoir { get; } = new()
    {
        Id = "hextech-noir",
        Name = "Hextech Noir",
        Tagline = "Black glass, live gold, electric cyan.",
        Motion = ThemeMotion.Sharp,
        Backdrop = BackdropStyle.HexGrid,

        Ink = C("#05080D"),
        SurfaceDeep = C("#0A0F17"),
        Surface = C("#0D141E"),
        SurfaceRaised = C("#121B28"),
        SurfaceHover = C("#1A2536"),
        Hairline = C("#1C2A3A"),
        EdgeHover = C("#2E4560"),
        EdgeStrong = C("#3E5A78"),

        Text = C("#EAF2F8"),
        TextSoft = C("#BFD0DE"),
        Muted = C("#8AA0B4"),
        Dim = C("#66809A"),
        Faint = C("#50657B"),

        Accent = C("#C8AA6E"),
        AccentDeep = C("#785A28"),
        AccentFillTop = C("#F0D394"),
        AccentFillBottom = C("#B8904A"),
        AccentFillHoverTop = C("#FBE3AE"),
        AccentFillHoverBottom = C("#CBA35A"),
        AccentPressed = C("#9C7A3C"),
        OnAccent = C("#140E03"),
        Energy = C("#0AC8E8"),

        Azure = C("#3FA9F5"),
        Crimson = C("#E84057"),
        Jade = C("#2FD08A"),

        GlowA = C("#C8AA6E"),
        GlowB = C("#0AC8E8"),
        GlowStrength = 1.0,
        WindowOpacity = 1,

        ControlRadius = 3,
        CardRadius = 4,
        OverlayRadius = 6,

        DisplayFont = $"{Fonts}/ChakraPetch#Chakra Petch",
        DisplayWeight = FontWeight.Bold,
        EyebrowWeight = FontWeight.SemiBold,
        DisplayTracking = 0.4,
        TitleTracking = 0.2,
        EyebrowTracking = 2.6,
    };

    public static ThemePalette ObsidianLuxe { get; } = new()
    {
        Id = "obsidian-luxe",
        Name = "Obsidian Luxe",
        Tagline = "Warm black, metallic gold, cinematic calm.",
        Motion = ThemeMotion.Elegant,
        Backdrop = BackdropStyle.FilmGrain,

        Ink = C("#0A0908"),
        SurfaceDeep = C("#100E0C"),
        Surface = C("#15120F"),
        SurfaceRaised = C("#1C1814"),
        SurfaceHover = C("#26201A"),
        Hairline = C("#2A241D"),
        EdgeHover = C("#463B2E"),
        EdgeStrong = C("#5A4C3B"),

        Text = C("#F3EDE4"),
        TextSoft = C("#D2C8B8"),
        Muted = C("#A0937F"),
        Dim = C("#7D705E"),
        Faint = C("#645949"),

        Accent = C("#D9B26A"),
        AccentDeep = C("#8A6A32"),
        AccentFillTop = C("#F0D08E"),
        AccentFillBottom = C("#C39A4E"),
        AccentFillHoverTop = C("#F8DDA6"),
        AccentFillHoverBottom = C("#D4AA5E"),
        AccentPressed = C("#A9823E"),
        OnAccent = C("#1A1206"),
        Energy = C("#F1E3C6"),

        Azure = C("#6FA8DC"),
        Crimson = C("#D2564B"),
        Jade = C("#6DBE7F"),

        GlowA = C("#D9B26A"),
        GlowB = C("#7A4A1E"),
        GlowStrength = 0.8,
        WindowOpacity = 1,

        ControlRadius = 2,
        CardRadius = 2,
        OverlayRadius = 4,

        DisplayFont = $"{Fonts}/Marcellus#Marcellus",
        DisplayWeight = FontWeight.Normal,
        EyebrowWeight = FontWeight.Normal,
        DisplayTracking = 1.6,
        TitleTracking = 0.6,
        EyebrowTracking = 3.6,
    };

    public static ThemePalette NeonRift { get; } = new()
    {
        Id = "neon-rift",
        Name = "Neon Rift",
        Tagline = "Violet dark, magenta and cyan neon, loud.",
        Motion = ThemeMotion.Bouncy,
        Backdrop = BackdropStyle.NeonFloor,

        Ink = C("#07040F"),
        SurfaceDeep = C("#0C0818"),
        Surface = C("#110B21"),
        SurfaceRaised = C("#18102E"),
        SurfaceHover = C("#22173F"),
        Hairline = C("#2A1D48"),
        EdgeHover = C("#4A3378"),
        EdgeStrong = C("#5E4596"),

        Text = C("#F4EEFF"),
        TextSoft = C("#CFC3EC"),
        Muted = C("#9C8DC4"),
        Dim = C("#7A6BA3"),
        Faint = C("#63568A"),

        Accent = C("#FF2E9A"),
        AccentDeep = C("#8A1452"),
        AccentFillTop = C("#FF5CB4"),
        AccentFillBottom = C("#E0207F"),
        AccentFillHoverTop = C("#FF85C8"),
        AccentFillHoverBottom = C("#F03A92"),
        AccentPressed = C("#B8186A"),
        OnAccent = C("#16000C"),
        Energy = C("#00E5FF"),

        Azure = C("#00C2FF"),
        Crimson = C("#FF3D6E"),
        Jade = C("#39FF9F"),

        GlowA = C("#FF2E9A"),
        GlowB = C("#00E5FF"),
        GlowStrength = 1.5,
        WindowOpacity = 1,

        ControlRadius = 6,
        CardRadius = 8,
        OverlayRadius = 10,

        DisplayFont = $"{Fonts}/Audiowide#Audiowide",
        DisplayWeight = FontWeight.Normal,
        EyebrowWeight = FontWeight.Normal,
        DisplayTracking = 0.6,
        TitleTracking = 0.3,
        EyebrowTracking = 2.6,
    };

    public static ThemePalette FrostCrystal { get; } = new()
    {
        Id = "frost-crystal",
        Name = "Frost Crystal",
        Tagline = "Frosted glass, ice-blue light, soft bloom.",
        Motion = ThemeMotion.Fluid,
        Backdrop = BackdropStyle.Aurora,

        Ink = C("#070D16"),
        SurfaceDeep = C("#0B1422"),
        Surface = C("#101C2D"),
        SurfaceRaised = C("#16263A"),
        SurfaceHover = C("#1F3350"),
        Hairline = C("#23364F"),
        EdgeHover = C("#3A5878"),
        EdgeStrong = C("#4F7396"),

        Text = C("#F2F8FF"),
        TextSoft = C("#CCE0F2"),
        Muted = C("#93B0CC"),
        Dim = C("#7192B2"),
        Faint = C("#5A7896"),

        Accent = C("#8FD8FF"),
        AccentDeep = C("#3A7FA8"),
        AccentFillTop = C("#C8EEFF"),
        AccentFillBottom = C("#7CC8F2"),
        AccentFillHoverTop = C("#DDF5FF"),
        AccentFillHoverBottom = C("#94D6FA"),
        AccentPressed = C("#5FB0E0"),
        OnAccent = C("#06182A"),
        Energy = C("#E8F4FF"),

        Azure = C("#6CB8FF"),
        Crimson = C("#FF6B81"),
        Jade = C("#5EE6B5"),

        GlowA = C("#8FD8FF"),
        GlowB = C("#B9A6FF"),
        GlowStrength = 1.3,
        WindowOpacity = 0.78,

        ControlRadius = 10,
        CardRadius = 16,
        OverlayRadius = 20,

        DisplayFont = $"{Fonts}/Poppins#Poppins",
        DisplayWeight = FontWeight.SemiBold,
        EyebrowWeight = FontWeight.Medium,
        DisplayTracking = -0.8,
        TitleTracking = -0.3,
        EyebrowTracking = 2.2,
    };

    public static IReadOnlyList<ThemePalette> All { get; } = [HextechNoir, ObsidianLuxe, NeonRift, FrostCrystal];

    public static ThemePalette Default => HextechNoir;

    /// <summary>The theme with this id, or the default for null or an unknown id (e.g. one from a newer version).</summary>
    public static ThemePalette Find(string? id) => All.FirstOrDefault(t => t.Id == id) ?? Default;

    private static Color C(string hex) => Color.Parse(hex);
}
