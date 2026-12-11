namespace LeagueCompanion.Lcu.Endpoints;

public interface IGameflowApi
{
    /// <summary>
    /// The current phase as the client reports it (e.g. <c>Lobby</c>, <c>ChampSelect</c>).
    /// Kept as a string so a phase Riot adds in a patch doesn't break parsing. Core maps it.
    /// </summary>
    Task<LcuResult<string>> GetPhaseAsync(CancellationToken ct = default);

    event Action<string>? PhaseChanged;
}

public sealed class GameflowApi : IGameflowApi
{
    private const string PhasePath = "/lol-gameflow/v1/gameflow-phase";

    private readonly LcuClient _client;

    public GameflowApi(LcuClient client)
    {
        _client = client;
        _client.Subscribe<string>(PhasePath, phase =>
        {
            if (phase is not null)
                PhaseChanged?.Invoke(phase);
        });
    }

    public event Action<string>? PhaseChanged;

    public Task<LcuResult<string>> GetPhaseAsync(CancellationToken ct = default) =>
        _client.GetAsync<string>(PhasePath, ct);
}
