using System.Text.Json;
using System.Text.Json.Serialization;

namespace LeagueCompanion.Lcu.Dtos;

/// <summary>
/// One entry of <c>GET /lol-lobby/v2/received-invitations</c>. The whole array is pushed as an Update
/// on that URI whenever it changes ([] once accepted/declined). Confirmed against a live client.
/// </summary>
public sealed record ReceivedInvitation
{
    public string? InvitationId { get; init; }

    public string? FromPuuid { get; init; }

    public long FromSummonerId { get; init; }

    /// <summary>"Pending" observed. Others presumably once answered.</summary>
    public string? State { get; init; }

    public bool CanAcceptInvitation { get; init; }

    /// <summary>"party" observed.</summary>
    public string? InvitationType { get; init; }

    public InvitationGameConfig? GameConfig { get; init; }

    // fromSummonerName is present but empty since the Riot ID migration; resolve the name by puuid.

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; init; }
}

public sealed record InvitationGameConfig
{
    public int QueueId { get; init; }

    public string? GameMode { get; init; }
}
