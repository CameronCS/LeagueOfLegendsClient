using System.Diagnostics.CodeAnalysis;

namespace LeagueCompanion.Lcu.Connection;

internal sealed record LcuCredentials(int ProcessId, int Port, string Password, string Protocol)
{
    // Records print every property by default. Override so the password can't leak through
    // logging or the debugger display.
    public override string ToString() =>
        $"LcuCredentials {{ ProcessId = {ProcessId}, Port = {Port}, Password = ***, Protocol = {Protocol} }}";

    /// <summary>Parses lockfile contents: <c>name:pid:port:password:protocol</c>.</summary>
    public static bool TryParse(string? contents, [NotNullWhen(true)] out LcuCredentials? credentials)
    {
        credentials = null;
        var parts = contents?.Trim().Split(':');
        if (parts is not { Length: 5 })
            return false;

        if (!int.TryParse(parts[1], out var pid)
            || !int.TryParse(parts[2], out var port) || port is <= 0 or > 65535
            || string.IsNullOrEmpty(parts[3]))
            return false;

        credentials = new LcuCredentials(pid, port, parts[3], parts[4]);
        return true;
    }
}
