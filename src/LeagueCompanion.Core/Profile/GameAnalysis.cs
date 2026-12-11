using System.Globalization;
using LeagueCompanion.Lcu.Dtos;

namespace LeagueCompanion.Core.Profile;

public enum TimelineMetric
{
    Gold,
    CreepScore,
    Experience,
    Level,
}

/// <summary>One player's values at each timeline frame.</summary>
public sealed record ParticipantTimeline(
    IReadOnlyList<int> Gold,
    IReadOnlyList<int> CreepScore,
    IReadOnlyList<int> Experience,
    IReadOnlyList<int> Level)
{
    public IReadOnlyList<int> Values(TimelineMetric metric) => metric switch
    {
        TimelineMetric.Gold => Gold,
        TimelineMetric.CreepScore => CreepScore,
        TimelineMetric.Experience => Experience,
        _ => Level,
    };
}

public enum GameEventKind
{
    ChampionKill,
    Dragon,
    Baron,
    RiftHerald,
    Voidgrubs,
    Atakhan,
    Tower,
    Inhibitor,
    OtherMonster,
}

/// <param name="TeamId">The team that got it: the killer's team, or for a building the team that destroyed it.</param>
/// <param name="KillerId">Participant id; 0 when no champion got it.</param>
/// <param name="VictimId">Participant id for champion kills; 0 otherwise.</param>
/// <param name="Detail">"Hextech Dragon", "Bot outer tower", …; empty for champion kills.</param>
public sealed record GameEvent(
    TimeSpan At,
    GameEventKind Kind,
    int TeamId,
    int KillerId,
    int VictimId,
    IReadOnlyList<int> Assists,
    string Detail)
{
    public string TimeText => $"{(int)At.TotalMinutes}:{At.Seconds:00}";

    public bool IsObjective => Kind != GameEventKind.ChampionKill;
}

