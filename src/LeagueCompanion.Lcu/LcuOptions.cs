using LeagueCompanion.Lcu.Connection;

namespace LeagueCompanion.Lcu;

public sealed class LcuOptions
{
    public const string DefaultLockfilePath = @"C:\Riot Games\League of Legends\lockfile";

    public static string ResolveDefaultLockfilePath() =>
        LeagueClientInstallLocator.FindLockfilePath() ?? DefaultLockfilePath;

    /// <summary>The Riot Client (launcher and sign-in) writes its own lockfile here while it runs.</summary>
    public static string DefaultRiotClientLockfilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Riot Games", "Riot Client", "Config", "lockfile");

    public string LockfilePath { get; set; } = ResolveDefaultLockfilePath();

    /// <summary>Used in logs and error messages, e.g. "League client is not connected."</summary>
    public string ClientName { get; set; } = "League client";

    /// <summary>How often to check for the lockfile while the client isn't connected.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>Timeout for a single HTTP request or WebSocket connect attempt.</summary>
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(10);
}
