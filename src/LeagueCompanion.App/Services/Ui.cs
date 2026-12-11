using Avalonia.Threading;

namespace LeagueCompanion.App.Services;

/// <summary>Helpers for getting work from service threads onto the UI thread.</summary>
public static class Ui
{
    private static readonly TimeSpan Window = TimeSpan.FromMilliseconds(16);

    /// <summary>
    /// <paramref name="fresh"/>, unless it holds the same items as <paramref name="current"/>, in which case
    /// <paramref name="current"/> is kept. Assigning a new list makes the screen tear down and rebuild every row, even
    /// when nothing changed; keeping the old one makes the assignment a no-op.
    /// </summary>
    public static IReadOnlyList<T> Reuse<T>(IReadOnlyList<T> current, IReadOnlyList<T> fresh) =>
        current.SequenceEqual(fresh) ? current : fresh;

    /// <summary>
    /// A handler that runs <paramref name="sync"/> on the UI thread, at most once per ~16 ms however many times it's called.
    /// A burst of service events (champ select pushes dozens) then rebuilds the view once instead of once per event.
    /// Hook several events to the same handler to merge them too.
    /// </summary>
    public static Action Coalesce(Action sync)
    {
        var pending = 0;
        return () =>
        {
            if (Interlocked.Exchange(ref pending, 1) == 1)
                return;

            _ = Task.Delay(Window).ContinueWith(_ => Dispatcher.UIThread.Post(() =>
            {
                Volatile.Write(ref pending, 0);
                sync();
            }), TaskScheduler.Default);
        };
    }
}
