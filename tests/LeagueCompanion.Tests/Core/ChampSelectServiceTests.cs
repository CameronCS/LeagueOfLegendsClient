using LeagueCompanion.Core.ChampSelect;
using LeagueCompanion.Core.GameData;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using static LeagueCompanion.Tests.Core.ChampSelectStateTests;

namespace LeagueCompanion.Tests.Core;

public class ChampSelectServiceTests
{
    private readonly FakeConnection _connection = new();
    private readonly FakeChampSelectApi _api = new();

    private ChampSelectService CreateService() => new(_connection, _api, NullLogger<ChampSelectService>.Instance);

    [Fact]
    public async Task LockIn_LocksTheHoveredChampionOnMyAction()
    {
        using var service = CreateService();
        _api.PushSession(Session([[Act(19, MyCell, "pick", champ: 81, inProgress: true)]]));

        var result = await service.LockInAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal((19L, 81), Assert.Single(_api.Locks));
    }

    [Fact]
    public async Task LockIn_WithoutHover_FailsWithoutCallingClient()
    {
        using var service = CreateService();
        _api.PushSession(Session([[Act(19, MyCell, "pick", inProgress: true)]]));

        var result = await service.LockInAsync();

        Assert.False(result.IsSuccess);
        Assert.Empty(_api.Locks);
    }

    [Fact]
    public async Task LockIn_DuringPlanning_FailsWithoutCallingClient()
    {
        using var service = CreateService();
        _api.PushSession(Session([[Act(19, MyCell, "pick", champ: 81)]], phase: "PLANNING"));

        Assert.False((await service.LockInAsync()).IsSuccess);
        Assert.Empty(_api.Locks);
    }

    [Fact]
    public async Task Hover_UsesMyActionId()
    {
        using var service = CreateService();
        _api.PushSession(Session([[Act(19, MyCell, "pick", inProgress: true)]]));

        await service.HoverAsync(119);

        Assert.Equal((19L, 119), Assert.Single(_api.Hovers));
    }

    [Fact]
    public async Task Hover_NotMyTurn_Fails()
    {
        using var service = CreateService();
        _api.PushSession(Session([[Act(10, 0, "pick", inProgress: true)], [Act(19, MyCell, "pick")]]));

        Assert.False((await service.HoverAsync(119)).IsSuccess);
        Assert.Empty(_api.Hovers);
    }

    [Fact]
    public void Started_IsRaisedOncePerChampSelect()
    {
        using var service = CreateService();
        var starts = 0;
        service.Started += () => starts++;

        _api.PushSession(Session([]));
        _api.PushSession(Session([]));
        _api.PushSession(null);
        _api.PushSession(Session([]));

        Assert.Equal(2, starts);
    }

    [Fact]
    public void SessionEnd_ClearsStateAndLists()
    {
        using var service = CreateService();
        _api.PushSession(Session([]));
        _api.PushPickable([1, 2, 3]);

        _api.PushSession(null);

        Assert.Null(service.State);
        Assert.Empty(service.PickableChampionIds);
    }

    [Fact]
    public async Task Refresh_404_MeansNotInChampSelect()
    {
        using var service = CreateService();

        await service.RefreshAsync();

        Assert.Null(service.State);
        Assert.True(service.Status.IsAvailable);
    }

    [Fact]
    public void UsableSkins_OnlyUnlockedAndEnabled()
    {
        var skins = ChampSelectService.UsableSkins(
        [
            new CarouselSkin { Id = 81000, Name = "Ezreal", Unlocked = true },
            new CarouselSkin { Id = 81001, Name = "Nottingham Ezreal", Unlocked = false },
            new CarouselSkin { Id = 81002, Name = "Broken", Unlocked = true, Disabled = true },
        ]);

        Assert.Equal([81000], skins.Select(s => s.Id));
    }

