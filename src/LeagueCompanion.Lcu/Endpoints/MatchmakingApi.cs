using LeagueCompanion.Lcu.Dtos;

namespace LeagueCompanion.Lcu.Endpoints;

public interface IMatchmakingApi
{
    /// <summary>Fails with <see cref="LcuErrorKind.HttpError"/> 404 when not searching.</summary>
    Task<LcuResult<MatchmakingSearch>> GetSearchAsync(CancellationToken ct = default);

    Task<LcuResult<ReadyCheck>> GetReadyCheckAsync(CancellationToken ct = default);

    Task<LcuResult> AcceptReadyCheckAsync(CancellationToken ct = default);

    Task<LcuResult> DeclineReadyCheckAsync(CancellationToken ct = default);

    /// <summary>The search state after any change, or null when the search ended.</summary>
    event Action<MatchmakingSearch?>? SearchChanged;

    /// <summary>The ready check after any change, or null when it's over.</summary>
    event Action<ReadyCheck?>? ReadyCheckChanged;
}

public sealed class MatchmakingApi : IMatchmakingApi
{
    private const string SearchPath = "/lol-matchmaking/v1/search";
    private const string ReadyCheckPath = "/lol-matchmaking/v1/ready-check";

    private readonly LcuClient _client;

    public MatchmakingApi(LcuClient client)
    {
        _client = client;
        _client.Subscribe<MatchmakingSearch>(SearchPath, search => SearchChanged?.Invoke(search));
        _client.Subscribe<ReadyCheck>(ReadyCheckPath, check => ReadyCheckChanged?.Invoke(check));
    }

    public event Action<MatchmakingSearch?>? SearchChanged;

    public event Action<ReadyCheck?>? ReadyCheckChanged;

    public Task<LcuResult<MatchmakingSearch>> GetSearchAsync(CancellationToken ct = default) =>
        _client.GetAsync<MatchmakingSearch>(SearchPath, ct);

    public Task<LcuResult<ReadyCheck>> GetReadyCheckAsync(CancellationToken ct = default) =>
        _client.GetAsync<ReadyCheck>(ReadyCheckPath, ct);

    public Task<LcuResult> AcceptReadyCheckAsync(CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, $"{ReadyCheckPath}/accept", ct: ct);

    public Task<LcuResult> DeclineReadyCheckAsync(CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, $"{ReadyCheckPath}/decline", ct: ct);
}
