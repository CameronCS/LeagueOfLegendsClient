using LeagueCompanion.Core.Lobby;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Lcu.Endpoints;
using Microsoft.Extensions.Logging;

namespace LeagueCompanion.Core.Matchmaking;

/// <param name="StartedAt">When the search started, by our clock. The UI derives the timer from this.</param>
/// <param name="LowPriorityRemaining">Leaver-buster wait left before the search really starts, if any.</param>
/// <param name="LowPriorityUntil">When that wait ends, by our clock, for a countdown.</param>
public sealed record SearchState(
    QueueInfo Queue,
    DateTimeOffset StartedAt,
    TimeSpan EstimatedWait,
    TimeSpan? LowPriorityRemaining,
    DateTimeOffset? LowPriorityUntil = null);

/// <summary>Tracks the queue search and starts/cancels it.</summary>
public sealed class MatchmakingService : IDisposable
{
    // If the client's timeInQueue drifts from our timer by more than this, re-sync. Smaller differences
    // are just event latency, and correcting them would make the displayed seconds jitter.
    private static readonly TimeSpan ResyncThreshold = TimeSpan.FromSeconds(1.5);

    private readonly ILcuConnection _connection;
    private readonly IMatchmakingApi _matchmakingApi;
    private readonly ILobbyApi _lobbyApi;
    private readonly TimeProvider _time;
    private readonly ILogger<MatchmakingService> _logger;
    private readonly Lock _lock = new();

    public MatchmakingService(
        ILcuConnection connection,
        IMatchmakingApi matchmakingApi,
        ILobbyApi lobbyApi,
        TimeProvider time,
        ILogger<MatchmakingService> logger)
    {
        _connection = connection;
        _matchmakingApi = matchmakingApi;
        _lobbyApi = lobbyApi;
        _time = time;
        _logger = logger;

        _connection.StateChanged += OnConnectionStateChanged;
        _matchmakingApi.SearchChanged += Apply;

        if (_connection.State == LcuConnectionState.Connected)
            _ = RefreshAsync();
    }

    /// <summary>The active search, or null when not queued.</summary>
    public SearchState? Search { get; private set; }

    public FeatureStatus Status { get; private set; } = FeatureStatus.Available;

    private IReadOnlyList<QueueBlock> _blocks = [];

    /// <summary>
    /// Why the last search couldn't start (dodge timer, lockout...). Kept after the client drops the search,
    /// until each one's timer runs out or a search gets going.
    /// </summary>
    public IReadOnlyList<QueueBlock> Blocks
    {
        get
        {
            var now = _time.GetUtcNow();
            lock (_lock)
                return [.. _blocks.Where(b => b.IsActive(now))];
        }
    }

    /// <summary>Raised on a background thread.</summary>
    public event Action? Changed;

    public TimeSpan Elapsed => Search is { } search ? _time.GetUtcNow() - search.StartedAt : TimeSpan.Zero;

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        var result = await _matchmakingApi.GetSearchAsync(ct);
        if (result.IsSuccess)
        {
            Apply(result.Value);
        }
        else if (result.Error is { Kind: LcuErrorKind.HttpError, StatusCode: 404 })
        {
            Apply(null);
        }
        else
        {
            lock (_lock)
                Status = FeatureStatus.Unavailable($"Couldn't read queue status ({result.Error.Message}).");
            Changed?.Invoke();
        }
    }

    public Task<LcuResult> StartAsync() => LogFailure(_lobbyApi.StartSearchAsync(), "start queue");

    public Task<LcuResult> CancelAsync() => LogFailure(_lobbyApi.CancelSearchAsync(), "cancel queue");

    public void Dispose()
    {
        _connection.StateChanged -= OnConnectionStateChanged;
        _matchmakingApi.SearchChanged -= Apply;
    }

    private void OnConnectionStateChanged(LcuConnectionState state)
    {
        if (state == LcuConnectionState.Connected)
            _ = RefreshAsync();
        else
            Apply(null);
    }

    private void Apply(MatchmakingSearch? dto)
    {
        lock (_lock)
        {
            Status = FeatureStatus.Available;

            var now = _time.GetUtcNow();
            if (dto?.Errors is { Count: > 0 } errors)
            {
                _blocks = [.. errors.Select(e => QueueBlocks.FromSearchError(e.ErrorType, e.Message, e.PenalizedSummonerId,
                    e.PenaltyTimeRemaining > 0 ? now + TimeSpan.FromSeconds(e.PenaltyTimeRemaining) : null))];
                _logger.LogInformation("Queue blocked: {Errors}", string.Join(", ", errors.Select(e => $"{e.ErrorType} {e.PenaltyTimeRemaining:0}s")));
            }

            // A leaver penalty's wait ("Penalized") counts as queued: the search starts by itself after it.
            var penalty = dto?.LowPriorityData?.PenaltyTimeRemaining ?? 0;
            var queued = dto is not null
                && (dto.IsCurrentlyInQueue || penalty > 0 || dto.SearchState == "Penalized");

            if (!queued)
            {
                Search = null;
            }
            else
            {
                var startedAt = now - TimeSpan.FromSeconds(dto!.TimeInQueue);
                if (Search is { } current && current.Queue.Id == dto.QueueId
                    && (startedAt - current.StartedAt).Duration() < ResyncThreshold)
                    startedAt = current.StartedAt;

                if (dto!.Errors is not { Count: > 0 })
                    _blocks = [];
                Search = new SearchState(
                    Queues.Get(dto.QueueId),
                    startedAt,
                    TimeSpan.FromSeconds(dto.EstimatedQueueTime),
                    penalty > 0 ? TimeSpan.FromSeconds(penalty) : null,
                    penalty > 0 ? now + TimeSpan.FromSeconds(penalty) : null);
            }
        }

        Changed?.Invoke();
    }

    private async Task<LcuResult> LogFailure(Task<LcuResult> action, string what)
    {
        var result = await action;
        if (!result.IsSuccess)
            _logger.LogWarning("Couldn't {Action}: {Error}", what, result.Error);
        return result;
    }
}
