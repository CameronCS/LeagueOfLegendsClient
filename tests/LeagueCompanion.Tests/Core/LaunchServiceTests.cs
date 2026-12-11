using LeagueCompanion.Core.Launch;
using LeagueCompanion.Core.Settings;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Connection;
using LeagueCompanion.Lcu.Launch;
using LeagueCompanion.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace LeagueCompanion.Tests.Core;

public class LaunchServiceTests
{
    private readonly FakeConnection _league = new();
    private readonly FakeConnection _riotClient = new();
    private readonly FakeSignInApi _api = new();
    private readonly FakeLauncher _launcher = new();
    private readonly FakeTimeProvider _time = new();

    private LaunchService CreateService(bool launchOnStart = false) => new(
        _league, _riotClient, _api, _launcher,
        new FakeSettingsStore(new AppSettings { LaunchLeagueOnStart = launchOnStart }),
        _time, NullLogger<LaunchService>.Instance);

    [Fact]
    public async Task NothingRunning_IsIdleAndSignedOut()
    {
        using var service = CreateService();

        await service.RefreshAsync();

        Assert.Equal(LaunchState.Idle, service.State);
        Assert.False(service.IsSignedIn);
    }

    [Fact]
    public async Task LeagueConnected_IsLeagueRunning()
    {
        using var service = CreateService();

        _league.SetState(LcuConnectionState.Connected);
        await service.RefreshAsync();

        Assert.Equal(LaunchState.LeagueRunning, service.State);
    }

    [Fact]
    public async Task RiotClientInBackgroundMode_IsIdle()
    {
        // Background mode answers 404 for the sign-in endpoint.
        using var service = CreateService();
        _riotClient.SetState(LcuConnectionState.Connected);

        await service.RefreshAsync();

        Assert.Equal(LaunchState.Idle, service.State);
        Assert.False(service.IsSignedIn);
    }

    [Fact]
    public async Task RiotClientSignedIn_IsIdleAndSignedIn()
    {
        using var service = CreateService();
        _api.SetSession("authenticated");
        _riotClient.SetState(LcuConnectionState.Connected);

        await service.RefreshAsync();

        Assert.Equal(LaunchState.Idle, service.State);
        Assert.True(service.IsSignedIn);
    }

    [Fact]
    public async Task SignedOutFlow_GoesThroughSignInToLeague()
    {
        using var service = CreateService();
        await service.RefreshAsync();

        service.LaunchLeague();
        Assert.Equal(LaunchState.StartingRiotClient, service.State);

        // The Riot Client opens on its sign-in screen.
        _api.SetSession("needs_credentials");
        _riotClient.SetState(LcuConnectionState.Connected);
        await service.RefreshAsync();
        Assert.Equal(LaunchState.NeedsSignIn, service.State);

        // Signing in can take a while (2FA); that's not a stalled launch.
        _time.Advance(TimeSpan.FromMinutes(3));
        _api.SetSession("authenticated");
        await service.RefreshAsync();
        Assert.Equal(LaunchState.StartingLeague, service.State);

        // The Riot Client drops back to background mode as it hands off to League.
        _api.NextSession = FakeSignInApi.BackgroundMode;
        _time.Advance(TimeSpan.FromSeconds(10));
        await service.RefreshAsync();
        Assert.Equal(LaunchState.StartingLeague, service.State);

        _league.SetState(LcuConnectionState.Connected);
        await service.RefreshAsync();
        Assert.Equal(LaunchState.LeagueRunning, service.State);
        Assert.Null(service.ErrorMessage);
    }

    [Fact]
    public async Task RiotClientNeverOpens_GivesUpWithError()
    {
        using var service = CreateService();
        service.LaunchLeague();

        _time.Advance(LaunchService.LaunchTimeout - TimeSpan.FromSeconds(1));
        await service.RefreshAsync();
        Assert.Equal(LaunchState.StartingRiotClient, service.State);

        _time.Advance(TimeSpan.FromSeconds(2));
        await service.RefreshAsync();

        Assert.Equal(LaunchState.Idle, service.State);
        Assert.Equal("The Riot Client didn't open. Try again.", service.ErrorMessage);
    }

    [Fact]
    public async Task LeagueNeverStartsAfterSignIn_GivesUpWithError()
    {
        using var service = CreateService();
        service.LaunchLeague();
        _api.SetSession("authenticated");
        _riotClient.SetState(LcuConnectionState.Connected);
        await service.RefreshAsync();

        _api.NextSession = FakeSignInApi.BackgroundMode;
        _time.Advance(LaunchService.LaunchTimeout + TimeSpan.FromSeconds(1));
        await service.RefreshAsync();

        Assert.Equal(LaunchState.Idle, service.State);
        Assert.Equal("League didn't start. Try again.", service.ErrorMessage);
    }

