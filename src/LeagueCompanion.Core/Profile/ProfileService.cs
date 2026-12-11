using System.Collections.Concurrent;
using System.Globalization;
using LeagueCompanion.Core.Lobby;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Lcu.Endpoints;
using Microsoft.Extensions.Logging;

namespace LeagueCompanion.Core.Profile;

public sealed record RankedEntry(
    string QueueName,
    string? Tier,
    string? Division,
    int LeaguePoints,
    int Wins,
    int Losses,
    bool IsProvisional,
    int ProvisionalGamesRemaining)
{
    private static readonly HashSet<string> ApexTiers = ["MASTER", "GRANDMASTER", "CHALLENGER"];

    public bool IsRanked => !string.IsNullOrEmpty(Tier) && Tier != "NONE";

    /// <summary>
    /// "Gold IV · 46 LP", "Master · 120 LP" or "Unranked". Players who haven't played ranked this season
    /// report 5 provisional games left (seen live); the real client shows them as Unranked too.
    /// </summary>
    public string RankText => this switch
    {
        { IsRanked: true } when ApexTiers.Contains(Tier!) => $"{Title(Tier!)} · {LeaguePoints} LP",
        { IsRanked: true } => $"{Title(Tier!)} {Division} · {LeaguePoints} LP",
        _ => "Unranked",
    };

    /// <summary>"30W 34L · 47%", or empty with no games.</summary>
    public string RecordText => Wins + Losses == 0
        ? ""
        : $"{Wins}W {Losses}L · {Math.Round(100.0 * Wins / (Wins + Losses))}%";

    private static string Title(string tier) => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(tier.ToLowerInvariant());
}

public sealed record MasteryEntry(int ChampionId, int Level, long Points);

/// <summary>One player's line in one game: what's shown in a match history row and on the scoreboard.</summary>
/// <param name="Items">Seven slots (the last is the trinket); 0 is an empty slot.</param>
public sealed record PlayerStats(
    int ChampionId,
    int ChampLevel,
    long Spell1Id,
    long Spell2Id,
    int KeystoneId,
    int SubStyleId,
    int Kills,
    int Deaths,
    int Assists,
    int CreepScore,
    int Gold,
    int DamageToChampions,
    int VisionScore,
    IReadOnlyList<int> Items)
{
    /// <summary>"3.25" or "Perfect" with no deaths.</summary>
    public string KdaRatio => Kda.Ratio(Kills, Deaths, Assists);

    internal static PlayerStats From(MatchParticipant p, MatchStats s) => new(
        p.ChampionId,
        s.ChampLevel,
        p.Spell1Id,
        p.Spell2Id,
        s.Perk0,
        s.PerkSubStyle,
        s.Kills,
        s.Deaths,
        s.Assists,
        s.TotalMinionsKilled + s.NeutralMinionsKilled,
        s.GoldEarned,
        s.TotalDamageDealtToChampions,
        s.VisionScore,
        [s.Item0, s.Item1, s.Item2, s.Item3, s.Item4, s.Item5, s.Item6]);
}

internal static class Kda
{
    public static string Ratio(double kills, double deaths, double assists) =>
        deaths == 0 ? "Perfect" : ((kills + assists) / deaths).ToString("0.00", CultureInfo.InvariantCulture);
}

public sealed record GameSummary(
    long GameId,
    bool Win,
    PlayerStats Stats,
    TimeSpan Duration,
    DateTimeOffset PlayedAt,
    int QueueId,
    string QueueName)
{
    public int ChampionId => Stats.ChampionId;

    public int Kills => Stats.Kills;

    public int Deaths => Stats.Deaths;

    public int Assists => Stats.Assists;

    public int CreepScore => Stats.CreepScore;

    public string KdaRatio => Stats.KdaRatio;
}

public sealed record ChampionRecord(int ChampionId, int Games, int Wins)
{
    public string RecordText => $"{Wins}W {Games - Wins}L · {Math.Round(100.0 * Wins / Games)}%";
}

