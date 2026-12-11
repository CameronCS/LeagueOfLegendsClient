using CommunityToolkit.Mvvm.ComponentModel;
using LeagueCompanion.Lcu;

namespace LeagueCompanion.App.ViewModels;

/// <summary>Base for the full-window screens the gameflow switches between.</summary>
public abstract partial class ScreenViewModel : ViewModelBase
{
    public abstract string Title { get; }

    public virtual string Description => "";

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    /// <summary>The last failed action on this screen, shown inline. Cleared by the next success.</summary>
    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    /// <summary>Runs an LCU action with a busy flag and turns a failure into <see cref="ErrorMessage"/>.</summary>
    protected async Task RunActionAsync(Func<Task<LcuResult>> action, string failureMessage)
    {
        IsBusy = true;
        try
        {
            var result = await action();
            ErrorMessage = result.IsSuccess ? null : $"{failureMessage}: {result.Error.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }
}

// Placeholders until each screen gets real content. A screen moves to its own file (with its own
// view and DataTemplate) when its feature is built; the rest keep using the generic placeholder view.

public sealed class InProgressViewModel : ScreenViewModel
{
    public override string Title => "Game in progress";
}

