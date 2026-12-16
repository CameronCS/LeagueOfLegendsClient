using Avalonia.Threading;
using LeagueCompanion.App.Audio;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LeagueCompanion.App.Services;
using LeagueCompanion.Core.ChampSelect;
using LeagueCompanion.Core.GameData;
using LeagueCompanion.Core.Gameflow;
using LeagueCompanion.Core.Lobby;
using LeagueCompanion.Core.Matchmaking;
using LeagueCompanion.Core.RealClient;
using LeagueCompanion.Core.Settings;
using LeagueCompanion.Core.Summoner;
using LeagueCompanion.Lcu;

namespace LeagueCompanion.App.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    private readonly ILcuConnection _connection;
    private readonly GameflowService _gameflow;
    private readonly SummonerService _summoner;
    private readonly RealClientService _realClient;
    private readonly LobbyService _lobby;
    private readonly MatchmakingService _matchmaking;
    private readonly GameDataService _gameData;
    private readonly ChampSelectService _champSelect;
    private readonly ISettingsStore _settings;
    private readonly AssetImageCache _images;
    private readonly Dictionary<GameScreen, ScreenViewModel> _screens;
    private readonly LaunchViewModel _launchScreen;
    private readonly HomeViewModel _play;

    // Result of the last header action; shown in the warning banner alongside feature statuses.
    private string? _actionError;

    public MainWindowViewModel(
        ILcuConnection connection,
        GameflowService gameflow,
        SummonerService summoner,
        RealClientService realClient,
        LobbyService lobby,
        MatchmakingService matchmaking,
        GameDataService gameData,
        ChampSelectService champSelect,
        ISettingsStore settings,
        LaunchViewModel launchScreen,
        HomeViewModel home,
        LobbyViewModel lobbyScreen,
        MatchmakingViewModel matchmakingScreen,
        ChampSelectViewModel champSelectScreen,
        PostGameViewModel postGameScreen,
        ReadyCheckViewModel readyCheck,
        FriendsViewModel friends,
        ChatViewModel chat,
        ProfileViewModel profile,
        RuneEditorViewModel runeEditor,
        InvitesViewModel invites,
        AssetImageCache images,
        CollectionViewModel collection,
        ThemesViewModel themes,
        LootViewModel loot,
        BrowserViewModel browser,
        UpdateService updates,
        RosterViewModel roster)
    {
        Roster = roster;
        _updates = updates;
        _updates.Changed += () => Dispatcher.UIThread.Post(SyncUpdate);
        Browser = browser;
        Collection = collection;
        Loot = loot;
        Themes = themes;
        _images = images;
        ReadyCheck = readyCheck;
        Friends = friends;
        Chat = chat;
        Profile = profile;
        RuneEditor = runeEditor;
        Invites = invites;
        _connection = connection;
        _gameflow = gameflow;
        _summoner = summoner;
        _realClient = realClient;
        _lobby = lobby;
        _matchmaking = matchmaking;
        _gameData = gameData;
        _champSelect = champSelect;
        _settings = settings;
        _launchScreen = launchScreen;

        _screens = new Dictionary<GameScreen, ScreenViewModel>
        {
            [GameScreen.Home] = home,
            [GameScreen.Lobby] = lobbyScreen,
            [GameScreen.Matchmaking] = matchmakingScreen,
            [GameScreen.ChampSelect] = champSelectScreen,
            [GameScreen.InProgress] = new InProgressViewModel(),
            [GameScreen.EndOfGame] = postGameScreen,
        };

        AutoAcceptReadyCheck = settings.Current.AutoAcceptReadyCheck;
        CurrentScreen = _screens[GameScreen.Home];

        // The nav rail lights up whichever overlay is open, or Play when none is.
        foreach (var overlay in new System.ComponentModel.INotifyPropertyChanged[] { Profile, Collection, RuneEditor, Themes, Loot, Roster, Browser })
        {
            overlay.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != "IsOpen")
                    return;
                OnPropertyChanged(nameof(IsPlayActive));
                // A profile opened from the drawer (or any overlay) takes the stage; the drawer steps aside.
                if (!IsPlayActive)
                    IsSocialOpen = false;
            };
        }

        _champSelectScreen = champSelectScreen;
        Chat.Incoming += OnIncomingMessage;

        // "Invite" on an empty lobby slot opens the friends drawer.
        lobbyScreen.InviteRequested += () => IsSocialOpen = true;

        // Opening a direct message pulls the friends drawer out so you can see it.
        Chat.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ChatViewModel.HasDirect) && Chat.HasDirect)
                IsSocialOpen = true;
            else if (e.PropertyName == nameof(ChatViewModel.Room))
            {
                OnPropertyChanged(nameof(ShowRoomDock));
                OnPropertyChanged(nameof(IsRoomChatVisible));
                if (Chat.Room is null)
                    RoomUnread = 0;
            }
        };

        // "Change mode" in the lobby shows the Play screen over it until a mode is picked or it's cancelled.
        _play = home;
        var syncFromServicesCoalesced = Ui.Coalesce(SyncFromServices);
        _play.ChangeModeClosed += syncFromServicesCoalesced;
        _play.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(HomeViewModel.IsChangingMode))
                SyncFromServices();
        };

        // Services raise these on background threads; bindings must be updated on the UI thread.
        _connection.StateChanged += _ => Dispatcher.UIThread.Post(SyncFromServices);
        _gameflow.Changed += syncFromServicesCoalesced;
        _summoner.Changed += syncFromServicesCoalesced;
        _lobby.Changed += syncFromServicesCoalesced;
        _matchmaking.Changed += syncFromServicesCoalesced;
        _gameData.Changed += syncFromServicesCoalesced;
        _champSelect.Changed += syncFromServicesCoalesced;

        SyncFromServices();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConnectionText), nameof(IsConnected), nameof(IsReconnecting))]
    [NotifyCanExecuteChangedFor(nameof(ShowRealClientCommand), nameof(OpenRunesCommand), nameof(OpenCollectionCommand), nameof(OpenLootCommand))]
    public partial LcuConnectionState ConnectionState { get; set; }

    public bool IsConnected => ConnectionState == LcuConnectionState.Connected;

    public bool IsReconnecting => ConnectionState == LcuConnectionState.Reconnecting;

    public string ConnectionText => ConnectionState switch
    {
        LcuConnectionState.Connected => "Connected",
        LcuConnectionState.Reconnecting => "Reconnecting…",
        _ => "League isn't running",
    };

    [ObservableProperty]
    public partial string? SummonerName { get; set; }

    [ObservableProperty]
    public partial string? SummonerDetail { get; set; }

    /// <summary>Your profile icon for the header, or null before the summoner loads.</summary>
    [ObservableProperty]
    public partial RemoteImage? SummonerIcon { get; set; }

    [ObservableProperty]
    public partial string? PhaseText { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsInChampSelect), nameof(IsInLobby), nameof(ShowRoomDock), nameof(IsRoomChatVisible))]
    public partial ScreenViewModel CurrentScreen { get; set; }

    /// <summary>Champ select shows its own chat, so the drawer leaves it out.</summary>
    public bool IsInChampSelect => CurrentScreen is ChampSelectViewModel;

    public bool IsInLobby => CurrentScreen is LobbyViewModel;

    /// <summary>
    /// The top bar's Chat button, for the party chat in queue and after the game. The lobby and champ select
    /// show the chat on screen, so the button steps aside there.
    /// </summary>
    public bool ShowRoomDock => Chat.Room is not null && !IsInChampSelect && !IsInLobby;

    private readonly ChampSelectViewModel _champSelectScreen;

    /// <summary>The party chat panel, floating under the top bar's Chat button.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRoomChatVisible))]
    public partial bool IsRoomChatOpen { get; set; }

    public bool IsRoomChatVisible => IsRoomChatOpen && ShowRoomDock;

    partial void OnIsRoomChatOpenChanged(bool value)
    {
        if (value)
            RoomUnread = 0;
    }

    [RelayCommand]
    private void ToggleRoomChat() => IsRoomChatOpen = !IsRoomChatOpen;

    /// <summary>Party chat messages that came in while its panel was closed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRoomUnread))]
    public partial int RoomUnread { get; set; }

    public bool HasRoomUnread => RoomUnread > 0;

    /// <summary>Direct messages that came in while the friends drawer wasn't showing them.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDirectUnread))]
    public partial int DirectUnread { get; set; }

    public bool HasDirectUnread => DirectUnread > 0;

    /// <summary>New-message pop-ups, newest last. Each goes by itself after a few seconds.</summary>
    public System.Collections.ObjectModel.ObservableCollection<ChatToast> Toasts { get; } = [];

    private static readonly TimeSpan ToastLife = TimeSpan.FromSeconds(6);

    private void OnIncomingMessage(ChatToast toast)
    {
        if (toast.IsDirect)
        {
            if (IsSocialOpen && Chat.Direct?.Id == toast.ConversationId)
                return;
            DirectUnread++;
        }
        else
        {
            // Already on screen: the lobby's chat, champ select's, or the open panel.
            var inChampSelectChat = IsInChampSelect && _champSelectScreen.IsChatOpen;
            if (IsInLobby || inChampSelectChat || (IsRoomChatVisible && Chat.Room?.Id == toast.ConversationId))
                return;
            if (!IsInChampSelect)
                RoomUnread++;
        }

        Toasts.Add(toast);
        while (Toasts.Count > 3)
            Toasts.RemoveAt(0);
        DispatcherTimer.RunOnce(() => Toasts.Remove(toast), ToastLife);
    }

    /// <summary>Clicking a pop-up opens its chat.</summary>
    [RelayCommand]
    private async Task OpenToastAsync(ChatToast toast)
    {
        Toasts.Remove(toast);
        if (toast.IsDirect)
        {
            await Chat.OpenDirectAsync(toast.ConversationId, toast.Sender);
            IsSocialOpen = true;
        }
        else if (IsInChampSelect)
        {
            _champSelectScreen.IsChatOpen = true;
        }
        else if (IsInLobby)
        {
            // The lobby's chat is already on screen.
        }
        else
        {
            IsRoomChatOpen = true;
        }
    }

    [RelayCommand]
    private void DismissToast(ChatToast toast) => Toasts.Remove(toast);

    /// <summary>True when no overlay (profile, collection, runes, themes) is open: you're looking at the game screen.</summary>
    public bool IsPlayActive => !Profile.IsOpen && !Collection.IsOpen && !RuneEditor.IsOpen && !Themes.IsOpen && !Loot.IsOpen && !Roster.IsOpen && !Browser.IsOpen;

    /// <summary>The friends and chat drawer on the right.</summary>
    [ObservableProperty]
    public partial bool IsSocialOpen { get; set; }

    partial void OnIsSocialOpenChanged(bool value)
    {
        Sfx.Play(value ? SoundCue.Open : SoundCue.Close);
        if (value)
            DirectUnread = 0;
    }

    [RelayCommand]
    private void ToggleSocial() => IsSocialOpen = !IsSocialOpen;

    [RelayCommand]
    private void CloseSocial() => IsSocialOpen = false;

    /// <summary>Back to the game screen: closes whatever overlay is open.</summary>
    [RelayCommand]
    private void GoPlay() => CloseOverlays();

    [RelayCommand]
    private void OpenThemes()
    {
        CloseOverlays();
        Themes.OpenCommand.Execute(null);
    }

    private void CloseOverlays()
    {
        if (Profile.IsOpen)
            Profile.CloseCommand.Execute(null);
        if (Collection.IsOpen)
            Collection.CloseCommand.Execute(null);
        if (RuneEditor.IsOpen)
            RuneEditor.CloseCommand.Execute(null);
        if (Themes.IsOpen)
            Themes.CloseCommand.Execute(null);
        if (Loot.IsOpen)
            Loot.CloseCommand.Execute(null);
        if (Roster.IsOpen)
            Roster.CloseCommand.Execute(null);
        if (Browser.IsOpen)
            Browser.Hide();
    }

    /// <summary>The players of this or the last match, kept after champ select.</summary>
    public RosterViewModel Roster { get; }

    [RelayCommand]
    private void OpenRoster()
    {
        CloseOverlays();
        Roster.OpenCommand.Execute(null);
    }

    /// <summary>Shows or hides the built-in browser over whatever screen you're on.</summary>
    [RelayCommand]
    public void ToggleBrowser()
    {
        if (Browser.IsOpen)
        {
            Browser.Hide();
            return;
        }

        CloseOverlays();
        Browser.Show();
    }

    [ObservableProperty]
    public partial string? Warning { get; set; }

    /// <summary>The "Match found" popup, drawn over <see cref="CurrentScreen"/>.</summary>
    public ReadyCheckViewModel ReadyCheck { get; }

    public FriendsViewModel Friends { get; }

    public ChatViewModel Chat { get; }

    /// <summary>A player's profile, drawn over <see cref="CurrentScreen"/> while open.</summary>
    public ProfileViewModel Profile { get; }

    public BrowserViewModel Browser { get; }

    /// <summary>Rune pages, drawn over <see cref="CurrentScreen"/> while open.</summary>
    public RuneEditorViewModel RuneEditor { get; }

    [RelayCommand(CanExecute = nameof(IsConnected))]
    private Task OpenRunesAsync()
    {
        CloseOverlays();
        return RuneEditor.OpenAsync();
    }

    /// <summary>Champions and skins, drawn over <see cref="CurrentScreen"/> while open.</summary>
    public CollectionViewModel Collection { get; }

    [RelayCommand(CanExecute = nameof(IsConnected))]
    private Task OpenCollectionAsync()
    {
        CloseOverlays();
        return Collection.OpenAsync();
    }

    /// <summary>Hextech crafting, drawn over <see cref="CurrentScreen"/> while open.</summary>
    public LootViewModel Loot { get; }

    [RelayCommand(CanExecute = nameof(IsConnected))]
    private Task OpenLootAsync()
    {
        CloseOverlays();
        return Loot.OpenAsync();
    }

    public InvitesViewModel Invites { get; }

    /// <summary>The Themes screen, drawn over <see cref="CurrentScreen"/> while open.</summary>
    public ThemesViewModel Themes { get; }

    private readonly UpdateService _updates;

    /// <summary>A newer version is downloaded and waiting for a restart.</summary>
    [ObservableProperty]
    public partial bool UpdateReady { get; set; }

    [ObservableProperty]
    public partial string UpdateTip { get; set; } = "";

    private void SyncUpdate()
    {
        UpdateReady = _updates.ReadyVersion is not null;
        UpdateTip = _updates.ReadyVersion is { } v ? $"Version {v} is ready: restart to update" : "";
    }

    [RelayCommand]
    private void ApplyUpdate() => _updates.ApplyAndRestart();

    [ObservableProperty]
    public partial bool AutoAcceptReadyCheck { get; set; }

    partial void OnAutoAcceptReadyCheckChanged(bool value)
    {
        if (value != _settings.Current.AutoAcceptReadyCheck)
            _settings.Update(s => s with { AutoAcceptReadyCheck = value });
    }

    [RelayCommand]
    private Task OpenMyProfileAsync()
    {
        if (_summoner.Summoner?.Puuid is not { Length: > 0 } puuid)
            return Task.CompletedTask;
        CloseOverlays();
        return Profile.OpenAsync(puuid);
    }

    [RelayCommand(CanExecute = nameof(IsConnected))]
    private Task ShowRealClientAsync() => RunActionAsync(_realClient.ShowAsync(), "Couldn't open the League client");

    private async Task RunActionAsync(Task<LcuResult> action, string failurePrefix)
    {
        var result = await action;
        _actionError = result.IsSuccess ? null : $"{failurePrefix}: {result.Error.Message}";
        SyncFromServices();
    }

    private GameScreen? _lastScreen;

    /// <summary>Sounds for the game moving on: into queue, and into the game.</summary>
    private void PlayFlowSounds(GameScreen? screen)
    {
        if (_lastScreen is { } previous && screen is { } current && previous != current)
        {
            if (current == GameScreen.InProgress)
                Sfx.Play(SoundCue.GameStart);
            else if (current == GameScreen.Matchmaking && previous == GameScreen.Lobby)
                Sfx.Play(SoundCue.QueueStart);
        }
        _lastScreen = screen;
    }

    private void SyncFromServices()
    {
        ConnectionState = _connection.State;

        var summoner = _summoner.Summoner;
        SummonerName = summoner is null ? null : $"{summoner.GameName}#{summoner.TagLine}";
        SummonerDetail = summoner is null ? null : $"Level {summoner.SummonerLevel}";
        SummonerIcon = summoner is null ? null : _images.ProfileIcon(summoner.ProfileIconId);

        PhaseText = IsConnected ? $"Phase: {_gameflow.RawPhase}" : null;
        // Until the League client connects, the launch screen starts League and handles sign-in.
        // Leaving the lobby (queue popped, game started) ends any mode change in progress.
        if (_play.IsChangingMode && _gameflow.Screen != GameScreen.Lobby)
            _play.IsChangingMode = false;

        PlayFlowSounds(IsConnected ? _gameflow.Screen : null);

        CurrentScreen = !IsConnected ? _launchScreen
            : _play.IsChangingMode ? _play
            : _screens[_gameflow.Screen];

        var messages = new[]
            {
                _gameflow.Status.Message, _summoner.Status.Message, _lobby.Status.Message,
                _matchmaking.Status.Message, _gameData.Status.Message, _champSelect.Status.Message, _actionError,
            }
            .Where(m => m is not null);
        Warning = string.Join(Environment.NewLine, messages) is { Length: > 0 } text ? text : null;
    }
}
