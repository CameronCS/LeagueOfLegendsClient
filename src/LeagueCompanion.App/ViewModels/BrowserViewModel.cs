using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace LeagueCompanion.App.ViewModels;

/// <summary>The built-in browser panel (blitz.gg, op.gg…). The page itself is a WebView2 hosted by the view.</summary>
public sealed partial class BrowserViewModel : ViewModelBase
{
    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    [ObservableProperty]
    public partial string Title { get; set; } = "";

    /// <summary>The address currently shown; updated by the page as it navigates.</summary>
    [ObservableProperty]
    public partial string Address { get; set; } = "";

    /// <summary>Raised when a page is requested while the panel is already open.</summary>
    public event Action<string>? NavigateRequested;

    public void Open(string url)
    {
        Address = url;
        if (IsOpen)
            NavigateRequested?.Invoke(url);
        else
            IsOpen = true;
    }

    /// <summary>The embedded browser couldn't start (no WebView2 runtime): fall back to the default browser.</summary>
    public void Fail()
    {
        IsOpen = false;
        OpenExternally();
    }

    [RelayCommand]
    private void Close() => IsOpen = false;

    [RelayCommand]
    private void OpenExternally()
    {
        if (Address.Length == 0)
            return;
        try { Process.Start(new ProcessStartInfo(Address) { UseShellExecute = true }); }
        catch { /* no default browser */ }
    }
}
