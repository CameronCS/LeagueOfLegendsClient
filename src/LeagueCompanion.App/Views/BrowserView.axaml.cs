using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using LeagueCompanion.App.Controls;
using LeagueCompanion.App.ViewModels;

namespace LeagueCompanion.App.Views;

public partial class BrowserView : UserControl
{
    private WebViewHost? _host;
    private BrowserViewModel? _vm;

    public BrowserView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null)
        {
            _vm.PropertyChanged -= OnVmChanged;
            _vm.NavigateRequested -= OnNavigateRequested;
        }

        _vm = DataContext as BrowserViewModel;
        if (_vm is null)
            return;

        _vm.PropertyChanged += OnVmChanged;
        _vm.NavigateRequested += OnNavigateRequested;
        Sync();
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(BrowserViewModel.IsOpen))
            Sync();
    }

    private void OnNavigateRequested(string url) => _host?.Navigate(url);

    // The WebView only exists while the panel is open, so a closed browser costs no memory.
    private void Sync()
    {
        if (_vm is null)
            return;

        if (_vm.IsOpen && _host is null)
        {
            var host = new WebViewHost();
            host.AddressChanged += url => _vm.Address = url;
            host.TitleChanged += title => _vm.Title = title;
            host.Failed += () => _vm.Fail();
            _host = host;
            Slot.Child = host;
            host.Navigate(_vm.Address);
        }
        else if (!_vm.IsOpen && _host is not null)
        {
            Slot.Child = null;
            _host = null;
            _vm.Title = "";
        }
    }

    private void OnBack(object? sender, RoutedEventArgs e) => _host?.GoBack();

    private void OnForward(object? sender, RoutedEventArgs e) => _host?.GoForward();

    private void OnReload(object? sender, RoutedEventArgs e) => _host?.Reload();
}
