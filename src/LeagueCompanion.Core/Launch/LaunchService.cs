using LeagueCompanion.Core.Settings;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Endpoints;
using LeagueCompanion.Lcu.Launch;
using Microsoft.Extensions.Logging;

namespace LeagueCompanion.Core.Launch;

public enum LaunchState
{
    /// <summary>The League client is connected; the rest of the app takes over.</summary>
    LeagueRunning,

    /// <summary>Nothing in progress. The player can press Play.</summary>
    Idle,

    /// <summary>We asked the Riot Client to start and are waiting for it to open.</summary>
    StartingRiotClient,

    /// <summary>The Riot Client is open and waiting for the player to sign in in its window.</summary>
    NeedsSignIn,

    /// <summary>Signed in; the Riot Client is starting (or patching) League.</summary>
    StartingLeague,
}

/// <summary>
/// Gets the player from "nothing running" to a connected League client. Sign-in happens in Riot's own
/// window: we start the Riot Client the way the official League shortcut does and follow its sign-in
/// state, but never see or send credentials.
/// </summary>
public sealed class LaunchService : IDisposable
{
    /// <summary>
    /// How long a launch may go without any sign of progress (the Riot Client answering, or League
    /// connecting) before we give up and show Play again.
    /// </summary>
    internal static readonly TimeSpan LaunchTimeout = TimeSpan.FromSeconds(60);

    /// <summary>
    /// The League connection's first attempt takes a moment. Waiting this long before the automatic
    /// launch avoids launching League when it's already running.
    /// </summary>
    internal static readonly TimeSpan AutoLaunchDelay = TimeSpan.FromSeconds(3);

    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    private readonly ILcuConnection _league;
    private readonly ILcuConnection _riotClient;
    private readonly IRiotSignInApi _api;
    private readonly IRiotClientLauncher _launcher;
    private readonly ISettingsStore _settings;
    private readonly TimeProvider _time;
    private readonly ILogger<LaunchService> _logger;
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private readonly DateTimeOffset _createdAt;

    // While a launch is in progress: when we last saw it make progress, and whether the player has
    // been signed in since it started.
    private DateTimeOffset? _launchProgressAt;
    private bool _launchSawSignedIn;
    private bool _autoLaunchConsidered;

    public LaunchService(
        ILcuConnection league,
        ILcuConnection riotClient,
        IRiotSignInApi api,
        IRiotClientLauncher launcher,
        ISettingsStore settings,
        TimeProvider time,
        ILogger<LaunchService> logger)
    {
        _league = league;
        _riotClient = riotClient;
        _api = api;
        _launcher = launcher;
        _settings = settings;
        _time = time;
        _logger = logger;
        _createdAt = time.GetUtcNow();

        _league.StateChanged += OnConnectionStateChanged;
        _riotClient.StateChanged += OnConnectionStateChanged;
    }

    public LaunchState State { get; private set; } = LaunchState.Idle;

    /// <summary>Whether the Riot Client reports a signed-in player. False when we can't tell.</summary>
    public bool IsSignedIn { get; private set; }

    /// <summary>
    /// We've started League and are waiting for it. False when, say, the player opened the Riot Client
    /// themselves: then signing in doesn't launch League by itself.
    /// </summary>
    public bool IsLaunchPending => _launchProgressAt is not null;

    /// <summary>Why the last launch failed, for the UI. Cleared by the next launch.</summary>
    public string? ErrorMessage { get; private set; }

    /// <summary>Raised on a background thread.</summary>
    public event Action? Changed;