    [Fact]
    public void UsableSkins_KeepOwnedChromas_AndNameTheBaseDefault()
    {
        var skins = ChampSelectService.UsableSkins(
        [
            new CarouselSkin { Id = 81000, Name = "Ezreal", IsBase = true, Unlocked = true },
            new CarouselSkin
            {
                Id = 81005, Name = "Pulsefire Ezreal", Unlocked = true, TilePath = "/tile.jpg", SplashPath = "/splash.jpg",
                Chromas =
                [
                    new CarouselChroma { Id = 81010, Name = "Ruby", Colors = ["#E0115F"], Unlocked = true },
                    new CarouselChroma { Id = 81011, Name = "Pearl", Unlocked = false },
                ],
            },
        ]);

        Assert.Equal("Default", skins[0].Name);
        var pulsefire = skins[1];
        Assert.Equal("/splash.jpg", pulsefire.SplashPath);
        Assert.Equal(81010, Assert.Single(pulsefire.OwnedChromas).Id);
        Assert.True(pulsefire.Matches(81010));
        Assert.False(pulsefire.Matches(81011));
    }

    [Fact]
    public void FromSession_ReadsLaneSwaps()
    {
        var state = ChampSelectState.FromSession(new ChampSelectSession
        {
            LocalPlayerCellId = 1,
            PositionSwaps =
            [
                new ChampSelectSwap { Id = 7, CellId = 2, State = "AVAILABLE" },
                new ChampSelectSwap { Id = 8, CellId = 3, State = "RECEIVED" },
                new ChampSelectSwap { Id = 9, CellId = 4, State = "BUSY" },
            ],
        });

        Assert.Equal(LaneSwapState.Available, state.SwapWith(2)?.State);
        Assert.Equal(8, state.IncomingSwap?.Id);
        Assert.Equal(LaneSwapState.Unavailable, state.SwapWith(4)?.State);
        Assert.Null(state.SwapWith(5));
    }

    [Fact]
    public void FromSession_ReadsPickOrderSwapsAndTrades()
    {
        var state = ChampSelectState.FromSession(new ChampSelectSession
        {
            MyTeam = [new ChampSelectPlayer { CellId = 1 }, new ChampSelectPlayer { CellId = 2 }],
            PickOrderSwaps = [new ChampSelectSwap { Id = 3, CellId = 2, State = "RECEIVED" }],
            Trades = [new ChampSelectSwap { Id = 4, CellId = 2, State = "AVAILABLE" }],
        });

        Assert.Equal(SwapKind.PickOrder, state.IncomingSwap?.Kind);
        Assert.Equal("pick-order-swaps", state.IncomingSwap?.Collection);
        Assert.Equal(2, state.SwapsWith(2).Count);
        Assert.Equal("trades", state.SwapsWith(2).Single(s => s.Kind == SwapKind.Champion).Collection);
    }

    [Fact]
    public void BuildChampions_SkipsNonePlaceholderAndMarksAvailability()
    {
        var champions = GameDataService.BuildChampions(
        [
            new ChampionSummary { Id = -1, Name = "None" },
            new ChampionSummary { Id = 81, Name = "Ezreal", Roles = ["marksman", "mage"] },
            new ChampionSummary { Id = 21, Name = "Miss Fortune", Roles = ["marksman"] },
        ], available: new HashSet<int> { 81 });

        Assert.Equal(["Ezreal", "Miss Fortune"], champions.Select(c => c.Name));
        Assert.True(champions[0].IsAvailable);
        Assert.False(champions[1].IsAvailable);
    }

    [Fact]
    public void SpellsFor_FiltersByModeAndFallsBackToClassic()
    {
        var data = new GameDataService(_connection, new FakeGameDataApi
        {
            Spells =
            [
                new SummonerSpell { Id = 4, Name = "Flash", GameModes = ["CLASSIC", "ARAM", "KIWI"] },
                new SummonerSpell { Id = 11, Name = "Smite", GameModes = ["CLASSIC"] },
                new SummonerSpell { Id = 32, Name = "Mark", GameModes = ["ARAM", "KIWI"] },
                new SummonerSpell { Id = 5, Name = "", GameModes = [] },
            ],
        }, NullLogger<GameDataService>.Instance);
        _connection.SetState(LcuConnectionState.Connected);

        Assert.Equal(["Flash", "Mark"], data.SpellsFor("ARAM").Select(s => s.Name));
        Assert.Equal(["Flash", "Smite"], data.SpellsFor("CLASSIC").Select(s => s.Name));
        Assert.Equal(["Flash", "Smite"], data.SpellsFor("UNKNOWN_MODE").Select(s => s.Name));
    }

