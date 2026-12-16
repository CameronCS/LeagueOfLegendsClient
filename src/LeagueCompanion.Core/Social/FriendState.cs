using System.Text.Json;
using LeagueCompanion.Core.Lobby;
using LeagueCompanion.Lcu.Dtos;

namespace LeagueCompanion.Core.Social;

/// <summary>What a friend is doing. Declaration order is the friends list sort order.</summary>
public enum Presence
{
    InGame,
    InChampSelect,
    InQueue,
    Online,
    Busy,
    Away,
    OtherGame,
    Mobile,
    Offline,
}

public sealed record FriendState(
    string Id,
    string Puuid,
    long SummonerId,
    string RiotId,
    Presence Presence,
    string StatusText,
    string? StatusMessage,
    int IconId = -1,
    string? JoinPartyId = null)
{
    /// <summary>They're in a party that's open to join, so a Join button can put me in it.</summary>
    public bool CanJoinParty => JoinPartyId is not null && IsOnline;

    /// <summary>Only friends who are in the League client can join a lobby.</summary>
    public bool CanBeInvited => Presence is Presence.Online or Presence.Busy or Presence.Away;

    public bool IsOnline => Presence != Presence.Offline;

    public static FriendState? FromDto(Friend dto)
    {
        if (dto.Id is null || dto.Puuid is null)
            return null;

        var (presence, text) = DescribePresence(dto);
        return new FriendState(
            dto.Id,
            dto.Puuid,
            dto.SummonerId,
            string.IsNullOrEmpty(dto.GameName) ? "Unknown" : $"{dto.GameName}#{dto.GameTag}",
            presence,
            text,
            string.IsNullOrWhiteSpace(dto.StatusMessage) ? null : dto.StatusMessage,
            dto.Icon,
            OpenPartyId(dto));
    }

    /// <summary>
    /// The id of the friend's party when it's open. League presence carries the party as a JSON string in <c>lol.pty</c>
    /// ({"partyId": ...}); the field names are from community docs and not yet confirmed live, so this reads them
    /// leniently and treats a missing open flag as open.
    /// </summary>
    internal static string? OpenPartyId(Friend dto)
    {
        if (dto.Lol?.AdditionalData is not { } extra || !extra.TryGetValue("pty", out var pty) || pty.ValueKind != JsonValueKind.String)
            return null;

        try
        {
            using var doc = JsonDocument.Parse(pty.GetString()!);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return null;

            foreach (var flag in new[] { "open", "isOpen", "o" })
            {
                if (root.TryGetProperty(flag, out var open) && open.ValueKind == JsonValueKind.False)
                    return null;
            }

            return root.TryGetProperty("partyId", out var id) && id.ValueKind == JsonValueKind.String && id.GetString() is { Length: > 0 } partyId
                ? partyId
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static (Presence, string) DescribePresence(Friend dto)
    {
        switch (dto.Availability)
        {
            case "offline" or null or "":
                return (Presence.Offline, "Offline");
            case "mobile":
                return (Presence.Mobile, "Mobile");
        }

        if (dto.Product != "league_of_legends")
        {
            var game = string.IsNullOrEmpty(dto.ProductName) ? "another game" : dto.ProductName;
            return (Presence.OtherGame, $"Playing {game}");
        }

        // "inGame" and "outOfGame" are confirmed; the others are the usual LCU values and only
        // affect wording, so an unexpected value just falls through to the availability text.
        switch (dto.Lol?.GameStatus)
        {
            case "inGame":
                return (Presence.InGame, WithQueue("In game", dto.Lol.QueueId));
            case "championSelect":
                return (Presence.InChampSelect, WithQueue("Champion select", dto.Lol.QueueId));
            case "inQueue":
                return (Presence.InQueue, WithQueue("In queue", dto.Lol.QueueId));
        }

        return dto.Availability switch
        {
            "away" => (Presence.Away, "Away"),
            "dnd" => (Presence.Busy, "Busy"),
            _ => (Presence.Online, "Online"),
        };
    }

    private static string WithQueue(string text, string? queueId) =>
        int.TryParse(queueId, out var id) && id > 0 ? $"{text} · {Queues.Get(id).Name}" : text;
}
