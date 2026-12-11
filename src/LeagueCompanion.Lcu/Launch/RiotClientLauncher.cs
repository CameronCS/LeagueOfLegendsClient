using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;

namespace LeagueCompanion.Lcu.Launch;

/// <summary>Starts League the way the official "League of Legends" shortcut does.</summary>
public interface IRiotClientLauncher
{
    /// <summary>
    /// Runs <c>RiotClientServices.exe --launch-product=league_of_legends --launch-patchline=live</c>.
    /// If the player is signed out, the Riot Client shows its sign-in window first; otherwise it
    /// launches League straight away. An already-running Riot Client picks up the arguments.
    /// </summary>
    LcuResult LaunchLeague();
}

public sealed class RiotClientLauncher : IRiotClientLauncher
{
    private const string DefaultExecutablePath = @"C:\Riot Games\Riot Client\RiotClientServices.exe";

    private static readonly string InstallsFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "Riot Games", "RiotClientInstalls.json");

    public LcuResult LaunchLeague()
    {
        if (FindExecutable() is not { } exe)
            return new LcuError(LcuErrorKind.InvalidRequest, "Couldn't find the Riot Client. Is League installed?");

        try
        {
            using var process = Process.Start(new ProcessStartInfo(exe)
            {
                ArgumentList = { "--launch-product=league_of_legends", "--launch-patchline=live" },
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(exe),
            });
            return LcuResult.Success();
        }
        catch (Win32Exception ex)
        {
            return new LcuError(LcuErrorKind.InvalidRequest, $"Couldn't start the Riot Client: {ex.Message}");
        }
    }

    /// <summary>
    /// The Riot Client records where it's installed in ProgramData (the official shortcuts point at the
    /// same exe). Falls back to the default install folder.
    /// </summary>
    private static string? FindExecutable()
    {
        foreach (var candidate in new[] { ReadInstallsFile(InstallsFile), DefaultExecutablePath })
        {
            if (candidate is not null && File.Exists(candidate))
                return Path.GetFullPath(candidate);
        }

        return null;
    }

    internal static string? ReadInstallsFile(string path)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            foreach (var key in new[] { "rc_live", "rc_default" })
            {
                if (doc.RootElement.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String)
                    return value.GetString();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
        }

        return null;
    }
}