    [Fact]
    public async Task LauncherFails_ShowsErrorAndStaysIdle()
    {
        using var service = CreateService();
        _launcher.NextResult = new LcuError(LcuErrorKind.InvalidRequest, "Couldn't find the Riot Client.");

        var result = service.LaunchLeague();
        await service.RefreshAsync();

        Assert.False(result.IsSuccess);
        Assert.Equal(LaunchState.Idle, service.State);
        Assert.Equal("Couldn't find the Riot Client.", service.ErrorMessage);
    }

    [Fact]
    public async Task AutoLaunch_WaitsForTheLeagueConnectionToHaveAChance()
    {
        using var service = CreateService(launchOnStart: true);

        await service.RefreshAsync();
        Assert.Equal(0, _launcher.LaunchCalls);

        _time.Advance(LaunchService.AutoLaunchDelay);
        await service.RefreshAsync();
        Assert.Equal(1, _launcher.LaunchCalls);
        Assert.Equal(LaunchState.StartingRiotClient, service.State);
    }

    [Fact]
    public async Task AutoLaunch_HappensOnlyOnce()
    {
        using var service = CreateService(launchOnStart: true);
        _time.Advance(LaunchService.AutoLaunchDelay);
        await service.RefreshAsync();

        // The launch times out; we must not keep relaunching.
        _time.Advance(LaunchService.LaunchTimeout + TimeSpan.FromSeconds(1));
        await service.RefreshAsync();
        await service.RefreshAsync();

        Assert.Equal(1, _launcher.LaunchCalls);
    }

    [Fact]
    public async Task AutoLaunch_NotWhenLeagueAlreadyRunning_OrAfterItCloses()
    {
        using var service = CreateService(launchOnStart: true);
        _league.SetState(LcuConnectionState.Connected);
        _time.Advance(LaunchService.AutoLaunchDelay);
        await service.RefreshAsync();

        // The player quits League.
        _league.SetState(LcuConnectionState.WaitingForClient);
        await service.RefreshAsync();

        Assert.Equal(0, _launcher.LaunchCalls);
        Assert.Equal(LaunchState.Idle, service.State);
    }

    [Fact]
    public async Task AutoLaunch_OffInSettings_DoesNothing()
    {
        using var service = CreateService(launchOnStart: false);
        _time.Advance(LaunchService.AutoLaunchDelay);

        await service.RefreshAsync();

        Assert.Equal(0, _launcher.LaunchCalls);
    }

    [Fact]
    public async Task AutoLaunch_OnSignInScreen_SoLeagueStartsAfterSignIn()
    {
        // The player opened the Riot Client themselves and it's waiting for sign-in.
        using var service = CreateService(launchOnStart: true);
        _api.SetSession("needs_credentials");
        _riotClient.SetState(LcuConnectionState.Connected);
        _time.Advance(LaunchService.AutoLaunchDelay);

        await service.RefreshAsync();

        Assert.Equal(1, _launcher.LaunchCalls);
        Assert.True(service.IsLaunchPending);
        Assert.Equal(LaunchState.NeedsSignIn, service.State);
    }

    [Fact]
    public void FindLockfilePath_UsesLeagueInstallFromRiotManifest()
    {
        var directory = Path.Combine(Path.GetTempPath(), "LeagueCompanionTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var installDirectory = Path.Combine(directory, "Custom Riot Install", "League of Legends");
        Directory.CreateDirectory(installDirectory);
        File.WriteAllText(Path.Combine(installDirectory, "LeagueClient.exe"), "");
        var manifestPath = Path.Combine(directory, "RiotClientInstalls.json");
        File.WriteAllText(manifestPath, $$"""
            { "associated_client": { "{{installDirectory.Replace("\\", "/")}}/": "unused" } }
            """);

        try
        {
            Assert.Equal(Path.Combine(installDirectory, "lockfile"),
                LeagueClientInstallLocator.FindLockfilePath(manifestPath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void FindLockfilePath_WithoutLeagueInstall_ReturnsNull()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "{ \"associated_client\": {} }");

            Assert.Null(LeagueClientInstallLocator.FindLockfilePath(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ReadInstallsFile_PrefersLiveClient()
    {
        var path = Path.GetTempFileName();
        try
        {
            // Shaped like C:\ProgramData\Riot Games\RiotClientInstalls.json.
            File.WriteAllText(path, """
                {
                    "associated_client": { "C:/Riot Games/League of Legends/": "C:/Riot Games/Riot Client/RiotClientServices.exe" },
                    "rc_default": "C:/Default/RiotClientServices.exe",
                    "rc_live": "C:/Live/RiotClientServices.exe"
                }
                """);

            Assert.Equal("C:/Live/RiotClientServices.exe", RiotClientLauncher.ReadInstallsFile(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ReadInstallsFile_MissingOrBroken_IsNull()
    {
        Assert.Null(RiotClientLauncher.ReadInstallsFile(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json")));
    }
}
