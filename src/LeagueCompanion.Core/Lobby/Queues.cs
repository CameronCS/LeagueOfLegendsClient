namespace LeagueCompanion.Core.Lobby;

/// <param name="GameMode">The game mode, e.g. "CLASSIC" or "ARAM". Null for queues we don't list.</param>
public sealed record QueueInfo(int Id, string Name, string? GameMode = null);

public static class Queues
{
    // IDs and game modes confirmed against /lol-game-queues/v1/queues on a live EUW client.
    public static IReadOnlyList<QueueInfo> Supported { get; } =
    [
        new(400, "Normal Draft", "CLASSIC"),
        new(420, "Ranked Solo/Duo", "CLASSIC"),
        new(440, "Ranked Flex", "CLASSIC"),
        new(450, "ARAM", "ARAM"),
        new(2400, "ARAM: Mayhem", "KIWI"),
        new(480, "Swiftplay", "SWIFTPLAY"),
    ];

    /// <summary>Lobbies can be on queues we don't list (e.g. created in the real client), so never fail.</summary>
    public static QueueInfo Get(int id) =>
        Supported.FirstOrDefault(q => q.Id == id) ?? new QueueInfo(id, $"Queue {id}");
}
