using System.Text.Json;
using System.Text.Json.Nodes;

namespace LeagueCompanion.Lcu.Dtos;

/// <summary>
/// <c>/lol-end-of-game/v1/eog-stats-block</c>: created during WaitingForStats, updated through PreEndOfGame
/// and EndOfGame, deleted when the player leaves the post-game screen (seen in a live capture). Only exists
/// while the post-game screen is up.
/// </summary>
public sealed record EogStatsBlock
{
    public long GameId { get; init; }

    /// <summary>Seconds.</summary>
    public int GameLength { get; init; }

    /// <summary>"CLASSIC", "ARAM", "KIWI" (ARAM: Mayhem), …</summary>
    public string? GameMode { get; init; }

    /// <summary>"RANKED_SOLO_5x5", "NORMAL", "KIWI", …</summary>
    public string? QueueType { get; init; }

    public bool Ranked { get; init; }

    public int ExperienceEarned { get; init; }

    /// <summary>XP into the current level, after this game.</summary>
    public int ExperienceTotal { get; init; }

    public int NextLevelXp { get; init; }

    public int CurrentLevel { get; init; }

    public bool LeveledUp { get; init; }

    public List<EogTeam>? Teams { get; init; }
}

public sealed record EogTeam
{
    public int TeamId { get; init; }

    public bool IsWinningTeam { get; init; }

    public bool IsPlayerTeam { get; init; }

    public List<EogPlayer>? Players { get; init; }

    /// <summary>Team totals. Same key layout as a player's <see cref="EogPlayer.Stats"/>.</summary>
    public Dictionary<string, JsonElement>? Stats { get; init; }
}

public sealed record EogPlayer
{
    public string? Puuid { get; init; }

    /// <summary>Needed to report a player; 0 if the client doesn't send it.</summary>
    public long SummonerId { get; init; }

    public string? RiotIdGameName { get; init; }

    public string? RiotIdTagLine { get; init; }

    public int ChampionId { get; init; }

    public long Spell1Id { get; init; }

    public long Spell2Id { get; init; }

    public bool IsLocalPlayer { get; init; }

    /// <summary>Seven slots, the last being the trinket.</summary>
    public List<int>? Items { get; init; }

    /// <summary>
    /// 189 keys: UPPER_SNAKE ones ("CHAMPIONS_KILLED", "WIN": 1) plus camelCase copies named like match
    /// history's ("kills", "win": true). They differ only by case in places ("ASSISTS"/"assists"), so this
    /// is a dictionary (exact keys), never a case-insensitive DTO. Use <see cref="EogStats"/> to read it.
    /// </summary>
    public Dictionary<string, JsonElement>? Stats { get; init; }
}

public static class EogStats
{
    // MatchStats flags that the end-of-game block sends as 0/1 (seen live: "firstBloodKill": 1).
    private static readonly HashSet<string> NumericFlags = typeof(MatchStats).GetProperties()
        .Where(p => p.PropertyType == typeof(bool))
        .Select(p => char.ToLowerInvariant(p.Name[0]) + p.Name[1..])
        .ToHashSet();

    /// <summary>
    /// The camelCase half of an end-of-game stats dictionary, read as match history's <see cref="MatchStats"/>.
    /// The UPPER_SNAKE half is skipped: under case-insensitive matching it would collide with the camelCase keys.
    /// Differences from match history, all seen in a live capture: flags are numbers, there's no "win" (use the
    /// team's result), runes are only UPPER_SNAKE, and two fields have other names.
    /// </summary>
    public static MatchStats ToMatchStats(IReadOnlyDictionary<string, JsonElement>? stats)
    {
        if (stats is null)
            return new MatchStats();

        var camel = new JsonObject();
        foreach (var (key, value) in stats)
        {
            if (key.Length == 0 || !char.IsLower(key[0]))
                continue;

            camel[key] = NumericFlags.Contains(key) && value.ValueKind == JsonValueKind.Number
                ? JsonValue.Create(value.TryGetInt32(out var flag) && flag != 0)
                : JsonNode.Parse(value.GetRawText());
        }

        MatchStats result;
        try
        {
            result = camel.Deserialize<MatchStats>(LcuJson.Options) ?? new MatchStats();
        }
        catch (JsonException)
        {
            // Another field changed type in a patch. Show this player with empty stats rather than no screen.
            result = new MatchStats();
        }

        return result with
        {
            Perk0 = Int(stats, "PERK0"),
            PerkPrimaryStyle = Int(stats, "PERK_PRIMARY_STYLE"),
            PerkSubStyle = Int(stats, "PERK_SUB_STYLE"),
            MagicalDamageTaken = Int(stats, "magicDamageTaken"),
            NeutralMinionsKilledEnemyJungle = Int(stats, "totalEnemyJungleMinionsKilled"),
        };
    }

    public static int Int(IReadOnlyDictionary<string, JsonElement>? stats, string key) =>
        stats is not null && stats.TryGetValue(key, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : 0;
}

/// <summary>
/// <c>/lol-ranked/v1/current-lp-change-notification</c>: the LP result of the last ranked game. Fields from the
/// client's API schema; empty when there's no ranked result to show. Not yet seen after a live ranked game.
/// </summary>
public sealed record LpChangeNotification
{
    public long GameId { get; init; }

    /// <summary>"RANKED_SOLO_5x5", "RANKED_FLEX_SR", …</summary>
    public string? QueueType { get; init; }

    public string? Tier { get; init; }

    public string? Division { get; init; }

    public int LeaguePoints { get; init; }

    public int LeaguePointsDelta { get; init; }

    /// <summary>Why the rank changed, e.g. a promotion or demotion. Exact values not yet seen.</summary>
    public string? ChangeReason { get; init; }

    public string? NotifyReason { get; init; }

    public int ProvisionalGamesRemaining { get; init; }

    public int Wins { get; init; }

    public int Losses { get; init; }

    public int AfkLpPenaltyAmount { get; init; }
}

/// <summary>Mastery gained this game, from <c>/lol-end-of-game/v1/champion-mastery-updates</c>.</summary>
public sealed record ChampionMasteryUpdate
{
    public long GameId { get; init; }

    public int ChampionId { get; init; }

    /// <summary>"S", "A+", …</summary>
    public string? Grade { get; init; }

    public int PointsGained { get; init; }

    public int Level { get; init; }

    public bool HasLeveledUp { get; init; }

    public int PointsUntilNextLevelAfterGame { get; init; }
}

/// <summary>
/// <c>GET /lol-honor-v2/v1/ballot</c>: who I can honor after a game. Outside the honor step it comes back
/// empty with gameId 0 (seen live). Honor lasts 40 seconds (<c>/lol-honor-v2/v1/config</c> SecondsToVote).
/// </summary>
public sealed record HonorBallot
{
    public long GameId { get; init; }

    public List<HonorEligiblePlayer>? EligibleAllies { get; init; }

    /// <summary>The other team: honor can go to them too.</summary>
    public List<HonorEligiblePlayer>? EligibleOpponents { get; init; }

    /// <summary>How many honors I can still give. Null when the client doesn't say.</summary>
    public HonorVotePool? VotePool { get; init; }
}

public sealed record HonorVotePool
{
    /// <summary>Honors left to give this game.</summary>
    public int Votes { get; init; }
}

public sealed record HonorEligiblePlayer
{
    public string? Puuid { get; init; }

    public long SummonerId { get; init; }

    public string? SummonerName { get; init; }

    public string? ChampionName { get; init; }

    public int ChampionId { get; init; }
}
