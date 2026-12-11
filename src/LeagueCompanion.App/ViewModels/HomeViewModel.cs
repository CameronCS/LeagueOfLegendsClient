using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LeagueCompanion.Core.GameModes;
using LeagueCompanion.Core.Lobby;
using LeagueCompanion.Core.Summoner;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.App.Services;

namespace LeagueCompanion.App.ViewModels;

public enum PlayTab
{
    PvP,
    CoopVsAi,
    Training,
    Custom,
}

public sealed record PlayTabOption(PlayTab Tab, string Name);

public sealed record ModeTileRow(ModeTile Tile)
{
    public string Name => Tile.Name;

    public string Detail => Tile.Queues.Count == 1 ? Tile.Queues[0].Name : $"{Tile.Queues.Count} queues";

    public bool IsLimitedTime => Tile.IsLimitedTime;
}

/// <param name="Blocker">Why it can't be picked right now (level, party size), or null.</param>
public sealed record QueueRow(QueueOption Queue, string? Blocker)
{
    public string Name => Queue.Name;

    public string? Description => Queue.Description;

    public bool IsAvailable => Blocker is null;

    public bool IsRanked => Queue.IsRanked;
}

public sealed record SpectatorOption(string Policy, string Name);

/// <summary>
/// The Play screen: PvP / Co-op vs. AI / Training / Custom, then a mode, then a queue, like the
/// official client. Also opens over the lobby to change mode.
/// </summary>
public sealed partial class HomeViewModel : ScreenViewModel
{
    private readonly GameModesService _modes;
    private readonly CustomGamesService _customGames;
    private readonly LobbyService _lobby;
    private readonly SummonerService _summoner;
    private bool _syncing;

    public HomeViewModel(GameModesService modes, CustomGamesService customGames, LobbyService lobby, SummonerService summoner)
    {
        _modes = modes;
        _customGames = customGames;
        _lobby = lobby;
        _summoner = summoner;

        var syncCoalesced = Ui.Coalesce(Sync);
        _modes.Changed += syncCoalesced;
        _lobby.Changed += syncCoalesced;
        _summoner.Changed += () => Dispatcher.UIThread.Post(() =>
        {
            OnPropertyChanged(nameof(DefaultLobbyName));
            Sync();
        });

        SelectedTab = Tabs[0];
        SelectedSpectators = SpectatorOptions[0];
        Sync();
    }

    public override string Title => IsChangingMode ? "Change mode" : "Play";

