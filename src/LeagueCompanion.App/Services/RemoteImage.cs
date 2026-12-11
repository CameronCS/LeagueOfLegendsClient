using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace LeagueCompanion.App.Services;

/// <summary>
/// An image the client serves, shared by every row that shows it. Bind to <see cref="Image"/>: it starts
/// null and fills in when the download finishes, so rebuilt rows reuse it without flickering.
/// Bulk images (skin tiles, splashes) can be evicted to cap memory; asking the cache for them again reloads them.
/// </summary>
public sealed partial class RemoteImage : ObservableObject
{
    private const int Idle = 0, Loading = 1, Loaded = 2;
    private int _state;

    [ObservableProperty]
    public partial Bitmap? Image { get; set; }

    /// <summary>Bookkeeping for <see cref="AssetImageCache"/>'s least-recently-used list.</summary>
    internal LinkedListNode<RemoteImage>? LruNode { get; set; }

    internal long Cost { get; set; }

    /// <summary>True for the one caller that should start the download.</summary>
    internal bool TryStartLoad() => Interlocked.CompareExchange(ref _state, Loading, Idle) == Idle;

    /// <summary>On the UI thread. A failed load (null) goes back to idle so the next request retries.</summary>
    internal void Complete(Bitmap? bitmap)
    {
        Image = bitmap;
        Volatile.Write(ref _state, bitmap is null ? Idle : Loaded);
    }

    /// <summary>On the UI thread. Drops the pixels and goes back to idle so the next request reloads them.</summary>
    internal void Evict()
    {
        var old = Image;
        Image = null;
        Cost = 0;
        Volatile.Write(ref _state, Idle);

        // Give the renderer a moment to finish any frame that still draws it before freeing the native pixels.
        if (old is not null)
            DispatcherTimer.RunOnce(old.Dispose, TimeSpan.FromSeconds(2));
    }
}
