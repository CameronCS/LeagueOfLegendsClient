using LeagueCompanion.Lcu.Dtos;

namespace LeagueCompanion.Lcu.Endpoints;

/// <summary>The post-game screen: stats, mastery gained, honor, and leaving it.</summary>
public interface IEndOfGameApi
{
    /// <summary>404 when not on the post-game screen.</summary>
    Task<LcuResult<EogStatsBlock>> GetStatsBlockAsync(CancellationToken ct = default);

    Task<LcuResult<ChampionMasteryUpdate>> GetMasteryUpdateAsync(CancellationToken ct = default);

    Task<LcuResult<HonorBallot>> GetBallotAsync(CancellationToken ct = default);

    /// <summary>The last ranked game's LP result. Fails (empty response) when there isn't one.</summary>
    Task<LcuResult<LpChangeNotification>> GetLpChangeAsync(CancellationToken ct = default);

    /// <summary>
    /// Honors a teammate. Not yet confirmed against a live game: the honor type value is the best known
    /// one, and the client's answer is logged.
    /// </summary>
    Task<LcuResult> HonorAsync(long gameId, string puuid, long summonerId, CancellationToken ct = default);

    /// <summary>
    /// Reports a player from the post-game screen. <paramref name="categories"/> are the client's names
    /// (NEGATIVE_ATTITUDE, VERBAL_ABUSE, LEAVING_AFK, ASSISTING_ENEMY_TEAM, HATE_SPEECH, THIRD_PARTY_TOOLS,
    /// INAPPROPRIATE_NAME). The path and body come from community docs, so the client's answer is logged.
    /// </summary>
    Task<LcuResult> ReportAsync(
        long gameId, string puuid, long summonerId, IReadOnlyList<string> categories, string comment,
        CancellationToken ct = default);

    /// <summary>Back to a lobby with the same party.</summary>
    Task<LcuResult> PlayAgainAsync(CancellationToken ct = default);

    /// <summary>Closes the post-game screen.</summary>
    Task<LcuResult> DismissAsync(CancellationToken ct = default);

    /// <summary>The block was created or updated (full object), or deleted (null).</summary>
    event Action<EogStatsBlock?>? StatsBlockChanged;

    event Action<ChampionMasteryUpdate?>? MasteryUpdateChanged;

    event Action<LpChangeNotification?>? LpChangeChanged;
}

public sealed class EndOfGameApi : IEndOfGameApi
{
    private const string StatsBlockPath = "/lol-end-of-game/v1/eog-stats-block";
    private const string MasteryPath = "/lol-end-of-game/v1/champion-mastery-updates";
    private const string LpChangePath = "/lol-ranked/v1/current-lp-change-notification";

    private readonly LcuClient _client;

    public EndOfGameApi(LcuClient client)
    {
        _client = client;
        _client.Subscribe<EogStatsBlock>(StatsBlockPath, block => StatsBlockChanged?.Invoke(block));
        _client.Subscribe<ChampionMasteryUpdate>(MasteryPath, update => MasteryUpdateChanged?.Invoke(update));
        _client.Subscribe<LpChangeNotification>(LpChangePath, change => LpChangeChanged?.Invoke(change));
    }

    public event Action<LpChangeNotification?>? LpChangeChanged;

    public Task<LcuResult<LpChangeNotification>> GetLpChangeAsync(CancellationToken ct = default) =>
        _client.GetAsync<LpChangeNotification>(LpChangePath, ct);

    public event Action<EogStatsBlock?>? StatsBlockChanged;

    public event Action<ChampionMasteryUpdate?>? MasteryUpdateChanged;

    public Task<LcuResult<EogStatsBlock>> GetStatsBlockAsync(CancellationToken ct = default) =>
        _client.GetAsync<EogStatsBlock>(StatsBlockPath, ct);

    public Task<LcuResult<ChampionMasteryUpdate>> GetMasteryUpdateAsync(CancellationToken ct = default) =>
        _client.GetAsync<ChampionMasteryUpdate>(MasteryPath, ct);

    public Task<LcuResult<HonorBallot>> GetBallotAsync(CancellationToken ct = default) =>
        _client.GetAsync<HonorBallot>("/lol-honor-v2/v1/ballot", ct);

    public Task<LcuResult> HonorAsync(long gameId, string puuid, long summonerId, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, "/lol-honor-v2/v1/honor-player",
            new { gameId, puuid, summonerId, honorType = "HEART" }, ct);

    public Task<LcuResult> ReportAsync(
        long gameId, string puuid, long summonerId, IReadOnlyList<string> categories, string comment,
        CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, "/lol-player-report-sender/v1/end-of-game-reports",
            new { gameId, offenderPuuid = puuid, offenderSummonerId = summonerId, categories, comment }, ct);

    public Task<LcuResult> PlayAgainAsync(CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, "/lol-lobby/v2/play-again", ct: ct);

    public Task<LcuResult> DismissAsync(CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, "/lol-end-of-game/v1/state/dismiss-stats", ct: ct);
}
