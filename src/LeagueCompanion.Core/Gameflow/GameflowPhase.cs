namespace LeagueCompanion.Core.Gameflow;

/// <summary>Phases the client reports at <c>/lol-gameflow/v1/gameflow-phase</c>. Names must match exactly.</summary>
public enum GameflowPhase
{
    /// <summary>A phase this version doesn't know about (Riot added one in a patch).</summary>
    Unknown,
    None,
    Lobby,
    Matchmaking,
    CheckedIntoTournament,
    ReadyCheck,
    ChampSelect,
    GameStart,
    FailedToLaunch,
    InProgress,
    Reconnect,
    WaitingForStats,
    PreEndOfGame,
    EndOfGame,
    TerminatedInError,
}

/// <summary>
/// The screens the app shows. Several phases share a screen. There's no ready check screen: it's a
/// popup over the queue screen, so if someone declines you're already back where you belong.
/// </summary>
public enum GameScreen
{
    Home,
    Lobby,
    Matchmaking,
    ChampSelect,
    InProgress,
    EndOfGame,
}

public static class GameflowPhases
{
    public static GameflowPhase Parse(string? raw) =>
        Enum.TryParse<GameflowPhase>(raw, out var phase) && Enum.IsDefined(phase) && !int.TryParse(raw, out _)
            ? phase
            : GameflowPhase.Unknown;

    /// <summary>The screen for <paramref name="phase"/>, or null for <see cref="GameflowPhase.Unknown"/>.</summary>
    public static GameScreen? ScreenFor(GameflowPhase phase) => phase switch
    {
        GameflowPhase.None or GameflowPhase.TerminatedInError => GameScreen.Home,
        GameflowPhase.Lobby or GameflowPhase.CheckedIntoTournament => GameScreen.Lobby,
        GameflowPhase.Matchmaking or GameflowPhase.ReadyCheck => GameScreen.Matchmaking,
        GameflowPhase.ChampSelect => GameScreen.ChampSelect,
        GameflowPhase.GameStart or GameflowPhase.FailedToLaunch
            or GameflowPhase.InProgress or GameflowPhase.Reconnect => GameScreen.InProgress,
        GameflowPhase.WaitingForStats or GameflowPhase.PreEndOfGame or GameflowPhase.EndOfGame => GameScreen.EndOfGame,
        _ => null,
    };
}
