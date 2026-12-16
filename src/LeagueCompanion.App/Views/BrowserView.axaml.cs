using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using LeagueCompanion.App.Controls;
using LeagueCompanion.App.ViewModels;

namespace LeagueCompanion.App.Views;

public partial class BrowserView : UserControl
{
    // Hidden pages stay alive so you can flip back to them mid-game; after this long closed they're dropped to free memory.
    private static readonly TimeSpan KeepAlive = TimeSpan.FromMinutes(10);

    private readonly Dictionary<BrowserTab, WebViewHost> _hosts = [];
    private readonly DispatcherTimer _idle = new() { Interval = KeepAlive };
    private BrowserViewModel? _vm;

    public BrowserView()
    {
        InitializeComponent();
        _idle.Tick += (_, _) =>
        {
            _idle.Stop();
            if (_vm is { IsOpen: false })
                DropAllPages();
        };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null)
        {
            _vm.PropertyChanged -= OnVmChanged;
            _vm.NavigateRequested -= OnNavigateRequested;
            _vm.Tabs.CollectionChanged -= OnTabsChanged;
        }

        _vm = DataContext as BrowserViewModel;
        if (_vm is null)
            return;

        _vm.PropertyChanged += OnVmChanged;
        _vm.NavigateRequested += OnNavigateRequested;
        _vm.Tabs.CollectionChanged += OnTabsChanged;
        Sync();
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(BrowserViewModel.IsOpen) or nameof(BrowserViewModel.ActiveTab))
            Sync();
    }

    private void OnTabsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        // A closed tab takes its page with it.
        foreach (var tab in _hosts.Keys.Where(t => !_vm!.Tabs.Contains(t)).ToList())
        {
            Slot.Children.Remove(_hosts[tab]);
            _hosts.Remove(tab);
        }
    }

    private void OnNavigateRequested(BrowserTab tab, string url)
    {
        // Pages only exist while the browser is open; a hidden tab just remembers its address.
        if (_vm is { IsOpen: true })
            HostFor(tab).Navigate(url);
        else if (_hosts.TryGetValue(tab, out var host))
            host.Navigate(url);
    }

    // The active tab's page is shown; the rest are hidden but keep their place.
    private void Sync()
    {
        if (_vm is null)
            return;

        if (_vm.IsOpen)
        {
            _idle.Stop();
            if (_vm.ActiveTab is { } active && !_hosts.ContainsKey(active))
                HostFor(active).Navigate(active.Address);
        }
        else if (_hosts.Count > 0)
        {
            _idle.Stop();
            _idle.Start();
        }

        foreach (var (tab, host) in _hosts)
            host.IsVisible = _vm.IsOpen && tab == _vm.ActiveTab;
    }

    private WebViewHost HostFor(BrowserTab tab)
    {
        if (_hosts.TryGetValue(tab, out var existing))
            return existing;

        var host = new WebViewHost { IsVisible = false };
        host.AddressChanged += url => _vm?.PageChanged(tab, url, null);
        host.TitleChanged += title => _vm?.PageChanged(tab, null, title);
        host.NewWindowRequested += url => _vm?.OpenInNewTab(url);
        host.Failed += () => _vm?.Fail();
        _hosts[tab] = host;
        Slot.Children.Add(host);
        host.IsVisible = _vm is { IsOpen: true } && tab == _vm.ActiveTab;
        return host;
    }

    private void DropAllPages()
    {
        foreach (var host in _hosts.Values)
            Slot.Children.Remove(host);
        _hosts.Clear();
        if (_vm is not null)
        {
            foreach (var tab in _vm.Tabs)
                tab.Title = "";
        }
    }

    private WebViewHost? Active => _vm?.ActiveTab is { } tab && _hosts.TryGetValue(tab, out var host) ? host : null;

    private void OnBack(object? sender, RoutedEventArgs e) => Active?.GoBack();

    private void OnForward(object? sender, RoutedEventArgs e) => Active?.GoForward();

    private void OnReload(object? sender, RoutedEventArgs e) => Active?.Reload();
}
