using LeagueCompanion.Core.Matchmaking;
using LeagueCompanion.Core.Settings;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;

namespace LeagueCompanion.Tests.Core;

public class ReadyCheckServiceTests
{
    private readonly FakeConnection _connection = new();
    private readonly FakeMatchmakingApi _api = new();
    private readonly FakeSettingsStore _settings = new();

    private ReadyCheckService CreateService() =>
        new(_connection, _api, _settings, NullLogger<ReadyCheckService>.Instance);

    // Shaped like the frames captured from a real pop.
    private static ReadyCheck Check(string state, string response = "None", double timer = 0) =>
        new() { State = state, PlayerResponse = response, Timer = timer };

    [Fact]
    public void InProgress_OpensReadyCheckAndPopsOnce()
    {
        using var service = CreateService();
        var pops = 0;
        service.Popped += () => pops++;

        // The client pushes an update every second while the check is open.
        _api.PushReadyCheck(Check("InProgress", timer: 0));
        _api.PushReadyCheck(Check("InProgress", timer: 1));
        _api.PushReadyCheck(Check("InProgress", timer: 2));

        Assert.Equal(ReadyCheckResponse.None, service.Current!.MyResponse);
        Assert.Equal(1, pops);
    }

    [Fact]
    public void TimerTicks_DoNotRaiseChanged()
    {
        using var service = CreateService();
        _api.PushReadyCheck(Check("InProgress", timer: 0));
        var changes = 0;
        service.Changed += () => changes++;

        _api.PushReadyCheck(Check("InProgress", timer: 1));

        Assert.Equal(0, changes);
    }

    [Fact]
    public void Accepted_IsReflected()
    {
        using var service = CreateService();
        _api.PushReadyCheck(Check("InProgress"));

        _api.PushReadyCheck(Check("InProgress", "Accepted", 10));

        Assert.Equal(ReadyCheckResponse.Accepted, service.Current!.MyResponse);
    }

    [Theory]
    [InlineData("EveryoneReady")]
    [InlineData("Invalid")]
    [InlineData("SomethingNew")]
    public void NonInProgressState_ClosesReadyCheck(string state)
    {
        using var service = CreateService();
        _api.PushReadyCheck(Check("InProgress"));

        _api.PushReadyCheck(Check(state, "Accepted"));

        Assert.Null(service.Current);
    }

    [Fact]
    public void Delete_ClosesReadyCheck()
    {
        using var service = CreateService();
        _api.PushReadyCheck(Check("InProgress"));

        _api.PushReadyCheck(null);

        Assert.Null(service.Current);
    }

    [Fact]
    public void AutoAcceptOff_DoesNotAccept()
    {
        using var service = CreateService();

        _api.PushReadyCheck(Check("InProgress"));

        Assert.Equal(0, _api.AcceptCalls);
    }

    [Fact]
    public void AutoAcceptOn_AcceptsOncePerPop()
    {
        _settings.Update(s => s with { AutoAcceptReadyCheck = true });
        using var service = CreateService();

        _api.PushReadyCheck(Check("InProgress", timer: 0));
        _api.PushReadyCheck(Check("InProgress", timer: 1));

        Assert.Equal(1, _api.AcceptCalls);
    }

    [Fact]
    public void AutoAcceptOn_NewPopAfterDecline_AcceptsAgain()
    {
        _settings.Update(s => s with { AutoAcceptReadyCheck = true });
        using var service = CreateService();

        _api.PushReadyCheck(Check("InProgress"));
        _api.PushReadyCheck(null);            // someone else declined, back in queue
        _api.PushReadyCheck(Check("InProgress"));

        Assert.Equal(2, _api.AcceptCalls);
    }

    [Fact]
    public void AutoAcceptOn_AlreadyAnswered_DoesNotAccept()
    {
        _settings.Update(s => s with { AutoAcceptReadyCheck = true });
        using var service = CreateService();

        // e.g. we connected mid-check after accepting in the real client
        _api.PushReadyCheck(Check("InProgress", "Accepted"));

        Assert.Equal(0, _api.AcceptCalls);
    }

    [Fact]
    public async Task FailedAccept_SetsLastErrorAndNextPopClearsIt()
    {
        _api.NextResponseResult = new LcuError(LcuErrorKind.HttpError, "Bad state", 500);
        using var service = CreateService();
        _api.PushReadyCheck(Check("InProgress"));

        await service.AcceptAsync();
        Assert.Contains("Bad state", service.LastError);

        _api.PushReadyCheck(null);
        _api.PushReadyCheck(Check("InProgress"));
        Assert.Null(service.LastError);
    }

    [Fact]
    public async Task Decline_CallsApi()
    {
        using var service = CreateService();
        _api.PushReadyCheck(Check("InProgress"));

        await service.DeclineAsync();

        Assert.Equal(1, _api.DeclineCalls);
    }

    [Fact]
    public async Task Refresh_404_MeansNoReadyCheck()
    {
        using var service = CreateService();

        await service.RefreshAsync();

        Assert.Null(service.Current);
    }

    [Fact]
    public void Disconnect_ClosesReadyCheck()
    {
        using var service = CreateService();
        _api.PushReadyCheck(Check("InProgress"));

        _connection.SetState(LcuConnectionState.Reconnecting);

        Assert.Null(service.Current);
    }
}
