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

    /// <summary>"Searching"; "Penalized" while a leaver penalty's wait runs; "Error" when <see cref="Errors"/> stopped it.</summary>
    public string? SearchState { get; init; }

    /// <summary>Seconds.</summary>
    public double TimeInQueue { get; init; }

    /// <summary>Seconds.</summary>
    public double EstimatedQueueTime { get; init; }

    public LowPriorityData? LowPriorityData { get; init; }

    /// <summary>Why the search couldn't start: a dodge timer ("QUEUE_DODGER"), a leaver lockout...</summary>
    public List<MatchmakingSearchError>? Errors { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; init; }
}

public sealed record LowPriorityData
{
    /// <summary>Seconds of leaver-buster wait left before the search actually starts.</summary>
    public double PenaltyTimeRemaining { get; init; }

    /// <summary>The whole wait, in seconds.</summary>
    public double PenaltyTime { get; init; }

    /// <summary>e.g. "LEAVER_BUSTED".</summary>
    public string? Reason { get; init; }
}

public sealed record MatchmakingSearchError
{
    /// <summary>e.g. "QUEUE_DODGER", "LEAVER_BUSTED", "QUEUE_LOCKOUT".</summary>
    public string? ErrorType { get; init; }

    public string? Message { get; init; }

    /// <summary>Who it's on; 0 when it's not about one player.</summary>
    public long PenalizedSummonerId { get; init; }

    /// <summary>Seconds left.</summary>
    public double PenaltyTimeRemaining { get; init; }
}
