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

    // Images are decoded no wider than they're ever shown: a 1280px splash for backgrounds, a 320px tile for the rest.
    private const int SplashWidth = 1280, TileWidth = 320;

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
        await _gate.WaitAsync();
        try
        {
            var result = await api.GetAssetAsync(assetPath);
            if (!result.IsSuccess)
                return null;

            var width = assetPath.Contains("splash", StringComparison.OrdinalIgnoreCase) ? SplashWidth : TileWidth;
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
