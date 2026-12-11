using System.Text.Json;
using System.Text.Json.Serialization;

namespace LeagueCompanion.Lcu.Dtos;

/// <summary>
/// One entry of <c>GET /lol-chat/v1/friends</c>. Each change is pushed as the full object on
/// <c>/lol-chat/v1/friends/{id}</c>. Confirmed against a live client.
/// </summary>
public sealed record Friend
{
    /// <summary>Chat id, e.g. "{puuid}@eu1.pvp.net". Also the last segment of the event URI.</summary>
    public string? Id { get; init; }

    public string? Puuid { get; init; }

    public string? GameName { get; init; }

    public string? GameTag { get; init; }

    public long SummonerId { get; init; }

    public int Icon { get; init; }

    /// <summary>"chat" (online), "away", "dnd", "offline". Also "mobile" in other clients' data.</summary>
    public string? Availability { get; init; }

    /// <summary>"league_of_legends" when in League; empty when offline; other Riot games otherwise.</summary>
    public string? Product { get; init; }

    public string? ProductName { get; init; }

    public string? StatusMessage { get; init; }

    /// <summary>League presence. Every value is a string, including numbers.</summary>
    public FriendLolPresence? Lol { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; init; }
}

public sealed record FriendLolPresence
{
    /// <summary>"inGame", "outOfGame" confirmed. Other values (champ select, queue) not yet observed.</summary>
    public string? GameStatus { get; init; }

    /// <summary>Queue id as a string, e.g. "2400"; may be empty.</summary>
    public string? QueueId { get; init; }

    public string? GameMode { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; init; }
}
