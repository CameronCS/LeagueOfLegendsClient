namespace LeagueCompanion.Lcu.Dtos;

/// <summary>
/// One entry of <c>GET /lol-game-queues/v1/queues</c> (90 on a live EUW client, 39 available). The
/// gameSelect* fields are what the official client builds its Play screen from.
/// </summary>
public sealed record GameQueue
{
    public int Id { get; init; }

    /// <summary>"Normal" for 400: use <see cref="Description"/> ("Draft Pick") for display.</summary>
    public string? Name { get; init; }

    public string? Description { get; init; }

    public string? DetailedDescription { get; init; }

    /// <summary>"PvP", "VersusAi", "Custom".</summary>
    public string? Category { get; init; }

    public string? GameMode { get; init; }

    public int MapId { get; init; }

    /// <summary>"Available" or "PlatformDisabled".</summary>
    public string? QueueAvailability { get; init; }

    public bool IsVisible { get; init; }

    public bool IsRanked { get; init; }

    public bool IsLimitedTimeQueue { get; init; }

    /// <summary>"kPvP", "kVersusAI", "kTraining", "CreateCustom".</summary>
    public string? GameSelectCategory { get; init; }

    /// <summary>"kSummonersRift", "kARAM", "kJade", "kTeamfightTactics", "kAlternativeLeagueGameModes".</summary>
    public string? GameSelectModeGroup { get; init; }

    /// <summary>Higher first within a mode group: Swiftplay 40, Draft 30, Solo/Duo 20, Flex 10.</summary>
    public int GameSelectPriority { get; init; }

    public int MinLevel { get; init; }

    /// <summary>Party sizes that may queue (0 means "no party"); e.g. [1, 2, 3, 5] for Flex.</summary>
    public List<int>? AllowablePremadeSizes { get; init; }

    public int NumPlayersPerTeam { get; init; }

    public int MaxLobbySpectatorCount { get; init; }

    /// <summary>For custom games, the pick type id: 19 Blind, 18 Draft, 21 All Random, 6 Tournament Draft.</summary>
    public GameTypeConfigRef? GameTypeConfig { get; init; }
}

public sealed record GameTypeConfigRef
{
    public int Id { get; init; }
}

/// <summary>One entry of <c>GET /lol-lobby/v1/custom-games</c>: an open custom game.</summary>
public sealed record CustomGameListing
{
    public long Id { get; init; }

    public string? LobbyName { get; init; }

    public string? OwnerDisplayName { get; init; }

    public int MapId { get; init; }

    public int FilledPlayerSlots { get; init; }

    public int MaxPlayerSlots { get; init; }

    public int FilledSpectatorSlots { get; init; }

    public int MaxSpectatorSlots { get; init; }

    public bool HasPassword { get; init; }

    /// <summary>Joining goes through the party: <c>POST /lol-lobby/v2/party/{partyId}/join</c>.</summary>
    public string? PartyId { get; init; }

    /// <summary>"NONE", "AllAllowed", …</summary>
    public string? SpectatorPolicy { get; init; }
}

/// <summary>A champion a custom-game bot can play, from <c>/lol-lobby/v2/lobby/custom/available-bots</c>.</summary>
public sealed record BotChampion
{
    public int Id { get; init; }

    public string? Name { get; init; }

    public bool Active { get; init; }

    public List<string>? BotDifficulties { get; init; }
}

/// <summary>What to create for a custom game.</summary>
/// <param name="QueueId">
/// The custom queue (3100 SR Blind, 3110 SR Draft, 3140 Practice Tool…). Required: without it the client
/// answers 500 INVALID_LOBBY, and it decides the pick type (sending Draft's mutator on 3100 still gave
/// Blind Pick). Both confirmed against a live client.
/// </param>
/// <param name="GameTypeConfigId">The pick type, from the custom queue's <see cref="GameQueue.GameTypeConfig"/>.</param>
/// <param name="SpectatorPolicy">"AllAllowed", "FriendsAllowed", "LobbyAllowed" or "NotAllowed".</param>
public sealed record CustomGameSettings(
    int QueueId,
    string LobbyName,
    string? Password,
    int MapId,
    string GameMode,
    int GameTypeConfigId,
    int TeamSize,
    string SpectatorPolicy);
