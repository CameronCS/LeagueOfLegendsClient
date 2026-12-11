using System.Collections.Immutable;
using System.Globalization;
using LeagueCompanion.Core.Summoner;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Lcu.Endpoints;
using Microsoft.Extensions.Logging;

namespace LeagueCompanion.Core.Chat;

public enum ConversationKind
{
    /// <summary>A DM with one player. Its id is that player's chat id, the same as their friend id.</summary>
    Direct,
    ChampSelect,
    /// <summary>Any other group room: lobby, post-game, custom game.</summary>
    Room,
}

public sealed record ChatMessage(
    string Id,
    string SenderPuuid,
    string SenderName,
    string Body,
    DateTimeOffset Timestamp,
    bool IsMine,
    bool IsSystem);

public sealed record Conversation(
    string Id,
    ConversationKind Kind,
    string Title,
    ImmutableList<ChatMessage> Messages,
    int UnreadCount,
    bool HistoryLoaded);

/// <summary>DMs and room chats (champ select, lobby…), kept live from push events.</summary>
public sealed class ChatService : IDisposable
{
    /// <summary>Older messages are dropped past this, per conversation.</summary>
    internal const int MaxMessages = 200;

    private readonly ILcuConnection _connection;
    private readonly IChatApi _api;
    private readonly SummonerService _summoner;
    private readonly ILogger<ChatService> _logger;
    private readonly Lock _lock = new();
    private readonly StartupRetry _retry;

    private ImmutableDictionary<string, Conversation> _conversations = ImmutableDictionary<string, Conversation>.Empty;

    // Room members' names by conversation id, then puuid. Rooms don't name senders on the message itself.
    private readonly Dictionary<string, Dictionary<string, string>> _participants = [];

    public ChatService(ILcuConnection connection, IChatApi api, SummonerService summoner, ILogger<ChatService> logger)
    {
        _connection = connection;
        _api = api;
        _summoner = summoner;
        _logger = logger;
        _retry = new StartupRetry(connection, () => RefreshAsync());

        _connection.StateChanged += OnConnectionStateChanged;
        _api.ConversationChanged += OnConversationPushed;
        _api.MessageReceived += OnMessagePushed;
        _api.ParticipantChanged += OnParticipantPushed;

        if (_connection.State == LcuConnectionState.Connected)
            _ = RefreshAsync();
    }

    public IReadOnlyCollection<Conversation> Conversations => _conversations.Values.ToList();

    /// <summary>The current champ select's chat room, or null outside champ select.</summary>
    public Conversation? ChampSelectRoom => _conversations.Values.FirstOrDefault(c => c.Kind == ConversationKind.ChampSelect);

    /// <summary>The post-game lobby's chat room ("{gameId}-eog@lol-post-game…"), or null.</summary>
    public Conversation? PostGameRoom => _conversations.Values.FirstOrDefault(c =>
        c.Kind == ConversationKind.Room && c.Id.Contains("@lol-post-game.", StringComparison.Ordinal));

    /// <summary>The party lobby's chat room ("{uuid}@lol-pre-game…", normal and custom lobbies alike), or null.</summary>
    public Conversation? LobbyRoom => _conversations.Values.FirstOrDefault(c =>
        c.Kind == ConversationKind.Room && c.Id.Contains("@lol-pre-game.", StringComparison.Ordinal));

    /// <summary>The DM the player has open, if any. Its messages don't count as unread.</summary>
    public string? OpenConversationId { get; private set; }

    public FeatureStatus Status { get; private set; } = FeatureStatus.Available;

    /// <summary>Raised on a background thread.</summary>
    public event Action? Changed;

    /// <summary>A live message from someone else (not history). Raised on a background thread.</summary>
    public event Action<Conversation, ChatMessage>? MessageReceived;

    public Conversation? Get(string id) => _conversations.GetValueOrDefault(id);

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        var result = await _api.GetConversationsAsync(ct);
        if (!result.IsSuccess)
        {
            if (_retry.OnFailure(result.Error))
            {
                _logger.LogInformation("Chat not ready yet ({Error}); retrying", result.Error.Message);
                return;
            }

            _logger.LogWarning("Couldn't load chat: {Error}", result.Error);
            lock (_lock)
                Status = FeatureStatus.Unavailable($"Couldn't load chat ({result.Error.Message}).");
            Changed?.Invoke();
            return;
        }

