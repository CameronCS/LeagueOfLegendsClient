using LeagueCompanion.Core.ChampSelect;
using LeagueCompanion.Core.Lobby;
using LeagueCompanion.Lcu.Dtos;

namespace LeagueCompanion.Tests.Core;

/// <summary>
/// Sessions here mirror a live Normal Draft capture: I'm cell 9 (bottom), allies 5-9, enemies 0-4,
/// ten simultaneous bans, then a ten_bans_reveal action, then alternating picks.
/// </summary>
public class ChampSelectStateTests
{
    internal const long MyCell = 9;
    private const long Now = 1_794_162_099_637;

    internal static ChampSelectAction Act(long id, long actor, string type, int champ = 0, bool done = false, bool inProgress = false) =>
        new() { Id = id, ActorCellId = actor, Type = type, ChampionId = champ, Completed = done, IsInProgress = inProgress, IsAllyAction = actor >= 5 };

    internal static ChampSelectSession Session(
        IEnumerable<List<ChampSelectAction>> actions,
        string phase = "BAN_PICK",
        long timeLeft = 25_000,
        Action<List<ChampSelectPlayer>>? editMyTeam = null)
    {
        var myTeam = Enumerable.Range(5, 5).Select(cell => new ChampSelectPlayer
        {
            CellId = cell,
            AssignedPosition = new[] { "middle", "utility", "jungle", "top", "bottom" }[cell - 5],
            Puuid = $"ally-{cell}",
            GameName = cell == MyCell ? "Cammo" : $"Ally{cell}",
            TagLine = "EUW",
            Spell1Id = 21,
            Spell2Id = 4,
            SelectedSkinId = 81000,
        }).ToList();
        editMyTeam?.Invoke(myTeam);

        return new ChampSelectSession
        {
            LocalPlayerCellId = MyCell,
            QueueId = 400,
            AllowSkinSelection = true,
            Actions = actions.ToList(),
            MyTeam = myTeam,
            // Enemies come through without names or puuids.
            TheirTeam = Enumerable.Range(0, 5).Select(cell => new ChampSelectPlayer { CellId = cell, Puuid = "", AssignedPosition = "" }).ToList(),
            Timer = new ChampSelectTimer { Phase = phase, AdjustedTimeLeftInPhase = timeLeft, InternalNowInEpochMs = Now, TotalTimeInPhase = 30_000 },
        };
    }

    private static List<ChampSelectAction> TenBans(bool done, int enemyChamp = 50, int myBan = 360) =>
        Enumerable.Range(0, 10).Select(cell => Act(cell, cell, "ban",
            champ: cell == MyCell ? myBan : enemyChamp + cell, done: done, inProgress: !done)).ToList();