/// <summary>Totals over a set of games, e.g. the ones matching a queue filter.</summary>
public sealed record HistorySummary(
    int Games,
    int Wins,
    double AverageKills,
    double AverageDeaths,
    double AverageAssists,
    IReadOnlyList<ChampionRecord> TopChampions)
{
    internal const int TopChampionCount = 3;

    public static HistorySummary From(IReadOnlyCollection<GameSummary> games)
    {
        if (games.Count == 0)
            return new HistorySummary(0, 0, 0, 0, 0, []);

        var top = games.GroupBy(g => g.ChampionId)
            .Select(g => new ChampionRecord(g.Key, g.Count(), g.Count(x => x.Win)))
            .OrderByDescending(c => c.Games).ThenByDescending(c => c.Wins)
            .Take(TopChampionCount)
            .ToList();

        return new HistorySummary(
            games.Count,
            games.Count(g => g.Win),
            games.Average(g => g.Kills),
            games.Average(g => g.Deaths),
            games.Average(g => g.Assists),
            top);
    }

    /// <summary>"12W 8L · 60%".</summary>
    public string RecordText => Games == 0 ? "" : $"{Wins}W {Games - Wins}L · {Math.Round(100.0 * Wins / Games)}%";

    /// <summary>"6.2 / 4.1 / 8.3".</summary>
    public string AverageKdaText => string.Create(CultureInfo.InvariantCulture,
        $"{AverageKills:0.0} / {AverageDeaths:0.0} / {AverageAssists:0.0}");

    public string KdaRatio => Kda.Ratio(AverageKills, AverageDeaths, AverageAssists);
}

public sealed record ScoreboardPlayer(int ParticipantId, string Puuid, string RiotId, bool IsFocus, PlayerStats Stats, PlayerTotals Totals);

/// <summary>A player's end-of-game totals for the comparison bar charts. Durations are in seconds.</summary>
public sealed record PlayerTotals(
    int PhysicalDealt,
    int MagicDealt,
    int TrueDealt,
    int PhysicalTaken,
    int MagicTaken,
    int TrueTaken,
    int TotalTaken,
    int Healing,
    int Mitigated,
    int ToObjectives,
    int ToTurrets,
    int CrowdControlSeconds,
    int WardsPlaced)
{
    internal static PlayerTotals From(MatchStats s) => new(
        s.PhysicalDamageDealtToChampions, s.MagicDamageDealtToChampions, s.TrueDamageDealtToChampions,
        s.PhysicalDamageTaken, s.MagicalDamageTaken, s.TrueDamageTaken, s.TotalDamageTaken,
        s.TotalHeal, s.DamageSelfMitigated, s.DamageDealtToObjectives, s.DamageDealtToTurrets,
        s.TimeCCingOthers, s.WardsPlaced);
}

public sealed record ScoreboardTeam(
    int TeamId,
    bool Win,
    IReadOnlyList<ScoreboardPlayer> Players,
    IReadOnlyList<int> Bans,
    int Towers,
    int Inhibitors,
    int Dragons,
    int Barons,
    int? Voidgrubs)
{
    public int Kills => Players.Sum(p => p.Stats.Kills);

    public int Deaths => Players.Sum(p => p.Stats.Deaths);

    public int Assists => Players.Sum(p => p.Stats.Assists);

    public int Gold => Players.Sum(p => p.Stats.Gold);
}

/// <summary>A full game: both teams and all ten players. The focus player's team comes first.</summary>
/// <param name="Stats">The detailed stats table; values are in <see cref="Players"/> order.</param>
/// <param name="Timeline">Per-minute data and events, or null if it couldn't be loaded.</param>
public sealed record GameDetails(
    long GameId,
    string QueueName,
    TimeSpan Duration,
    DateTimeOffset PlayedAt,
    IReadOnlyList<ScoreboardTeam> Teams,
    IReadOnlyList<StatRow> Stats,
    TimelineData? Timeline,
    string? TimelineProblem)
{
    /// <summary>Everyone, focus team first: the column order of <see cref="Stats"/>.</summary>
    public IReadOnlyList<ScoreboardPlayer> Players => Teams.SelectMany(t => t.Players).ToList();

    /// <summary>Most damage to champions by anyone in the game, for scaling damage bars.</summary>
    public int MaxDamage => Teams.SelectMany(t => t.Players).Select(p => p.Stats.DamageToChampions).DefaultIfEmpty(0).Max();
}

/// <param name="XpProgress">0–1 through the current level.</param>
/// <param name="Problems">Sections that failed to load; the rest of the profile still shows.</param>
public sealed record PlayerProfile(
    string Puuid,
    string RiotId,
    int Level,
    int IconId,
    double XpProgress,
    bool IsPrivate,
    IReadOnlyList<RankedEntry> Ranked,
    IReadOnlyList<MasteryEntry> TopMastery,
    long TotalMasteryPoints,
    IReadOnlyList<GameSummary> RecentGames,
    IReadOnlyList<string> Problems)
{
    /// <summary>"12W 8L · 60%" over <see cref="RecentGames"/>.</summary>
    public string RecentRecordText
    {
        get
        {
            var wins = RecentGames.Count(g => g.Win);
            return RecentGames.Count == 0 ? "" : $"{wins}W {RecentGames.Count - wins}L · {Math.Round(100.0 * wins / RecentGames.Count)}%";
        }
    }
}

