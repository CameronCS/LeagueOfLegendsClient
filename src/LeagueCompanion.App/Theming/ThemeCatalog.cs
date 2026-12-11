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

    public static ThemePalette EmberForge { get; } = new()
    {
        Id = "ember-forge",
        Name = "Ember Forge",
        Tagline = "Charred steel, molten orange, rising sparks.",
        Motion = ThemeMotion.Sharp,
        Backdrop = BackdropStyle.Embers,

        Ink = C("#0B0605"),
        SurfaceDeep = C("#120A08"),
        Surface = C("#180E0B"),
        SurfaceRaised = C("#201310"),
        SurfaceHover = C("#2D1B15"),
        Hairline = C("#33211A"),
        EdgeHover = C("#573527"),
        EdgeStrong = C("#744833"),

        Text = C("#FBEFE8"),
        TextSoft = C("#E3CABC"),
        Muted = C("#B08F7E"),
        Dim = C("#8D6D5D"),
        Faint = C("#715548"),

        Accent = C("#FF7A2F"),
        AccentDeep = C("#8F3A0E"),
        AccentFillTop = C("#FFA766"),
        AccentFillBottom = C("#E5601A"),
        AccentFillHoverTop = C("#FFBD8A"),
        AccentFillHoverBottom = C("#F5752F"),
        AccentPressed = C("#B84A12"),
        OnAccent = C("#1C0A02"),
        Energy = C("#FFC857"),

        Azure = C("#5BA8E8"),
        Crimson = C("#F0455A"),
        Jade = C("#4CC98A"),

        GlowA = C("#FF7A2F"),
        GlowB = C("#FFC857"),
        GlowStrength = 1.2,
        WindowOpacity = 1,

        ControlRadius = 3,
        CardRadius = 4,
        OverlayRadius = 6,

        DisplayFont = $"{Fonts}/ChakraPetch#Chakra Petch",
        DisplayWeight = FontWeight.Bold,
        EyebrowWeight = FontWeight.SemiBold,
        DisplayTracking = 0.5,
        TitleTracking = 0.2,
        EyebrowTracking = 2.8,
    };

    public static ThemePalette VerdantGrove { get; } = new()
    {
        Id = "verdant-grove",
        Name = "Verdant Grove",
        Tagline = "Deep forest, emerald light, drifting pollen.",
        Motion = ThemeMotion.Fluid,
        Backdrop = BackdropStyle.Aurora,

        Ink = C("#050C08"),
        SurfaceDeep = C("#09130D"),
        Surface = C("#0D1B13"),
        SurfaceRaised = C("#12251A"),
        SurfaceHover = C("#1A3425"),
        Hairline = C("#1E3A2A"),
        EdgeHover = C("#33604A"),
        EdgeStrong = C("#46805F"),

        Text = C("#EEF9F2"),
        TextSoft = C("#C4E0CF"),
        Muted = C("#8DB09B"),
        Dim = C("#6C9279"),
        Faint = C("#547460"),

        Accent = C("#4FE39A"),
        AccentDeep = C("#1E7A4B"),
        AccentFillTop = C("#8DF2BE"),
        AccentFillBottom = C("#2FC47C"),
        AccentFillHoverTop = C("#AEF7D0"),
        AccentFillHoverBottom = C("#47D68E"),
        AccentPressed = C("#24995F"),
        OnAccent = C("#02150B"),
        Energy = C("#D8F56A"),

        Azure = C("#4FB3F0"),
        Crimson = C("#F0546A"),
        Jade = C("#4FE39A"),

        GlowA = C("#4FE39A"),
        GlowB = C("#D8F56A"),
        GlowStrength = 1.1,
        WindowOpacity = 1,

        ControlRadius = 8,
        CardRadius = 12,
        OverlayRadius = 16,

        DisplayFont = $"{Fonts}/Poppins#Poppins",
        DisplayWeight = FontWeight.SemiBold,
        EyebrowWeight = FontWeight.Medium,
        DisplayTracking = -0.5,
        TitleTracking = -0.2,
        EyebrowTracking = 2.2,
    };

    public static ThemePalette SakuraDusk { get; } = new()
    {
        Id = "sakura-dusk",
        Name = "Sakura Dusk",
        Tagline = "Plum twilight, soft blossom pink, quiet drift.",
        Motion = ThemeMotion.Elegant,
        Backdrop = BackdropStyle.Petals,

        Ink = C("#0C060B"),
        SurfaceDeep = C("#140A12"),
        Surface = C("#1B0F18"),
        SurfaceRaised = C("#241521"),
        SurfaceHover = C("#321E2D"),
        Hairline = C("#382233"),
        EdgeHover = C("#5C3A52"),
        EdgeStrong = C("#7A4E6D"),

        Text = C("#FFF0F6"),
        TextSoft = C("#EBCBDB"),
        Muted = C("#BC93A9"),
        Dim = C("#997089"),
        Faint = C("#7A576B"),

        Accent = C("#FF9EC4"),
        AccentDeep = C("#A84A76"),
        AccentFillTop = C("#FFC4DB"),
        AccentFillBottom = C("#F27CAB"),
        AccentFillHoverTop = C("#FFD6E6"),
        AccentFillHoverBottom = C("#FA92BB"),
        AccentPressed = C("#CC5F8C"),
        OnAccent = C("#240812"),
        Energy = C("#FFE3B8"),

        Azure = C("#7DB2F0"),
        Crimson = C("#F0506E"),
        Jade = C("#79D9AA"),

        GlowA = C("#FF9EC4"),
        GlowB = C("#B9A0FF"),
        GlowStrength = 1.0,
        WindowOpacity = 1,

        ControlRadius = 8,
        CardRadius = 12,
        OverlayRadius = 16,

        DisplayFont = $"{Fonts}/Marcellus#Marcellus",
        DisplayWeight = FontWeight.Normal,
        EyebrowWeight = FontWeight.Normal,
        DisplayTracking = 1.4,
        TitleTracking = 0.5,
        EyebrowTracking = 3.4,
    };

    public static ThemePalette AbyssalTide { get; } = new()
    {
        Id = "abyssal-tide",
        Name = "Abyssal Tide",
        Tagline = "Deep-sea teal, bioluminescent glow, slow currents.",
        Motion = ThemeMotion.Fluid,
        Backdrop = BackdropStyle.HexGrid,

        Ink = C("#030A0D"),
        SurfaceDeep = C("#071218"),
        Surface = C("#0A1A22"),
        SurfaceRaised = C("#0F252F"),
        SurfaceHover = C("#16343F"),
        Hairline = C("#193A47"),
        EdgeHover = C("#2A5E70"),
        EdgeStrong = C("#3A7C91"),

        Text = C("#E9FAFC"),
        TextSoft = C("#BDE3EA"),
        Muted = C("#85B2BD"),
        Dim = C("#648F9B"),
        Faint = C("#4D7480"),

        Accent = C("#2DE0D0"),
        AccentDeep = C("#128078"),
        AccentFillTop = C("#7AF0E4"),
        AccentFillBottom = C("#1FC0B2"),
        AccentFillHoverTop = C("#A2F5EC"),
        AccentFillHoverBottom = C("#35D4C5"),
        AccentPressed = C("#17978C"),
        OnAccent = C("#021412"),
        Energy = C("#7C9CFF"),

        Azure = C("#4DA8FF"),
        Crimson = C("#FF5A72"),
        Jade = C("#3DE0A0"),

        GlowA = C("#2DE0D0"),
        GlowB = C("#7C9CFF"),
        GlowStrength = 1.2,
        WindowOpacity = 1,

        ControlRadius = 6,
        CardRadius = 8,
        OverlayRadius = 12,

        DisplayFont = $"{Fonts}/Audiowide#Audiowide",
        DisplayWeight = FontWeight.Normal,
        EyebrowWeight = FontWeight.Normal,
        DisplayTracking = 0.5,
        TitleTracking = 0.3,
        EyebrowTracking = 2.4,
    };

    public static ThemePalette Graphite { get; } = new()
    {
        Id = "graphite",
        Name = "Graphite",
        Tagline = "Plain neutral grey, steel blue. No animation.",
        Motion = ThemeMotion.Sharp,
        Backdrop = BackdropStyle.None,

        Ink = C("#0C0D0F"),
        SurfaceDeep = C("#121316"),
        Surface = C("#17191D"),
        SurfaceRaised = C("#1E2126"),
        SurfaceHover = C("#292D34"),
        Hairline = C("#2B2F36"),
        EdgeHover = C("#454B55"),
        EdgeStrong = C("#5A616D"),

        Text = C("#F0F2F5"),
        TextSoft = C("#CDD2D9"),
        Muted = C("#9AA1AC"),
        Dim = C("#7A818C"),
        Faint = C("#5F6671"),

        Accent = C("#7FA6D6"),
        AccentDeep = C("#3F6794"),
        AccentFillTop = C("#A8C5E8"),
        AccentFillBottom = C("#6A93C4"),
        AccentFillHoverTop = C("#BDD4EF"),
        AccentFillHoverBottom = C("#7FA6D6"),
        AccentPressed = C("#547DAD"),
        OnAccent = C("#0A1522"),
        Energy = C("#D6DCE6"),

        Azure = C("#5BA3EA"),
        Crimson = C("#E8566A"),
        Jade = C("#4CC48C"),

        GlowA = C("#7FA6D6"),
        GlowB = C("#7FA6D6"),
        GlowStrength = 0.4,
        WindowOpacity = 1,

        ControlRadius = 4,
        CardRadius = 6,
        OverlayRadius = 8,

        DisplayFont = $"{Fonts}/Poppins#Poppins",
        DisplayWeight = FontWeight.SemiBold,
        EyebrowWeight = FontWeight.Medium,
        DisplayTracking = -0.4,
        TitleTracking = -0.2,
        EyebrowTracking = 2.0,
    };

    public static ThemePalette Midnight { get; } = new()
    {
        Id = "midnight",
        Name = "Midnight",
        Tagline = "Flat navy, clean gold. No animation.",
        Motion = ThemeMotion.Elegant,
        Backdrop = BackdropStyle.None,

        Ink = C("#060912"),
        SurfaceDeep = C("#0A0F1C"),
        Surface = C("#0F1626"),
        SurfaceRaised = C("#151E33"),
        SurfaceHover = C("#1E2A45"),
        Hairline = C("#212D49"),
        EdgeHover = C("#36476F"),
        EdgeStrong = C("#4A5E8C"),

        Text = C("#EDF1FA"),
        TextSoft = C("#C5CEE3"),
        Muted = C("#8F9CBA"),
        Dim = C("#6F7C9C"),
        Faint = C("#566280"),

        Accent = C("#E6C16A"),
        AccentDeep = C("#8A6E26"),
        AccentFillTop = C("#F4D890"),
        AccentFillBottom = C("#D1A94A"),
        AccentFillHoverTop = C("#F9E3AB"),
        AccentFillHoverBottom = C("#E0B95A"),
        AccentPressed = C("#B08B34"),
        OnAccent = C("#171103"),
        Energy = C("#9DB4F0"),

        Azure = C("#5C9DF2"),
        Crimson = C("#EC5A6C"),
        Jade = C("#4FCB92"),

        GlowA = C("#E6C16A"),
        GlowB = C("#9DB4F0"),
        GlowStrength = 0.4,
        WindowOpacity = 1,

        ControlRadius = 4,
        CardRadius = 6,
        OverlayRadius = 8,

        DisplayFont = $"{Fonts}/Marcellus#Marcellus",
        DisplayWeight = FontWeight.Normal,
        EyebrowWeight = FontWeight.Normal,
        DisplayTracking = 1.2,
        TitleTracking = 0.4,
        EyebrowTracking = 3.0,
    };

    public static ThemePalette CherryBlossom { get; } = new()
    {
        Id = "cherry-blossom",
        Name = "Cherry Blossom",
        Tagline = "Blush and white petals on warm rosewood.",
        Motion = ThemeMotion.Fluid,
        Backdrop = BackdropStyle.Petals,

        Ink = C("#120A0B"),
        SurfaceDeep = C("#1A0F11"),
        Surface = C("#221416"),
        SurfaceRaised = C("#2B191C"),
        SurfaceHover = C("#3A2226"),
        Hairline = C("#432A2E"),
        EdgeHover = C("#6B4048"),
        EdgeStrong = C("#8A5560"),

        Text = C("#FFF5F5"),
        TextSoft = C("#F2D6D9"),
        Muted = C("#C79DA3"),
        Dim = C("#A27B82"),
        Faint = C("#82616A"),

        Accent = C("#FFB7C5"),
        AccentDeep = C("#B8566E"),
        AccentFillTop = C("#FFD3DC"),
        AccentFillBottom = C("#F593A9"),
        AccentFillHoverTop = C("#FFE2E8"),
        AccentFillHoverBottom = C("#FFA8BA"),
        AccentPressed = C("#D4728A"),
        OnAccent = C("#2A0A14"),
        Energy = C("#FFFFFF"),

        Azure = C("#86B6F0"),
        Crimson = C("#F25A74"),
        Jade = C("#86DDB0"),

        GlowA = C("#FFB7C5"),
        GlowB = C("#FFF0F3"),
        GlowStrength = 1.2,
        WindowOpacity = 1,

        ControlRadius = 10,
        CardRadius = 14,
        OverlayRadius = 18,

        DisplayFont = $"{Fonts}/Poppins#Poppins",
        DisplayWeight = FontWeight.Medium,
        EyebrowWeight = FontWeight.Medium,
        DisplayTracking = -0.3,
        TitleTracking = -0.1,
        EyebrowTracking = 2.4,
    };

    public static ThemePalette Crimson { get; } = Basic(
        "crimson", "Crimson", "Flat black and red. No animation.", ThemeMotion.Sharp, "Chakra Petch",
        ink: "#0E0707", deep: "#150A0A", surface: "#1B0E0E", raised: "#241414", hover: "#331D1D", hairline: "#392222",
        edgeHover: "#5C3434", edgeStrong: "#7A4545",
        text: "#F8EEEE", soft: "#E0C8C8", muted: "#B09494", dim: "#8D7070", faint: "#715858",
        accent: "#E5484D", deepAccent: "#8F1D22", fillTop: "#F27A7E", fillBottom: "#D13A40", onAccent: "#1F0405", energy: "#FFB4A8");

    public static ThemePalette Forest { get; } = Basic(
        "forest", "Forest", "Flat dark green. No animation.", ThemeMotion.Elegant, "Poppins",
        ink: "#060A07", deep: "#0A100C", surface: "#0F1711", raised: "#151F18", hover: "#1E2C23", hairline: "#223228",
        edgeHover: "#37503F", edgeStrong: "#4A6B54",
        text: "#EEF5F0", soft: "#C8D9CD", muted: "#93AA99", dim: "#728A78", faint: "#586E5E",
        accent: "#5FBF85", deepAccent: "#27704A", fillTop: "#8ED8AC", fillBottom: "#48A870", onAccent: "#04140A", energy: "#C9E8A0");

    public static ThemePalette Violet { get; } = Basic(
        "violet", "Violet", "Flat deep purple. No animation.", ThemeMotion.Fluid, "Poppins",
        ink: "#09060F", deep: "#0F0A18", surface: "#150F21", raised: "#1D152C", hover: "#291E3E", hairline: "#2E2247",
        edgeHover: "#483670", edgeStrong: "#5E4A8C",
        text: "#F3EFFB", soft: "#D3C9EA", muted: "#A396C4", dim: "#8176A3", faint: "#645A84",
        accent: "#A98BFF", deepAccent: "#5B3FB5", fillTop: "#C7B4FF", fillBottom: "#8F6EF2", onAccent: "#120833", energy: "#E0D4FF");

    public static ThemePalette Amber { get; } = Basic(
        "amber", "Amber", "Flat warm charcoal and amber. No animation.", ThemeMotion.Sharp, "Chakra Petch",
        ink: "#0C0A07", deep: "#13100B", surface: "#191510", raised: "#221C15", hover: "#2F271D", hairline: "#352C21",
        edgeHover: "#58493A", edgeStrong: "#74614A",
        text: "#F8F2E8", soft: "#E0D5C0", muted: "#B0A28A", dim: "#8D806B", faint: "#716654",
        accent: "#F2A93B", deepAccent: "#8F5C0E", fillTop: "#F8C575", fillBottom: "#DC8F1F", onAccent: "#1D1002", energy: "#FFE08A");

    public static IReadOnlyList<ThemePalette> All { get; } =
    [
        Graphite, Midnight, Crimson, Forest, Violet, Amber,
        HextechNoir, ObsidianLuxe, NeonRift, FrostCrystal, EmberForge, VerdantGrove, SakuraDusk, CherryBlossom, AbyssalTide,
    ];

    /// <summary>A flat, unanimated theme from its colours; the rest is shared across the basics.</summary>
    private static ThemePalette Basic(string id, string name, string tagline, ThemeMotion motion, string font,
        string ink, string deep, string surface, string raised, string hover, string hairline, string edgeHover, string edgeStrong,
        string text, string soft, string muted, string dim, string faint,
        string accent, string deepAccent, string fillTop, string fillBottom, string onAccent, string energy) => new()
    {
        Id = id,
        Name = name,
        Tagline = tagline,
        Motion = motion,
        Backdrop = BackdropStyle.None,

        Ink = C(ink),
        SurfaceDeep = C(deep),
        Surface = C(surface),
        SurfaceRaised = C(raised),
        SurfaceHover = C(hover),
        Hairline = C(hairline),
        EdgeHover = C(edgeHover),
        EdgeStrong = C(edgeStrong),

        Text = C(text),
        TextSoft = C(soft),
        Muted = C(muted),
        Dim = C(dim),
        Faint = C(faint),

        Accent = C(accent),
        AccentDeep = C(deepAccent),
        AccentFillTop = C(fillTop),
        AccentFillBottom = C(fillBottom),
        AccentFillHoverTop = Lighten(C(fillTop)),
        AccentFillHoverBottom = Lighten(C(fillBottom)),
        AccentPressed = C(deepAccent),
        OnAccent = C(onAccent),
        Energy = C(energy),

        Azure = C("#5BA3EA"),
        Crimson = C("#E8566A"),
        Jade = C("#4CC48C"),

        GlowA = C(accent),
        GlowB = C(accent),
        GlowStrength = 0.4,
        WindowOpacity = 1,

        ControlRadius = 4,
        CardRadius = 6,
        OverlayRadius = 8,

        DisplayFont = $"{Fonts}/{font.Replace(" ", "")}#{font}",
        DisplayWeight = font == "Poppins" ? FontWeight.SemiBold : FontWeight.Bold,
        EyebrowWeight = FontWeight.Medium,
        DisplayTracking = font == "Poppins" ? -0.4 : 0.4,
        TitleTracking = font == "Poppins" ? -0.2 : 0.2,
        EyebrowTracking = 2.4,
    };

    private static Color Lighten(Color c) => Color.FromRgb(
        (byte)(c.R + (255 - c.R) * 0.2), (byte)(c.G + (255 - c.G) * 0.2), (byte)(c.B + (255 - c.B) * 0.2));

    public static ThemePalette Default => HextechNoir;

    /// <summary>The theme with this id, or the default for null or an unknown id (e.g. one from a newer version).</summary>
    public static ThemePalette Find(string? id) => All.FirstOrDefault(t => t.Id == id) ?? Default;

    private static Color C(string hex) => Color.Parse(hex);
}
