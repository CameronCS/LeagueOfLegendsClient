namespace LeagueCompanion.Lcu;

public enum LcuConnectionState
{
    /// <summary>No lockfile found, or the client is still starting up.</summary>
    WaitingForClient,
    Connected,
    /// <summary>We were connected and lost the connection; retrying while the lockfile exists.</summary>
    Reconnecting,
}

/// <summary>Connection status, kept separate from the HTTP/event surface so Core can depend on it alone.</summary>
public interface ILcuConnection
{
    LcuConnectionState State { get; }

    /// <summary>Raised on the connection loop's thread. UI subscribers must marshal to the UI thread.</summary>
    event Action<LcuConnectionState>? StateChanged;
}
