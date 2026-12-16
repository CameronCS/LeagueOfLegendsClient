using LeagueCompanion.Core.ChampSelect;
using LeagueCompanion.Core.Lobby;
using LeagueCompanion.Core.Settings;

namespace LeagueCompanion.Tests.Core;

public class DraftAutopilotTests
{
    private const int Ahri = 103, Lux = 99, Zed = 238, Yasuo = 157;

    private static readonly DraftPlan Plan = new()
    {
        Enabled = true,
        BanChampionId = Yasuo,
        PickChampionIds = [Ahri, Lux, Zed],
    };

    private static TeamSlot Slot(long cell, int champ = 0, bool locked = false, bool local = false) =>
        new(cell, local, null, Position.Unselected, champ, locked, false, 0, 0, 0);

    private static ChampSelectState State(
        IReadOnlyList<TeamSlot>? myTeam = null,
        IReadOnlyList<TeamSlot>? theirTeam = null,
        IReadOnlyList<int>? myBans = null,
        IReadOnlyList<int>? theirBans = null) =>
        new(new QueueInfo(400, "Draft"), ChampSelectPhase.BanPick, "BAN_PICK", null,
            myTeam ?? [Slot(9, local: true)], theirTeam ?? [], myBans ?? [], theirBans ?? [], null, true);

    private static readonly HashSet<int> All = [Ahri, Lux, Zed, Yasuo];

    private static ChampSelectState StateAs(Position position) =>
        new(new QueueInfo(420, "Ranked"), ChampSelectPhase.BanPick, "BAN_PICK", null,
            [new TeamSlot(9, true, null, position, 0, false, false, 0, 0, 0)], [], [], [], null, true);

    [Fact]
    public void Pick_UsesTheAssignedRolesPlan_WhenItHasPicks()
    {
        var plan = Plan with { Roles = new Dictionary<string, RolePlan> { ["Top"] = new() { PickChampionIds = [Zed] } } };
        var action = new MyAction(2, ActionKind.Pick, 0, IsInProgress: true);

        Assert.Equal(Zed, DraftAutopilot.Choose(plan, StateAs(Position.Top), action, All, All));
    }

    [Fact]
    public void Pick_FallsBackToTheGeneralPlan_ForARoleWithoutOne()
    {
        var plan = Plan with { Roles = new Dictionary<string, RolePlan> { ["Top"] = new() { PickChampionIds = [Zed] } } };
        var action = new MyAction(2, ActionKind.Pick, 0, IsInProgress: true);

        Assert.Equal(Ahri, DraftAutopilot.Choose(plan, StateAs(Position.Middle), action, All, All));
    }

    [Fact]
    public void Ban_KeepsTheGeneralBan_WhenTheRolePlanHasNone()
    {
        var plan = Plan with { Roles = new Dictionary<string, RolePlan> { ["Top"] = new() { PickChampionIds = [Zed] } } };
        var action = new MyAction(1, ActionKind.Ban, 0, IsInProgress: true);

        Assert.Equal(Yasuo, DraftAutopilot.Choose(plan, StateAs(Position.Top), action, All, All));
    }

    [Fact]
    public void Ban_UsesTheRolesBan_WhenTheRolePlanHasOnlyABan()
    {
        // A plan saved under a lane with just a ban and no general plan: the editor always edits a lane.
        var plan = new DraftPlan
        {
            Enabled = true,
            Roles = new Dictionary<string, RolePlan> { ["Top"] = new() { BanChampionId = Yasuo } },
        };
        var action = new MyAction(1, ActionKind.Ban, 0, IsInProgress: true);

        Assert.Equal(Yasuo, DraftAutopilot.Choose(plan, StateAs(Position.Top), action, All, All));
    }

    [Fact]
    public void Ban_UsesPlannedBan_WhenBannable()
    {
        var action = new MyAction(1, ActionKind.Ban, 0, IsInProgress: true);

        Assert.Equal(Yasuo, DraftAutopilot.Choose(Plan, State(), action, All, All));
    }

    [Fact]
    public void Ban_DoesNothing_WhenPlannedBanIsNotBannable()
    {
        var action = new MyAction(1, ActionKind.Ban, 0, IsInProgress: true);

        Assert.Null(DraftAutopilot.Choose(Plan, State(), action, All, new HashSet<int> { Ahri }));
    }

    [Fact]
    public void Pick_TakesFirstPriority_WhenFree()
    {
        var action = new MyAction(2, ActionKind.Pick, 0, IsInProgress: true);

        Assert.Equal(Ahri, DraftAutopilot.Choose(Plan, State(), action, All, All));
    }

    [Fact]
    public void Pick_SkipsBannedAndTakenChampions()
    {
        var action = new MyAction(2, ActionKind.Pick, 0, IsInProgress: true);
        var state = State(
            myTeam: [Slot(9, local: true), Slot(5, champ: Lux)],
            theirBans: [Ahri]);

        Assert.Equal(Zed, DraftAutopilot.Choose(Plan, state, action, All, All));
    }

    [Fact]
    public void Pick_SkipsEnemyLockButNotEnemyHover()
    {
        var action = new MyAction(2, ActionKind.Pick, 0, IsInProgress: true);
        var state = State(theirTeam: [Slot(0, champ: Ahri, locked: true)]);

        Assert.Equal(Lux, DraftAutopilot.Choose(Plan, state, action, All, All));
    }

    [Fact]
    public void Pick_DoesNothing_WhenNothingInThePlanIsFree()
    {
        var action = new MyAction(2, ActionKind.Pick, 0, IsInProgress: true);

        Assert.Null(DraftAutopilot.Choose(Plan, State(), action, new HashSet<int> { Yasuo }, All));
    }

    [Fact]
    public void Pick_WaitsForThePickableList()
    {
        var action = new MyAction(2, ActionKind.Pick, 0, IsInProgress: true);

        Assert.Null(DraftAutopilot.Choose(Plan, State(), action, new HashSet<int>(), All));
    }

    [Fact]
    public void Planning_DeclaresIntent_ButNeverOverridesThePlayersOwnHover()
    {
        var empty = new MyAction(2, ActionKind.Pick, 0, IsInProgress: false);
        var hovered = new MyAction(2, ActionKind.Pick, Zed, IsInProgress: false);

        Assert.Equal(Ahri, DraftAutopilot.Choose(Plan, State(), empty, All, All));
        Assert.Null(DraftAutopilot.Choose(Plan, State(), hovered, All, All));
    }

    [Theory]
    [InlineData(400, false, true)]
    [InlineData(420, false, true)]
    [InlineData(440, false, true)]
    [InlineData(400, true, false)]
    [InlineData(450, false, false)]
    [InlineData(480, false, false)]
    [InlineData(3100, true, false)]
    public void RunsOnlyInDraftAndRanked(int queueId, bool custom, bool runs)
    {
        var state = State() with { Queue = new QueueInfo(queueId, "Queue"), IsCustomGame = custom };
        var action = new MyAction(2, ActionKind.Pick, 0, IsInProgress: true);

        Assert.Equal(runs, DraftAutopilot.RunsIn(state));
        Assert.Equal(runs ? Ahri : (int?)null, DraftAutopilot.Choose(Plan, state, action, All, All));
    }
}
