using System.Collections.Immutable;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Lcu.Endpoints;
using Microsoft.Extensions.Logging;

namespace LeagueCompanion.Core.Social;

/// <summary>The friends list, kept live from per-friend push events, plus lobby invites.</summary>
public sealed class FriendsService : IDisposable
{
    private readonly ILcuConnection _connection;
    private readonly ISocialApi _api;
    private readonly ILogger<FriendsService> _logger;
    private readonly Lock _lock = new();
    private readonly StartupRetry _retry;

    // Keyed by chat id. Immutable so readers can enumerate a snapshot while events keep arriving.
    private ImmutableDictionary<string, FriendState> _friends = ImmutableDictionary<string, FriendState>.Empty;

    public FriendsService(ILcuConnection connection, ISocialApi api, ILogger<FriendsService> logger)
    {
        _connection = connection;
        _api = api;
        _logger = logger;
        _retry = new StartupRetry(connection, () => RefreshAsync());

        _connection.StateChanged += OnConnectionStateChanged;
        _api.FriendChanged += OnFriendPushed;

        if (_connection.State == LcuConnectionState.Connected)
            _ = RefreshAsync();
    }

    /// <summary>Sorted: most active first (in game, champ select, …), then by name.</summary>
    public IReadOnlyList<FriendState> Friends { get; private set; } = [];

    public FeatureStatus Status { get; private set; } = FeatureStatus.Available;

    /// <summary>Raised on a background thread.</summary>
    public event Action? Changed;

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        var result = await _api.GetFriendsAsync(ct);
        if (!result.IsSuccess)
        {
            if (_retry.OnFailure(result.Error))
            {
                _logger.LogInformation("Friends list not ready yet ({Error}); retrying", result.Error.Message);
                return;
            }

            _logger.LogWarning("Couldn't load friends: {Error}", result.Error);
            lock (_lock)
                Status = FeatureStatus.Unavailable($"Couldn't load your friends list ({result.Error.Message}).");
            Changed?.Invoke();
            return;
        }

        _retry.OnSuccess();

        var friends = result.Value
            .Select(FriendState.FromDto)
            .OfType<FriendState>()
            .ToImmutableDictionary(f => f.Id);

        lock (_lock)
        {
            _friends = friends;
            Status = FeatureStatus.Available;
            Publish();
        }

        Changed?.Invoke();
    }

    public async Task<LcuResult> InviteAsync(FriendState friend)
    {
        var result = await _api.InviteToLobbyAsync(friend.SummonerId, friend.Puuid);
        if (!result.IsSuccess)
            _logger.LogWarning("Couldn't invite a friend: {Error}", result.Error);
        return result;
    }

    public void Dispose()
    {
        _connection.StateChanged -= OnConnectionStateChanged;
        _api.FriendChanged -= OnFriendPushed;
    }

    internal static IReadOnlyList<FriendState> Sort(IEnumerable<FriendState> friends) =>
        friends.OrderBy(f => f.Presence)
            .ThenBy(f => f.RiotId, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    private void OnConnectionStateChanged(LcuConnectionState state)
    {
        if (state == LcuConnectionState.Connected)
        {
            _ = RefreshAsync();
            return;
        }

        lock (_lock)
        {
            _friends = _friends.Clear();
            Publish();
        }

        Changed?.Invoke();
    }

    private void OnFriendPushed(string id, Friend? dto)
    {
        lock (_lock)
        {
            _friends = dto is not null && FriendState.FromDto(dto) is { } friend
                ? _friends.SetItem(friend.Id, friend)
                : _friends.Remove(id);
            Publish();
        }

        Changed?.Invoke();
    }

    // Caller holds _lock.
    private void Publish() => Friends = Sort(_friends.Values);
}