    [Fact]
    public void Deadline_IsClientNowPlusTimeLeft()
    {
        var state = ChampSelectState.FromSession(Session([], timeLeft: 25_000));

        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(Now + 25_000), state.Deadline);
        Assert.Equal(ChampSelectPhase.BanPick, state.Phase);
        Assert.Equal("Normal Draft", state.Queue.Name);
    }

    [Fact]
    public void InfiniteTimer_HasNoDeadline()
    {
        var session = Session([]) with { Timer = new ChampSelectTimer { Phase = "BAN_PICK", IsInfinite = true } };

        Assert.Null(ChampSelectState.FromSession(session).Deadline);
    }

    [Fact]
    public void MyPickTurn_WithHover_IsMyAction()
    {
        var state = ChampSelectState.FromSession(Session(
        [
            TenBans(done: true),
            [Act(19, MyCell, "pick", champ: 81, inProgress: true)],
        ]));

        Assert.Equal(new MyAction(19, ActionKind.Pick, 81, IsInProgress: true), state.MyAction);
        var me = state.Me!;
        Assert.Equal(81, me.ChampionId);
        Assert.False(me.IsLocked);
        Assert.True(me.IsPicking);
    }

    [Fact]
    public void MyBanTurn_IsBanAction()
    {
        var state = ChampSelectState.FromSession(Session([TenBans(done: false)]));

        Assert.Equal(ActionKind.Ban, state.MyAction!.Kind);
        Assert.True(state.MyAction.IsInProgress);
    }

    [Fact]
    public void Planning_HoverTargetsUpcomingPickButNotInProgress()
    {
        // During planning nothing is in progress yet.
        var bans = TenBans(done: false).Select(b => b with { IsInProgress = false }).ToList();
        var state = ChampSelectState.FromSession(Session([bans, [Act(19, MyCell, "pick")]], phase: "PLANNING"));

        Assert.Equal(new MyAction(19, ActionKind.Pick, 0, IsInProgress: false), state.MyAction);
    }

    [Fact]
    public void Planning_TargetsPickEvenThoughBanIsFlaggedInProgress()
    {
        // Live capture: during PLANNING every ally ban action already reports isInProgress = true.
        var state = ChampSelectState.FromSession(Session(
            [TenBans(done: false), [Act(19, MyCell, "pick")]], phase: "PLANNING"));

        Assert.Equal(new MyAction(19, ActionKind.Pick, 0, IsInProgress: false), state.MyAction);
    }

    [Fact]
    public void BanPick_SimultaneousBans_TargetsMyBan()
    {
        var state = ChampSelectState.FromSession(Session([TenBans(done: false), [Act(19, MyCell, "pick")]]));

        Assert.Equal(new MyAction(MyCell, ActionKind.Ban, 360, IsInProgress: true), state.MyAction);
    }

    [Fact]
    public void NotMyTurn_HasNoAction()
    {
        var state = ChampSelectState.FromSession(Session(
        [
            TenBans(done: true),
            [Act(10, 0, "pick", champ: 90, inProgress: true)],
            [Act(19, MyCell, "pick")],
        ]));

        Assert.Null(state.MyAction);
    }

    [Fact]
    public void AfterLocking_HasNoAction()
    {
        var state = ChampSelectState.FromSession(Session(
            [TenBans(done: true), [Act(19, MyCell, "pick", champ: 81, done: true)]], phase: "FINALIZATION"));

        Assert.Null(state.MyAction);
        Assert.True(state.Me!.IsLocked);
    }

    [Fact]
    public void AllyHover_IsShownFaded_AllyLock_IsShownLocked()
    {
        var state = ChampSelectState.FromSession(Session(
        [
            TenBans(done: true),
            [Act(11, 5, "pick", champ: 112, done: true), Act(12, 6, "pick", champ: 43, inProgress: true)],
        ]));

        var mid = state.MyTeam.Single(s => s.CellId == 5);
        Assert.Equal((112, true), (mid.ChampionId, mid.IsLocked));
        var support = state.MyTeam.Single(s => s.CellId == 6);
        Assert.Equal((43, false), (support.ChampionId, support.IsLocked));
    }

    [Fact]
    public void AllyPlanningIntent_IsShownAsHover()
    {
        var state = ChampSelectState.FromSession(Session(
            [[Act(19, MyCell, "pick")]], phase: "PLANNING",
            editMyTeam: team => team[0] = team[0] with { ChampionPickIntent = 112 }));

        var mid = state.MyTeam.Single(s => s.CellId == 5);
        Assert.Equal((112, false), (mid.ChampionId, mid.IsLocked));
    }

    [Fact]
    public void EnemyHover_IsNeverShown()
    {
        // Seen in a live capture: enemy uncompleted pick actions carry the champion they're hovering.
        var state = ChampSelectState.FromSession(Session(
            [TenBans(done: true), [Act(13, 1, "pick", champ: 950, inProgress: true)]]));

        var enemy = state.TheirTeam.Single(s => s.CellId == 1);
        Assert.Equal(0, enemy.ChampionId);
        Assert.True(enemy.IsPicking);
    }

    [Fact]
    public void EnemyLockedPick_IsShown()
    {
        var state = ChampSelectState.FromSession(Session(
            [TenBans(done: true), [Act(10, 0, "pick", champ: 90, done: true)]]));

        Assert.Equal(90, state.TheirTeam.Single(s => s.CellId == 0).ChampionId);
    }

    [Fact]
    public void EnemyNames_AreNeverShown()
    {
        var state = ChampSelectState.FromSession(Session([]));

        Assert.All(state.TheirTeam, s => Assert.Null(s.Name));
        Assert.Equal("Cammo#EUW", state.Me!.Name);
    }

    [Fact]
    public void EnemyBans_HiddenUntilReveal()
    {
        var beforeReveal = ChampSelectState.FromSession(Session(
            [TenBans(done: true), [Act(104, -1, "ten_bans_reveal")]]));
        var afterReveal = ChampSelectState.FromSession(Session(
            [TenBans(done: true), [Act(104, -1, "ten_bans_reveal", done: true)]]));

        Assert.Empty(beforeReveal.TheirBans);
        Assert.Equal(5, afterReveal.TheirBans.Count);
    }

    [Fact]
    public void MyTeamBans_ShowOnceCompleted()
    {
        var state = ChampSelectState.FromSession(Session(
            [TenBans(done: true), [Act(104, -1, "ten_bans_reveal")]]));

        Assert.Equal(5, state.MyBans.Count);
        Assert.Contains(360, state.MyBans);
    }

    [Fact]
    public void AssignedPositions_AreMapped()
    {
        var state = ChampSelectState.FromSession(Session([]));

        Assert.Equal(Position.Bottom, state.Me!.Position);
        Assert.Equal(Position.Middle, state.MyTeam.Single(s => s.CellId == 5).Position);
        Assert.All(state.TheirTeam, s => Assert.Equal(Position.Unselected, s.Position));
    }

    [Theory]
    [InlineData("PLANNING", ChampSelectPhase.Planning)]
    [InlineData("BAN_PICK", ChampSelectPhase.BanPick)]
    [InlineData("FINALIZATION", ChampSelectPhase.Finalization)]
    [InlineData("GAME_STARTING", ChampSelectPhase.GameStarting)]
    [InlineData("SOMETHING_NEW", ChampSelectPhase.Unknown)]
    public void Phases_AreParsed(string raw, ChampSelectPhase expected)
    {
        Assert.Equal(expected, ChampSelectState.ParsePhase(raw));
    }
}
