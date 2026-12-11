namespace LeagueCompanion.Lcu.Dtos;

// Shapes confirmed against a live client (2026-11-09). All three endpoints work for any player's puuid.

/// <summary><c>GET /lol-ranked/v1/ranked-stats/{puuid}</c>. Only the per-queue entries are used.</summary>
public sealed record RankedStats
{
    public List<RankedQueueStats>? Queues { get; init; }
}

public sealed record RankedQueueStats
{
    /// <summary>"RANKED_SOLO_5x5", "RANKED_FLEX_SR", "RANKED_TFT", …</summary>
    public string? QueueType { get; init; }

    /// <summary>"GOLD" etc.; empty when unranked.</summary>
    public string? Tier { get; init; }

    /// <summary>"I"–"IV"; "NA" when unranked or for apex tiers.</summary>
    public string? Division { get; init; }

    public int LeaguePoints { get; init; }

    public int Wins { get; init; }

    public int Losses { get; init; }

    public bool IsProvisional { get; init; }

    public int ProvisionalGamesRemaining { get; init; }
}

/// <summary><c>GET /lol-game-queues/v1/queues/{id}</c>, e.g. 3100 = { "SR Blind Pick Custom", category "Custom" }.</summary>
public sealed record QueueDto
{
    public string? Name { get; init; }

    /// <summary>"Draft Pick" for 400, where Name is just "Normal".</summary>
    public string? Description { get; init; }

    /// <summary>"PvP", "Custom", …</summary>
    public string? Category { get; init; }

    public string? GameMode { get; init; }
}

/// <summary>One entry of <c>GET /lol-champion-mastery/v1/{puuid}/champion-mastery</c>.</summary>
public sealed record ChampionMasteryDto
{
    public int ChampionId { get; init; }

    public int ChampionLevel { get; init; }

    public long ChampionPoints { get; init; }

    /// <summary>Unix milliseconds.</summary>
    public long LastPlayTime { get; init; }
}

/// <summary>
/// <c>GET /lol-match-history/v1/products/lol/{puuid}/matches</c>. Each game only carries the requested
/// player's own participant row (one entry in each list), not all ten.
/// </summary>
public sealed record MatchHistory
{
    public MatchHistoryPage? Games { get; init; }
}

public sealed record MatchHistoryPage
{
    public List<MatchDto>? Games { get; init; }
}

/// <summary>
/// A game. From the match list it has only the requested player's row; from
/// <c>GET /lol-match-history/v1/games/{gameId}</c> it has all ten players, with Riot IDs, and both teams.
/// </summary>
public sealed record MatchDto
{
    public long GameId { get; init; }

    /// <summary>Unix milliseconds.</summary>
    public long GameCreation { get; init; }

    /// <summary>Seconds.</summary>
    public int GameDuration { get; init; }

    public int QueueId { get; init; }

    public string? GameMode { get; init; }

    public List<MatchParticipantIdentity>? ParticipantIdentities { get; init; }

    public List<MatchParticipant>? Participants { get; init; }

    /// <summary>Only in the full game.</summary>
    public List<MatchTeam>? Teams { get; init; }
}

public sealed record MatchTeam
{
    /// <summary>100 (blue) or 200 (red).</summary>
    public int TeamId { get; init; }

    /// <summary>"Win" or "Fail".</summary>
    public string? Win { get; init; }

    public List<MatchBan>? Bans { get; init; }

    public int TowerKills { get; init; }

    public int InhibitorKills { get; init; }

    public int DragonKills { get; init; }

    public int BaronKills { get; init; }

    /// <summary>Voidgrubs.</summary>
    public int HordeKills { get; init; }

    public int RiftHeraldKills { get; init; }
}

public sealed record MatchBan
{
    public int ChampionId { get; init; }

    public int PickTurn { get; init; }
}

public sealed record MatchParticipantIdentity
{
    public int ParticipantId { get; init; }

    public MatchPlayer? Player { get; init; }
}

public sealed record MatchPlayer
{
    public string? Puuid { get; init; }

    public string? GameName { get; init; }

    public string? TagLine { get; init; }
}

public sealed record MatchParticipant
{
    public int ParticipantId { get; init; }

    public int ChampionId { get; init; }

    public int TeamId { get; init; }

    public long Spell1Id { get; init; }

    public long Spell2Id { get; init; }

    public MatchStats? Stats { get; init; }
}

public sealed record MatchStats
{
    public bool Win { get; init; }

    public int Kills { get; init; }

    public int Deaths { get; init; }

    public int Assists { get; init; }

    public int ChampLevel { get; init; }

