using LeagueCompanion.Lcu.Dtos;

namespace LeagueCompanion.Lcu.Endpoints;

public interface IGameQueuesApi
{
    /// <summary>Every queue the client knows, open or not.</summary>
    Task<LcuResult<List<GameQueue>>> GetQueuesAsync(CancellationToken ct = default);
}

public sealed class GameQueuesApi(LcuClient client) : IGameQueuesApi
{
    public Task<LcuResult<List<GameQueue>>> GetQueuesAsync(CancellationToken ct = default) =>
        client.GetAsync<List<GameQueue>>("/lol-game-queues/v1/queues", ct);
}
