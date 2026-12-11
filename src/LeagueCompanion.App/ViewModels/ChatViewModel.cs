using Avalonia.Threading;
using LeagueCompanion.App.Audio;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LeagueCompanion.Core.Chat;
using LeagueCompanion.Core.Gameflow;
using LeagueCompanion.Core.Lobby;
using LeagueCompanion.App.Services;

namespace LeagueCompanion.App.ViewModels;

public sealed record ChatMessageRow(ChatMessage Message)
{
    public string Sender => Message.SenderName;

    public string Body => Message.Body;

    public string TimeText => Message.Timestamp.ToLocalTime().ToString("HH:mm");

    public bool IsMine => Message.IsMine;

    public bool IsSystem => Message.IsSystem;

    public bool IsNormal => !Message.IsSystem;
}

/// <summary>A new message from someone else, for the pop-up notification.</summary>
/// <param name="Label">What kind of chat it's in: "MESSAGE", "PARTY CHAT", "CHAMP SELECT"...</param>
public sealed record ChatToast(string ConversationId, bool IsDirect, string Label, string Sender, string Body);

/// <summary>One open conversation: its messages and the box to type in.</summary>
public sealed partial class ConversationViewModel(ChatService chat, string id) : ViewModelBase
{
    public string Id { get; } = id;

    [ObservableProperty]
    public partial string Title { get; set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<ChatMessageRow> Messages { get; set; } = [];

    [ObservableProperty]
    public partial string Draft { get; set; } = "";

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    public partial bool IsSending { get; set; }

    [RelayCommand]
    private async Task SendAsync()
    {
        if (IsSending || string.IsNullOrWhiteSpace(Draft))
            return;

        IsSending = true;
        var text = Draft;
        try
        {
            var result = await chat.SendAsync(Id, text);
            if (result.IsSuccess)
            {
                // Only clear what was sent, in case the player kept typing meanwhile.
                if (Draft == text)
                    Draft = "";
                ErrorMessage = null;
            }
            else
            {
                ErrorMessage = $"Couldn't send: {result.Error.Message}";
            }
        }
        finally
        {
            IsSending = false;
        }
    }

    public void Sync()
    {
        if (chat.Get(Id) is not { } conversation)
            return;

        Title = conversation.Title;
        if (conversation.Messages.Count != Messages.Count
            || (Messages.Count > 0 && conversation.Messages[^1].Id != Messages[^1].Message.Id))
        {
            Messages = conversation.Messages.Select(m => new ChatMessageRow(m)).ToList();
        }
    }
}

/// <summary>The chats in the sidebar: the room I'm in (lobby, champ select, post-game), and the DM I have open.</summary>
public sealed partial class ChatViewModel : ViewModelBase
{
    private readonly ChatService _chat;
    private readonly GameflowService _gameflow;
    private readonly LobbyService _lobby;

    public ChatViewModel(ChatService chat, GameflowService gameflow, LobbyService lobby)
    {
        _chat = chat;
        _gameflow = gameflow;
        _lobby = lobby;
        // Join the party's room as soon as there is one, rather than waiting for someone to talk.
        var syncFromServiceCoalesced = Ui.Coalesce(SyncFromService);
        _lobby.Changed += syncFromServiceCoalesced;
        _chat.Changed += syncFromServiceCoalesced;
        // The client can keep champ select's and the post-game room around after they end, so the room
        // shown follows the phase rather than whichever rooms still exist.
        _gameflow.Changed += syncFromServiceCoalesced;
        _chat.MessageReceived += (conversation, message) => Dispatcher.UIThread.Post(() => OnMessageReceived(conversation, message));
        SyncFromService();
    }

    [ObservableProperty]
    public partial ConversationViewModel? Room { get; set; }

    /// <summary>"Champ select chat", "Post-game chat" or "Party chat".</summary>
    [ObservableProperty]
    public partial string RoomTitle { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDirect))]
    public partial ConversationViewModel? Direct { get; set; }

    public bool HasDirect => Direct is not null;

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    public async Task OpenDirectAsync(string friendId, string friendRiotId)
    {
        var result = await _chat.OpenDirectAsync(friendId, friendRiotId);
        ErrorMessage = result.IsSuccess ? null : $"Couldn't open chat with {friendRiotId}: {result.Error.Message}";
        SyncFromService();
    }

    [RelayCommand]
    private void CloseDirect() => _chat.CloseConversation();

    /// <summary>Someone else said something, in any chat (DMs not open included). The window decides whether to pop it up.</summary>
    public event Action<ChatToast>? Incoming;

    private void OnMessageReceived(Conversation conversation, ChatMessage message)
    {
        if (message.IsMine || message.IsSystem)
            return;

        Sfx.Play(SoundCue.Message);
        var label = conversation.Kind switch
        {
            ConversationKind.Direct => "MESSAGE",
            ConversationKind.ChampSelect => "CHAMP SELECT",
            _ when conversation.Id == Room?.Id => RoomTitle.ToUpperInvariant(),
            _ => "GROUP CHAT",
        };
        Incoming?.Invoke(new ChatToast(conversation.Id, conversation.Kind == ConversationKind.Direct, label,
            message.SenderName, message.Body));
    }

    private void SyncFromService()
    {
        // The group room for where you are now. Older rooms (champ select after a dodge or the game starting,
        // post-game after Play Again) can linger in the client's list, so the phase decides, not what exists.
        var phase = _gameflow.Phase;
        var partyRoom = _lobby.Lobby?.ChatRoom;
        if (partyRoom is not null && phase != GameflowPhase.ChampSelect)
            _ = _chat.EnsureJoinedAsync(partyRoom);

        // This lobby's own room first: an older party's can still be in the list.
        var lobbyRoom = (partyRoom is null ? null : _chat.Get(partyRoom.Id)) ?? _chat.LobbyRoom;
        var room = phase switch
        {
            GameflowPhase.ChampSelect => _chat.ChampSelectRoom ?? lobbyRoom,
            GameflowPhase.WaitingForStats or GameflowPhase.PreEndOfGame or GameflowPhase.EndOfGame =>
                _chat.PostGameRoom ?? lobbyRoom,
            _ => lobbyRoom,
        };
        Room = Track(Room, room?.Id);
        RoomTitle = room switch
        {
            null => "",
            { Kind: ConversationKind.ChampSelect } => "Champ select chat",
            _ when room.Id == _chat.PostGameRoom?.Id => "Post-game chat",
            _ => "Party chat",
        };
        Direct = Track(Direct, _chat.OpenConversationId);
    }

    // Keeps the same view model while the conversation stays the same, so the draft and scroll survive updates.
    private ConversationViewModel? Track(ConversationViewModel? current, string? id)
    {
        if (id is null || _chat.Get(id) is null)
            return null;

        var vm = current?.Id == id ? current : new ConversationViewModel(_chat, id);
        vm.Sync();
        return vm;
    }
}
