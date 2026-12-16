using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using LeagueCompanion.App.Services;
using LeagueCompanion.Core.Chat;
using LeagueCompanion.Core.Lobby;
using LeagueCompanion.Core.Social;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Lcu.Endpoints;

namespace LeagueCompanion.App.ViewModels;

/// <summary>An incoming ("in") or outgoing friend request.</summary>
public sealed record FriendRequestRow(FriendRequest Request, string Name, bool Incoming)
{
    public bool Outgoing => !Incoming;

    public string Detail => Incoming ? "wants to be your friend" : "request sent";
}

public sealed record FriendRow(
    FriendState Friend,
    string StatusText,
    IBrush Dot,
    bool CanInvite,
    bool IsInvited,
    bool CanJoin,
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
    private readonly ISocialApi _social;

    // Friends invited from this app since the lobby was created. The client tracks invites too, but
    // their pending state isn't confirmed yet, so this is just to stop double-clicks and show feedback.
    private readonly HashSet<string> _invited = [];

    public FriendsViewModel(
        FriendsService friends, LobbyService lobby, ChatService chat, ChatViewModel chatScreen, ProfileViewModel profile,
        AssetImageCache images, ISocialApi social)
    {
        _social = social;
        _social.FriendRequestsChanged += () => _ = RefreshRequestsAsync();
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
        _ = RefreshRequestsAsync();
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

    /// <summary>The "Name#Tag" typed into the add-friend box.</summary>
    [ObservableProperty]
    public partial string AddFriendText { get; set; } = "";

    [ObservableProperty]
    public partial string? AddFriendResult { get; set; }

    [ObservableProperty]
    public partial bool AddFriendFailed { get; set; }

    [RelayCommand]
    private async Task AddFriendAsync()
    {
        var text = AddFriendText.Trim();
        var hash = text.LastIndexOf('#');
        if (hash <= 0 || hash == text.Length - 1)
        {
            AddFriendFailed = true;
            AddFriendResult = "Enter a Riot ID like Name#TAG.";
            return;
        }

        var result = await _social.SendFriendRequestAsync(text[..hash].Trim(), text[(hash + 1)..].Trim());
        AddFriendFailed = !result.IsSuccess;
        AddFriendResult = result.IsSuccess ? $"Friend request sent to {text}." : $"Couldn't add {text}: {result.Error.Message} (HTTP {result.Error.StatusCode?.ToString() ?? "?"})";
        if (result.IsSuccess)
            AddFriendText = "";
    }

    [ObservableProperty]
    public partial IReadOnlyList<FriendRequestRow> Requests { get; set; } = [];

    [ObservableProperty]
    public partial string RequestsHeader { get; set; } = "Requests";

    public bool HasRequests => Requests.Count > 0;

    /// <summary>Incoming requests waiting on me.</summary>
    [ObservableProperty]
    public partial int IncomingCount { get; set; }

    partial void OnRequestsChanged(IReadOnlyList<FriendRequestRow> value) => OnPropertyChanged(nameof(HasRequests));

    private async Task RefreshRequestsAsync()
    {
        var result = await _social.GetFriendRequestsAsync();
        if (!result.IsSuccess)
            return;

        var rows = result.Value
            .Where(r => r.Id is { Length: > 0 })
            .Select(r => new FriendRequestRow(
                r,
                !string.IsNullOrEmpty(r.GameName) ? $"{r.GameName}#{r.TagLine}" : r.Name ?? r.Id!,
                !string.Equals(r.Direction, "out", StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(r => r.Incoming)
            .ToList();

        Dispatcher.UIThread.Post(() =>
        {
            Requests = rows;
            IncomingCount = rows.Count(r => r.Incoming);
            RequestsHeader = IncomingCount > 0 ? $"Requests ({IncomingCount} new)" : $"Requests ({rows.Count})";
        });
    }

    // Sending a request to someone who already asked me accepts theirs.
    [RelayCommand]
    private async Task AcceptRequestAsync(FriendRequestRow row)
    {
        var r = row.Request;
        var result = !string.IsNullOrEmpty(r.GameName)
            ? await _social.SendFriendRequestAsync(r.GameName, r.TagLine ?? "")
            : await _social.SendFriendRequestAsync(r.Name?.Split('#')[0] ?? "", r.Name?.Split('#').ElementAtOrDefault(1) ?? "");
        ErrorMessage = result.IsSuccess ? null : $"Couldn't accept {row.Name}: {result.Error.Message}";
        await RefreshRequestsAsync();
    }

    [RelayCommand]
    private async Task RemoveRequestAsync(FriendRequestRow row)
    {
        var result = await _social.RemoveFriendRequestAsync(row.Request.Id!);
        ErrorMessage = result.IsSuccess ? null : $"Couldn't remove the request: {result.Error.Message}";
        await RefreshRequestsAsync();
    }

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
    private async Task JoinAsync(FriendRow row)
    {
        if (row.Friend.JoinPartyId is not { } partyId)
            return;

        var result = await _lobby.JoinPartyAsync(partyId);
        ErrorMessage = result.IsSuccess ? null : $"Couldn't join {row.Name}'s party: {result.Error.Message}";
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
                CanInvite: lobby is { CanInvite: true } && f.CanBeInvited && !f.CanJoinParty
                    && !partyPuuids.Contains(f.Puuid) && !_invited.Contains(f.Puuid),
                IsInvited: _invited.Contains(f.Puuid) && !partyPuuids.Contains(f.Puuid),
                CanJoin: f.CanJoinParty && !partyPuuids.Contains(f.Puuid),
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
