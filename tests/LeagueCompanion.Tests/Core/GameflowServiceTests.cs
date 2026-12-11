using LeagueCompanion.Core.Gameflow;
using LeagueCompanion.Lcu;
using LeagueCompanion.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;

namespace LeagueCompanion.Tests.Core;

public class GameflowServiceTests
{
    private readonly FakeConnection _connection = new();
    private readonly FakeGameflowApi _api = new();

    private GameflowService CreateService() =>
        new(_connection, _api, NullLogger<GameflowService>.Instance);

    [Theory]
    [InlineData("None", GameScreen.Home)]
    [InlineData("Lobby", GameScreen.Lobby)]
    [InlineData("Matchmaking", GameScreen.Matchmaking)]
    [InlineData("ReadyCheck", GameScreen.Matchmaking)] // ready check is a popup over the queue screen
    [InlineData("ChampSelect", GameScreen.ChampSelect)]
    [InlineData("GameStart", GameScreen.InProgress)]
    [InlineData("InProgress", GameScreen.InProgress)]
    [InlineData("Reconnect", GameScreen.InProgress)]
    [InlineData("WaitingForStats", GameScreen.EndOfGame)]
    [InlineData("PreEndOfGame", GameScreen.EndOfGame)]
    [InlineData("EndOfGame", GameScreen.EndOfGame)]
    public void PushedPhase_SwitchesToMatchingScreen(string phase, GameScreen expected)
    {
        using var service = CreateService();

        _api.PushPhase(phase);

        Assert.Equal(expected, service.Screen);
    }

    [Theory]
    [InlineData("SomethingNewFromRiot")]
    [InlineData("lobby")]  // phase names are case-sensitive
    [InlineData("5")]      // numeric strings must not map onto enum values
    public void UnknownPhase_KeepsCurrentScreen(string phase)
    {
        using var service = CreateService();
        _api.PushPhase("ChampSelect");

        _api.PushPhase(phase);

        Assert.Equal(GameflowPhase.Unknown, service.Phase);
        Assert.Equal(phase, service.RawPhase);
        Assert.Equal(GameScreen.ChampSelect, service.Screen);
    }

    [Fact]
    public void Connecting_FetchesCurrentPhase()
    {
        _api.NextPhaseResponse = Task.FromResult(LcuResult<string>.Success("Lobby"));
        using var service = CreateService();

        _connection.SetState(LcuConnectionState.Connected);

        Assert.Equal(1, _api.GetPhaseCalls);
        Assert.Equal(GameScreen.Lobby, service.Screen);
    }

    [Fact]
    public void AlreadyConnectedAtConstruction_FetchesCurrentPhase()
    {
        _connection.SetState(LcuConnectionState.Connected);
        _api.NextPhaseResponse = Task.FromResult(LcuResult<string>.Success("ChampSelect"));

        using var service = CreateService();

        Assert.Equal(GameScreen.ChampSelect, service.Screen);
    }

    [Fact]
    public async Task PushDuringFetch_WinsOverStaleFetchResult()
    {
        var slowResponse = new TaskCompletionSource<LcuResult<string>>();
        _api.NextPhaseResponse = slowResponse.Task;
        using var service = CreateService();

        var refresh = service.RefreshAsync();
        _api.PushPhase("ChampSelect");                          // newer state arrives first
        slowResponse.SetResult(LcuResult<string>.Success("Lobby")); // then the older GET answer
        await refresh;

        Assert.Equal(GameScreen.ChampSelect, service.Screen);
    }

    [Fact]
    public async Task FailedFetch_ReportsUnavailableWithoutThrowing()
    {
        _api.NextPhaseResponse = Task.FromResult<LcuResult<string>>(
            new LcuError(LcuErrorKind.HttpError, "Not found", 404));
        using var service = CreateService();

        await service.RefreshAsync();

        Assert.False(service.Status.IsAvailable);
        Assert.Contains("Not found", service.Status.Message);
        Assert.Equal(GameScreen.Home, service.Screen);
    }

    [Fact]
    public async Task PushAfterFailure_RestoresAvailability()
    {
        _api.NextPhaseResponse = Task.FromResult<LcuResult<string>>(new LcuError(LcuErrorKind.Timeout, "slow"));
        using var service = CreateService();
        await service.RefreshAsync();

        _api.PushPhase("Lobby");

        Assert.True(service.Status.IsAvailable);
        Assert.Equal(GameScreen.Lobby, service.Screen);
    }

    [Fact]
    public void Disconnecting_ReturnsToHome()
    {
        using var service = CreateService();
        _connection.SetState(LcuConnectionState.Connected);
        _api.PushPhase("InProgress");

        _connection.SetState(LcuConnectionState.Reconnecting);

        Assert.Equal(GameScreen.Home, service.Screen);
    }

    [Fact]
    public void Changed_IsRaisedOnlyWhenSomethingChanges()
    {
        using var service = CreateService();
        var count = 0;
        service.Changed += () => count++;

        _api.PushPhase("Lobby");
        _api.PushPhase("Lobby");

        Assert.Equal(1, count);
    }
}
