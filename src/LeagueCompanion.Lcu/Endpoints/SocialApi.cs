using LeagueCompanion.Lcu.Dtos;

namespace LeagueCompanion.Lcu.Endpoints;

public interface ISocialApi
{
    Task<LcuResult<List<Friend>>> GetFriendsAsync(CancellationToken ct = default);

    /// <summary>Invites a player to my lobby. Fails if I'm not in one or not allowed to invite.</summary>
    Task<LcuResult> InviteToLobbyAsync(long summonerId, string puuid, CancellationToken ct = default);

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
    private const string InvitationsPath = "/lol-lobby/v2/received-invitations";

    private readonly LcuClient _client;

    public SocialApi(LcuClient client)
    {
        _client = client;
        _client.SubscribeItems<Friend>(FriendsPath + "/", (id, friend) => FriendChanged?.Invoke(id, friend));
        _client.Subscribe<List<ReceivedInvitation>>(InvitationsPath, list => InvitationsChanged?.Invoke(list ?? []));
    }

    public event Action<string, Friend?>? FriendChanged;

    public event Action<List<ReceivedInvitation>>? InvitationsChanged;

    public Task<LcuResult<List<ReceivedInvitation>>> GetReceivedInvitationsAsync(CancellationToken ct = default) =>
        _client.GetAsync<List<ReceivedInvitation>>(InvitationsPath, ct);

    public Task<LcuResult> AcceptInvitationAsync(string invitationId, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, $"{InvitationsPath}/{Uri.EscapeDataString(invitationId)}/accept", ct: ct);

    public Task<LcuResult> DeclineInvitationAsync(string invitationId, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, $"{InvitationsPath}/{Uri.EscapeDataString(invitationId)}/decline", ct: ct);

    public Task<LcuResult<List<Friend>>> GetFriendsAsync(CancellationToken ct = default) =>
        _client.GetAsync<List<Friend>>(FriendsPath, ct);

    // Not yet confirmed against a live client. The body mirrors the invitation objects the lobby
    // itself reports (which carry both toSummonerId and toPuuid).
    public Task<LcuResult> InviteToLobbyAsync(long summonerId, string puuid, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, "/lol-lobby/v2/lobby/invitations",
            new[] { new { toSummonerId = summonerId, toPuuid = puuid } }, ct);
}