    /// <summary>Polls the Riot Client's sign-in state until <paramref name="ct"/> is cancelled.</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await RefreshAsync(ct);
                await Task.Delay(PollInterval, _time, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Normal shutdown.
        }
    }

    /// <summary>Starts League through the Riot Client, which shows its sign-in window first if needed.</summary>
    public LcuResult LaunchLeague()
    {
        _logger.LogInformation("Launching League through the Riot Client");
        var result = _launcher.LaunchLeague();

        if (result.IsSuccess)
        {
            _launchProgressAt = _time.GetUtcNow();
            _launchSawSignedIn = IsSignedIn;
            ErrorMessage = null;
            if (State == LaunchState.Idle)
                State = IsSignedIn ? LaunchState.StartingLeague : LaunchState.StartingRiotClient;
        }
        else
        {
            _logger.LogWarning("Couldn't launch League: {Error}", result.Error);
            ErrorMessage = result.Error.Message;
        }

        // The next poll picks up the Riot Client's progress.
        Changed?.Invoke();
        return result;
    }

    /// <summary>Brings the Riot Client window to the front, e.g. when its sign-in screen is hidden behind ours.</summary>
    public async Task<LcuResult> ShowRiotClientAsync()
    {
        var result = await _api.ShowWindowAsync();
        if (!result.IsSuccess)
            _logger.LogWarning("Couldn't show the Riot Client: {Error}", result.Error);
        return result;
    }

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        await _refreshGate.WaitAsync(ct);
        try
        {
            await RefreshCoreAsync(ct);
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    public void Dispose()
    {
        _league.StateChanged -= OnConnectionStateChanged;
        _riotClient.StateChanged -= OnConnectionStateChanged;
    }

    private async Task RefreshCoreAsync(CancellationToken ct)
    {
        var now = _time.GetUtcNow();
        var (state, signedIn) = await ComputeStateAsync(now, ct);

        // Also on the sign-in screen: passing the launch arguments to an open Riot Client makes it start
        // League as soon as the player signs in.
        if (state is LaunchState.Idle or LaunchState.NeedsSignIn && !IsLaunchPending
            && !_autoLaunchConsidered && now - _createdAt >= AutoLaunchDelay)
        {
            _autoLaunchConsidered = true;
            if (_settings.Current.LaunchLeagueOnStart)
            {
                _logger.LogInformation("Launching League on start ({State})", state);
                State = state;
                IsSignedIn = signedIn;
                LaunchLeague();
                return;
            }
        }

        if (state == LaunchState.LeagueRunning)
            _autoLaunchConsidered = true; // Never auto-launch after the player quits League themselves.

        if (state == State && signedIn == IsSignedIn)
            return;

        _logger.LogInformation("Launch state: {State} (signed in: {SignedIn})", state, signedIn);
        State = state;
        IsSignedIn = signedIn;
        Changed?.Invoke();
    }

    private async Task<(LaunchState State, bool SignedIn)> ComputeStateAsync(DateTimeOffset now, CancellationToken ct)
    {
        if (_league.State == LcuConnectionState.Connected)
        {
            _launchProgressAt = null;
            return (LaunchState.LeagueRunning, true);
        }

        // Only the full Riot Client serves the sign-in endpoint. In background mode (or while it's still
        // starting) this fails, and we can't tell whether the player is signed in.
        string? sessionType = null;
        if (_riotClient.State == LcuConnectionState.Connected)
        {
            var session = await _api.GetSessionAsync(ct);
            if (session.IsSuccess)
                sessionType = session.Value.Type;
        }

        var launchPending = _launchProgressAt is not null;
        if (launchPending && sessionType is not null)
            _launchProgressAt = now;

        switch (sessionType)
        {
            case "authenticated":
                _launchSawSignedIn |= launchPending;
                return (launchPending ? LaunchState.StartingLeague : LaunchState.Idle, true);

            case null:
                // Either the Riot Client is still opening, or it has handed off to League and dropped
                // back to background mode while the League client boots.
                if (launchPending && now - _launchProgressAt > LaunchTimeout)
                {
                    _logger.LogWarning("Launch made no progress for {Timeout}; giving up", LaunchTimeout);
                    _launchProgressAt = null;
                    ErrorMessage = _launchSawSignedIn
                        ? "League didn't start. Try again."
                        : "The Riot Client didn't open. Try again.";
                    return (LaunchState.Idle, false);
                }

                if (!launchPending)
                    return (LaunchState.Idle, false);
                return (_launchSawSignedIn ? LaunchState.StartingLeague : LaunchState.StartingRiotClient,
                    _launchSawSignedIn);

            default:
                // needs_credentials, needs_multifactor_verification, needs_password, error: all are
                // handled in the Riot Client's window. Once the player signs in, it launches League itself
                // if we asked it to.
                return (LaunchState.NeedsSignIn, false);
        }
    }

    private void OnConnectionStateChanged(LcuConnectionState state) => _ = RefreshAsync();
}
