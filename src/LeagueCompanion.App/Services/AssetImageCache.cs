using System.Collections.Concurrent;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using LeagueCompanion.Lcu.Endpoints;

namespace LeagueCompanion.App.Services;

/// <summary>
/// Loads images the League client serves (champion icons etc.) and caches them for the session. They
/// need the client's auth header, so Avalonia can't load them from a URL itself.
/// </summary>
public sealed class AssetImageCache(IGameDataApi api)
{
    private readonly ConcurrentDictionary<string, Task<Bitmap?>> _cache = new();
    private readonly ConcurrentDictionary<string, RemoteImage> _shared = new();

    /// <summary>A summoner's profile icon (icon 0 is a real icon, so only negative ids mean none).</summary>
    public RemoteImage? ProfileIcon(int iconId) =>
        iconId < 0 ? null : Shared($"/lol-game-data/assets/v1/profile-icons/{iconId}.jpg");

    /// <summary>
    /// One bindable image per asset path for the session. Starts loading on first request, and retries on a
    /// later request if the last load failed.
    /// </summary>
    public RemoteImage? Shared(string? assetPath)
    {
        if (string.IsNullOrEmpty(assetPath))
            return null;

        var image = _shared.GetOrAdd(assetPath, _ => new RemoteImage());
        if (image.TryStartLoad())
            _ = FillAsync(assetPath, image);
        return image;
    }

    private async Task FillAsync(string assetPath, RemoteImage image)
    {
        var bitmap = await GetAsync(assetPath);
        Dispatcher.UIThread.Post(() => image.Complete(bitmap));
    }

    /// <summary>The image, or null if there's no path or it couldn't be loaded.</summary>
    public async Task<Bitmap?> GetAsync(string? assetPath)
    {
        if (string.IsNullOrEmpty(assetPath))
            return null;

        var task = _cache.GetOrAdd(assetPath, LoadAsync);
        var bitmap = await task;

        // Don't cache failures (e.g. the client was still starting); the next request retries.
        if (bitmap is null)
            _cache.TryRemove(KeyValuePair.Create(assetPath, task));

        return bitmap;
    }

    private async Task<Bitmap?> LoadAsync(string assetPath)
    {
        var result = await api.GetAssetAsync(assetPath);
        if (!result.IsSuccess)
            return null;

        try
        {
            return new Bitmap(new MemoryStream(result.Value));
        }
        catch (Exception)
        {
            // Not an image Avalonia can decode. Show the placeholder instead of failing the screen.
            return null;
        }
    }
}
