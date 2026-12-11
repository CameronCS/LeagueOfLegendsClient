using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Layout;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace LeagueCompanion.App.Views;

public partial class ChampSelectView : UserControl
{
    /// <summary>Open, the team chat fills the space under the team; collapsed, its header sits at the bottom.</summary>
    public static readonly IValueConverter ChatAlignment =
        new FuncValueConverter<bool, VerticalAlignment>(open => open ? VerticalAlignment.Stretch : VerticalAlignment.Bottom);

    public ChampSelectView()
    {
        InitializeComponent();
    }

    // A pick in either spell picker closes it; the command itself does the work. Click fires before the
    // button runs its Command, and closing the flyout right away detaches the picker, which clears the
    // button's Command binding before it can run, so the close waits until after.
    private void OnSpellPicked(object? sender, RoutedEventArgs e) =>
        Dispatcher.UIThread.Post(() =>
        {
            Spell1Button.Flyout?.Hide();
            Spell2Button.Flyout?.Hide();
        });
}
