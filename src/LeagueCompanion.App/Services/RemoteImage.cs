using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;

namespace LeagueCompanion.App.Services;

/// <summary>
/// An image the client serves, shared by every row that shows it. Bind to <see cref="Image"/>: it starts
/// null and fills in when the download finishes, so rebuilt rows reuse it without flickering.
/// </summary>
public sealed partial class RemoteImage : ObservableObject
{
    private const int Idle = 0, Loading = 1, Loaded = 2;
    private int _state;

    [ObservableProperty]
    public partial Bitmap? Image { get; set; }

    /// <summary>True for the one caller that should start the download.</summary>
    internal bool TryStartLoad() => Interlocked.CompareExchange(ref _state, Loading, Idle) == Idle;

    /// <summary>On the UI thread. A failed load (null) goes back to idle so the next request retries.</summary>
    internal void Complete(Bitmap? bitmap)
    {
        Image = bitmap;
        Volatile.Write(ref _state, bitmap is null ? Idle : Loaded);
    }
}
