using System.Windows.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LeagueCompanion.App.Services;
using LeagueCompanion.Core.Profile;

namespace LeagueCompanion.App.ViewModels;

public sealed record MasteryRow(ChampionTile? Champion, int Level, long Points)
{
    public string Name => Champion?.Name ?? "Unknown";

    public string LevelText => $"Mastery {Level}";

    public string PointsText => $"{Points:N0} pts";
}

/// <summary>
/// A player's profile, shown over the current screen. Mine or anyone's. Clicking a game swaps the
/// profile for that game's scoreboard; clicking a player there opens their profile.
/// </summary>
public sealed partial class ProfileViewModel(
    ProfileService profiles,
    IconFactory icons,
    AssetImageCache images,
    TimeProvider time) : ViewModelBase
{
    private const string AllGames = "All games";

    private CancellationTokenSource? _loading;
    private CancellationTokenSource? _gameLoading;
    private string _puuid = "";
    private IReadOnlyList<GameRow> _allGames = [];

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial bool HasProfile { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    public partial string RiotId { get; set; } = "";

    [ObservableProperty]
    public partial string LevelText { get; set; } = "";

    /// <summary>0–100 through the current level.</summary>
    [ObservableProperty]
    public partial double XpPercent { get; set; }

    [ObservableProperty]
    public partial Bitmap? Icon { get; set; }

    [ObservableProperty]
    public partial bool IsPrivate { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<RankedEntry> Ranked { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<MasteryRow> Mastery { get; set; } = [];

    [ObservableProperty]
    public partial string MasteryTotalText { get; set; } = "";

    // Match history, filtered by queue.

    [ObservableProperty]
    public partial IReadOnlyList<string> QueueFilters { get; set; } = [AllGames];

    [ObservableProperty]
    public partial string? SelectedQueueFilter { get; set; } = AllGames;

    [ObservableProperty]
    public partial IReadOnlyList<GameRow> Games { get; set; } = [];

    [ObservableProperty]
    public partial bool HasGames { get; set; }

    [ObservableProperty]
    public partial string SummaryRecordText { get; set; } = "";

    [ObservableProperty]
    public partial string SummaryKdaText { get; set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<ChampionRecordRow> TopChampions { get; set; } = [];

    // The scoreboard of one game, shown instead of the profile while open.

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowingProfile))]
    public partial bool ShowingGame { get; set; }

    public bool ShowingProfile => !ShowingGame;

    [ObservableProperty]
    public partial bool IsGameLoading { get; set; }

    [ObservableProperty]
    public partial GameDetailsViewModel? Game { get; set; }

    [ObservableProperty]
    public partial string? GameErrorMessage { get; set; }

    partial void OnSelectedQueueFilterChanged(string? value) => ApplyFilter();

    public async Task OpenAsync(string puuid)
    {
        // Opening another profile while one is loading: the older load mustn't overwrite the newer one.
        _loading?.Cancel();
        _gameLoading?.Cancel();
        var loading = _loading = new CancellationTokenSource();

        _puuid = puuid;
        IsOpen = true;
        IsLoading = true;
        HasProfile = false;
        ShowingGame = false;
        Game = null;
        ErrorMessage = null;
        Icon = null;

        var result = await profiles.LoadAsync(puuid, loading.Token);
        if (loading.IsCancellationRequested)
            return;

        IsLoading = false;
        if (!result.IsSuccess)
        {
            ErrorMessage = $"Couldn't load this profile: {result.Error.Message}";
            return;
        }

        Show(result.Value);
        var icon = await images.GetAsync($"/lol-game-data/assets/v1/profile-icons/{result.Value.IconId}.jpg");
        if (!loading.IsCancellationRequested)
            Dispatcher.UIThread.Post(() => Icon = icon);
    }

    [RelayCommand]
    private void Close()
    {
        _loading?.Cancel();
        _gameLoading?.Cancel();
        IsOpen = false;
    }

    [RelayCommand]
    private void BackToProfile()
    {
        _gameLoading?.Cancel();
        ShowingGame = false;
    }

    private async Task OpenGameAsync(GameSummary summary, string agoText)
    {
        _gameLoading?.Cancel();
        var loading = _gameLoading = new CancellationTokenSource();

        ShowingGame = true;
        IsGameLoading = true;
        Game = null;
        GameErrorMessage = null;

        var result = await profiles.LoadGameAsync(summary.GameId, _puuid, loading.Token);
        if (loading.IsCancellationRequested)
            return;

        IsGameLoading = false;
        if (result.IsSuccess)
            Game = new GameDetailsViewModel(result.Value, icons, agoText, OpenProfileCommandFor);
        else
            GameErrorMessage = $"Couldn't load this game: {result.Error.Message}";
    }

    private ICommand OpenProfileCommandFor(string puuid) =>
        new AsyncRelayCommand(() => OpenAsync(puuid), () => puuid.Length > 0 && puuid != _puuid);

    private void Show(PlayerProfile profile)
    {
        RiotId = profile.RiotId;
        LevelText = $"Level {profile.Level}";
        XpPercent = profile.XpProgress * 100;
        IsPrivate = profile.IsPrivate;
        Ranked = profile.Ranked;
        Mastery = profile.TopMastery.Select(m => new MasteryRow(icons.Champion(m.ChampionId), m.Level, m.Points)).ToList();
        MasteryTotalText = profile.TotalMasteryPoints > 0 ? $"{profile.TotalMasteryPoints:N0} total points" : "";

        var now = time.GetUtcNow();
        _allGames = profile.RecentGames
            .Select(g =>
            {
                var ago = Ago(now - g.PlayedAt);
                return new GameRow(g, icons, ago, new AsyncRelayCommand(() => OpenGameAsync(g, ago)));
            })
            .ToList();

        // Only offer the queues this player actually has games in.
        QueueFilters = [AllGames, .. _allGames.Select(g => g.Queue).Distinct()];
        SelectedQueueFilter = AllGames;
        ApplyFilter();

        ErrorMessage = profile.Problems.Count > 0 ? string.Join(Environment.NewLine, profile.Problems) : null;
        HasProfile = true;
    }

    private void ApplyFilter()
    {
        Games = SelectedQueueFilter is null or AllGames ? _allGames : _allGames.Where(g => g.Queue == SelectedQueueFilter).ToList();
        HasGames = Games.Count > 0;

        var summary = HistorySummary.From(Games.Select(g => g.Game).ToList());
        SummaryRecordText = summary.Games == 0 ? "" : $"Last {summary.Games}: {summary.RecordText}";
        SummaryKdaText = summary.Games == 0 ? "" : $"{summary.AverageKdaText} ({summary.KdaRatio} KDA)";
        TopChampions = summary.TopChampions.Select(c => new ChampionRecordRow(icons.Champion(c.ChampionId), c)).ToList();
    }

    internal static string Ago(TimeSpan age) => age switch
    {
        { TotalMinutes: < 1 } => "just now",
        { TotalHours: < 1 } => $"{(int)age.TotalMinutes}m ago",
        { TotalDays: < 1 } => $"{(int)age.TotalHours}h ago",
        { TotalDays: < 30 } => $"{(int)age.TotalDays}d ago",
        _ => $"{(int)(age.TotalDays / 30)}mo ago",
    };
}