/// <summary>Loads a player's profile (mine or anyone's) on demand.</summary>
public sealed class ProfileService(ISummonerApi summoners, IProfileApi api, ILogger<ProfileService> logger)
{
    internal const int GameCount = 20;
    internal const int MasteryCount = 6;

    // Ranked queues worth showing on a League profile, in order.
    private static readonly (string Type, string Name)[] ShownQueues =
    [
        ("RANKED_SOLO_5x5", "Ranked Solo/Duo"),
        ("RANKED_FLEX_SR", "Ranked Flex"),
    ];

    private readonly ConcurrentDictionary<int, string> _queueNames = new();

    public async Task<LcuResult<PlayerProfile>> LoadAsync(string puuid, CancellationToken ct = default)
    {
        var summonerTask = summoners.GetSummonerByPuuidAsync(puuid, ct);
        var rankedTask = api.GetRankedStatsAsync(puuid, ct);
        var masteryTask = api.GetChampionMasteryAsync(puuid, ct);
        var historyTask = api.GetMatchHistoryAsync(puuid, GameCount, ct);
        await Task.WhenAll(summonerTask, rankedTask, masteryTask, historyTask);

        var summoner = summonerTask.Result;
        if (!summoner.IsSuccess)
        {
            logger.LogWarning("Couldn't load profile: {Error}", summoner.Error);
            return summoner.Error;
        }

        var problems = new List<string>();
        var ranked = rankedTask.Result;
        var mastery = masteryTask.Result;
        var history = historyTask.Result;
        if (!ranked.IsSuccess)
            problems.Add(Problem("rank", ranked.Error));
        if (!mastery.IsSuccess)
            problems.Add(Problem("champion mastery", mastery.Error));
        if (!history.IsSuccess)
            problems.Add(Problem("match history", history.Error));

        var s = summoner.Value;
        var xpTotal = s.XpSinceLastLevel + s.XpUntilNextLevel;
        var masteryList = mastery.IsSuccess ? mastery.Value : [];

        return LcuResult<PlayerProfile>.Success(new PlayerProfile(
            puuid,
            string.IsNullOrEmpty(s.GameName) ? "Unknown" : $"{s.GameName}#{s.TagLine}",
            s.SummonerLevel,
            s.ProfileIconId,
            xpTotal > 0 ? (double)s.XpSinceLastLevel / xpTotal : 0,
            s.Privacy == "PRIVATE",
            ToRanked(ranked.IsSuccess ? ranked.Value.Queues : null),
            masteryList.OrderByDescending(m => m.ChampionPoints).Take(MasteryCount)
                .Select(m => new MasteryEntry(m.ChampionId, m.ChampionLevel, m.ChampionPoints)).ToList(),
            masteryList.Sum(m => m.ChampionPoints),
            history.IsSuccess ? await ToGamesAsync(puuid, history.Value, ct) : [],
            problems));
    }

    internal static IReadOnlyList<RankedEntry> ToRanked(List<RankedQueueStats>? queues) =>
        ShownQueues.Select(shown =>
        {
            var q = queues?.FirstOrDefault(q => q.QueueType == shown.Type);
            return q is null
                ? new RankedEntry(shown.Name, null, null, 0, 0, 0, false, 0)
                : new RankedEntry(shown.Name, q.Tier, q.Division, q.LeaguePoints, q.Wins, q.Losses, q.IsProvisional, q.ProvisionalGamesRemaining);
        }).ToList();

    private async Task<IReadOnlyList<GameSummary>> ToGamesAsync(string puuid, MatchHistory history, CancellationToken ct)
    {
        var games = new List<GameSummary>();
        foreach (var game in history.Games?.Games ?? [])
        {
            // Each game carries only this player's row, but match by puuid in case that ever changes.
            var participantId = game.ParticipantIdentities?.FirstOrDefault(i => i.Player?.Puuid == puuid)?.ParticipantId;
            var me = game.Participants?.FirstOrDefault(p => p.ParticipantId == participantId)
                     ?? (game.Participants is [var only] ? only : null);
            if (me?.Stats is not { } stats)
                continue;

            games.Add(new GameSummary(
                game.GameId,
                stats.Win,
                PlayerStats.From(me, stats),
                TimeSpan.FromSeconds(game.GameDuration),
                DateTimeOffset.FromUnixTimeMilliseconds(game.GameCreation),
                game.QueueId,
                await QueueNameAsync(game.QueueId, ct)));
        }

        return games.OrderByDescending(g => g.PlayedAt).ToList();
    }

