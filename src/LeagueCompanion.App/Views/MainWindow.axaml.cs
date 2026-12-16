using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using LeagueCompanion.App.Theming;
using LeagueCompanion.App.ViewModels;

namespace LeagueCompanion.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is MainWindowViewModel vm)
        {
            vm.ReadyCheck.AttentionRequested += BringToFront;
            vm.Invites.AttentionRequested += BringToFront;
            // The browser page is a native window that would cover the popup, so it steps aside.
            vm.ReadyCheck.AttentionRequested += vm.Browser.Hide;
            vm.Invites.AttentionRequested += vm.Browser.Hide;
            vm.Themes.ThemeChanged += ApplyWindowTheme;
            ApplyWindowTheme(vm.Themes.Current);
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        // The glyphs are null until InitializeComponent has run.
        if (change.Property == WindowStateProperty && MaximizeGlyph is not null && RestoreGlyph is not null)
        {
            var maximized = WindowState == WindowState.Maximized;
            MaximizeGlyph.IsVisible = !maximized;
            RestoreGlyph.IsVisible = maximized;
        }
    }

    // See-through themes let Windows blur the desktop behind the window; the rest stay solid.
    private void ApplyWindowTheme(ThemePalette theme) =>
        TransparencyLevelHint = theme.WindowOpacity < 1
            ? [WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Mica, WindowTransparencyLevel.None]
            : [WindowTransparencyLevel.None];

    // The header doubles as the title bar. Buttons in it handle their own presses, so only presses on
    // empty space (or plain text) get here.
    private void OnTitleBarPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        if (e.ClickCount == 2)
            ToggleMaximize();
        else
            BeginMoveDrag(e);
        e.Handled = true;
    }

    // Clicking beside the open drawer closes it.
    private void OnDrawerScrimPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
            vm.IsSocialOpen = false;
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        // Ctrl+B: show or hide the browser, from anywhere in the app.
        if (!e.Handled && e.Key == Key.B && e.KeyModifiers == KeyModifiers.Control && DataContext is MainWindowViewModel browserVm)
        {
            browserVm.ToggleBrowser();
            e.Handled = true;
            return;
        }

        // Ctrl + / Ctrl - / Ctrl 0: UI scale, from anywhere.
        if (!e.Handled && e.KeyModifiers.HasFlag(KeyModifiers.Control) && DataContext is MainWindowViewModel scaleVm)
        {
            switch (e.Key)
            {
                case Key.OemPlus or Key.Add:
                    scaleVm.Themes.StepScale(1);
                    e.Handled = true;
                    return;
                case Key.OemMinus or Key.Subtract:
                    scaleVm.Themes.StepScale(-1);
                    e.Handled = true;
                    return;
                case Key.D0 or Key.NumPad0:
                    scaleVm.Themes.ResetScaleCommand.Execute(null);
                    e.Handled = true;
                    return;
            }
        }

        if (!e.Handled && e.Key == Key.Escape && DataContext is MainWindowViewModel { IsSocialOpen: true } vm)
        {
            vm.IsSocialOpen = false;
            e.Handled = true;
        }
    }

    private void OnMinimizeClick(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeClick(object? sender, RoutedEventArgs e) => ToggleMaximize();

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private void ToggleMaximize() =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    // Window placement is view-only behaviour, so it lives here rather than in the view model.
    private void BringToFront()
    {
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;

        // Windows won't let a background app steal focus with Activate() alone. Flipping Topmost
        // briefly raises the window above whatever's in front (e.g. a browser) without pinning it there.
        Topmost = true;
        Activate();
        Topmost = false;
    }
}
