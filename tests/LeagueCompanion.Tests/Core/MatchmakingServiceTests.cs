using LeagueCompanion.Core.Matchmaking;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace LeagueCompanion.Tests.Core;

public class MatchmakingServiceTests
{
    private readonly FakeConnection _connection = new();
    private readonly FakeMatchmakingApi _api = new();
    private readonly FakeLobbyApi _lobbyApi = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 8, 18, 0, 0, TimeSpan.Zero));

    private MatchmakingService CreateService() =>
        new(_connection, _api, _lobbyApi, _time, NullLogger<MatchmakingService>.Instance);

    // Shaped like the real search captured from the client.
    private static MatchmakingSearch Searching(double timeInQueue, double estimate = 50.8, int queueId = 400) => new()
    {
        QueueId = queueId,
        IsCurrentlyInQueue = true,
        SearchState = "Searching",
        TimeInQueue = timeInQueue,
        EstimatedQueueTime = estimate,
        LowPriorityData = new LowPriorityData { PenaltyTimeRemaining = 0 },
    };

    [Fact]
    public void Search_TimerStartsFromClientTimeInQueue()
    {
        using var service = CreateService();

        _api.PushSearch(Searching(timeInQueue: 7));

        Assert.Equal(TimeSpan.FromSeconds(7), service.Elapsed);
        Assert.Equal("Normal Draft", service.Search!.Queue.Name);
        Assert.Equal(TimeSpan.FromSeconds(50.8), service.Search.EstimatedWait);
        Assert.Null(service.Search.LowPriorityRemaining);
    }

    [Fact]
    public void Timer_AdvancesWithClockWithoutEvents()
    {
        using var service = CreateService();
        _api.PushSearch(Searching(timeInQueue: 7));

        _time.Advance(TimeSpan.FromSeconds(30));

        Assert.Equal(TimeSpan.FromSeconds(37), service.Elapsed);
    }

    [Fact]
    public void SmallDrift_DoesNotMoveTheTimer()
    {
        using var service = CreateService();
        _api.PushSearch(Searching(timeInQueue: 7));

        // Event arrives 0.6 s late: the client says 8, we'd compute 8.6. Keep our start time.
        _time.Advance(TimeSpan.FromSeconds(1.6));
        _api.PushSearch(Searching(timeInQueue: 8));

        Assert.Equal(TimeSpan.FromSeconds(8.6), service.Elapsed);
    }

    [Fact]
    public void LargeDrift_ResyncsToClient()
    {
        using var service = CreateService();
        _api.PushSearch(Searching(timeInQueue: 7));

        _time.Advance(TimeSpan.FromSeconds(1));
        _api.PushSearch(Searching(timeInQueue: 20));

        Assert.Equal(TimeSpan.FromSeconds(20), service.Elapsed);
    }

    [Fact]
    public void LowPriority_IsReported()
    {
        using var service = CreateService();

        _api.PushSearch(Searching(0) with { LowPriorityData = new LowPriorityData { PenaltyTimeRemaining = 120 } });

        Assert.Equal(TimeSpan.FromMinutes(2), service.Search!.LowPriorityRemaining);
    }

    [Fact]
    public void SearchDeleted_ClearsSearchAndTimer()
    {
        using var service = CreateService();
        _api.PushSearch(Searching(7));

        _api.PushSearch(null);

        Assert.Null(service.Search);
        Assert.Equal(TimeSpan.Zero, service.Elapsed);
    }

    [Fact]
    public void LeaverPenaltyWait_CountsAsQueued()
    {
        using var service = CreateService();

        _api.PushSearch(Searching(0) with
        {
            IsCurrentlyInQueue = false,
            SearchState = "Penalized",
            LowPriorityData = new LowPriorityData { PenaltyTimeRemaining = 60, Reason = "LEAVER_BUSTED" },
        });

        Assert.NotNull(service.Search);
        Assert.Equal(TimeSpan.FromSeconds(60), service.Search!.LowPriorityRemaining);
        Assert.NotNull(service.Search.LowPriorityUntil);
    }

    [Fact]
    public void DodgeTimer_IsKeptAfterTheSearchGoes()
    {
        using var service = CreateService();

        _api.PushSearch(Searching(0) with
        {
            IsCurrentlyInQueue = false,
            SearchState = "Error",
            Errors = [new MatchmakingSearchError { ErrorType = "QUEUE_DODGER", PenalizedSummonerId = 42, PenaltyTimeRemaining = 300 }],
        });
        _api.PushSearch(null);

        Assert.Null(service.Search);
        var block = Assert.Single(service.Blocks);
        Assert.Equal("Dodge timer", block.Title);
        Assert.Equal(42L, block.SummonerId);
        Assert.True(block.BlocksQueue);
        Assert.NotNull(block.Until);
    }

    [Fact]
    public void RealSearch_ClearsOldBlocks()
    {
        using var service = CreateService();

        _api.PushSearch(Searching(0) with
        {
            IsCurrentlyInQueue = false,
            SearchState = "Error",
            Errors = [new MatchmakingSearchError { ErrorType = "QUEUE_DODGER", PenaltyTimeRemaining = 300 }],
        });
        _api.PushSearch(Searching(3));

        Assert.Empty(service.Blocks);
    }

    [Fact]
    public void NotInQueueFlag_MeansNoSearch()
    {
        using var service = CreateService();

        _api.PushSearch(Searching(7) with { IsCurrentlyInQueue = false });

        Assert.Null(service.Search);
    }

    [Fact]
    public async Task Refresh_404_MeansNotSearching()
    {
        using var service = CreateService();

        await service.RefreshAsync();

        Assert.Null(service.Search);
        Assert.True(service.Status.IsAvailable);
    }

    [Fact]
    public async Task Start_GoesThroughLobbyApi()
    {
        using var service = CreateService();

        var result = await service.StartAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(1, _lobbyApi.StartSearchCalls);
    }
}
