using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LeagueCompanion.Core.Launch;
using LeagueCompanion.Core.Settings;
using LeagueCompanion.Lcu;
using LeagueCompanion.App.Services;

namespace LeagueCompanion.App.ViewModels;

/// <summary>Shown while the League client isn't connected: start League and sign in through Riot's window.</summary>
public sealed partial class LaunchViewModel : ScreenViewModel
{
    private readonly LaunchService _launch;
    private readonly ISettingsStore _settings;

    public LaunchViewModel(LaunchService launch, ISettingsStore settings)
    {
        _launch = launch;
        _settings = settings;
        LaunchOnStart = settings.Current.LaunchLeagueOnStart;

        var syncCoalesced = Ui.Coalesce(Sync);
        _launch.Changed += syncCoalesced;
        Sync();
    }

    public override string Title => "Start League";

    [ObservableProperty]
    public partial string Heading { get; set; } = "";

    [ObservableProperty]
    public partial string Detail { get; set; } = "";

    /// <summary>Something is in progress that the player waits on: show a spinner.</summary>
    [ObservableProperty]
    public partial bool IsWorking { get; set; }

    [ObservableProperty]
    public partial bool ShowPlay { get; set; }

    [ObservableProperty]
    public partial string PlayText { get; set; } = "Play";

    [ObservableProperty]
    public partial bool ShowRiotClientButton { get; set; }

    [ObservableProperty]
    public partial string RiotClientButtonText { get; set; } = "Show Riot Client";

    [ObservableProperty]
    public partial bool LaunchOnStart { get; set; }

    partial void OnLaunchOnStartChanged(bool value)
    {
        if (value != _settings.Current.LaunchLeagueOnStart)
            _settings.Update(s => s with { LaunchLeagueOnStart = value });
    }

    [RelayCommand]
    private void Play()
    {
        var result = _launch.LaunchLeague();
        ErrorMessage = result.IsSuccess ? null : result.Error.Message;
    }

    [RelayCommand]
    private Task ShowRiotClientAsync() =>
        RunActionAsync(_launch.ShowRiotClientAsync, "Couldn't bring up the Riot Client");

    private void Sync()
    {
        var state = _launch.State;
        var pending = _launch.IsLaunchPending;

        (Heading, Detail) = state switch
        {
            LaunchState.StartingRiotClient => ("Opening the Riot Client…", "This takes a few seconds."),
            LaunchState.NeedsSignIn => ("Sign in to Riot",
                "Sign in in the Riot Client window. Tick \"Stay signed in\" so you won't have to next time."
                + (pending ? " League starts by itself once you're in." : " Then press Play.")),
            LaunchState.StartingLeague => ("Starting League…",
                "If League is updating, the Riot Client shows the progress."),
            LaunchState.LeagueRunning => ("Connecting…", ""),
            _ when _launch.IsSignedIn => ("Ready to play", "You're signed in to the Riot Client."),
            _ => ("Ready to play", "Press Play to start League. If you're signed out, Riot's sign-in window opens."),
        };

        IsWorking = state is LaunchState.StartingRiotClient or LaunchState.StartingLeague or LaunchState.LeagueRunning
            || (state == LaunchState.NeedsSignIn && pending);

        // On the sign-in screen without a pending launch (the player opened the Riot Client themselves),
        // Play passes the launch arguments on, so League starts right after sign-in.
        ShowPlay = state == LaunchState.Idle || (state == LaunchState.NeedsSignIn && !pending)
            || state == LaunchState.StartingLeague;
        PlayText = state == LaunchState.StartingLeague ? "Try again" : "Play";

        ShowRiotClientButton = state is LaunchState.NeedsSignIn or LaunchState.StartingLeague;
        RiotClientButtonText = state == LaunchState.NeedsSignIn ? "Show sign-in window" : "Show Riot Client";

        if (_launch.ErrorMessage is { } error)
            ErrorMessage = error;
    }
}
