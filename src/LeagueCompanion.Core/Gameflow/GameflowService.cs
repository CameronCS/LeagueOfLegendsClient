using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Endpoints;
using Microsoft.Extensions.Logging;

namespace LeagueCompanion.Core.Gameflow;

/// <summary>
/// Tracks the gameflow phase and which screen should be visible. Fetches the phase on connect,
/// then follows WebSocket pushes.
/// </summary>
public sealed class GameflowService : IDisposable
{
    private readonly ILcuConnection _connection;
    private readonly IGameflowApi _api;
    private readonly ILogger<GameflowService> _logger;
    private readonly Lock _lock = new();

    // Incremented on every push. Lets RefreshAsync tell whether a push arrived while its GET was in flight.
    private int _pushVersion;

    public GameflowService(ILcuConnection connection, IGameflowApi api, ILogger<GameflowService> logger)
    {
        _connection = connection;
        _api = api;
        _logger = logger;

        _connection.StateChanged += OnConnectionStateChanged;
        _api.PhaseChanged += OnPhasePushed;

        if (_connection.State == LcuConnectionState.Connected)
            _ = RefreshAsync();
    }

    public GameflowPhase Phase { get; private set; } = GameflowPhase.None;

    /// <summary>The phase exactly as the client sent it. Useful to show when it's <see cref="GameflowPhase.Unknown"/>.</summary>
    public string RawPhase { get; private set; } = nameof(GameflowPhase.None);

    public GameScreen Screen { get; private set; } = GameScreen.Home;

    public FeatureStatus Status { get; private set; } = FeatureStatus.Available;

    /// <summary>Raised on a background thread whenever any property above changes.</summary>
    public event Action? Changed;

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        var versionAtStart = Volatile.Read(ref _pushVersion);
        var result = await _api.GetPhaseAsync(ct);

        if (!result.IsSuccess)
        {
            _logger.LogWarning("Couldn't read gameflow phase: {Error}", result.Error);
            SetStatus(FeatureStatus.Unavailable(
                $"Couldn't read the game phase ({result.Error.Message}). Screens won't switch automatically."));
            return;
        }

        // If a push arrived while the GET was in flight, the push is newer, so drop the GET's answer.
        Apply(result.Value, expectedPushVersion: versionAtStart);
    }

    public void Dispose()
    {
        _connection.StateChanged -= OnConnectionStateChanged;
        _api.PhaseChanged -= OnPhasePushed;
    }

    private void OnConnectionStateChanged(LcuConnectionState state)
    {
        if (state == LcuConnectionState.Connected)
            _ = RefreshAsync();
        else
            Apply(nameof(GameflowPhase.None), expectedPushVersion: null);
    }

    private void OnPhasePushed(string rawPhase)
    {
        Interlocked.Increment(ref _pushVersion);
        Apply(rawPhase, expectedPushVersion: null);
    }

    private void Apply(string rawPhase, int? expectedPushVersion)
    {
        var phase = GameflowPhases.Parse(rawPhase);
        if (phase == GameflowPhase.Unknown)
            _logger.LogWarning("Unknown gameflow phase '{Phase}'; keeping the current screen", rawPhase);

        lock (_lock)
        {
            if (expectedPushVersion is { } expected && expected != _pushVersion)
                return;

            var screen = GameflowPhases.ScreenFor(phase) ?? Screen;
            if (RawPhase == rawPhase && Screen == screen && Status.IsAvailable)
                return;

            Phase = phase;
            RawPhase = rawPhase;
            Screen = screen;
            Status = FeatureStatus.Available;
        }

        Changed?.Invoke();
    }

    private void SetStatus(FeatureStatus status)
    {
        lock (_lock)
        {
            if (Status == status)
                return;
            Status = status;
        }

        Changed?.Invoke();
    }
}
