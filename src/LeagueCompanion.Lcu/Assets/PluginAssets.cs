using System.Collections.Concurrent;

namespace LeagueCompanion.Lcu.Assets;

/// <summary>
/// Files the official interface serves itself under <c>/fe/{plugin}/...</c> (loot chest, key and ticket icons).
/// The API answers those paths with 404, so they're read from the plugin's <c>assets.wad</c> on disk instead.
/// </summary>
internal sealed class PluginAssets(Func<string?> installDirectory)
{
    private readonly ConcurrentDictionary<string, Lazy<WadArchive?>> _archives = new(StringComparer.OrdinalIgnoreCase);

    public static bool Handles(string path) => path.StartsWith("/fe/", StringComparison.Ordinal);

    /// <summary>"/fe/lol-loot/assets/x.png" → Plugins/rcp-fe-lol-loot/assets.wad, entry "plugins/rcp-fe-lol-loot/global/default/assets/x.png".</summary>
    public byte[]? TryRead(string path)
    {
        if (!TryMap(path, out var plugin, out var entry) || installDirectory() is not { Length: > 0 } install)
            return null;

        var wadPath = Path.Combine(install, "Plugins", plugin, "assets.wad");
        var archive = _archives.GetOrAdd(wadPath, p => new Lazy<WadArchive?>(() => WadArchive.TryOpen(p))).Value;
        return archive?.TryRead(entry);
    }

    internal static bool TryMap(string path, out string plugin, out string entry)
    {
        plugin = entry = "";
        if (!Handles(path))
            return false;

        var rest = path["/fe/".Length..].Split('?', 2)[0];
        var slash = rest.IndexOf('/', StringComparison.Ordinal);
        if (slash <= 0 || slash == rest.Length - 1 || rest.Contains("..", StringComparison.Ordinal))
            return false;

        plugin = "rcp-fe-" + rest[..slash];
        entry = $"plugins/{plugin}/global/default/{Uri.UnescapeDataString(rest[(slash + 1)..])}";
        return true;
    }
}
