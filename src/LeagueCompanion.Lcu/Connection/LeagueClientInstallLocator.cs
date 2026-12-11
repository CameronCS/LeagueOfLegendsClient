using System.Text.Json;

namespace LeagueCompanion.Lcu.Connection;

internal static class LeagueClientInstallLocator
{
    private static readonly string InstallsFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "Riot Games", "RiotClientInstalls.json");

    public static string? FindLockfilePath() => FindLockfilePath(InstallsFilePath);

    internal static string? FindLockfilePath(string installsFilePath)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(installsFilePath));
            if (!doc.RootElement.TryGetProperty("associated_client", out var clients)
                || clients.ValueKind != JsonValueKind.Object)
                return null;

            foreach (var client in clients.EnumerateObject())
            {
                var installDirectory = client.Name.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (File.Exists(Path.Combine(installDirectory, "LeagueClient.exe")))
                    return Path.Combine(Path.GetFullPath(installDirectory), "lockfile");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException
            or ArgumentException or NotSupportedException)
        {
        }

        return null;
    }
}