    /// <summary>One game in full. <paramref name="focusPuuid"/> is the player whose profile it was opened from.</summary>
    public async Task<LcuResult<GameDetails>> LoadGameAsync(long gameId, string focusPuuid, CancellationToken ct = default)
    {
        var gameTask = api.GetGameAsync(gameId, ct);
        var timelineTask = api.GetTimelineAsync(gameId, ct);
        await Task.WhenAll(gameTask, timelineTask);

        var result = gameTask.Result;
        if (!result.IsSuccess)
        {
            logger.LogWarning("Couldn't load game {GameId}: {Error}", gameId, result.Error);
            return result.Error;
        }

        var game = result.Value;
        var identities = (game.ParticipantIdentities ?? []).ToDictionary(i => i.ParticipantId, i => i.Player);

        var players = (game.Participants ?? [])
            .Where(p => p.Stats is not null)
            .Select(p =>
            {
                var player = identities.GetValueOrDefault(p.ParticipantId);
                var puuid = player?.Puuid ?? "";
                var riotId = string.IsNullOrEmpty(player?.GameName) ? "Unknown" : $"{player.GameName}#{player.TagLine}";
                return (p.TeamId, p.Stats!, Line: new ScoreboardPlayer(p.ParticipantId, puuid, riotId, puuid == focusPuuid, PlayerStats.From(p, p.Stats!), PlayerTotals.From(p.Stats!)));
            })
            .ToList();

        var teams = players.Select(p => p.TeamId).Distinct()
            .Select(teamId =>
            {
                var team = game.Teams?.FirstOrDefault(t => t.TeamId == teamId);
                var lines = players.Where(p => p.TeamId == teamId).Select(p => p.Line).ToList();
                return new ScoreboardTeam(
                    teamId,
                    team?.Win == "Win" || (team is null && lines.Any(l => l.IsFocus)),
                    lines,
                    (team?.Bans ?? []).OrderBy(b => b.PickTurn).Select(b => b.ChampionId).Where(id => id > 0).ToList(),
                    team?.TowerKills ?? 0,
                    team?.InhibitorKills ?? 0,
                    team?.DragonKills ?? 0,
                    team?.BaronKills ?? 0,
                    team?.HordeKills ?? 0);
            })
            .OrderByDescending(t => t.Players.Any(p => p.IsFocus))
            .ThenBy(t => t.TeamId)
            .ToList();

        // The stats table's columns follow the scoreboard: focus team first.
        var statsByParticipant = players.ToDictionary(p => p.Line.ParticipantId, p => p.Item2);
        var columns = teams.SelectMany(t => t.Players).Select(p => statsByParticipant[p.ParticipantId]).ToList();

        var timeline = timelineTask.Result;
        if (!timeline.IsSuccess)
            logger.LogWarning("Couldn't load the timeline of game {GameId}: {Error}", gameId, timeline.Error);

        return LcuResult<GameDetails>.Success(new GameDetails(
            game.GameId,
            await QueueNameAsync(game.QueueId, ct),
            TimeSpan.FromSeconds(game.GameDuration),
            DateTimeOffset.FromUnixTimeMilliseconds(game.GameCreation),
            teams,
            StatRow.From(columns),
            timeline.IsSuccess ? TimelineData.From(timeline.Value, players.ToDictionary(p => p.Line.ParticipantId, p => p.TeamId)) : null,
            timeline.IsSuccess ? null : $"Couldn't load the timeline ({timeline.Error.Message})."));
    }

    private async Task<string> QueueNameAsync(int queueId, CancellationToken ct)
    {
        if (Queues.Supported.FirstOrDefault(q => q.Id == queueId) is { } known)
            return known.Name;
        if (_queueNames.TryGetValue(queueId, out var cached))
            return cached;

        var queue = await api.GetQueueAsync(queueId, ct);
        var name = !queue.IsSuccess ? "Other"
            : queue.Value.GameMode == "PRACTICETOOL" ? "Practice Tool"
            : queue.Value.Category == "Custom" ? "Custom"
            : queue.Value.Description is { Length: > 0 } description ? description
            : queue.Value.Name ?? "Other";

        // Don't cache a failure: the next profile can try again.
        if (queue.IsSuccess)
            _queueNames[queueId] = name;
        return name;
    }

    private string Problem(string section, LcuError error)
    {
        logger.LogWarning("Couldn't load {Section}: {Error}", section, error);
        return $"Couldn't load {section} ({error.Message}).";
    }
}
