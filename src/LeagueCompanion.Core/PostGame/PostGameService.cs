using System.Globalization;
using LeagueCompanion.Core.Gameflow;
using LeagueCompanion.Core.Profile;
using LeagueCompanion.Core.Summoner;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Lcu.Endpoints;
using Microsoft.Extensions.Logging;

namespace LeagueCompanion.Core.PostGame;

/// <summary>The headline of the post-game screen: result, XP and mastery.</summary>
public sealed record PostGameSummary(
    long GameId,
    bool Win,
    string ModeName,
    TimeSpan Duration,
    int XpEarned,
    int Level,
    double LevelProgress,
    bool LeveledUp);

public sealed record MasteryGain(int ChampionId, string? Grade, int PointsGained, int Level, bool LeveledUp);

/// <summary>A ranked game's LP result.</summary>
public sealed record RankedResult(string QueueName, string RankText, int LpDelta, string? Reason, int AfkPenalty)
{
    /// <summary>"+21 LP", "-18 LP", "±0 LP".</summary>
    public string DeltaText => LpDelta switch { > 0 => $"+{LpDelta} LP", < 0 => $"{LpDelta} LP", _ => "±0 LP" };

    public bool Gained => LpDelta > 0;

    internal static RankedResult From(LpChangeNotification n)
    {
        var queue = n.QueueType switch { "RANKED_FLEX_SR" => "Ranked Flex", _ => "Ranked Solo/Duo" };
        var rank = new RankedEntry(queue, n.Tier, n.Division, n.LeaguePoints, n.Wins, n.Losses, n.ProvisionalGamesRemaining > 0, n.ProvisionalGamesRemaining).RankText;
        var reason = (n.ChangeReason ?? "").ToUpperInvariant() switch
        {
            var r when r.Contains("PROMOT") => "Promoted!",
            var r when r.Contains("DEMOT") => "Demoted",
            _ => null,
        };
        return new RankedResult(queue, rank, n.LeaguePointsDelta, reason, n.AfkLpPenaltyAmount);
    }
}

public enum HonorState
{
    /// <summary>No honor step right now (or nobody to honor).</summary>
    None,
    Voting,
    Honored,
    Skipped,
}

/// <summary>
/// The post-game lobby: from the end-of-game stats (there straight away) up to the full game from match
/// history (graphs and timeline, loaded once the server has it), plus honor and leaving the screen.
/// </summary>
public sealed class PostGameService : IDisposable
{
    /// <summary>How long to keep asking match history for the full game before giving up.</summary>
    internal static readonly TimeSpan FullGameRetryWindow = TimeSpan.FromMinutes(2);

    internal static readonly TimeSpan FullGameRetryDelay = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan BallotPollDelay = TimeSpan.FromSeconds(2);

    private readonly ILcuConnection _connection;
    private readonly IEndOfGameApi _api;
    private readonly GameflowService _gameflow;
    private readonly ProfileService _profiles;
    private readonly SummonerService _summoner;
    private readonly TimeProvider _time;
    private readonly ILogger<PostGameService> _logger;
    private readonly Lock _lock = new();

    // Cancels background work (full game retries, ballot polling) when the post-game screen goes away.
    private CancellationTokenSource _work = new();
    private long _fullGameRequestedFor;

    // From the end-of-game block: the full game from match history doesn't carry summoner ids, which reports need.
    private readonly Dictionary<string, long> _summonerIds = [];

    public PostGameService(
        ILcuConnection connection,
        IEndOfGameApi api,
        GameflowService gameflow,
        ProfileService profiles,
        SummonerService summoner,
        TimeProvider time,
        ILogger<PostGameService> logger)
    {
        _connection = connection;
        _api = api;
        _gameflow = gameflow;
        _profiles = profiles;
        _summoner = summoner;
        _time = time;
        _logger = logger;

        _api.StatsBlockChanged += OnStatsBlockPushed;
        _api.MasteryUpdateChanged += OnMasteryPushed;
        _api.LpChangeChanged += OnLpChangePushed;
        _gameflow.Changed += OnGameflowChanged;
    }

