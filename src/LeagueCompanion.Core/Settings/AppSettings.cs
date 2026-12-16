using System.Text.Json.Serialization;
using LeagueCompanion.Lcu;

namespace LeagueCompanion.Core.Settings;

/// <summary>
/// Per-user settings. Immutable: change them through <see cref="ISettingsStore.Update"/> with a
/// <c>with</c> expression. Defaults apply to any property missing from the file, so adding a setting
/// never breaks an existing settings.json.
/// </summary>
public sealed record AppSettings
{
    public string LockfilePath { get; init; } = LcuOptions.DefaultLockfilePath;

    /// <summary>Accept ready checks automatically as soon as they pop.</summary>
    public bool AutoAcceptReadyCheck { get; init; }

    /// <summary>Start League (through the Riot Client and its sign-in) when this app opens.</summary>
    public bool LaunchLeagueOnStart { get; init; } = true;

    /// <summary>Check for new versions and download them in the background.</summary>
    public bool AutoUpdate { get; init; } = true;

    /// <summary>What to ban and pick automatically in champ select.</summary>
    public DraftPlan DraftPlan { get; init; } = new();

    /// <summary>Id of the chosen UI theme, or null for the default.</summary>
    public string? Theme { get; init; }

    /// <summary>Animate the theme's background. Off shows a still frame.</summary>
    public bool AnimatedBackground { get; init; } = true;

    /// <summary>How big the interface is drawn: 1 is normal, 0.75 to 1.5 are allowed.</summary>
    public double UiScale { get; init; } = 1.0;

    /// <summary>Which interface sounds play.</summary>
    public SoundLevel Sounds { get; init; } = SoundLevel.Full;

    /// <summary>Volume of interface sounds, 0 to 1.</summary>
    public double SoundVolume { get; init; } = 0.6;
}

/// <summary>How much the app plays sounds.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SoundLevel>))]
public enum SoundLevel
{
    /// <summary>Everything: hovers and clicks as well as big moments.</summary>
    Full,

    /// <summary>Only big moments: match found, lock-in, game start, messages...</summary>
    Moments,

    /// <summary>No sounds at all.</summary>
    Off,
}

/// <summary>
/// A pre-planned champ select: one ban and up to three picks in priority order. When enabled, the
/// autopilot bans and locks for you on your turn, so you can queue and step away.
/// </summary>
public sealed record DraftPlan
{
    /// <summary>Autopilot: declare and lock in your picks.</summary>
    public bool Enabled { get; init; }

    /// <summary>Auto ban: ban the planned champion on your ban turn. Independent of <see cref="Enabled"/>.</summary>
    public bool AutoBan { get; init; } = true;

    /// <summary>Champion to ban, or 0 for none.</summary>
    public int BanChampionId { get; init; }

    /// <summary>Picks in priority order; 0 marks an empty slot.</summary>
    public IReadOnlyList<int> PickChampionIds { get; init; } = [];

    /// <summary>
    /// Plans for particular roles, keyed by the <c>Position</c> name ("Top", "Jungle", "Middle", "Bottom", "Utility").
    /// When you're assigned a role with picks here, that plan is used instead of the one above, so being filled
    /// into a lane you don't play doesn't lock in your support main.
    /// </summary>
    public IReadOnlyDictionary<string, RolePlan> Roles { get; init; } = new Dictionary<string, RolePlan>();

    /// <summary>
    /// The plan to follow when assigned <paramref name="position"/>: that role's own ban and picks, each falling back
    /// to the general plan when the role has none. A role with only a ban (no picks) still bans.
    /// </summary>
    public DraftPlan ForRole(string? position)
    {
        if (position is null || !Roles.TryGetValue(position, out var role))
            return this;

        var hasPicks = role.PickChampionIds.Any(id => id > 0);
        if (!hasPicks && role.BanChampionId <= 0)
            return this;

        return this with
        {
            BanChampionId = role.BanChampionId > 0 ? role.BanChampionId : BanChampionId,
            PickChampionIds = hasPicks ? role.PickChampionIds : PickChampionIds,
        };
    }
}

/// <summary>A ban and prioritized picks for one role.</summary>
public sealed record RolePlan
{
    public int BanChampionId { get; init; }

    public IReadOnlyList<int> PickChampionIds { get; init; } = [];
}
