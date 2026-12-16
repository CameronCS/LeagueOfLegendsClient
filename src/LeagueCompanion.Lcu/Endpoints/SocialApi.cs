using LeagueCompanion.Lcu.Dtos;

namespace LeagueCompanion.Lcu.Endpoints;

public interface ISocialApi
{
    Task<LcuResult<List<Friend>>> GetFriendsAsync(CancellationToken ct = default);

    /// <summary>Invites a player to my lobby. Fails if I'm not in one or not allowed to invite.</summary>
    Task<LcuResult> InviteToLobbyAsync(long summonerId, string puuid, CancellationToken ct = default);

    /// <summary>Sends a friend request to a Riot ID.</summary>
    Task<LcuResult> SendFriendRequestAsync(string gameName, string tagLine, CancellationToken ct = default);

    Task<LcuResult<List<FriendRequest>>> GetFriendRequestsAsync(CancellationToken ct = default);

    /// <summary>Declines a request I received, or cancels one I sent.</summary>
    Task<LcuResult> RemoveFriendRequestAsync(string requestId, CancellationToken ct = default);

    /// <summary>Any friend request was added, changed or removed; re-read the list.</summary>
    event Action? FriendRequestsChanged;

    Task<LcuResult<List<ReceivedInvitation>>> GetReceivedInvitationsAsync(CancellationToken ct = default);

    Task<LcuResult> AcceptInvitationAsync(string invitationId, CancellationToken ct = default);

    Task<LcuResult> DeclineInvitationAsync(string invitationId, CancellationToken ct = default);

    /// <summary>A friend was added or changed (full object), or removed (null). The string is the friend's id.</summary>
    event Action<string, Friend?>? FriendChanged;

    /// <summary>The full list of received invitations after any change.</summary>
    event Action<List<ReceivedInvitation>>? InvitationsChanged;
}

public sealed class SocialApi : ISocialApi
{
    private const string FriendsPath = "/lol-chat/v1/friends";
    private const string FriendRequestsPath = "/lol-chat/v1/friend-requests";
    private const string InvitationsPath = "/lol-lobby/v2/received-invitations";

    private readonly LcuClient _client;

    public SocialApi(LcuClient client)
    {
        _client = client;
        _client.SubscribeItems<Friend>(FriendsPath + "/", (id, friend) => FriendChanged?.Invoke(id, friend));
        _client.SubscribeItems<FriendRequest>(FriendRequestsPath + "/", (_, _) => FriendRequestsChanged?.Invoke());
        _client.Subscribe<List<ReceivedInvitation>>(InvitationsPath, list => InvitationsChanged?.Invoke(list ?? []));
    }

    public event Action<string, Friend?>? FriendChanged;

    public event Action<List<ReceivedInvitation>>? InvitationsChanged;

    public event Action? FriendRequestsChanged;

    public Task<LcuResult<List<FriendRequest>>> GetFriendRequestsAsync(CancellationToken ct = default) =>
        _client.GetAsync<List<FriendRequest>>(FriendRequestsPath, ct);

    public Task<LcuResult> RemoveFriendRequestAsync(string requestId, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Delete, $"{FriendRequestsPath}/{Uri.EscapeDataString(requestId)}", ct: ct);

    public Task<LcuResult<List<ReceivedInvitation>>> GetReceivedInvitationsAsync(CancellationToken ct = default) =>
        _client.GetAsync<List<ReceivedInvitation>>(InvitationsPath, ct);

    public Task<LcuResult> AcceptInvitationAsync(string invitationId, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, $"{InvitationsPath}/{Uri.EscapeDataString(invitationId)}/accept", ct: ct);

    public Task<LcuResult> DeclineInvitationAsync(string invitationId, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, $"{InvitationsPath}/{Uri.EscapeDataString(invitationId)}/decline", ct: ct);

    // Not yet confirmed against a live client.
    public async Task<LcuResult> SendFriendRequestAsync(string gameName, string tagLine, CancellationToken ct = default)
    {
        var result = await _client.SendAsync(HttpMethod.Post, "/lol-chat/v2/friend-requests", new { gameName, tagLine }, ct);
        if (result.IsSuccess || result.Error.Kind != LcuErrorKind.HttpError)
            return result;

        // Older body shape: the whole Riot ID as "name". If that fails too, report the first error.
        var fallback = await _client.SendAsync(HttpMethod.Post, "/lol-chat/v1/friend-requests", new { name = $"{gameName}#{tagLine}" }, ct);
        return fallback.IsSuccess ? fallback : result;
    }

    public Task<LcuResult<List<Friend>>> GetFriendsAsync(CancellationToken ct = default) =>
        _client.GetAsync<List<Friend>>(FriendsPath, ct);

    // Not yet confirmed against a live client. The body mirrors the invitation objects the lobby
    // itself reports (which carry both toSummonerId and toPuuid).
    public Task<LcuResult> InviteToLobbyAsync(long summonerId, string puuid, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, "/lol-lobby/v2/lobby/invitations",
            new[] { new { toSummonerId = summonerId, toPuuid = puuid } }, ct);
}