    public int TotalMinionsKilled { get; init; }

    public int NeutralMinionsKilled { get; init; }

    public int GoldEarned { get; init; }

    public int TotalDamageDealtToChampions { get; init; }

    public int TotalDamageTaken { get; init; }

    public int VisionScore { get; init; }

    // Item slots; 0 is empty. Item6 is the trinket.
    public int Item0 { get; init; }

    public int Item1 { get; init; }

    public int Item2 { get; init; }

    public int Item3 { get; init; }

    public int Item4 { get; init; }

    public int Item5 { get; init; }

    public int Item6 { get; init; }

    /// <summary>The keystone rune.</summary>
    public int Perk0 { get; init; }

    public int PerkPrimaryStyle { get; init; }

    public int PerkSubStyle { get; init; }

    // The rest: the detailed stats tab. All present in a live full game (118 fields in total).

    public int LargestKillingSpree { get; init; }

    public int LargestMultiKill { get; init; }

    public int DoubleKills { get; init; }

    public int TripleKills { get; init; }

    public int QuadraKills { get; init; }

    public int PentaKills { get; init; }

    public bool FirstBloodKill { get; init; }

    public int PhysicalDamageDealtToChampions { get; init; }

    public int MagicDamageDealtToChampions { get; init; }

    public int TrueDamageDealtToChampions { get; init; }

    public int TotalDamageDealt { get; init; }

    public int LargestCriticalStrike { get; init; }

    public int DamageDealtToTurrets { get; init; }

    public int DamageDealtToObjectives { get; init; }

    public int PhysicalDamageTaken { get; init; }

    public int MagicalDamageTaken { get; init; }

    public int TrueDamageTaken { get; init; }

    public int DamageSelfMitigated { get; init; }

    public int TotalHeal { get; init; }

    /// <summary>Seconds.</summary>
    public int TimeCCingOthers { get; init; }

    public int WardsPlaced { get; init; }

    public int WardsKilled { get; init; }

    public int VisionWardsBoughtInGame { get; init; }

    public int GoldSpent { get; init; }

    public int NeutralMinionsKilledEnemyJungle { get; init; }

    public int TurretKills { get; init; }

    public int InhibitorKills { get; init; }
}

/// <summary>
/// <c>GET /lol-match-history/v1/game-timelines/{gameId}</c>: a snapshot of every player each minute,
/// plus kill, building and epic monster events. No item or ward events (seen live, 31 frames for 29 min).
/// </summary>
public sealed record MatchTimeline
{
    public List<TimelineFrame>? Frames { get; init; }
}

public sealed record TimelineFrame
{
    /// <summary>Milliseconds since the game started; 0, ~60000, ~120000, …, then the game's end.</summary>
    public long Timestamp { get; init; }

    /// <summary>Keyed by participant id as a string ("1"–"10").</summary>
    public Dictionary<string, TimelineParticipantFrame>? ParticipantFrames { get; init; }

    public List<TimelineEvent>? Events { get; init; }
}

public sealed record TimelineParticipantFrame
{
    public int ParticipantId { get; init; }

    public int TotalGold { get; init; }

    public int Xp { get; init; }

    public int Level { get; init; }

    public int MinionsKilled { get; init; }

    public int JungleMinionsKilled { get; init; }
}

public sealed record TimelineEvent
{
    /// <summary>"CHAMPION_KILL", "BUILDING_KILL", "ELITE_MONSTER_KILL" seen live.</summary>
    public string? Type { get; init; }

    public long Timestamp { get; init; }

    /// <summary>0 when no champion got it (e.g. an execute, or minions taking a tower).</summary>
    public int KillerId { get; init; }

    public int VictimId { get; init; }

    public List<int>? AssistingParticipantIds { get; init; }

    /// <summary>For BUILDING_KILL, the team that LOST the building. 0 otherwise.</summary>
    public int TeamId { get; init; }

    /// <summary>"DRAGON", "BARON_NASHOR", "RIFTHERALD", "HORDE", …</summary>
    public string? MonsterType { get; init; }

    /// <summary>e.g. "HEXTECH_DRAGON".</summary>
    public string? MonsterSubType { get; init; }

    /// <summary>"TOWER_BUILDING", "INHIBITOR_BUILDING".</summary>
    public string? BuildingType { get; init; }

    /// <summary>"TOP_LANE", "MID_LANE", "BOT_LANE".</summary>
    public string? LaneType { get; init; }

    /// <summary>"OUTER_TURRET", "INNER_TURRET", "BASE_TURRET", "NEXUS_TURRET".</summary>
    public string? TowerType { get; init; }
}
