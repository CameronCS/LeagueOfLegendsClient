using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Microsoft.Web.WebView2.Core;

namespace LeagueCompanion.App.Controls;

/// <summary>
/// A WebView2 (Edge) page inside an Avalonia window. It's a native child window, so Avalonia content can't be drawn over it.
/// It keeps its page while hidden (IsVisible false); remove it from the tree to close it and free the browser process.
/// </summary>
public sealed class WebViewHost : NativeControlHost
{
    private CoreWebView2Controller? _controller;
    private string? _pending;
    private bool _destroyed;

    // One browser environment for every tab, so they share cookies and sign-ins and start faster.
    private static Task<CoreWebView2Environment>? _environment;

    public event Action<string>? AddressChanged;
    public event Action<string>? TitleChanged;
    public event Action? Failed;

    /// <summary>The page asked for a new window; the browser opens it as a new tab.</summary>
    public event Action<string>? NewWindowRequested;

    public void Navigate(string url)
    {
        if (_controller?.CoreWebView2 is { } core)
            core.Navigate(url);
        else
            _pending = url;
    }

    public void GoBack()
    {
        if (_controller?.CoreWebView2 is { CanGoBack: true } core)
            core.GoBack();
    }

    public void GoForward()
    {
        if (_controller?.CoreWebView2 is { CanGoForward: true } core)
            core.GoForward();
    }

    public void Reload() => _controller?.CoreWebView2?.Reload();

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        _destroyed = false;
        var handle = base.CreateNativeControlCore(parent);
        _ = InitializeAsync(handle.Handle);
        return handle;
    }

    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        _destroyed = true;
        try { _controller?.Close(); }
        catch { /* already gone */ }
        _controller = null;
        base.DestroyNativeControlCore(control);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        // The page is a native window that would otherwise stay drawn on top while its tab or the whole panel is hidden.
        // (BrowserView sets IsVisible on every page, so it doesn't need to watch the ancestors.)
        if (change.Property == IsVisibleProperty && _controller is not null)
            _controller.IsVisible = IsVisible;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var size = base.ArrangeOverride(finalSize);
        UpdateBounds(size);
        return size;
    }

    private async Task InitializeAsync(IntPtr hwnd)
    {
        try
        {
            var dataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LeagueCompanion", "WebView2");
            var environment = await (_environment ??= CoreWebView2Environment.CreateAsync(null, dataFolder));
            var controller = await environment.CreateCoreWebView2ControllerAsync(hwnd);

            if (_destroyed)
            {
                controller.Close();
                return;
            }

            _controller = controller;
            controller.IsVisible = IsVisible;
            UpdateBounds(Bounds.Size);

            var core = controller.CoreWebView2;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.SourceChanged += (_, _) => AddressChanged?.Invoke(core.Source);
            core.DocumentTitleChanged += (_, _) => TitleChanged?.Invoke(core.DocumentTitle);
            // Links that want a new window get a new tab
            core.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                if (NewWindowRequested is { } open)
                    open(e.Uri);
                else
                    core.Navigate(e.Uri);
            };

            if (_pending is { } url)
            {
                _pending = null;
                core.Navigate(url);
            }
        }
        catch
        {
            // Most likely the WebView2 runtime isn't installed
            if (!_destroyed)
                Failed?.Invoke();
        }
    }

    private void UpdateBounds(Size size)
    {
        if (_controller is null)
            return;
        var scale = (VisualRoot as TopLevel)?.RenderScaling ?? 1;
        _controller.Bounds = new System.Drawing.Rectangle(0, 0,
            Math.Max(1, (int)(size.Width * scale)), Math.Max(1, (int)(size.Height * scale)));
    }
}
