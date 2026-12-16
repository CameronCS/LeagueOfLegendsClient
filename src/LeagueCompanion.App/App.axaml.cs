using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using LeagueCompanion.App.Audio;
using LeagueCompanion.App.Services;
using LeagueCompanion.App.Theming;
using LeagueCompanion.App.ViewModels;
using LeagueCompanion.App.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace LeagueCompanion.App;

public partial class App : Application
{
    private IHost? _host;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _host = AppHost.Build();

            // Every colour in the views comes from the theme, so it must be in place before any window exists.
            _host.Services.GetRequiredService<ThemeService>().ApplySaved();

            // Creating the sound service switches sounds on; the hooks add hover and click sounds everywhere.
            _host.Services.GetRequiredService<SoundService>();
            SoundService.HookInterfaceSounds();
            _host.Services.GetRequiredService<UpdateService>().Start();

            // Resolve the view model (and with it every Core service) before starting the connection
            // loop, so no service misses the first "Connected" event.
            desktop.MainWindow = new MainWindow
            {
                DataContext = _host.Services.GetRequiredService<MainWindowViewModel>(),
            };

            _host.Start();
            desktop.Exit += (_, _) => StopHost();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void StopHost()
    {
        if (_host is null)
            return;

        // Blocking is safe here: the connection loop runs on the thread pool (see LcuConnectionWorker).
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        _host.StopAsync(timeout.Token).GetAwaiter().GetResult();
        _host.Dispose();
        _host = null;
    }
}
