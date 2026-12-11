using System.Text.Json;
using System.Text.Json.Serialization;

namespace LeagueCompanion.Lcu.Dtos;

/// <summary>
/// Returned by <c>/lol-summoner/v1/current-summoner</c> and <c>/lol-summoner/v2/summoners/puuid/{puuid}</c>
/// (same shape, confirmed against a live client). Only the fields we use.
/// <c>displayName</c> is deliberately absent: it comes back empty since the Riot ID migration.
/// </summary>
public sealed record SummonerProfile
{
    public string? GameName { get; init; }

    public string? TagLine { get; init; }

    public string? Puuid { get; init; }

    // Larger than int.MaxValue on real accounts.
    public long SummonerId { get; init; }

    public int SummonerLevel { get; init; }

    public int ProfileIconId { get; init; }

    public int XpSinceLastLevel { get; init; }

    public int XpUntilNextLevel { get; init; }

    /// <summary>"PUBLIC" or "PRIVATE".</summary>
    public string? Privacy { get; init; }

    /// <summary>Every field we don't map, kept so it's visible when debugging.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; init; }
}
