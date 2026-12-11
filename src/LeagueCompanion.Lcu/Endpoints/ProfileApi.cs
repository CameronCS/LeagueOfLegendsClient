using LeagueCompanion.Lcu.Dtos;

namespace LeagueCompanion.Lcu.Endpoints;

/// <summary>Profile data for any player by puuid: rank, champion mastery, recent games.</summary>
public interface IProfileApi
{
    Task<LcuResult<RankedStats>> GetRankedStatsAsync(string puuid, CancellationToken ct = default);

    Task<LcuResult<List<ChampionMasteryDto>>> GetChampionMasteryAsync(string puuid, CancellationToken ct = default);

    /// <summary>The player's most recent games, newest first. The client keeps at most 20.</summary>
    Task<LcuResult<MatchHistory>> GetMatchHistoryAsync(string puuid, int count, CancellationToken ct = default);

    /// <summary>One game with all ten players and both teams.</summary>
    Task<LcuResult<MatchDto>> GetGameAsync(long gameId, CancellationToken ct = default);

    Task<LcuResult<MatchTimeline>> GetTimelineAsync(long gameId, CancellationToken ct = default);

    /// <summary>Any queue, including ones that aren't open right now (custom, practice tool).</summary>
    Task<LcuResult<QueueDto>> GetQueueAsync(int queueId, CancellationToken ct = default);
}

public sealed class ProfileApi(LcuClient client) : IProfileApi
{
    public Task<LcuResult<RankedStats>> GetRankedStatsAsync(string puuid, CancellationToken ct = default) =>
        client.GetAsync<RankedStats>($"/lol-ranked/v1/ranked-stats/{Uri.EscapeDataString(puuid)}", ct);

    public Task<LcuResult<List<ChampionMasteryDto>>> GetChampionMasteryAsync(string puuid, CancellationToken ct = default) =>
        client.GetAsync<List<ChampionMasteryDto>>($"/lol-champion-mastery/v1/{Uri.EscapeDataString(puuid)}/champion-mastery", ct);

    // endIndex is inclusive.
    public Task<LcuResult<MatchHistory>> GetMatchHistoryAsync(string puuid, int count, CancellationToken ct = default) =>
        client.GetAsync<MatchHistory>(
            $"/lol-match-history/v1/products/lol/{Uri.EscapeDataString(puuid)}/matches?begIndex=0&endIndex={count - 1}", ct);

    public Task<LcuResult<MatchDto>> GetGameAsync(long gameId, CancellationToken ct = default) =>
        client.GetAsync<MatchDto>($"/lol-match-history/v1/games/{gameId}", ct);

    public Task<LcuResult<MatchTimeline>> GetTimelineAsync(long gameId, CancellationToken ct = default) =>
        client.GetAsync<MatchTimeline>($"/lol-match-history/v1/game-timelines/{gameId}", ct);

    public Task<LcuResult<QueueDto>> GetQueueAsync(int queueId, CancellationToken ct = default) =>
        client.GetAsync<QueueDto>($"/lol-game-queues/v1/queues/{queueId}", ct);
}
