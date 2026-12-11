using System.Text.Json;

namespace LeagueCompanion.Lcu.Endpoints;

public interface IChampionPositionsApi
{
    /// <summary>
    /// <c>GET /lol-perks/v1/recommended-champion-positions</c>: the positions each champion is usually played in,
    /// keyed by champion id. Expected values look like <c>{ "recommendedPositions": ["MIDDLE", "TOP"] }</c> (from
    /// community docs, not yet confirmed live), so they're returned raw and read defensively.
    /// </summary>
    Task<LcuResult<Dictionary<string, JsonElement>>> GetRecommendedPositionsAsync(CancellationToken ct = default);
}

public sealed class ChampionPositionsApi(LcuClient client) : IChampionPositionsApi
{
    public Task<LcuResult<Dictionary<string, JsonElement>>> GetRecommendedPositionsAsync(CancellationToken ct = default) =>
        client.GetAsync<Dictionary<string, JsonElement>>("/lol-perks/v1/recommended-champion-positions", ct);
}
