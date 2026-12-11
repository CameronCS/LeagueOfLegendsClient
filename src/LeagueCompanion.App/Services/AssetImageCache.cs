using System.Collections.Concurrent;
using Avalonia;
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

    // A skin screen can ask for hundreds of tiles at once. Fetching and decoding them all in parallel
    // floods the client's API and the thread pool, so a handful at a time.
    private readonly SemaphoreSlim _gate = new(6);

    // Images are decoded no wider than they're ever shown: a splash for backgrounds, a tile for the rest.
    // Evictable bulk tiles (skins) are drawn ~120px square, so they decode much smaller.
    private const int SplashWidth = 1024, TileWidth = 320, BulkTileWidth = 200;

    // Bulk images (skin tiles, splashes) are kept only up to this many bytes of pixels, least recently asked-for first out.
    private const long BulkBudgetBytes = 150L * 1024 * 1024;
    private readonly LinkedList<RemoteImage> _lru = new();
    private readonly Lock _lruLock = new();
    private long _lruBytes;

    /// <summary>A summoner's profile icon (icon 0 is a real icon, so only negative ids mean none).</summary>
    public RemoteImage? ProfileIcon(int iconId) =>
        iconId < 0 ? null : Shared($"/lol-game-data/assets/v1/profile-icons/{iconId}.jpg");

    /// <summary>
    /// One bindable image per asset path for the session. Starts loading on first request, and retries on a
    /// later request if the last load failed.
    /// </summary>
    /// <param name="assetPath">The asset's path on the client.</param>
    /// <param name="evictable">
    /// For bulk images (skin tiles, splashes, collection grids): decoded smaller and dropped, oldest request first,
    /// once over the memory budget. Calling this again for an evicted image reloads it, so call it each time the
    /// image is about to be shown, not just once.
    /// </param>
    public RemoteImage? Shared(string? assetPath, bool evictable = false)
    {
        if (string.IsNullOrEmpty(assetPath))
            return null;

        var image = _shared.GetOrAdd(assetPath, _ => new RemoteImage());
        if (evictable)
            Touch(image);
        if (image.TryStartLoad())
            _ = FillAsync(assetPath, image, evictable);
        return image;
    }

    private async Task FillAsync(string assetPath, RemoteImage image, bool evictable)
    {
        // Evictable images skip the permanent task cache, or it would keep every bitmap alive anyway.
        var bitmap = evictable ? await LoadAsync(assetPath, BulkTileWidth) : await GetAsync(assetPath);
        Dispatcher.UIThread.Post(() =>
        {
            image.Complete(bitmap);
            if (evictable && bitmap is not null)
                Track(image, (long)bitmap.PixelSize.Width * bitmap.PixelSize.Height * 4);
        });
    }

    /// <summary>Marks the image as just wanted, so it's the last to go.</summary>
    private void Touch(RemoteImage image)
    {
        lock (_lruLock)
        {
            if (image.LruNode is { List: not null } node)
            {
                _lru.Remove(node);
                _lru.AddLast(node);
            }
        }
    }

    /// <summary>On the UI thread: records a freshly loaded bulk image, then evicts the oldest while over budget.</summary>
    private void Track(RemoteImage image, long cost)
    {
        List<RemoteImage>? evicted = null;
        lock (_lruLock)
        {
            image.Cost = cost;
            image.LruNode = _lru.AddLast(image);
            _lruBytes += cost;

            // The newest image always stays, even if it alone is over budget.
            while (_lruBytes > BulkBudgetBytes && _lru.First is { } oldest && oldest != _lru.Last)
            {
                _lru.RemoveFirst();
                _lruBytes -= oldest.Value.Cost;
                oldest.Value.LruNode = null;
                (evicted ??= []).Add(oldest.Value);
            }
        }

        if (evicted is not null)
            foreach (var old in evicted)
                old.Evict();
    }

    /// <summary>The image, or null if there's no path or it couldn't be loaded.</summary>
    public async Task<Bitmap?> GetAsync(string? assetPath)
    {
        if (string.IsNullOrEmpty(assetPath))
            return null;

        var task = _cache.GetOrAdd(assetPath, path => LoadAsync(path, TileWidth));
        var bitmap = await task;

        // Don't cache failures (e.g. the client was still starting); the next request retries.
        if (bitmap is null)
            _cache.TryRemove(KeyValuePair.Create(assetPath, task));

        return bitmap;
    }

    private async Task<Bitmap?> LoadAsync(string assetPath, int tileWidth)
    {
        await _gate.WaitAsync();
        try
        {
            var result = await api.GetAssetAsync(assetPath);
            if (!result.IsSuccess)
                return null;

            var width = assetPath.Contains("splash", StringComparison.OrdinalIgnoreCase) ? SplashWidth : tileWidth;
            using var stream = new MemoryStream(result.Value);
            var full = new Bitmap(stream);

            // Only ever shrink: small icons stay as they are.
            if (full.PixelSize.Width <= width)
                return full;

            var scaled = full.CreateScaledBitmap(
                new PixelSize(width, (int)Math.Round(full.PixelSize.Height * (double)width / full.PixelSize.Width)),
                BitmapInterpolationMode.HighQuality);
            full.Dispose();
            return scaled;
        }
        catch (Exception)
        {
            // Not an image Avalonia can decode. Show the placeholder instead of failing the screen.
            return null;
        }
        finally
        {
            _gate.Release();
        }
    }
}