        _retry.OnSuccess();
        lock (_lock)
        {
            var fresh = ImmutableDictionary.CreateBuilder<string, Conversation>();
            foreach (var dto in result.Value.Where(c => !string.IsNullOrEmpty(c.Id)))
                fresh[dto.Id!] = Merge(_conversations.GetValueOrDefault(dto.Id!), dto);
            _conversations = fresh.ToImmutable();
            Status = FeatureStatus.Available;
        }

        Changed?.Invoke();

        // Rooms are short-lived and shown as soon as they exist, so fetch what was said before we connected.
        foreach (var room in _conversations.Values.Where(c => c.Kind != ConversationKind.Direct && !c.HistoryLoaded))
            _ = LoadHistoryAsync(room.Id);
    }

    private readonly Dictionary<string, DateTimeOffset> _joinAttempts = [];
    private static readonly TimeSpan JoinRetry = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Joins a group room (the party's) if it isn't in the list yet, so its chat shows straight away instead
    /// of only after someone talks. Cheap to call often: it tries at most every few seconds per room.
    /// </summary>
    public async Task EnsureJoinedAsync(LeagueCompanion.Core.Lobby.RoomJoin room)
    {
        lock (_lock)
        {
            if (_conversations.ContainsKey(room.Id))
                return;
            var now = DateTimeOffset.UtcNow;
            if (_joinAttempts.TryGetValue(room.Id, out var last) && now - last < JoinRetry)
                return;
            _joinAttempts[room.Id] = now;
        }

        var result = await _api.JoinRoomAsync(room.Id, room.Type, room.Password, room.Jwt);
        if (result.IsSuccess)
        {
            _logger.LogInformation("Joined the party chat room");
            // The Create event usually follows; refresh anyway in case it doesn't.
            await RefreshAsync();
        }
        else
        {
            _logger.LogWarning("Couldn't join the party chat room: {Error}", result.Error);
        }
    }

    /// <summary>Opens a conversation: loads its history and marks it read.</summary>
    public async Task OpenAsync(string id)
    {
        lock (_lock)
        {
            OpenConversationId = id;
            Update(id, c => c with { UnreadCount = 0 });
        }

        Changed?.Invoke();

        if (Get(id) is { HistoryLoaded: false })
            await LoadHistoryAsync(id);

        // Keeps the real client's unread count in step with ours. Not essential, so only log a failure.
        var active = await _api.SetActiveConversationAsync(id);
        if (!active.IsSuccess)
            _logger.LogInformation("Couldn't mark conversation read in the client: {Error}", active.Error);
    }

    /// <summary>Opens my DM with a friend, starting one if we've never talked.</summary>
    public async Task<LcuResult> OpenDirectAsync(string friendId, string friendRiotId)
    {
        if (Get(friendId) is null)
        {
            var created = await _api.CreateDirectConversationAsync(friendId);
            if (!created.IsSuccess)
            {
                _logger.LogWarning("Couldn't start a conversation with {Friend}: {Error}", friendRiotId, created.Error);
                return created;
            }

            lock (_lock)
            {
                if (!_conversations.ContainsKey(friendId))
                    _conversations = _conversations.SetItem(friendId,
                        new Conversation(friendId, ConversationKind.Direct, friendRiotId, [], 0, HistoryLoaded: false));
            }
        }

        await OpenAsync(friendId);
        return LcuResult.Success();
    }

    public void CloseConversation()
    {
        lock (_lock)
            OpenConversationId = null;
        Changed?.Invoke();
    }

    /// <summary>Sends a message. It shows up when the client echoes it back as a new message.</summary>
    public async Task<LcuResult> SendAsync(string conversationId, string text)
    {
        var body = text.Trim();
        if (body.Length == 0)
            return new LcuError(LcuErrorKind.InvalidRequest, "Type a message first.");
        if (Get(conversationId) is not { } conversation)
            return new LcuError(LcuErrorKind.InvalidRequest, "That chat has ended.");

        var type = conversation.Kind == ConversationKind.Direct ? "chat" : "groupchat";
        var result = await _api.SendMessageAsync(conversationId, body, type);
        if (result.IsSuccess)
            _logger.LogInformation("Sent a {Type} message to {Kind} conversation", type, conversation.Kind);
        else
        {
            _logger.LogWarning("Couldn't send a {Type} message to {Kind} conversation: {Error}", type, conversation.Kind, result.Error);
            return await ExplainSendFailureAsync(conversation, result.Error);
        }

        return result;
    }

    // The client's own error body is often empty ("Error response for POST /chat/v5/messages:"), so say what it means.
    private async Task<LcuResult> ExplainSendFailureAsync(Conversation conversation, LcuError error)
    {
        if (conversation.Kind != ConversationKind.Direct && error.Kind == LcuErrorKind.HttpError)
        {
            // A room closes when someone dodges or the game starts. Re-read the list so a dead room stops being offered.
            await RefreshAsync();
            return new LcuError(LcuErrorKind.HttpError, "That chat has closed (someone left, or champ select ended).", error.StatusCode);
        }

        return string.IsNullOrWhiteSpace(error.Message) || error.Message.TrimEnd().EndsWith(':')
            ? new LcuError(error.Kind, "The League client refused the message.", error.StatusCode)
            : error;
    }

    public void Dispose()
    {
        _connection.StateChanged -= OnConnectionStateChanged;
        _api.ConversationChanged -= OnConversationPushed;
        _api.MessageReceived -= OnMessagePushed;
        _api.ParticipantChanged -= OnParticipantPushed;
    }

    internal static ConversationKind KindOf(string id, string? type) => type switch
    {
        "chat" => ConversationKind.Direct,
        "championSelect" => ConversationKind.ChampSelect,
        _ when id.Contains("@lol-champ-select.", StringComparison.Ordinal) => ConversationKind.ChampSelect,
        _ when id.Contains("@lol-", StringComparison.Ordinal) => ConversationKind.Room,
        null or "" => ConversationKind.Direct,
        _ => ConversationKind.Room,
    };

    private static string TitleFor(string id, ConversationKind kind, ChatConversation? dto) => kind switch
    {
        ConversationKind.Direct when !string.IsNullOrEmpty(dto?.GameName) => $"{dto.GameName}#{dto.GameTag}",
        ConversationKind.Direct => "Unknown",
        ConversationKind.ChampSelect => "Champ select",
        _ when id.Contains("@lol-pre-game.", StringComparison.Ordinal) => "Lobby",
        _ when id.Contains("@lol-post-game.", StringComparison.Ordinal) => "Post-game",
        _ => "Group chat",
    };

    // Call under _lock.
    private Conversation Merge(Conversation? existing, ChatConversation dto)
    {
        var id = dto.Id!;
        var kind = KindOf(id, dto.Type);
        return new Conversation(
            id,
            kind,
            TitleFor(id, kind, dto),
            existing?.Messages ?? [],
            id == OpenConversationId ? 0 : dto.UnreadMessageCount,
            existing?.HistoryLoaded ?? false);
    }

    // Call under _lock.
    private void Update(string id, Func<Conversation, Conversation> change)
    {
        if (_conversations.TryGetValue(id, out var conversation))
            _conversations = _conversations.SetItem(id, change(conversation));
    }

    private async Task LoadHistoryAsync(string id)
    {
        var result = await _api.GetMessagesAsync(id);
        if (!result.IsSuccess)
        {
            _logger.LogWarning("Couldn't load messages: {Error}", result.Error);
            return;
        }

        lock (_lock)
        {
            Update(id, c =>
            {
                // Messages pushed while the request was in flight are kept; history fills in before them.
                var known = c.Messages.Select(m => m.Id).ToHashSet();
                var history = result.Value.Select(m => ToMessage(c, m)).OfType<ChatMessage>().Where(m => !known.Contains(m.Id));
                var all = history.Concat(c.Messages).OrderBy(m => m.Timestamp).TakeLast(MaxMessages);
                return c with { Messages = [.. all], HistoryLoaded = true };
            });
        }

        Changed?.Invoke();
    }

    // Call under _lock.
    private ChatMessage? ToMessage(Conversation conversation, ChatMessageDto dto)
    {
        if (string.IsNullOrEmpty(dto.Id) || dto.Body is null)
            return null;

        var sender = dto.FromPuuid ?? "";
        var me = _summoner.Summoner;
        var isMine = me?.Puuid is { Length: > 0 } myPuuid && sender == myPuuid;
        var isSystem = dto.Type == "system";

        var name = isMine ? me!.GameName ?? "You"
            : conversation.Kind == ConversationKind.Direct ? conversation.Title.Split('#')[0]
            : _participants.GetValueOrDefault(conversation.Id)?.GetValueOrDefault(sender) ?? "Teammate";

        var body = (isSystem, dto.Body) switch
        {
            (true, "joined_room") => $"{name} joined the chat",
            (true, "left_room") => $"{name} left the chat",
            _ => dto.Body,
        };

        var timestamp = DateTimeOffset.TryParse(dto.Timestamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t)
            ? t
            : DateTimeOffset.UtcNow;

        return new ChatMessage(dto.Id, sender, name, body, timestamp, isMine, isSystem);
    }

    private void OnConversationPushed(string id, ChatConversation? dto)
    {
        bool isNewRoom;
        lock (_lock)
        {
            if (dto is null)
            {
                _conversations = _conversations.Remove(id);
                _participants.Remove(id);
                if (OpenConversationId == id)
                    OpenConversationId = null;
                isNewRoom = false;
            }
            else
            {
                var existing = _conversations.GetValueOrDefault(id);
                var merged = Merge(existing, dto with { Id = id });
                _conversations = _conversations.SetItem(id, merged);
                isNewRoom = existing is null && merged.Kind != ConversationKind.Direct;
            }
        }

        Changed?.Invoke();
        if (isNewRoom)
            _ = LoadHistoryAsync(id);
    }

    private void OnMessagePushed(string id, ChatMessageDto dto)
    {
        Conversation conversation;
        ChatMessage? message;
        lock (_lock)
        {
            // A message can arrive before its conversation's own event.
            if (!_conversations.TryGetValue(id, out var existing))
            {
                var kind = KindOf(id, null);
                existing = new Conversation(id, kind, TitleFor(id, kind, null), [], 0, HistoryLoaded: false);
            }

            message = ToMessage(existing, dto);
            if (message is null || existing.Messages.Any(m => m.Id == message.Id))
                return;

            var countsAsUnread = !message.IsMine && !message.IsSystem && !dto.IsHistorical && id != OpenConversationId;
            conversation = existing with
            {
                Messages = existing.Messages.Count >= MaxMessages
                    ? existing.Messages.RemoveAt(0).Add(message)
                    : existing.Messages.Add(message),
                UnreadCount = existing.UnreadCount + (countsAsUnread ? 1 : 0),
            };
            _conversations = _conversations.SetItem(id, conversation);
        }

        Changed?.Invoke();
        if (!message.IsMine && !message.IsSystem && !dto.IsHistorical)
            MessageReceived?.Invoke(conversation, message);
    }

    private void OnParticipantPushed(string id, ChatParticipant participant)
    {
        if (string.IsNullOrEmpty(participant.Puuid) || string.IsNullOrEmpty(participant.GameName))
            return;

        lock (_lock)
        {
            if (!_participants.TryGetValue(id, out var names))
                _participants[id] = names = [];
            names[participant.Puuid] = participant.GameName;
        }
    }

    private void OnConnectionStateChanged(LcuConnectionState state)
    {
        if (state == LcuConnectionState.Connected)
        {
            _ = RefreshAsync();
            return;
        }

        lock (_lock)
        {
            _conversations = ImmutableDictionary<string, Conversation>.Empty;
            _participants.Clear();
            OpenConversationId = null;
        }

        Changed?.Invoke();
    }
}
