using LeagueCompanion.Core.Lobby;
using LeagueCompanion.Lcu.Dtos;

namespace LeagueCompanion.Core.ChampSelect;

public enum ChampSelectPhase
{
    Unknown,
    Planning,
    BanPick,
    Finalization,
    GameStarting,
}

public enum ActionKind
{
    Pick,
    Ban,
}

/// <summary>An action of mine that can take a champion right now.</summary>
/// <param name="IsInProgress">False during PLANNING, where a hover only declares intent and can't be locked.</param>
public sealed record MyAction(long ActionId, ActionKind Kind, int ChampionId, bool IsInProgress);

public enum LaneSwapState
{
    /// <summary>Can't swap with them right now (busy, already swapped, wrong phase...).</summary>
    Unavailable,
    Available,
    /// <summary>I asked; waiting on them.</summary>
    Sent,
    /// <summary>They asked me.</summary>
    Received,
}

public enum SwapKind
{
    /// <summary>Assigned lanes.</summary>
    Position,
    /// <summary>Who picks when.</summary>
    PickOrder,
    /// <summary>Champions, after picking.</summary>
    Champion,
}

/// <summary>A possible swap (lane, pick order or champion) with the teammate in <paramref name="CellId"/>.</summary>
public sealed record LaneSwap(long Id, long CellId, LaneSwapState State, SwapKind Kind = SwapKind.Position)
{
    /// <summary>The session collection this kind of swap lives in, which is also its endpoint's path segment.</summary>
    public string Collection => Kind switch
    {
        SwapKind.PickOrder => "pick-order-swaps",
        SwapKind.Champion => "trades",
        _ => "position-swaps",
    };

    internal static LaneSwapState Parse(string? state) => state?.ToUpperInvariant() switch
    {
        "AVAILABLE" => LaneSwapState.Available,
        "SENT" => LaneSwapState.Sent,
        "RECEIVED" => LaneSwapState.Received,
        _ => LaneSwapState.Unavailable,
    };
}

/// <param name="Name">Riot ID for allies; null for enemies (the client hides them).</param>
/// <param name="ChampionId">Locked champion, or for allies the hovered/declared one; 0 for none.</param>
/// <param name="IsPicking">This player's pick is in progress right now.</param>
public sealed record TeamSlot(
    long CellId,
    bool IsLocal,
    string? Name,
    Position Position,
    int ChampionId,
    bool IsLocked,
    bool IsPicking,
    long Spell1Id,
    long Spell2Id,
    int SkinId);

