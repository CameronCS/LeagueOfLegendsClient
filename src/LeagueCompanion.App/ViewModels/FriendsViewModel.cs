using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using LeagueCompanion.App.Services;
using LeagueCompanion.Core.Chat;
using LeagueCompanion.Core.Lobby;
using LeagueCompanion.Core.Social;

namespace LeagueCompanion.App.ViewModels;

public sealed record FriendRow(
    FriendState Friend,
    string StatusText,
    IBrush Dot,
    bool CanInvite,
    bool IsInvited,
    int UnreadCount,
    ICommand ViewProfile,
    RemoteImage? Icon = null)
{
    public bool HasUnread => UnreadCount > 0;

    public string UnreadText => UnreadCount > 9 ? "9+" : UnreadCount.ToString();

    public string Name => Friend.RiotId;

    public string? StatusMessage => Friend.StatusMessage;
}

/// <summary>The social sidebar: friends by status, with one-click lobby invites and a click to chat.</summary>
public sealed partial class FriendsViewModel : ViewModelBase
{
    private static readonly IBrush InGameBrush = new SolidColorBrush(Color.Parse("#58A6FF"));
    private static readonly IBrush OnlineBrush = new SolidColorBrush(Color.Parse("#3FB950"));
    private static readonly IBrush AwayBrush = new SolidColorBrush(Color.Parse("#D29922"));
    private static readonly IBrush BusyBrush = new SolidColorBrush(Color.Parse("#F85149"));
    private static readonly IBrush OfflineBrush = new SolidColorBrush(Color.Parse("#6E7681"));

    private readonly FriendsService _friends;
    private readonly LobbyService _lobby;
    private readonly ChatService _chat;
    private readonly ChatViewModel _chatScreen;
    private readonly ProfileViewModel _profile;
    private readonly AssetImageCache _images;

    // Friends invited from this app since the lobby was created. The client tracks invites too, but
    // their pending state isn't confirmed yet, so this is just to stop double-clicks and show feedback.
    private readonly HashSet<string> _invited = [];

    public FriendsViewModel(
        FriendsService friends, LobbyService lobby, ChatService chat, ChatViewModel chatScreen, ProfileViewModel profile,
        AssetImageCache images)
    {
        _images = images;
        _profile = profile;
        _friends = friends;
        _lobby = lobby;
        _chat = chat;
        _chatScreen = chatScreen;

        var syncFromServicesCoalesced = Ui.Coalesce(SyncFromServices);
        _friends.Changed += syncFromServicesCoalesced;
        _lobby.Changed += syncFromServicesCoalesced;
        _chat.Changed += syncFromServicesCoalesced;
        SyncFromServices();
    }

    [ObservableProperty]
    public partial IReadOnlyList<FriendRow> OnlineFriends { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<FriendRow> OfflineFriends { get; set; } = [];

    [ObservableProperty]
    public partial string OnlineHeader { get; set; } = "Online";

    /// <summary>For the badge on the friends button.</summary>
    [ObservableProperty]
    public partial int OnlineCount { get; set; }

    [ObservableProperty]
    public partial string OfflineHeader { get; set; } = "Offline";

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [RelayCommand]
    private async Task InviteAsync(FriendRow row)
    {
        _invited.Add(row.Friend.Puuid);
        SyncFromServices();

        var result = await _friends.InviteAsync(row.Friend);
        if (!result.IsSuccess)
            _invited.Remove(row.Friend.Puuid);

        ErrorMessage = result.IsSuccess ? null : $"Couldn't invite {row.Name}: {result.Error.Message}";
        SyncFromServices();
    }

    [RelayCommand]
    private Task OpenChatAsync(FriendRow row) => _chatScreen.OpenDirectAsync(row.Friend.Id, row.Name);

    private void SyncFromServices()
    {
        var lobby = _lobby.Lobby;
        if (lobby is null)
            _invited.Clear();

        var partyPuuids = lobby?.Members.Select(m => m.Puuid).ToHashSet() ?? [];
        var rows = _friends.Friends.Select(f => new FriendRow(
                f,
                f.StatusText,
                DotFor(f.Presence),
                CanInvite: lobby is { CanInvite: true } && f.CanBeInvited
                    && !partyPuuids.Contains(f.Puuid) && !_invited.Contains(f.Puuid),
                IsInvited: _invited.Contains(f.Puuid) && !partyPuuids.Contains(f.Puuid),
                UnreadCount: _chat.Get(f.Id)?.UnreadCount ?? 0,
                ViewProfile: new AsyncRelayCommand(() => _profile.OpenAsync(f.Puuid)),
                Icon: _images.ProfileIcon(f.IconId)))
            .ToList();

        OnlineFriends = rows.Where(r => r.Friend.IsOnline).ToList();
        OfflineFriends = rows.Where(r => !r.Friend.IsOnline).ToList();
        OnlineHeader = $"Online ({OnlineFriends.Count})";
        OnlineCount = OnlineFriends.Count;
        OfflineHeader = $"Offline ({OfflineFriends.Count})";

        if (_friends.Status.Message is { } message)
            ErrorMessage = message;
    }

    private static IBrush DotFor(Presence presence) => presence switch
    {
        Presence.InGame or Presence.InChampSelect or Presence.InQueue => InGameBrush,
        Presence.Online or Presence.Mobile or Presence.OtherGame => OnlineBrush,
        Presence.Away => AwayBrush,
        Presence.Busy => BusyBrush,
        _ => OfflineBrush,
    };
}
