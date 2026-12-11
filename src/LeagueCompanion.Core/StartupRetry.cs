using LeagueCompanion.Lcu;

namespace LeagueCompanion.Core;

/// <summary>
/// Retries a load that failed because the client was still starting up, e.g. chat and friends answer
/// 503 "not connected to RC chat yet" for a few seconds after the League client opens (seen live).
/// </summary>
internal sealed class StartupRetry(ILcuConnection connection, Func<Task> refresh, TimeProvider? time = null)
{
    internal static readonly TimeSpan Delay = TimeSpan.FromSeconds(3);
    internal const int MaxAttempts = 20;

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private int _attempts;

    public static bool IsStartupError(LcuError error) => error is { Kind: LcuErrorKind.HttpError, StatusCode: 503 };

    /// <summary>
    /// Call after a load fails. Schedules another try if the error is a startup one, and returns whether
    /// it did: while a retry is pending, the failure isn't worth showing the player.
    /// </summary>
    public bool OnFailure(LcuError error)
    {
        if (!IsStartupError(error) || Interlocked.Increment(ref _attempts) > MaxAttempts)
            return false;

        _ = RetryAsync();
        return true;
    }

    /// <summary>Call after a load succeeds, so a later client restart gets its own retries.</summary>
    public void OnSuccess() => Interlocked.Exchange(ref _attempts, 0);

    private async Task RetryAsync()
    {
        await Task.Delay(Delay, _time);
        if (connection.State == LcuConnectionState.Connected)
            await refresh();
    }
}