/// <param name="Deadline">When the current phase ends, by the client's clock. Null when the timer is infinite.</param>
/// <param name="MyAction">The action my hover/lock applies to, or null when it's not my turn.</param>
public sealed record ChampSelectState(
    QueueInfo Queue,
    ChampSelectPhase Phase,
    string RawPhase,
    DateTimeOffset? Deadline,
    IReadOnlyList<TeamSlot> MyTeam,
    IReadOnlyList<TeamSlot> TheirTeam,
    IReadOnlyList<int> MyBans,
    IReadOnlyList<int> TheirBans,
    MyAction? MyAction,
    bool AllowSkinSelection,
    bool IsCustomGame = false,
    IReadOnlyList<LaneSwap>? LaneSwaps = null)
{
    public TeamSlot? Me => MyTeam.FirstOrDefault(s => s.IsLocal);

    /// <summary>The swap with the teammate in <paramref name="cellId"/>, if the client offers one.</summary>
    public LaneSwap? SwapWith(long cellId) =>
        LaneSwaps?.FirstOrDefault(s => s.CellId == cellId && s.Kind == SwapKind.Position);

    /// <summary>Every kind of swap (lane, pick order, champion) with the teammate in <paramref name="cellId"/>.</summary>
    public IReadOnlyList<LaneSwap> SwapsWith(long cellId) => LaneSwaps?.Where(s => s.CellId == cellId).ToList() ?? [];

    /// <summary>A teammate asking me to swap lanes, if any.</summary>
    public LaneSwap? IncomingSwap => LaneSwaps?.FirstOrDefault(s => s.State == LaneSwapState.Received);

    public static ChampSelectState FromSession(ChampSelectSession session)
    {
        var actions = (session.Actions ?? []).SelectMany(group => group).ToList();
        var local = session.LocalPlayerCellId;

        var myTeam = (session.MyTeam ?? []).Select(p => AllySlot(p, actions, local)).ToList();
        var theirTeam = (session.TheirTeam ?? []).Select(p => EnemySlot(p, actions)).ToList();

        // With simultaneous bans, the enemy's bans are secret until a "ten_bans_reveal" action completes.
        // Never show them earlier, even if the data has them: that would be hidden information.
        var reveal = actions.FirstOrDefault(a => a.Type == "ten_bans_reveal");
        var enemyBansVisible = reveal is null || reveal.Completed;

        var bans = actions.Where(a => a is { Type: "ban", Completed: true, ChampionId: > 0 }).ToList();

        var timer = session.Timer;
        DateTimeOffset? deadline = timer is null || timer.IsInfinite
            ? null
            : DateTimeOffset.FromUnixTimeMilliseconds(timer.InternalNowInEpochMs + timer.AdjustedTimeLeftInPhase);

        return new ChampSelectState(
            Queues.Get(session.QueueId),
            ParsePhase(timer?.Phase),
            timer?.Phase ?? "",
            deadline,
            myTeam,
            theirTeam,
            bans.Where(a => a.IsAllyAction).Select(a => a.ChampionId).ToList(),
            enemyBansVisible ? bans.Where(a => !a.IsAllyAction).Select(a => a.ChampionId).ToList() : [],
            FindMyAction(actions, local, ParsePhase(timer?.Phase)),
            session.AllowSkinSelection,
            session.IsCustomGame,
            Swaps(session.PositionSwaps, SwapKind.Position)
                .Concat(Swaps(session.PickOrderSwaps, SwapKind.PickOrder))
                .Concat(Swaps(session.Trades, SwapKind.Champion))
                .ToList());
    }

    private static IEnumerable<LaneSwap> Swaps(List<ChampSelectSwap>? swaps, SwapKind kind) =>
        (swaps ?? []).Select(s => new LaneSwap(s.Id, s.CellId, LaneSwap.Parse(s.State), kind));

    internal static ChampSelectPhase ParsePhase(string? phase) => phase switch
    {
        "PLANNING" => ChampSelectPhase.Planning,
        "BAN_PICK" => ChampSelectPhase.BanPick,
        "FINALIZATION" => ChampSelectPhase.Finalization,
        "GAME_STARTING" => ChampSelectPhase.GameStarting,
        _ => ChampSelectPhase.Unknown,
    };

    private static MyAction? FindMyAction(List<ChampSelectAction> actions, long local, ChampSelectPhase phase)
    {
        var mine = actions.Where(a => a.ActorCellId == local && !a.Completed && a.Type is "pick" or "ban").ToList();

        // During planning, hovering my upcoming pick declares my intent to the team. My ban action is
        // already flagged in progress during planning (seen live), but banning only opens in BAN_PICK,
        // so planning must target the pick, not the ban.
        if (phase == ChampSelectPhase.Planning)
        {
            var upcomingPick = mine.FirstOrDefault(a => a.Type == "pick");
            return upcomingPick is null ? null : new MyAction(upcomingPick.Id, ActionKind.Pick, upcomingPick.ChampionId, false);
        }

        var active = mine.FirstOrDefault(a => a.IsInProgress);
        return active is null
            ? null
            : new MyAction(active.Id, active.Type == "ban" ? ActionKind.Ban : ActionKind.Pick, active.ChampionId, true);
    }

    private static TeamSlot AllySlot(ChampSelectPlayer p, List<ChampSelectAction> actions, long local)
    {
        var picks = actions.Where(a => a.Type == "pick" && a.ActorCellId == p.CellId).ToList();
        var locked = picks.FirstOrDefault(a => a is { Completed: true, ChampionId: > 0 });
        var hover = picks.FirstOrDefault(a => a is { Completed: false, ChampionId: > 0 });

        // Locked pick beats a hover, which beats the planning intent. ChampionId on the player fills in late.
        var (championId, isLocked) = locked is not null ? (locked.ChampionId, true)
            : hover is not null ? (hover.ChampionId, false)
            : p.ChampionPickIntent > 0 ? (p.ChampionPickIntent, false)
            : (p.ChampionId, p.ChampionId > 0);

        return new TeamSlot(
            p.CellId,
            p.CellId == local,
            string.IsNullOrEmpty(p.GameName) ? null : $"{p.GameName}#{p.TagLine}",
            Positions.FromLcu(p.AssignedPosition?.ToUpperInvariant()),
            championId,
            isLocked,
            picks.Any(a => a is { IsInProgress: true, Completed: false }),
            p.Spell1Id,
            p.Spell2Id,
            p.SelectedSkinId);
    }

    private static TeamSlot EnemySlot(ChampSelectPlayer p, List<ChampSelectAction> actions)
    {
        var picks = actions.Where(a => a.Type == "pick" && a.ActorCellId == p.CellId).ToList();

        // Only completed picks. The data DOES carry enemy hovers on their uncompleted pick actions
        // (seen in a live capture), but the real client hides them, so we must too.
        var locked = picks.FirstOrDefault(a => a is { Completed: true, ChampionId: > 0 })?.ChampionId ?? 0;

        return new TeamSlot(
            p.CellId,
            IsLocal: false,
            Name: null,
            Position.Unselected,
            locked,
            IsLocked: locked > 0,
            picks.Any(a => a is { IsInProgress: true, Completed: false }),
            Spell1Id: 0,
            Spell2Id: 0,
            SkinId: 0);
    }
}
