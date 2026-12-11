using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LeagueCompanion.App.Audio;
using LeagueCompanion.Core.Matchmaking;
using LeagueCompanion.Core.Settings;
using LeagueCompanion.App.Services;

namespace LeagueCompanion.App.ViewModels;

/// <summary>The "Match found" popup shown over whatever screen is visible.</summary>
public sealed partial class ReadyCheckViewModel : ViewModelBase
{
    private readonly ReadyCheckService _readyCheck;
    private readonly ISettingsStore _settings;

    public ReadyCheckViewModel(ReadyCheckService readyCheck, ISettingsStore settings)
    {
        _readyCheck = readyCheck;
        _settings = settings;

        var syncFromServiceCoalesced = Ui.Coalesce(SyncFromService);
        _readyCheck.Changed += syncFromServiceCoalesced;
        _readyCheck.Popped += () => Dispatcher.UIThread.Post(() =>
        {
            Sfx.Play(SoundCue.MatchFound);
            AttentionRequested?.Invoke();
        });

        SyncFromService();
    }

    /// <summary>Asks the window to come to the front. Handled in MainWindow's code-behind.</summary>
    public event Action? AttentionRequested;

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AcceptCommand), nameof(DeclineCommand))]
    public partial bool CanRespond { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [RelayCommand(CanExecute = nameof(CanRespond))]
    private Task AcceptAsync()
    {
        Sfx.Play(SoundCue.Accept);
        return _readyCheck.AcceptAsync();
    }

    [RelayCommand(CanExecute = nameof(CanRespond))]
    private Task DeclineAsync()
    {
        Sfx.Play(SoundCue.Decline);
        return _readyCheck.DeclineAsync();
    }

    private void SyncFromService()
    {
        var current = _readyCheck.Current;
        IsOpen = current is not null;
        CanRespond = current is { MyResponse: ReadyCheckResponse.None };
        ErrorMessage = _readyCheck.LastError;
        StatusText = current?.MyResponse switch
        {
            ReadyCheckResponse.Accepted => _settings.Current.AutoAcceptReadyCheck
                ? "Auto-accepted. Waiting for other players…"
                : "Accepted. Waiting for other players…",
            ReadyCheckResponse.Declined => "Declined.",
            _ => "Accept to join the match.",
        };
    }
}
