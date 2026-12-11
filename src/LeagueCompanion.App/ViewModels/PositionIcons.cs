using Avalonia.Media;
using LeagueCompanion.Core.Lobby;

namespace LeagueCompanion.App.ViewModels;

/// <summary>
/// Line-art role icons on a 24×24 grid, drawn with a stroke (no fill). Our own simple shapes:
/// lane corners for top and bot, a diagonal for mid, a fang for jungle, a shield for support.
/// </summary>
public static class PositionIcons
{
    private static readonly Geometry Top = Geometry.Parse("M4,20 L4,4 L20,4 M9,15 L9,9 L15,9");
    private static readonly Geometry Bottom = Geometry.Parse("M4,20 L20,20 L20,4 M9,15 L15,15 L15,9");
    private static readonly Geometry Middle = Geometry.Parse("M6,18 L18,6 M4,9 L4,4 L9,4 M20,15 L20,20 L15,20");
    private static readonly Geometry Jungle = Geometry.Parse("M12,3 C7,8 7,14 12,21 C17,14 17,8 12,3 Z M12,9 L12,16");
    private static readonly Geometry Utility = Geometry.Parse(
        "M12,3 L19,6 L19,12 C19,16 16,19 12,21 C8,19 5,16 5,12 L5,6 Z M12,8.5 L12,15.5 M8.5,12 L15.5,12");
    private static readonly Geometry Fill = Geometry.Parse("M12,3 L21,12 L12,21 L3,12 Z M12,8 L16,12 L12,16 L8,12 Z");

    public static Geometry? For(Position position) => position switch
    {
        Position.Top => Top,
        Position.Jungle => Jungle,
        Position.Middle => Middle,
        Position.Bottom => Bottom,
        Position.Utility => Utility,
        Position.Fill => Fill,
        _ => null,
    };
}