    public IReadOnlyList<PlayTabOption> Tabs { get; } =
    [
        new(PlayTab.PvP, "PvP"),
        new(PlayTab.CoopVsAi, "Co-op vs. AI"),
        new(PlayTab.Training, "Training"),
        new(PlayTab.Custom, "Custom"),
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsQueueTab), nameof(IsTrainingTab), nameof(IsCustomTab))]
    public partial PlayTabOption? SelectedTab { get; set; }

    public bool IsQueueTab => SelectedTab?.Tab is PlayTab.PvP or PlayTab.CoopVsAi;

    public bool IsTrainingTab => SelectedTab?.Tab == PlayTab.Training;

    public bool IsCustomTab => SelectedTab?.Tab == PlayTab.Custom;

    /// <summary>Opened from the lobby to switch mode: confirm says "Change mode" and there's a way back.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title), nameof(ConfirmText))]
    public partial bool IsChangingMode { get; set; }

    public string ConfirmText => IsChangingMode ? "Change mode" : "Confirm";

    // Queues

    [ObservableProperty]
    public partial IReadOnlyList<ModeTileRow> TileRows { get; set; } = [];

    [ObservableProperty]
    public partial ModeTileRow? SelectedTile { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<QueueRow> QueueRows { get; set; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    public partial QueueRow? SelectedQueue { get; set; }

    [ObservableProperty]
    public partial string? PartyNote { get; set; }

    // Training

    [ObservableProperty]
    public partial bool HasPracticeTool { get; set; }

    // Custom: create

    [ObservableProperty]
    public partial IReadOnlyList<CustomMode> CustomModes { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PickTypes), nameof(TeamSizes))]
    public partial CustomMode? SelectedCustomMode { get; set; }

    public IReadOnlyList<CustomPickType> PickTypes => SelectedCustomMode?.PickTypes ?? [];

    [ObservableProperty]
    public partial CustomPickType? SelectedPickType { get; set; }

    public IReadOnlyList<int> TeamSizes => Enumerable.Range(1, SelectedCustomMode?.MaxTeamSize ?? 5).ToList();

    [ObservableProperty]
    public partial int SelectedTeamSize { get; set; } = 5;

    [ObservableProperty]
    public partial string LobbyName { get; set; } = "";

    [ObservableProperty]
    public partial string Password { get; set; } = "";

    public IReadOnlyList<SpectatorOption> SpectatorOptions { get; } =
    [
        new("AllAllowed", "Anyone can spectate"),
        new("FriendsAllowed", "Friends only"),
        new("LobbyAllowed", "Lobby only"),
        new("NotAllowed", "No spectators"),
    ];

    [ObservableProperty]
    public partial SpectatorOption? SelectedSpectators { get; set; }

    // Custom: browse

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    public partial bool HidePassworded { get; set; }

    [ObservableProperty]
    public partial bool HideFull { get; set; } = true;

    [ObservableProperty]
    public partial IReadOnlyList<CustomGameRow> CustomGames { get; set; } = [];

    [ObservableProperty]
    public partial string JoinPassword { get; set; } = "";

    [ObservableProperty]
    public partial string? BrowseNote { get; set; }

    /// <summary>Raised when the mode change is done or cancelled, so the lobby can come back.</summary>
    public event Action? ChangeModeClosed;

    public void BeginChangeMode()
    {
        IsChangingMode = true;
        ErrorMessage = null;
        Sync();
    }

    partial void OnSelectedTabChanged(PlayTabOption? value)
    {
        if (!_syncing)
            Sync();
        if (value?.Tab == PlayTab.Custom && _customGames.Games.Count == 0)
            _ = RefreshCustomGamesAsync();
    }

    partial void OnSelectedTileChanged(ModeTileRow? value)
    {
        if (!_syncing)
            SyncQueues();
    }

    partial void OnSelectedCustomModeChanged(CustomMode? value)
    {
        SelectedPickType = value?.PickTypes.FirstOrDefault();
        SelectedTeamSize = Math.Min(Math.Max(SelectedTeamSize, 1), value?.MaxTeamSize ?? 5);
    }

    partial void OnSearchTextChanged(string value) => ApplyCustomFilter();

    partial void OnHidePasswordedChanged(bool value) => ApplyCustomFilter();

    partial void OnHideFullChanged(bool value) => ApplyCustomFilter();

    private bool CanConfirm() => SelectedQueue is { IsAvailable: true } && !IsBusy;

    // IsBusy lives on the base class, so its generated hook can't be implemented here.
    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(IsBusy))
            ConfirmCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private async Task ConfirmAsync()
    {
        if (SelectedQueue is not { } row)
            return;

        await RunActionAsync(() => _lobby.CreateAsync(row.Queue.Id), $"Couldn't start a {row.Name} lobby");
        if (ErrorMessage is null)
            CloseChangeMode();
    }

    [RelayCommand]
    private void CancelChangeMode() => CloseChangeMode();

    [RelayCommand]
    private async Task StartPracticeToolAsync()
    {
        if (_modes.PracticeTool is not { } practice)
            return;

        await RunActionAsync(() => CreateNamedAsync(
            [Possessive("Practice Tool"), "Practice Tool"],
            name => new CustomGameSettings(
                practice.PickTypes[0].QueueId, name, null, practice.MapId, practice.GameMode,
                practice.PickTypes[0].GameTypeConfigId, practice.MaxTeamSize, "NotAllowed")),
            "Couldn't start the Practice Tool");
        if (ErrorMessage is null)
            CloseChangeMode();
    }

    [RelayCommand]
    private async Task CreateCustomAsync()
    {
        if (SelectedCustomMode is not { } mode || SelectedPickType is not { } pick)
            return;

        // A name you typed is used as is. Left empty, it falls back from the client's own default to a plain one,
        // since the server turns some names down (INVALID_LOBBY_NAME) without saying why.
        var typed = !string.IsNullOrWhiteSpace(LobbyName);
        string[] names = typed ? [LobbyName.Trim()] : [DefaultLobbyName, "Custom Game"];
        await RunActionAsync(() => CreateNamedAsync(names, name => new CustomGameSettings(
                pick.QueueId, name, string.IsNullOrEmpty(Password) ? null : Password, mode.MapId, mode.GameMode,
                pick.GameTypeConfigId, SelectedTeamSize, SelectedSpectators?.Policy ?? "AllAllowed")),
            "Couldn't create the custom game");
        if (typed && ErrorMessage?.Contains("INVALID_LOBBY_NAME", StringComparison.Ordinal) == true)
            ErrorMessage = "League turned that lobby name down. Try a different one, or leave the box empty.";
        if (ErrorMessage is null)
            CloseChangeMode();
    }

    [RelayCommand]
    private async Task RefreshCustomGamesAsync()
    {
        BrowseNote = "Loading custom games…";
        await _customGames.RefreshAsync();
        BrowseNote = _customGames.Status.Message;
        ApplyCustomFilter();
    }

    [RelayCommand]
    private async Task JoinCustomGameAsync(CustomGameRow game)
    {
        if (game.HasPassword && string.IsNullOrEmpty(JoinPassword))
        {
            ErrorMessage = $"\"{game.Name}\" needs a password: type it in the box above the list first.";
            return;
        }

        await RunActionAsync(() => _lobby.JoinCustomAsync(game.PartyId, game.HasPassword ? JoinPassword : null),
            $"Couldn't join \"{game.Name}\"");
        if (ErrorMessage is null)
            CloseChangeMode();
    }

    private void CloseChangeMode()
    {
        if (!IsChangingMode)
            return;
        IsChangingMode = false;
        ChangeModeClosed?.Invoke();
    }

    /// <summary>What a custom game is called when the name box is left empty: "{summoner name}'s Game", like the real client.</summary>
    public string DefaultLobbyName => Possessive("Game");

    /// <summary>Creates the lobby with the first name the server accepts; any other failure stops at once.</summary>
    private async Task<LcuResult> CreateNamedAsync(IReadOnlyList<string> names, Func<string, CustomGameSettings> settingsFor)
    {
        LcuResult? result = null;
        foreach (var name in names.Distinct())
        {
            result = await _lobby.CreateCustomAsync(settingsFor(name));
            if (result.IsSuccess || !result.Error.Message.Contains("INVALID_LOBBY_NAME", StringComparison.Ordinal))
                break;
        }
        return result!;
    }

    // "Cammo's Custom Game"; just "Custom Game" while my name isn't known yet.
    private string Possessive(string thing) =>
        _summoner.Summoner?.GameName is { Length: > 0 } name ? $"{name}'s {thing}" : thing;

    private void Sync()
    {
        _syncing = true;
        try
        {
            var category = SelectedTab?.Tab switch
            {
                PlayTab.CoopVsAi => PlayCategory.CoopVsAi,
                _ => PlayCategory.PvP,
            };

            var tiles = _modes.Tiles.Where(t => t.Category == category).Select(t => new ModeTileRow(t)).ToList();
            var keep = SelectedTile?.Tile.Key;
            TileRows = tiles;

            // In a lobby, start on the mode it's in; otherwise keep the pick, or the first tile.
            var current = _lobby.Lobby?.Queue.Id;
            SelectedTile = tiles.FirstOrDefault(t => t.Tile.Key == keep)
                           ?? tiles.FirstOrDefault(t => t.Tile.Queues.Any(q => q.Id == current))
                           ?? tiles.FirstOrDefault();

            HasPracticeTool = _modes.PracticeTool is not null;

            CustomModes = _modes.CustomModes;
            SelectedCustomMode ??= CustomModes.FirstOrDefault();
        }
        finally
        {
            _syncing = false;
        }

        SyncQueues();
    }

    private void SyncQueues()
    {
        var level = _summoner.Summoner?.SummonerLevel ?? 0;
        var partySize = Math.Max(1, _lobby.Lobby?.Members.Count(m => !m.IsBot) ?? 1);
        var keep = SelectedQueue?.Queue.Id ?? _lobby.Lobby?.Queue.Id;

        QueueRows = SelectedTile?.Tile.Queues.Select(q => new QueueRow(q, GameModesService.Blocker(q, level, partySize))).ToList() ?? [];
        SelectedQueue = QueueRows.FirstOrDefault(q => q.Queue.Id == keep && q.IsAvailable) ?? QueueRows.FirstOrDefault(q => q.IsAvailable);
        PartyNote = partySize > 1 ? $"Your party has {partySize} players." : null;
    }

    private void ApplyCustomFilter() =>
        CustomGames = CustomGamesService.Filter(_customGames.Games, SearchText, HidePassworded, HideFull);
}
