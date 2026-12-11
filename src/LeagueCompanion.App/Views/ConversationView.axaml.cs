using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using LeagueCompanion.App.ViewModels;

namespace LeagueCompanion.App.Views;

public partial class ConversationView : UserControl
{
    private ConversationViewModel? _viewModel;

    public ConversationView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_viewModel is not null)
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel = DataContext as ConversationViewModel;
        if (_viewModel is not null)
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;

        ScrollToLatest();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ConversationViewModel.Messages))
            ScrollToLatest();
    }

    // After layout, so the new message has a size to scroll to.
    private void ScrollToLatest() => Dispatcher.UIThread.Post(() => Scroller.ScrollToEnd(), DispatcherPriority.Background);
}
