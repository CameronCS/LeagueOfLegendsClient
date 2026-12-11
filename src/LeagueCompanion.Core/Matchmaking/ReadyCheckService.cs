using LeagueCompanion.Core.Settings;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Endpoints;
using Microsoft.Extensions.Logging;
using ReadyCheckDto = LeagueCompanion.Lcu.Dtos.ReadyCheck;

namespace LeagueCompanion.Core.Matchmaking;

public enum ReadyCheckResponse
{
    None,
    Accepted,
    Declined,
}

/// <summary>An active ready check (a popped match waiting for everyone to accept).</summary>
public sealed record ReadyCheckState(ReadyCheckResponse MyResponse);

/// <summary>Tracks ready checks, accepts/declines them, and auto-accepts if the user turned that on.</summary>
public sealed class ReadyCheckService : IDisposable
{
    private readonly ILcuConnection _connection;
    private readonly IMatchmakingApi _api;
    private readonly ISettingsStore _settings;
    private readonly ILogger<ReadyCheckService> _logger;
    private readonly Lock _lock = new();

    public ReadyCheckService(
        ILcuConnection connection, IMatchmakingApi api, ISettingsStore settings, ILogger<ReadyCheckService> logger)
    {
        _connection = connection;
        _api = api;
        _settings = settings;
        _logger = logger;

        _connection.StateChanged += OnConnectionStateChanged;
        _api.ReadyCheckChanged += Apply;

        if (_connection.State == LcuConnectionState.Connected)
            _ = RefreshAsync();
    }

    /// <summary>The active ready check, or null when none is in progress.</summary>
    public ReadyCheckState? Current { get; private set; }

    /// <summary>Message from the last failed accept/decline (including auto-accept), or null.</summary>
    public string? LastError { get; private set; }

    /// <summary>Raised on a background thread whenever <see cref="Current"/> or <see cref="LastError"/> changes.</summary>
    public event Action? Changed;

    /// <summary>Raised once when a new ready check starts. Use it for sound and bringing the window forward.</summary>
    public event Action? Popped;

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        var result = await _api.GetReadyCheckAsync(ct);
        if (result.IsSuccess)
            Apply(result.Value);
        else if (result.Error is { Kind: LcuErrorKind.HttpError, StatusCode: 404 })
            Apply(null);
        else
            _logger.LogWarning("Couldn't read ready check: {Error}", result.Error);
    }

    public Task<LcuResult> AcceptAsync() => RespondAsync(_api.AcceptReadyCheckAsync(), "accept");

    public Task<LcuResult> DeclineAsync() => RespondAsync(_api.DeclineReadyCheckAsync(), "decline");

    public void Dispose()
    {
        _connection.StateChanged -= OnConnectionStateChanged;
        _api.ReadyCheckChanged -= Apply;
    }

    internal static ReadyCheckResponse ParseResponse(string? value) => value switch
    {
        "Accepted" => ReadyCheckResponse.Accepted,
        "Declined" => ReadyCheckResponse.Declined,
        _ => ReadyCheckResponse.None,
    };

    private void OnConnectionStateChanged(LcuConnectionState state)
    {
        if (state == LcuConnectionState.Connected)
            _ = RefreshAsync();
        else
            Apply(null);
    }

    private void Apply(ReadyCheckDto? dto)
    {
        // Only "InProgress" means there's something to answer. EveryoneReady is followed by a Delete
        // within milliseconds, and if someone declines we're back in queue, so both end the popup.
        var next = dto is { State: "InProgress" } ? new ReadyCheckState(ParseResponse(dto.PlayerResponse)) : null;

        bool popped;
        lock (_lock)
        {
            if (next == Current)
                return;

            popped = Current is null && next is not null;
            Current = next;
            if (popped)
                LastError = null;
        }

        Changed?.Invoke();

        if (!popped)
            return;

        Popped?.Invoke();
        if (_settings.Current.AutoAcceptReadyCheck && next!.MyResponse == ReadyCheckResponse.None)
        {
            _logger.LogInformation("Auto-accepting ready check");
            _ = AcceptAsync();
        }
    }

    private async Task<LcuResult> RespondAsync(Task<LcuResult> action, string verb)
    {
        var result = await action;
        if (!result.IsSuccess)
            _logger.LogWarning("Couldn't {Verb} ready check: {Error}", verb, result.Error);

        lock (_lock)
            LastError = result.IsSuccess ? null : $"Couldn't {verb}: {result.Error.Message}";
        Changed?.Invoke();

        return result;
    }
}
