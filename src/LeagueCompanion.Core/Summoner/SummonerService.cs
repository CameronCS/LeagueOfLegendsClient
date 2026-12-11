using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Lcu.Endpoints;
using Microsoft.Extensions.Logging;

namespace LeagueCompanion.Core.Summoner;

/// <summary>The logged-in summoner. Loaded on connect, cleared on disconnect.</summary>
public sealed class SummonerService : IDisposable
{
    private readonly ILcuConnection _connection;
    private readonly ISummonerApi _api;
    private readonly ILogger<SummonerService> _logger;

    public SummonerService(ILcuConnection connection, ISummonerApi api, ILogger<SummonerService> logger)
    {
        _connection = connection;
        _api = api;
        _logger = logger;

        _connection.StateChanged += OnConnectionStateChanged;
        _api.CurrentSummonerChanged += OnSummonerPushed;

        if (_connection.State == LcuConnectionState.Connected)
            _ = RefreshAsync();
    }

    public SummonerProfile? Summoner { get; private set; }

    public FeatureStatus Status { get; private set; } = FeatureStatus.Available;

    /// <summary>Raised on a background thread.</summary>
    public event Action? Changed;

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        var result = await _api.GetCurrentSummonerAsync(ct);
        if (result.IsSuccess)
        {
            Set(result.Value, FeatureStatus.Available);
            return;
        }

        _logger.LogWarning("Couldn't load current summoner: {Error}", result.Error);
        Set(Summoner, FeatureStatus.Unavailable($"Couldn't load your profile ({result.Error.Message})."));
    }

    public void Dispose()
    {
        _connection.StateChanged -= OnConnectionStateChanged;
        _api.CurrentSummonerChanged -= OnSummonerPushed;
    }

    private void OnConnectionStateChanged(LcuConnectionState state)
    {
        if (state == LcuConnectionState.Connected)
            _ = RefreshAsync();
        else
            Set(null, FeatureStatus.Available);
    }

    private void OnSummonerPushed(SummonerProfile summoner) => Set(summoner, FeatureStatus.Available);

    private void Set(SummonerProfile? summoner, FeatureStatus status)
    {
        Summoner = summoner;
        Status = status;
        Changed?.Invoke();
    }
}