/// <param name="Minutes">The X of every frame, in minutes (0, 1, 2, …, then the end of the game).</param>
public sealed record TimelineData(
    IReadOnlyList<double> Minutes,
    IReadOnlyDictionary<int, ParticipantTimeline> ByParticipant,
    IReadOnlyList<GameEvent> Events)
{
    /// <summary>Team gold minus the other team's at each frame. Positive means <paramref name="teamPlayers"/> lead.</summary>
    public IReadOnlyList<int> GoldLead(IReadOnlyCollection<int> teamPlayers, IReadOnlyCollection<int> otherPlayers) =>
        Minutes.Select((_, i) => Sum(teamPlayers, i) - Sum(otherPlayers, i)).ToList();

    private int Sum(IEnumerable<int> participants, int frame) =>
        participants.Sum(p => ByParticipant.TryGetValue(p, out var t) && frame < t.Gold.Count ? t.Gold[frame] : 0);

    internal static TimelineData From(MatchTimeline timeline, IReadOnlyDictionary<int, int> teamOf)
    {
        var frames = (timeline.Frames ?? []).OrderBy(f => f.Timestamp).ToList();
        var minutes = frames.Select(f => f.Timestamp / 60_000.0).ToList();

        var byParticipant = teamOf.Keys.ToDictionary(id => id, id =>
        {
            var points = frames.Select(f => f.ParticipantFrames?.GetValueOrDefault(id.ToString(CultureInfo.InvariantCulture))).ToList();
            return new ParticipantTimeline(
                points.Select(p => p?.TotalGold ?? 0).ToList(),
                points.Select(p => (p?.MinionsKilled ?? 0) + (p?.JungleMinionsKilled ?? 0)).ToList(),
                points.Select(p => p?.Xp ?? 0).ToList(),
                points.Select(p => p?.Level ?? 0).ToList());
        });

        var events = frames.SelectMany(f => f.Events ?? [])
            .Select(e => ToEvent(e, teamOf))
            .OfType<GameEvent>()
            .OrderBy(e => e.At)
            .ToList();

        return new TimelineData(minutes, byParticipant, events);
    }

    private static GameEvent? ToEvent(TimelineEvent e, IReadOnlyDictionary<int, int> teamOf)
    {
        var at = TimeSpan.FromMilliseconds(e.Timestamp);
        var assists = e.AssistingParticipantIds ?? [];
        var killerTeam = teamOf.GetValueOrDefault(e.KillerId);

        switch (e.Type)
        {
            case "CHAMPION_KILL":
                // With no champion killer (an execute), credit the victim's enemies.
                var team = killerTeam != 0 ? killerTeam : Opposite(teamOf.GetValueOrDefault(e.VictimId));
                return new GameEvent(at, GameEventKind.ChampionKill, team, e.KillerId, e.VictimId, assists, "");

            case "ELITE_MONSTER_KILL":
                var (kind, detail) = Monster(e.MonsterType, e.MonsterSubType);
                return new GameEvent(at, kind, killerTeam != 0 ? killerTeam : e.TeamId, e.KillerId, 0, assists, detail);

            case "BUILDING_KILL":
                // TeamId is the team that lost the building.
                var isInhibitor = e.BuildingType == "INHIBITOR_BUILDING";
                return new GameEvent(at, isInhibitor ? GameEventKind.Inhibitor : GameEventKind.Tower, Opposite(e.TeamId),
                    e.KillerId, 0, assists, Building(e));

            default:
                return null;
        }
    }

    private static int Opposite(int teamId) => teamId switch { 100 => 200, 200 => 100, _ => 0 };

    private static (GameEventKind Kind, string Detail) Monster(string? type, string? subType) => type switch
    {
        "DRAGON" => (GameEventKind.Dragon, subType switch
        {
            "AIR_DRAGON" => "Cloud Drake",
            "FIRE_DRAGON" => "Infernal Drake",
            "WATER_DRAGON" => "Ocean Drake",
            "EARTH_DRAGON" => "Mountain Drake",
            "HEXTECH_DRAGON" => "Hextech Drake",
            "CHEMTECH_DRAGON" => "Chemtech Drake",
            "ELDER_DRAGON" => "Elder Dragon",
            _ => "Dragon",
        }),
        "BARON_NASHOR" => (GameEventKind.Baron, "Baron Nashor"),
        "RIFTHERALD" => (GameEventKind.RiftHerald, "Rift Herald"),
        "HORDE" => (GameEventKind.Voidgrubs, "Voidgrub"),
        "ATAKHAN" => (GameEventKind.Atakhan, "Atakhan"),
        _ => (GameEventKind.OtherMonster, Words(type)),
    };

    private static string Building(TimelineEvent e)
    {
        var lane = e.LaneType switch { "TOP_LANE" => "Top", "MID_LANE" => "Mid", "BOT_LANE" => "Bot", _ => "" };
        if (e.BuildingType == "INHIBITOR_BUILDING")
            return $"{lane} inhibitor".Trim();

        return e.TowerType switch
        {
            "NEXUS_TURRET" => "Nexus tower",
            "OUTER_TURRET" => $"{lane} outer tower",
            "INNER_TURRET" => $"{lane} inner tower",
            "BASE_TURRET" => $"{lane} inhibitor tower",
            _ => $"{lane} tower".Trim(),
        };
    }

    /// <summary>"SOME_THING" → "Some thing".</summary>
    private static string Words(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return "Monster";
        var text = value.Replace('_', ' ').ToLowerInvariant();
        return char.ToUpperInvariant(text[0]) + text[1..];
    }
}

public enum StatFormat
{
    Number,
    /// <summary>Seconds, shown as m:ss.</summary>
    Duration,
    /// <summary>1 or 0, shown as a check or nothing.</summary>
    YesNo,
}