    public PostGameSummary? Summary { get; private set; }

    /// <summary>
    /// The game to show: built from the end-of-game stats at first (scoreboard and stats only), replaced by
    /// the full game from match history once it loads (<see cref="HasFullGame"/>).
    /// </summary>
    public GameDetails? Game { get; private set; }

    public bool HasFullGame { get; private set; }

    public MasteryGain? Mastery { get; private set; }

    /// <summary>LP gained or lost, for ranked games. Matched to this game by id, so an old result never shows.</summary>
    public RankedResult? Ranked { get; private set; }

    public HonorState Honor { get; private set; }

    /// <summary>Teammates still honorable.</summary>
    public IReadOnlyList<HonorEligiblePlayer> HonorCandidates { get; private set; } = [];

    /// <summary>Opponents still honorable.</summary>
    public IReadOnlyList<HonorEligiblePlayer> HonorOpponents { get; private set; } = [];

    /// <summary>Honors I can still give; the vote only finishes at 0 (or on skip).</summary>
    public int HonorVotesLeft { get; private set; }

    /// <summary>The last player honored.</summary>
    public string? HonoredPuuid { get; private set; }

    public IReadOnlyList<string> HonoredPuuids { get; private set; } = [];

    /// <summary>Players I've reported this game, so each is only reported once.</summary>
    public IReadOnlyList<string> ReportedPuuids { get; private set; } = [];

    /// <summary>Raised on a background thread.</summary>
    public event Action? Changed;

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        var block = await _api.GetStatsBlockAsync(ct);
        if (block.IsSuccess)
            OnStatsBlockPushed(block.Value);

