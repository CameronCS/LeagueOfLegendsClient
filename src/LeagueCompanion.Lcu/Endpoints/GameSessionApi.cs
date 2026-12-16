using System.Text.Json;

namespace LeagueCompanion.Lcu.Endpoints;

public interface IGameSessionApi
{
    /// <summary>
    /// <c>GET /lol-gameflow/v1/session</c>: once the game is loading, <c>gameData.teamOne</c> and <c>teamTwo</c> list both teams
    /// (puuid, summonerName, championId, selectedPosition). Kept as raw JSON and read leniently; the shape is not confirmed live.
    /// </summary>
    Task<LcuResult<JsonElement>> GetSessionAsync(CancellationToken ct = default);
}

public sealed class GameSessionApi(LcuClient client) : IGameSessionApi
{
    public Task<LcuResult<JsonElement>> GetSessionAsync(CancellationToken ct = default) =>
        client.GetAsync<JsonElement>("/lol-gameflow/v1/session", ct);
}