/// <summary>One row of the stats table: a value per player, in scoreboard order.</summary>
/// <param name="HighlightLeader">Mark the best value. False where more isn't better (deaths) or it means nothing.</param>
public sealed record StatRow(string Section, string Name, IReadOnlyList<double> Values, StatFormat Format, bool HighlightLeader)
{
    /// <summary>Index of the player to highlight, or -1 (no highlight, or nobody above zero).</summary>
    public int LeaderIndex
    {
        get
        {
            if (!HighlightLeader || Values.Count == 0)
                return -1;
            var max = Values.Max();
            return max > 0 ? Values.ToList().IndexOf(max) : -1;
        }
    }

    public string FormatValue(double value) => Format switch
    {
        StatFormat.Duration => $"{(int)value / 60}:{(int)value % 60:00}",
        StatFormat.YesNo => value > 0 ? "✓" : "",
        _ => value.ToString("N0", CultureInfo.InvariantCulture),
    };

    internal static IReadOnlyList<StatRow> From(IReadOnlyList<MatchStats> players)
    {
        StatRow Row(string section, string name, Func<MatchStats, double> value, StatFormat format = StatFormat.Number, bool highlight = true) =>
            new(section, name, players.Select(value).ToList(), format, highlight);

        return
        [
            Row("Combat", "Kills", s => s.Kills),
            Row("Combat", "Deaths", s => s.Deaths, highlight: false),
            Row("Combat", "Assists", s => s.Assists),
            Row("Combat", "Largest killing spree", s => s.LargestKillingSpree),
            Row("Combat", "Largest multi-kill", s => s.LargestMultiKill),
            Row("Combat", "Double kills", s => s.DoubleKills),
            Row("Combat", "Triple kills", s => s.TripleKills),
            Row("Combat", "Quadra kills", s => s.QuadraKills),
            Row("Combat", "Penta kills", s => s.PentaKills),
            Row("Combat", "First blood", s => s.FirstBloodKill ? 1 : 0, StatFormat.YesNo, highlight: false),

            Row("Damage dealt", "To champions", s => s.TotalDamageDealtToChampions),
            Row("Damage dealt", "Physical to champions", s => s.PhysicalDamageDealtToChampions),
            Row("Damage dealt", "Magic to champions", s => s.MagicDamageDealtToChampions),
            Row("Damage dealt", "True to champions", s => s.TrueDamageDealtToChampions),
            Row("Damage dealt", "Total", s => s.TotalDamageDealt),
            Row("Damage dealt", "Largest critical strike", s => s.LargestCriticalStrike),
            Row("Damage dealt", "To turrets", s => s.DamageDealtToTurrets),
            Row("Damage dealt", "To objectives", s => s.DamageDealtToObjectives),

            Row("Damage taken & healing", "Damage taken", s => s.TotalDamageTaken),
            Row("Damage taken & healing", "Physical taken", s => s.PhysicalDamageTaken),
            Row("Damage taken & healing", "Magic taken", s => s.MagicalDamageTaken),
            Row("Damage taken & healing", "True taken", s => s.TrueDamageTaken),
            Row("Damage taken & healing", "Self-mitigated", s => s.DamageSelfMitigated),
            Row("Damage taken & healing", "Healing", s => s.TotalHeal),
            Row("Damage taken & healing", "Time crowd-controlling others", s => s.TimeCCingOthers, StatFormat.Duration),

            Row("Vision", "Vision score", s => s.VisionScore),
            Row("Vision", "Wards placed", s => s.WardsPlaced),
            Row("Vision", "Wards destroyed", s => s.WardsKilled),
            Row("Vision", "Control wards bought", s => s.VisionWardsBoughtInGame),

            Row("Income", "Gold earned", s => s.GoldEarned),
            Row("Income", "Gold spent", s => s.GoldSpent),
            Row("Income", "Minions killed", s => s.TotalMinionsKilled),
            Row("Income", "Jungle monsters killed", s => s.NeutralMinionsKilled),
            Row("Income", "Enemy jungle monsters", s => s.NeutralMinionsKilledEnemyJungle),

            Row("Objectives", "Towers destroyed", s => s.TurretKills),
            Row("Objectives", "Inhibitors destroyed", s => s.InhibitorKills),
        ];
    }
}
