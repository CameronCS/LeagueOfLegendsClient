using System.Text.Json;
using System.Text.Json.Serialization;

namespace LeagueCompanion.Lcu.Dtos;

/// <summary>
/// <c>GET /lol-matchmaking/v1/search</c>. Pushed as Create when queueing, Update every second while
/// searching, and Delete (no data) when the search ends. Confirmed against a live client.
/// </summary>
public sealed record MatchmakingSearch
{
    public int QueueId { get; init; }

    public bool IsCurrentlyInQueue { get; init; }

    /// <summary>e.g. "Searching". Other values not yet observed.</summary>
    public string? SearchState { get; init; }

    /// <summary>Seconds.</summary>
    public double TimeInQueue { get; init; }

    /// <summary>Seconds.</summary>
    public double EstimatedQueueTime { get; init; }

    public LowPriorityData? LowPriorityData { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; init; }
}

public sealed record LowPriorityData
{
    /// <summary>Seconds of leaver-buster wait left before the search actually starts.</summary>
    public double PenaltyTimeRemaining { get; init; }

    public string? Reason { get; init; }
}
