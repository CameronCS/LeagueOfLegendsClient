using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace LeagueCompanion.App.Views;

public partial class DraftPlanEditor : UserControl
{
    public DraftPlanEditor()
    {
        InitializeComponent();
    }

    // A choice was made in a slot's picker: close whichever picker is open. Click fires before the
    // button runs its command, and closing the picker detaches the button (its command binding goes
    // null), so close it only after the command has run.
    private void OnChoicePicked(object? sender, RoutedEventArgs e) =>
        Dispatcher.UIThread.Post(() =>
        {
            foreach (var button in this.GetVisualDescendants().OfType<Button>())
                button.Flyout?.Hide();
        }, DispatcherPriority.Background);
}
