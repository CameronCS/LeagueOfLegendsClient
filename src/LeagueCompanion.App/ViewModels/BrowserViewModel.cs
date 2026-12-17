using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LeagueCompanion.App.Services;

namespace LeagueCompanion.App.ViewModels;

/// <summary>One page in the built-in browser. The page itself is a WebView2 owned by the view.</summary>
public sealed partial class BrowserTab : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Header))]
    public partial string Title { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Header))]
    public partial string Address { get; set; } = "";

    [ObservableProperty]
    public partial bool IsActive { get; set; }

    public string Header => Title.Length > 0 ? Title : Address.Length > 0 ? Address : "New tab";
}

public sealed record QuickLink(string Name, string Url);

/// <summary>
/// The built-in browser, in the spirit of Steam's overlay browser: tabs, an address bar, and it opens over any screen
/// and keeps its pages while hidden (the view drops them after a while to free memory).
/// </summary>
public sealed partial class BrowserViewModel : ViewModelBase
{
    private const int MaxTabs = 6;
    private const string HomePage = "https://www.op.gg";

    public ObservableCollection<BrowserTab> Tabs { get; } = [];

    public IReadOnlyList<QuickLink> QuickLinks { get; } =
    [
        new("OP.GG", "https://www.op.gg"),
        new("Blitz", "https://blitz.gg/lol"),
        new("U.GG", "https://u.gg"),
        new("Lolalytics", "https://lolalytics.com"),
    ];

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    [ObservableProperty]
    public partial BrowserTab? ActiveTab { get; set; }

    /// <summary>What's typed in the address bar; follows the page until you edit it.</summary>
    [ObservableProperty]
    public partial string AddressInput { get; set; } = "";

    /// <summary>This match's players, so you can jump to another one's profile without leaving the browser.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPlayers))]
    public partial IReadOnlyList<TeamSlotRow> Players { get; set; } = [];

    public bool HasPlayers => Players.Count > 0;

    /// <summary>Which site the player buttons open: OP.GG, or Blitz when on.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SiteLabel))]
    public partial bool UseBlitz { get; set; }

    public string SiteLabel => UseBlitz ? "Blitz" : "OP.GG";

    /// <summary>Set by whoever knows how to turn a player into a profile address (it needs the client's region).</summary>
    public Func<TeamSlotRow, ProfileSite, Task>? PlayerOpener { get; set; }

    [RelayCommand]
    private Task OpenPlayerAsync(TeamSlotRow? row) =>
        row is null || PlayerOpener is null ? Task.CompletedTask : PlayerOpener(row, UseBlitz ? ProfileSite.Blitz : ProfileSite.OpGg);

    /// <summary>Raised to send a tab to an address (the view owns the actual web page).</summary>
    public event Action<BrowserTab, string>? NavigateRequested;

    public bool HasTabs => Tabs.Count > 0;

    public bool CanAddTab => Tabs.Count < MaxTabs;

    public void Show()
    {
        if (Tabs.Count == 0)
            AddTab(HomePage);
        IsOpen = true;
    }

    public void Hide() => IsOpen = false;

    /// <summary>Shows <paramref name="url"/> in the current tab (or a first one) and opens the browser.</summary>
    public void Open(string url)
    {
        if (ActiveTab is { } tab)
            Navigate(tab, url);
        else
            AddTab(url);
        IsOpen = true;
    }

    /// <summary>Opens <paramref name="url"/> in its own tab (or switches to the tab that already has it).</summary>
    public void OpenInTab(string url)
    {
        if (Tabs.FirstOrDefault(t => t.Address == url) is { } existing)
            ActiveTab = existing;
        else
            AddTab(url);
        IsOpen = true;
    }

    /// <summary>The embedded browser couldn't start (no WebView2 runtime): fall back to the default browser.</summary>
    public void Fail()
    {
        IsOpen = false;
        OpenExternally();
    }

    /// <summary>A page asked for a new window: it gets its own tab.</summary>
    public void OpenInNewTab(string url) => AddTab(url);

    /// <summary>Called by the view as a page navigates.</summary>
    public void PageChanged(BrowserTab tab, string? address, string? title)
    {
        if (address is not null)
            tab.Address = address;
        if (title is not null)
            tab.Title = title;
        if (tab == ActiveTab && address is not null)
            AddressInput = address;
    }

    [RelayCommand]
    private void NewTab() => AddTab(HomePage);

    [RelayCommand]
    private void SelectTab(BrowserTab? tab)
    {
        if (tab is not null)
            ActiveTab = tab;
    }

    [RelayCommand]
    private void CloseTab(BrowserTab? tab)
    {
        if (tab is null)
            return;

        var index = Tabs.IndexOf(tab);
        Tabs.Remove(tab);
        OnPropertyChanged(nameof(HasTabs));
        OnPropertyChanged(nameof(CanAddTab));

        if (Tabs.Count == 0)
        {
            ActiveTab = null;
            IsOpen = false;
        }
        else if (tab == ActiveTab)
        {
            ActiveTab = Tabs[Math.Min(index, Tabs.Count - 1)];
        }
    }

    [RelayCommand]
    private void Go()
    {
        if (ActiveTab is null || AddressInput.Trim().Length == 0)
            return;
        Navigate(ActiveTab, ToUrl(AddressInput));
    }

    [RelayCommand]
    private void GoTo(QuickLink? link)
    {
        if (link is not null && ActiveTab is { } tab)
            Navigate(tab, link.Url);
    }

    [RelayCommand]
    private void Close() => Hide();

    [RelayCommand]
    private void OpenExternally()
    {
        var address = ActiveTab?.Address;
        if (string.IsNullOrEmpty(address))
            return;
        try { Process.Start(new ProcessStartInfo(address) { UseShellExecute = true }); }
        catch { /* no default browser */ }
    }

    partial void OnActiveTabChanged(BrowserTab? value)
    {
        foreach (var tab in Tabs)
            tab.IsActive = tab == value;
        AddressInput = value?.Address ?? "";
    }

    private void AddTab(string url)
    {
        if (Tabs.Count >= MaxTabs)
        {
            // Out of tabs: reuse the current one rather than refuse.
            if (ActiveTab is { } current)
                Navigate(current, url);
            return;
        }

        var tab = new BrowserTab { Address = url };
        Tabs.Add(tab);
        OnPropertyChanged(nameof(HasTabs));
        OnPropertyChanged(nameof(CanAddTab));
        ActiveTab = tab;
        NavigateRequested?.Invoke(tab, url);
    }

    private void Navigate(BrowserTab tab, string url)
    {
        tab.Address = url;
        if (tab == ActiveTab)
            AddressInput = url;
        NavigateRequested?.Invoke(tab, url);
    }

    /// <summary>A full address as typed, a bare domain with https added, or anything else as a web search.</summary>
    internal static string ToUrl(string input)
    {
        input = input.Trim();
        if (input.Contains("://", StringComparison.Ordinal))
            return input;
        if (!input.Contains(' ') && input.Contains('.'))
            return "https://" + input;
        return "https://duckduckgo.com/?q=" + Uri.EscapeDataString(input);
    }
}
