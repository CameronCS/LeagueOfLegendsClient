using System.Text.Json;
using System.Text.Json.Serialization;

namespace LeagueCompanion.Lcu.Dtos;

/// <summary><c>GET /lol-lobby/v2/lobby</c>, also pushed as the event data. Confirmed against a live client.</summary>
public sealed record Lobby
{
    public string? PartyId { get; init; }

    /// <summary>Whether the party as a whole may queue (e.g. false while a member's positions are missing).</summary>
    public bool CanStartActivity { get; init; }

    public LobbyGameConfig? GameConfig { get; init; }

    public LobbyMember? LocalMember { get; init; }

    public List<LobbyMember>? Members { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; init; }
}

public sealed record LobbyGameConfig
{
    public int QueueId { get; init; }

    public string? GameMode { get; init; }

    public bool IsCustom { get; init; }

    public int MaxLobbySize { get; init; }

    /// <summary>False for queues without roles (ARAM, Swiftplay).</summary>
    public bool ShowPositionSelector { get; init; }

    public int MapId { get; init; }

    public string? CustomLobbyName { get; init; }

    /// <summary>Custom games only: who is on each team, bots included.</summary>
    public List<LobbyMember>? CustomTeam100 { get; init; }

    public List<LobbyMember>? CustomTeam200 { get; init; }

    public List<LobbyMember>? CustomSpectators { get; init; }
}

public sealed record LobbyMember
{
    public string? Puuid { get; init; }

    public long SummonerId { get; init; }

    public int SummonerIconId { get; init; }

    public int SummonerLevel { get; init; }

    public bool IsLeader { get; init; }

    public bool IsBot { get; init; }

    public bool Ready { get; init; }

    public bool AllowedStartActivity { get; init; }

    public bool AllowedInviteOthers { get; init; }

    /// <summary>"TOP", "JUNGLE", "MIDDLE", "BOTTOM", "UTILITY", "FILL", "UNSELECTED", or null.</summary>
    public string? FirstPositionPreference { get; init; }

    public string? SecondPositionPreference { get; init; }

    /// <summary>100 or 200 in a custom game.</summary>
    public int TeamId { get; init; }

    public int BotChampionId { get; init; }

    /// <summary>"RSINTRO", "RSBEGINNER", "RSINTERMEDIATE", …</summary>
    public string? BotDifficulty { get; init; }

    public string? BotUuid { get; init; }

    /// <summary>"TOP", "JUNGLE", "MIDDLE", "BOTTOM", "UTILITY".</summary>
    public string? BotPosition { get; init; }

    /// <summary>Bots: a name for the first part of the bot endpoints' path (with <see cref="BotUuid"/> after it).</summary>
    public string? BotId { get; init; }

    /// <summary>The documented name for that path part; may be empty for bots now (falls back after <see cref="BotId"/>).</summary>
    public string? SummonerInternalName { get; init; }

    // summonerName exists but is empty since the Riot ID migration; resolve names by puuid instead.
}
