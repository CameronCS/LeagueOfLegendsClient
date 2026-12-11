namespace LeagueCompanion.Core.Lobby;

public enum Position
{
    Unselected,
    Top,
    Jungle,
    Middle,
    Bottom,
    Utility,
    Fill,
}

public static class Positions
{
    /// <summary>The positions a player can choose, in the order the client shows them.</summary>
    public static IReadOnlyList<Position> Selectable { get; } =
        [Position.Top, Position.Jungle, Position.Middle, Position.Bottom, Position.Utility, Position.Fill];

    /// <summary>Unrecognised or missing values become <see cref="Position.Unselected"/>.</summary>
    public static Position FromLcu(string? value) => value switch
    {
        "TOP" => Position.Top,
        "JUNGLE" => Position.Jungle,
        "MIDDLE" => Position.Middle,
        "BOTTOM" => Position.Bottom,
        "UTILITY" => Position.Utility,
        "FILL" => Position.Fill,
        _ => Position.Unselected,
    };

    public static string ToLcu(Position position) => position switch
    {
        Position.Top => "TOP",
        Position.Jungle => "JUNGLE",
        Position.Middle => "MIDDLE",
        Position.Bottom => "BOTTOM",
        Position.Utility => "UTILITY",
        Position.Fill => "FILL",
        _ => "UNSELECTED",
    };

    public static string DisplayName(Position position) => position switch
    {
        Position.Top => "Top",
        Position.Jungle => "Jungle",
        Position.Middle => "Mid",
        Position.Bottom => "Bot",
        Position.Utility => "Support",
        Position.Fill => "Fill",
        _ => "—",
    };
}
