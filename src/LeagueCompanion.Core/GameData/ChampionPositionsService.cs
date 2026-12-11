using System.Text.Json;
using LeagueCompanion.Core.Lobby;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Endpoints;
using Microsoft.Extensions.Logging;

namespace LeagueCompanion.Core.GameData;

/// <summary>The positions each champion is popular in, from the client's rune recommender. Loaded once per connection.</summary>
public sealed class ChampionPositionsService : IDisposable
{
    private readonly ILcuConnection _connection;
    private readonly IChampionPositionsApi _api;
    private readonly ILogger<ChampionPositionsService> _logger;
    private int _loading;

    public ChampionPositionsService(ILcuConnection connection, IChampionPositionsApi api, ILogger<ChampionPositionsService> logger)
    {
        _connection = connection;
        _api = api;
        _logger = logger;

        _connection.StateChanged += OnConnectionStateChanged;
        if (_connection.State == LcuConnectionState.Connected)
            _ = RefreshAsync();
    }

    /// <summary>Champion id to its positions, most popular first. Empty until loaded (or if loading failed).</summary>
    public IReadOnlyDictionary<int, IReadOnlyList<Position>> ByChampion { get; private set; } =
        new Dictionary<int, IReadOnlyList<Position>>();

    /// <summary>Raised on a background thread.</summary>
    public event Action? Changed;

    /// <summary>Loads the list if it isn't loaded yet.</summary>
    public Task EnsureLoadedAsync() => ByChampion.Count > 0 ? Task.CompletedTask : RefreshAsync();

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        if (Interlocked.Exchange(ref _loading, 1) == 1)
            return;
        try
        {
            var result = await _api.GetRecommendedPositionsAsync(ct);
            if (!result.IsSuccess)
            {
                _logger.LogWarning("Couldn't load champion positions: {Error}", result.Error);
                return;
            }

            ByChampion = Parse(result.Value);
            _logger.LogInformation("Champion positions loaded for {Count} champions", ByChampion.Count);
            if (ByChampion.Count == 0 && result.Value.Count > 0)
                _logger.LogWarning("Champion positions came back in an unexpected shape, e.g. {Sample}",
                    result.Value.First().Value.GetRawText());
            Changed?.Invoke();
        }
        finally
        {
            Volatile.Write(ref _loading, 0);
        }
    }

    public void Dispose() => _connection.StateChanged -= OnConnectionStateChanged;

    /// <summary>Accepts <c>{ "recommendedPositions": [...] }</c> or a bare array per champion; skips anything else.</summary>
    internal static IReadOnlyDictionary<int, IReadOnlyList<Position>> Parse(IReadOnlyDictionary<string, JsonElement> raw)
    {
        var result = new Dictionary<int, IReadOnlyList<Position>>();
        foreach (var (key, value) in raw)
        {
            if (!int.TryParse(key, out var championId))
                continue;

            var list = value.ValueKind switch
            {
                JsonValueKind.Array => value,
                JsonValueKind.Object when value.TryGetProperty("recommendedPositions", out var p) && p.ValueKind == JsonValueKind.Array => p,
                _ => default,
            };
            if (list.ValueKind != JsonValueKind.Array)
                continue;

            var positions = list.EnumerateArray()
                .Where(e => e.ValueKind == JsonValueKind.String)
                .Select(e => Positions.FromLcu(e.GetString()?.ToUpperInvariant()))
                .Where(p => p is not (Position.Unselected or Position.Fill))
                .Distinct()
                .ToList();
            if (positions.Count > 0)
                result[championId] = positions;
        }

        return result;
    }

    private void OnConnectionStateChanged(LcuConnectionState state)
    {
        if (state == LcuConnectionState.Connected)
            _ = RefreshAsync();
    }
}
