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
    int IconId = -1)
{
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
            dto.Icon);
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
