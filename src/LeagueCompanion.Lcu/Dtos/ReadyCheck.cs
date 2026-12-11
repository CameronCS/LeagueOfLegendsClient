using System.Text.Json;
using System.Text.Json.Serialization;

namespace LeagueCompanion.Lcu.Dtos;

/// <summary>
/// <c>GET /lol-matchmaking/v1/ready-check</c>, also pushed every second while a match is popped, then
/// Deleted. Confirmed against a live client: state goes Invalid → InProgress → EveryoneReady.
/// </summary>
public sealed record ReadyCheck
{
    /// <summary>"Invalid" (no ready check), "InProgress", "EveryoneReady". Other values not yet observed.</summary>
    public string? State { get; init; }

    /// <summary>"None", "Accepted"; presumably "Declined".</summary>
    public string? PlayerResponse { get; init; }

    /// <summary>Seconds since the match popped (counts up, not down).</summary>
    public double Timer { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; init; }
}
