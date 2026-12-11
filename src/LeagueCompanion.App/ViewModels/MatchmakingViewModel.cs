using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LeagueCompanion.Core.ChampSelect;
using LeagueCompanion.Core.Matchmaking;
using LeagueCompanion.App.Services;

namespace LeagueCompanion.App.ViewModels;

public sealed partial class MatchmakingViewModel : ScreenViewModel
{
    private readonly MatchmakingService _matchmaking;

    public MatchmakingViewModel(MatchmakingService matchmaking, DraftPlanViewModel plan)
    {
        Plan = plan;
        _matchmaking = matchmaking;
        var syncFromServiceCoalesced = Ui.Coalesce(SyncFromService);
        _matchmaking.Changed += syncFromServiceCoalesced;

        // Tick the timer locally from the search start time, so it stays smooth even if a
        // once-a-second update from the client arrives late or not at all.
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) => UpdateElapsed();
        timer.Start();

        SyncFromService();
    }

    public override string Title => "In queue";

    /// <summary>The pre-planned ban and picks the autopilot follows.</summary>
    public DraftPlanViewModel Plan { get; }

    [ObservableProperty]
    public partial string QueueName { get; set; } = "";

    /// <summary>Searching for draft or ranked, where the autopilot plays the plan.</summary>
    [ObservableProperty]
    public partial bool IsAutopilotQueue { get; set; }

    [ObservableProperty]
    public partial string ElapsedText { get; set; } = "0:00";

    [ObservableProperty]
    public partial string? EstimatedText { get; set; }

    [ObservableProperty]
    public partial string? LowPriorityText { get; set; }

    [RelayCommand]
    private Task CancelAsync() => RunActionAsync(_matchmaking.CancelAsync, "Couldn't cancel the queue");

    private void SyncFromService()
    {
        var search = _matchmaking.Search;
        QueueName = search?.Queue.Name ?? "";
        IsAutopilotQueue = search is not null && DraftAutopilot.IsDraftQueue(search.Queue.Id);
        EstimatedText = search is { EstimatedWait.TotalSeconds: > 0 } ? $"Estimated {Format(search.EstimatedWait)}" : null;
        UpdateElapsed();
    }

    private void UpdateElapsed()
    {
        ElapsedText = Format(_matchmaking.Elapsed);

        // Leaver penalty: the search waits this long before it really starts.
        var left = _matchmaking.Search?.LowPriorityUntil is { } until ? until - DateTimeOffset.UtcNow : TimeSpan.Zero;
        LowPriorityText = left > TimeSpan.Zero
            ? $"Leaver penalty: the search starts in {Format(left + TimeSpan.FromSeconds(0.99))}"
            : null;
    }

    private static string Format(TimeSpan time) =>
        time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"m\:ss");
}
