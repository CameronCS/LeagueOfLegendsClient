using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Lcu.Endpoints;

namespace LeagueCompanion.Tests.Fakes;

internal sealed class FakeChatApi : IChatApi
{
    public List<ChatConversation> Conversations { get; } = [];

    /// <summary>Conversation id → its history.</summary>
    public Dictionary<string, List<ChatMessageDto>> History { get; } = [];

    public List<(string ConversationId, string Body, string Type)> Sent { get; } = [];

    public List<string> Created { get; } = [];

    public List<string> Activated { get; } = [];

    public List<string> Joined { get; } = [];

    public int GetMessagesCalls { get; private set; }

    public event Action<string, ChatConversation?>? ConversationChanged;

    public event Action<string, ChatMessageDto>? MessageReceived;

    public event Action<string, ChatParticipant>? ParticipantChanged;

    public Task<LcuResult<List<ChatConversation>>> GetConversationsAsync(CancellationToken ct = default) =>
        Task.FromResult(LcuResult<List<ChatConversation>>.Success([.. Conversations]));

    public Task<LcuResult<List<ChatMessageDto>>> GetMessagesAsync(string conversationId, CancellationToken ct = default)
    {
        GetMessagesCalls++;
        return Task.FromResult(LcuResult<List<ChatMessageDto>>.Success([.. History.GetValueOrDefault(conversationId) ?? []]));
    }

    public Task<LcuResult> SendMessageAsync(string conversationId, string body, string type, CancellationToken ct = default)
    {
        Sent.Add((conversationId, body, type));
        return Task.FromResult(LcuResult.Success());
    }

    public Task<LcuResult> CreateDirectConversationAsync(string friendId, CancellationToken ct = default)
    {
        Created.Add(friendId);
        return Task.FromResult(LcuResult.Success());
    }

    public Task<LcuResult> SetActiveConversationAsync(string conversationId, CancellationToken ct = default)
    {
        Activated.Add(conversationId);
        return Task.FromResult(LcuResult.Success());
    }

    public Task<LcuResult> JoinRoomAsync(string roomId, string type, string? password, MucJwt? jwt, CancellationToken ct = default)
    {
        Joined.Add(roomId);
        return Task.FromResult(LcuResult.Success());
    }

    public void PushConversation(string id, ChatConversation? conversation) => ConversationChanged?.Invoke(id, conversation);

    public void PushMessage(string conversationId, ChatMessageDto message) => MessageReceived?.Invoke(conversationId, message);

    public void PushParticipant(string conversationId, ChatParticipant participant) =>
        ParticipantChanged?.Invoke(conversationId, participant);
}
