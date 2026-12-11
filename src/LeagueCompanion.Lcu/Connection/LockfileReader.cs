namespace LeagueCompanion.Lcu.Connection;

internal sealed class LockfileReader(string path)
{
    /// <summary>Returns the current credentials, or null if the client isn't running.</summary>
    public LcuCredentials? TryRead()
    {
        try
        {
            // The client keeps the lockfile open while it runs, so we must share read/write/delete
            // access. File.ReadAllText would fail intermittently with a sharing violation.
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return LcuCredentials.TryParse(reader.ReadToEnd(), out var credentials) ? credentials : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
