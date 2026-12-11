using LeagueCompanion.Lcu.Dtos;

namespace LeagueCompanion.Lcu.Endpoints;

public interface IChatApi
{
    Task<LcuResult<List<ChatConversation>>> GetConversationsAsync(CancellationToken ct = default);

    Task<LcuResult<List<ChatMessageDto>>> GetMessagesAsync(string conversationId, CancellationToken ct = default);

    /// <param name="type">"chat" for DMs, "groupchat" for rooms: the types the client reports back.</param>
    Task<LcuResult> SendMessageAsync(string conversationId, string body, string type, CancellationToken ct = default);

    /// <summary>Starts a DM with a friend (their chat id) if there isn't one yet.</summary>
    Task<LcuResult> CreateDirectConversationAsync(string friendId, CancellationToken ct = default);

    /// <summary>Tells the client which conversation I'm looking at, which also marks it read.</summary>
    Task<LcuResult> SetActiveConversationAsync(string conversationId, CancellationToken ct = default);

    /// <summary>
    /// Joins a group room, e.g. the party's. The official interface does this itself when it shows the lobby;
    /// without it running, nobody joins and the room only appears once someone else talks.
    /// </summary>
    /// <param name="type">"customGame" for the party room (what the client reports for it).</param>
    Task<LcuResult> JoinRoomAsync(string roomId, string type, string? password, MucJwt? jwt, CancellationToken ct = default);

    /// <summary>A conversation was created or changed (full object), or ended (null).</summary>
    event Action<string, ChatConversation?>? ConversationChanged;

    /// <summary>A new message. Raised for Create events only: Deletes come when rooms close.</summary>
    event Action<string, ChatMessageDto>? MessageReceived;

    /// <summary>A room member joined or changed. The string is the conversation id.</summary>
    event Action<string, ChatParticipant>? ParticipantChanged;
}

public sealed class ChatApi : IChatApi
{
    private const string ConversationsPath = "/lol-chat/v1/conversations";

    private readonly LcuClient _client;

    public ChatApi(LcuClient client)
    {
        _client = client;
        _client.SubscribeTree(ConversationsPath + "/", OnEvent);
    }

    public event Action<string, ChatConversation?>? ConversationChanged;

    public event Action<string, ChatMessageDto>? MessageReceived;

    public event Action<string, ChatParticipant>? ParticipantChanged;

    public Task<LcuResult<List<ChatConversation>>> GetConversationsAsync(CancellationToken ct = default) =>
        _client.GetAsync<List<ChatConversation>>(ConversationsPath, ct);

    public Task<LcuResult<List<ChatMessageDto>>> GetMessagesAsync(string conversationId, CancellationToken ct = default) =>
        _client.GetAsync<List<ChatMessageDto>>($"{ConversationsPath}/{Escape(conversationId)}/messages", ct);

    public Task<LcuResult> SendMessageAsync(string conversationId, string body, string type, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, $"{ConversationsPath}/{Escape(conversationId)}/messages", new { body, type }, ct);

    public Task<LcuResult> CreateDirectConversationAsync(string friendId, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, ConversationsPath, new { id = friendId, type = "chat" }, ct);

    public Task<LcuResult> SetActiveConversationAsync(string conversationId, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Put, $"{ConversationsPath}/active", new { id = conversationId }, ct);

    public Task<LcuResult> JoinRoomAsync(string roomId, string type, string? password, MucJwt? jwt, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, ConversationsPath, new
        {
            id = roomId,
            type,
            password,
            mucJwtDto = jwt is null ? null : new
            {
                jwt = jwt.Jwt,
                channelClaim = jwt.ChannelClaim,
                domain = jwt.Domain,
                targetRegion = jwt.TargetRegion,
            },
        }, ct);

    private static string Escape(string id) => Uri.EscapeDataString(id);

    // Conversation ids contain '@' and '.', never '/', so the rest of the URI splits cleanly:
    //   {id}  |  {id}/messages/{messageId}  |  {id}/participants/{pid}  |  {id}/participants
    private void OnEvent(string rest, LcuEvent evt)
    {
        var parts = rest.Split('/');
        switch (parts)
        {
            case [var id]:
                if (_client.TryRead<ChatConversation>(evt, out var conversation))
                    ConversationChanged?.Invoke(id, conversation);
                break;

            case [var id, "messages", _] when evt.EventType == "Create":
                if (_client.TryRead<ChatMessageDto>(evt, out var message) && message is not null)
                    MessageReceived?.Invoke(id, message);
                break;

            case [var id, "participants", _] when evt.EventType != "Delete":
                if (_client.TryRead<ChatParticipant>(evt, out var participant) && participant is not null)
                    ParticipantChanged?.Invoke(id, participant);
                break;
        }
    }
}