        var mastery = await _api.GetMasteryUpdateAsync(ct);
        if (mastery.IsSuccess)
            OnMasteryPushed(mastery.Value);

    }

    // Only ranked games have an LP result; elsewhere the client answers with an empty body.
    private async Task FetchLpChangeAsync()
    {
        var lp = await _api.GetLpChangeAsync();
        if (lp.IsSuccess)
            OnLpChangePushed(lp.Value);
    }

    public async Task<LcuResult> HonorAsync(HonorEligiblePlayer player)
    {
        long gameId;
        lock (_lock)
            gameId = Summary?.GameId ?? 0;

        var result = await _api.HonorAsync(gameId, player.Puuid ?? "", player.SummonerId);
        if (result.IsSuccess)
        {
            _logger.LogInformation("Honored {Champion} in game {GameId}: OK", player.ChampionName, gameId);
            lock (_lock)
            {
                HonoredPuuid = player.Puuid;
                HonoredPuuids = [.. HonoredPuuids, player.Puuid ?? ""];
                HonorCandidates = HonorCandidates.Where(p => p.Puuid != player.Puuid).ToList();
                HonorOpponents = HonorOpponents.Where(p => p.Puuid != player.Puuid).ToList();
                HonorVotesLeft = Math.Max(0, HonorVotesLeft - 1);
                // Done when no honors are left (or nobody left to give them to); otherwise keep voting.
                if (HonorVotesLeft == 0 || HonorCandidates.Count + HonorOpponents.Count == 0)
                {
                    HonorVotesLeft = 0;
                    Honor = HonorState.Honored;
                }
            }

            Changed?.Invoke();
        }
        else
        {
            _logger.LogWarning("Couldn't honor {Champion} in game {GameId}: {Error}", player.ChampionName, gameId, result.Error);
        }

        return result;
    }

    /// <summary>Reports a player from this game for <paramref name="categories"/> (the client's names, e.g. VERBAL_ABUSE).</summary>
    public async Task<LcuResult> ReportAsync(string puuid, IReadOnlyList<string> categories)
    {
        long gameId;
        long summonerId;
        lock (_lock)
        {
            gameId = Summary?.GameId ?? 0;
            summonerId = _summonerIds.GetValueOrDefault(puuid);
        }

        if (gameId == 0 || puuid.Length == 0)
            return new LcuError(LcuErrorKind.InvalidRequest, "This game isn't ready to report from yet.");
        if (categories.Count == 0)
            return new LcuError(LcuErrorKind.InvalidRequest, "Pick a reason first.");

        var result = await _api.ReportAsync(gameId, puuid, summonerId, categories, "");
        if (result.IsSuccess)
        {
            _logger.LogInformation("Reported {Puuid} in game {GameId} for [{Categories}]: OK", puuid, gameId, string.Join(", ", categories));
            lock (_lock)
                ReportedPuuids = [.. ReportedPuuids, puuid];
            Changed?.Invoke();
        }
        else
        {
            _logger.LogWarning("Couldn't report {Puuid} in game {GameId} for [{Categories}]: {Error}",
                puuid, gameId, string.Join(", ", categories), result.Error);
        }

        return result;
    }

    /// <summary>Hides the honor step. The client ends it by itself when its timer runs out.</summary>
    public void SkipHonor()
    {
        lock (_lock)
            Honor = HonorState.Skipped;
        Changed?.Invoke();
    }

    public Task<LcuResult> PlayAgainAsync() => LogFailure(_api.PlayAgainAsync(), "play again");

    public Task<LcuResult> LeaveAsync() => LogFailure(_api.DismissAsync(), "leave the post-game screen");

    public void Dispose()
    {
        _api.StatsBlockChanged -= OnStatsBlockPushed;
        _api.MasteryUpdateChanged -= OnMasteryPushed;
        _api.LpChangeChanged -= OnLpChangePushed;
        _gameflow.Changed -= OnGameflowChanged;
        _work.Cancel();
    }

    internal static string ModeName(EogStatsBlock block) => (block.QueueType, block.GameMode) switch
    {
        ("RANKED_SOLO_5x5", _) => "Ranked Solo/Duo",
        ("RANKED_FLEX_SR", _) => "Ranked Flex",
        (_, "CLASSIC") => "Summoner's Rift",
        (_, "ARAM") => "ARAM",
        (_, "KIWI") => "ARAM: Mayhem",
        (_, "CHERRY") => "Arena",
        (_, "SWIFTPLAY") => "Swiftplay",
        (_, "URF") => "URF",
        (_, "PRACTICETOOL") => "Practice Tool",
        (_, { Length: > 0 } mode) => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(mode.ToLowerInvariant()),
        _ => "Game",
    };

    /// <summary>The scoreboard and stats table, from the end-of-game stats alone (no graphs or timeline).</summary>
    internal static GameDetails ToGame(EogStatsBlock block, string? myPuuid)
    {
        var participant = 0;
        var teams = (block.Teams ?? [])
            .OrderByDescending(t => t.IsPlayerTeam)
            .ThenBy(t => t.TeamId)
            .Select(team =>
            {
                var players = (team.Players ?? []).Select(p =>
                {
                    var stats = EogStats.ToMatchStats(p.Stats);
                    var items = p.Items ?? [];
                    stats = stats with
                    {
                        Win = team.IsWinningTeam,
                        Item0 = Slot(items, 0), Item1 = Slot(items, 1), Item2 = Slot(items, 2), Item3 = Slot(items, 3),
                        Item4 = Slot(items, 4), Item5 = Slot(items, 5), Item6 = Slot(items, 6),
                    };
                    var match = new MatchParticipant { ChampionId = p.ChampionId, Spell1Id = p.Spell1Id, Spell2Id = p.Spell2Id };
                    var riotId = string.IsNullOrEmpty(p.RiotIdGameName) ? "Unknown" : $"{p.RiotIdGameName}#{p.RiotIdTagLine}";
                    var isFocus = p.IsLocalPlayer || (myPuuid is not null && p.Puuid == myPuuid);
                    return (Stats: stats, Line: new ScoreboardPlayer(++participant, p.Puuid ?? "", riotId, isFocus,
                        PlayerStats.From(match, stats), PlayerTotals.From(stats)));
                }).ToList();

                var totals = team.Stats;
                return (Players: players, Team: new ScoreboardTeam(
                    team.TeamId,
                    team.IsWinningTeam,
                    players.Select(p => p.Line).ToList(),
                    [],
                    EogStats.Int(totals, "turretKills"),
                    EogStats.Int(totals, "inhibitorKills"),
                    EogStats.Int(totals, "dragonKills"),
                    EogStats.Int(totals, "baronKills"),
                    Voidgrubs: null));
            })
            .ToList();

        return new GameDetails(
            block.GameId,
            ModeName(block),
            TimeSpan.FromSeconds(block.GameLength),
            DateTimeOffset.UtcNow,
            teams.Select(t => t.Team).ToList(),
            StatRow.From(teams.SelectMany(t => t.Players).Select(p => p.Stats).ToList()),
            Timeline: null,
            "Graphs and the timeline appear once match history has this game.");
    }

    private static int Slot(List<int> items, int index) => index < items.Count ? items[index] : 0;

    private void OnStatsBlockPushed(EogStatsBlock? block)
    {
        if (block is null || block.GameId == 0)
            return;

        var myPuuid = _summoner.Summoner?.Puuid;
        var myTeam = block.Teams?.FirstOrDefault(t => t.IsPlayerTeam);
        var progress = block.NextLevelXp > 0 ? (double)block.ExperienceTotal / block.NextLevelXp : 0;
        var summary = new PostGameSummary(
            block.GameId,
            myTeam?.IsWinningTeam ?? false,
            ModeName(block),
            TimeSpan.FromSeconds(block.GameLength),
            block.ExperienceEarned,
            block.CurrentLevel,
            Math.Clamp(progress, 0, 1),
            block.LeveledUp);

        bool startFullGame;
        lock (_lock)
        {
            Summary = summary;
            foreach (var player in (block.Teams ?? []).SelectMany(t => t.Players ?? []))
            {
                if (!string.IsNullOrEmpty(player.Puuid) && player.SummonerId > 0)
                    _summonerIds[player.Puuid] = player.SummonerId;
            }

            // Updates to the block mustn't throw away a full game that already loaded.
            if (!HasFullGame || Game?.GameId != block.GameId)
            {
                Game = ToGame(block, myPuuid);
                HasFullGame = false;
            }

            startFullGame = _fullGameRequestedFor != block.GameId;
            _fullGameRequestedFor = block.GameId;
        }

        Changed?.Invoke();
        ApplyLpChange();
        if (block.Ranked && startFullGame)
            _ = FetchLpChangeAsync();

        if (startFullGame && myPuuid is not null)
            _ = LoadFullGameAsync(block.GameId, myPuuid, _work.Token);
    }

    private void OnMasteryPushed(ChampionMasteryUpdate? update)
    {
        lock (_lock)
            Mastery = update is null ? null : new MasteryGain(update.ChampionId, update.Grade, update.PointsGained, update.Level, update.HasLeveledUp);
        Changed?.Invoke();
    }

    // The notification can come before or after the stats block, so keep the last one and match it either way.
    private LpChangeNotification? _lastLpChange;

    private void OnLpChangePushed(LpChangeNotification? change)
    {
        if (change is { GameId: > 0 })
            _logger.LogInformation("LP change for game {GameId}: {Delta} ({Reason})", change.GameId, change.LeaguePointsDelta, change.ChangeReason);

        lock (_lock)
            _lastLpChange = change;
        ApplyLpChange();
    }

    private void ApplyLpChange()
    {
        lock (_lock)
        {
            var change = _lastLpChange;
            var ranked = change is { GameId: > 0 } && change.GameId == Summary?.GameId ? RankedResult.From(change) : null;
            if (ranked == Ranked)
                return;
            Ranked = ranked;
        }

        Changed?.Invoke();
    }

    private void OnGameflowChanged()
    {
        switch (_gameflow.Phase)
        {
            case GameflowPhase.WaitingForStats or GameflowPhase.EndOfGame:
                if (Summary is null)
                    _ = RefreshAsync();
                EndHonorVote();
                break;

            case GameflowPhase.PreEndOfGame:
                if (Summary is null)
                    _ = RefreshAsync();
                if (Honor == HonorState.None)
                    _ = PollBallotAsync(_work.Token);
                break;

            default:
                Reset();
                break;
        }
    }

    /// <summary>The honor step is over once the client moves past PreEndOfGame: stop offering the vote.</summary>
    private void EndHonorVote()
    {
        lock (_lock)
        {
            if (Honor != HonorState.Voting)
                return;
            Honor = HonorState.None;
            HonorCandidates = [];
            HonorOpponents = [];
            HonorVotesLeft = 0;
        }

        Changed?.Invoke();
    }

    private void Reset()
    {
        lock (_lock)
        {
            if (Summary is null && Game is null && Honor == HonorState.None)
                return;

            _work.Cancel();
            _work = new CancellationTokenSource();
            Summary = null;
            Game = null;
            HasFullGame = false;
            Mastery = null;
            Ranked = null;
            Honor = HonorState.None;
            HonorCandidates = [];
            HonorOpponents = [];
            HonorVotesLeft = 0;
            HonoredPuuid = null;
            HonoredPuuids = [];
            ReportedPuuids = [];
            _summonerIds.Clear();
            _fullGameRequestedFor = 0;
        }

        Changed?.Invoke();
    }

    // The honor ballot wasn't pushed as an event in a live capture, so ask while the honor step lasts.
    private async Task PollBallotAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested && _gameflow.Phase == GameflowPhase.PreEndOfGame && Honor == HonorState.None)
            {
                var ballot = await _api.GetBallotAsync(ct);
                List<HonorEligiblePlayer> allies = ballot.IsSuccess ? ballot.Value.EligibleAllies ?? [] : [];
                List<HonorEligiblePlayer> opponents = ballot.IsSuccess ? ballot.Value.EligibleOpponents ?? [] : [];
                // No vote pool in the answer: assume the classic single honor.
                var votes = ballot.IsSuccess ? ballot.Value.VotePool?.Votes ?? 1 : 0;
                if (ballot.IsSuccess && allies.Count + opponents.Count > 0 && votes > 0)
                {
                    lock (_lock)
                    {
                        HonorCandidates = allies;
                        HonorOpponents = opponents;
                        HonorVotesLeft = votes;
                        Honor = HonorState.Voting;
                    }

                    _logger.LogInformation("Honor ballot: {Allies} teammates and {Opponents} opponents, {Votes} honors to give",
                        allies.Count, opponents.Count, votes);
                    Changed?.Invoke();
                    return;
                }

                await Task.Delay(BallotPollDelay, _time, ct);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task LoadFullGameAsync(long gameId, string myPuuid, CancellationToken ct)
    {
        var giveUpAt = _time.GetUtcNow() + FullGameRetryWindow;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var result = await _profiles.LoadGameAsync(gameId, myPuuid, ct);
                if (result.IsSuccess && result.Value.Teams.Count > 0)
                {
                    lock (_lock)
                    {
                        if (Summary?.GameId != gameId)
                            return;
                        Game = result.Value;
                        HasFullGame = true;
                    }

                    _logger.LogInformation("Full game {GameId} loaded from match history", gameId);
                    Changed?.Invoke();
                    return;
                }

                if (_time.GetUtcNow() >= giveUpAt)
                {
                    _logger.LogWarning("Match history still doesn't have game {GameId}; showing end-of-game stats only", gameId);
                    return;
                }

                await Task.Delay(FullGameRetryDelay, _time, ct);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task<LcuResult> LogFailure(Task<LcuResult> action, string what)
    {
        var result = await action;
        if (!result.IsSuccess)
            _logger.LogWarning("Couldn't {Action}: {Error}", what, result.Error);
        return result;
    }
}
