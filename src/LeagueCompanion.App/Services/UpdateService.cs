using LeagueCompanion.Core.Settings;
using Microsoft.Extensions.Logging;
using Velopack;
using Velopack.Sources;

namespace LeagueCompanion.App.Services;

/// <summary>
/// Checks GitHub Releases for a newer version, downloads it quietly in the background, and applies it
/// when the player picks "restart to update". Does nothing when the app isn't an installed (Velopack) build,
/// e.g. when running from Visual Studio or an unpacked zip.
/// </summary>
public sealed class UpdateService : IDisposable
{
    private const string RepoUrl = "https://github.com/CameronCS/LeagueOfLegendsClient";
    private static readonly TimeSpan CheckEvery = TimeSpan.FromHours(4);

    private readonly ISettingsStore _settings;
    private readonly ILogger<UpdateService> _logger;
    private readonly UpdateManager _manager = new(new GithubSource(RepoUrl, null, false));
    private readonly CancellationTokenSource _cts = new();
    private UpdateInfo? _ready;
    private int _checking;

    public UpdateService(ISettingsStore settings, ILogger<UpdateService> logger)
    {
        _settings = settings;
        _logger = logger;
    }

    /// <summary>Raised on a background thread when <see cref="Status"/> or <see cref="ReadyVersion"/> changes.</summary>
    public event Action? Changed;

    /// <summary>True for an installed build; updates only work there.</summary>
    public bool IsSupported => _manager.IsInstalled;

    /// <summary>The version waiting to be installed on restart, or null.</summary>
    public string? ReadyVersion { get; private set; }

    /// <summary>A short line about what the updater is doing, for the UI.</summary>
    public string Status { get; private set; } = "";

    public string CurrentVersion => _manager.CurrentVersion?.ToString() ?? "dev";

    /// <summary>Starts the periodic check. Safe to call on a non-installed build (no-op).</summary>
    public void Start()
    {
        if (!IsSupported)
            return;
        _ = LoopAsync(_cts.Token);
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                if (_settings.Current.AutoUpdate)
                    await CheckAsync();
                await Task.Delay(CheckEvery, ct);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>Looks for an update now and downloads it if there is one.</summary>
    public async Task CheckAsync()
    {
        if (!IsSupported || _ready is not null || Interlocked.Exchange(ref _checking, 1) == 1)
            return;

        try
        {
            SetStatus("Checking for updates…");
            var info = await _manager.CheckForUpdatesAsync();
            if (info is null)
            {
                SetStatus("Up to date.");
                return;
            }

            var version = info.TargetFullRelease.Version.ToString();
            SetStatus($"Downloading {version}…");
            await _manager.DownloadUpdatesAsync(info);
            _ready = info;
            ReadyVersion = version;
            SetStatus($"Version {version} is ready.");
            _logger.LogInformation("Update {Version} downloaded; waiting for restart", version);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Update check failed");
            SetStatus("Couldn't check for updates.");
        }
        finally
        {
            Interlocked.Exchange(ref _checking, 0);
        }
    }

    /// <summary>Closes the app, installs the downloaded update and starts the new version.</summary>
    public void ApplyAndRestart()
    {
        if (_ready is { } info)
            _manager.ApplyUpdatesAndRestart(info.TargetFullRelease);
    }

    private void SetStatus(string text)
    {
        Status = text;
        Changed?.Invoke();
    }

    public void Dispose() => _cts.Cancel();
}