    [Fact]
    public void Bannable_ShortListMidPlanning_DoesNotEmptyTheBanGrid()
    {
        // Replays a live Draft (2026-11-09): 173 bannable at the start, then after my planning hover
        // the client pushed a 1-champion list, and my ban turn showed nothing to ban.
        using var service = CreateService();
        _api.PushSession(Session([[Act(0, MyCell, "ban")], [Act(1, MyCell, "pick")]], phase: "PLANNING"));
        _api.PushBannable([1, 2, 3, 84, 81]);

        _api.PushSession(Session([[Act(0, MyCell, "ban")], [Act(1, MyCell, "pick", champ: 84)]], phase: "PLANNING"));
        _api.PushBannable([3]);
        _api.PushSession(Session([[Act(0, MyCell, "ban", inProgress: true)], [Act(1, MyCell, "pick", champ: 84)]]));

        // My own declared pick can't be banned, like in the real client.
        Assert.Equal([1, 2, 3, 81], service.BannableChampionIds.Order());
    }

    [Fact]
    public void Bannable_ExcludesBansLockedPicksAndTeammateHovers()
    {
        using var service = CreateService();
        _api.PushBannable([1, 2, 3, 4, 5, 6]);

        _api.PushSession(Session(
        [
            [Act(0, MyCell, "ban", inProgress: true), Act(20, 6, "ban", champ: 1, done: true), Act(21, 0, "ban", champ: 2, done: true)],
            [Act(30, 0, "pick", champ: 3, done: true), Act(31, 1, "pick", champ: 6)],
            [Act(32, 5, "pick", champ: 4)],
        ]));

        // 1, 2 banned; 3 locked by an enemy; 4 hovered by a teammate. 6 is only an enemy hover: hidden, so bannable.
        Assert.Equal([5, 6], service.BannableChampionIds.Order());
    }

    [Fact]
    public void Bannable_ResetsBetweenChampSelects()
    {
        using var service = CreateService();
        _api.PushSession(Session([[Act(0, MyCell, "ban", inProgress: true)]]));
        _api.PushBannable([1, 2, 3]);

        // The client deletes the list when champ select ends (seen in captures), which arrives as empty.
        _api.PushSession(null);
        _api.PushBannable([]);
        Assert.Empty(service.BannableChampionIds);

        _api.PushSession(Session([[Act(0, MyCell, "ban", inProgress: true)]]));
        _api.PushBannable([7]);
        Assert.Equal([7], service.BannableChampionIds.Order());
    }

    [Fact]
    public async Task QuitCustom_UsesTeamBuilderQuit()
    {
        using var service = CreateService();

        Assert.True((await service.QuitCustomAsync()).IsSuccess);
        Assert.Equal(["quit"], _api.QuitCalls);
    }

    [Fact]
    public async Task QuitCustom_FallsBackToCancel_WhenQuitIsRefused()
    {
        using var service = CreateService();
        _api.QuitResult = new LcuError(LcuErrorKind.HttpError, "Not in team builder", 404);

        Assert.True((await service.QuitCustomAsync()).IsSuccess);
        Assert.Equal(["quit", "cancel"], _api.QuitCalls);
    }

    [Fact]
    public void State_KnowsCustomGames()
    {
        var session = Session([[Act(1, MyCell, "pick", inProgress: true)]]) with { IsCustomGame = true };

        Assert.True(ChampSelectState.FromSession(session).IsCustomGame);
    }
}
