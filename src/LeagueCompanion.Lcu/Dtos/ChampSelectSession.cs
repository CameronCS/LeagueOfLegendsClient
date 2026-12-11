using System.Text.Json;
using System.Text.Json.Serialization;

namespace LeagueCompanion.Lcu.Dtos;

/// <summary>
/// <c>GET /lol-champ-select/v1/session</c>, also pushed as Update on every change. Confirmed against a
/// live Normal Draft: phases PLANNING → BAN_PICK → FINALIZATION; enemy names/puuids are blank.
/// </summary>
public sealed record ChampSelectSession
{
    public long LocalPlayerCellId { get; init; }

    public int QueueId { get; init; }

    public bool IsCustomGame { get; init; }

    public bool AllowSkinSelection { get; init; }

    /// <summary>Grouped in turn order. Each inner list happens at the same time (e.g. all ten bans).</summary>
    public List<List<ChampSelectAction>>? Actions { get; init; }

    public List<ChampSelectPlayer>? MyTeam { get; init; }

    public List<ChampSelectPlayer>? TheirTeam { get; init; }

    public ChampSelectTimer? Timer { get; init; }

    /// <summary>One entry per teammate I could swap assigned positions with.</summary>
    public List<ChampSelectSwap>? PositionSwaps { get; init; }

    /// <summary>Swaps of who picks when.</summary>
    public List<ChampSelectSwap>? PickOrderSwaps { get; init; }

    /// <summary>Champion trades with teammates, once picks are made.</summary>
    public List<ChampSelectSwap>? Trades { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; init; }
}

public sealed record ChampSelectAction
{
    public long Id { get; init; }

    public long ActorCellId { get; init; }

    /// <summary>The hovered champion while in progress, the locked one once completed; 0 for none.</summary>
    public int ChampionId { get; init; }

    public bool Completed { get; init; }

    public bool IsInProgress { get; init; }

    public bool IsAllyAction { get; init; }

    /// <summary>"ban", "pick", "ten_bans_reveal" observed.</summary>
    public string? Type { get; init; }
}

public sealed record ChampSelectPlayer
{
    public long CellId { get; init; }

    /// <summary>The locked champion (filled in after picking); 0 before.</summary>
    public int ChampionId { get; init; }

    /// <summary>Champion declared during PLANNING; 0 when none.</summary>
    public int ChampionPickIntent { get; init; }

    /// <summary>"top", "jungle", "middle", "bottom", "utility", or empty (enemies, blind modes).</summary>
    public string? AssignedPosition { get; init; }

    public long Spell1Id { get; init; }

    public long Spell2Id { get; init; }

    public int SelectedSkinId { get; init; }

    /// <summary>Empty for enemies.</summary>
    public string? Puuid { get; init; }

    public string? GameName { get; init; }

    public string? TagLine { get; init; }
}

/// <summary>
/// A possible swap with a teammate. States from community docs (not yet seen live): AVAILABLE, SENT (I asked),
/// RECEIVED (they asked), BUSY, INVALID, ACCEPTED, DECLINED, CANCELLED.
/// </summary>
public sealed record ChampSelectSwap
{
    public long Id { get; init; }

    /// <summary>The teammate's cell.</summary>
    public long CellId { get; init; }

    public string? State { get; init; }
}

public sealed record ChampSelectTimer
{
    /// <summary>"PLANNING", "BAN_PICK", "FINALIZATION" observed.</summary>
    public string? Phase { get; init; }

    /// <summary>Milliseconds left at <see cref="InternalNowInEpochMs"/>.</summary>
    public long AdjustedTimeLeftInPhase { get; init; }

    /// <summary>The client's clock (Unix ms) when this snapshot was taken.</summary>
    public long InternalNowInEpochMs { get; init; }

    public long TotalTimeInPhase { get; init; }

    public bool IsInfinite { get; init; }
}
