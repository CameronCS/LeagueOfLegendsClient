using System.Text.Json;
using System.Text.Json.Serialization;

namespace LeagueCompanion.Lcu.Dtos;

/// <summary>One entry of <c>GET /lol-chat/v1/friend-requests</c>. Not yet confirmed against a live client.</summary>
public sealed record FriendRequest
{
    public string? Id { get; init; }

    public string? Puuid { get; init; }

    public string? GameName { get; init; }

    public string? TagLine { get; init; }

    /// <summary>Older clients: the whole name.</summary>
    public string? Name { get; init; }

    /// <summary>"in" (they asked me) or "out" (I asked them).</summary>
    public string? Direction { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; init; }
}
