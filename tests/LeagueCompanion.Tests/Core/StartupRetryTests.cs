using LeagueCompanion.Core;
using LeagueCompanion.Lcu;
using LeagueCompanion.Tests.Fakes;
using Microsoft.Extensions.Time.Testing;

namespace LeagueCompanion.Tests.Core;

public class StartupRetryTests
{
    private static readonly LcuError NotReady = new(LcuErrorKind.HttpError, "not connected to RC chat yet", 503);

    private readonly FakeConnection _connection = new();
    private readonly FakeTimeProvider _time = new();
    private int _refreshes;

    private StartupRetry Create() => new(_connection, () =>
    {
        _refreshes++;
        return Task.CompletedTask;
    }, _time);

    [Fact]
    public void StartupError_RetriesAfterTheDelay()
    {
        _connection.SetState(LcuConnectionState.Connected);
        var retry = Create();

        Assert.True(retry.OnFailure(NotReady));
        _time.Advance(StartupRetry.Delay - TimeSpan.FromMilliseconds(1));
        Assert.Equal(0, _refreshes);

        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(1, _refreshes);
    }

    [Fact]
    public void OtherErrors_AreNotRetried()
    {
        var retry = Create();

        Assert.False(retry.OnFailure(new LcuError(LcuErrorKind.HttpError, "boom", 500)));
        Assert.False(retry.OnFailure(new LcuError(LcuErrorKind.Timeout, "slow")));
    }

    [Fact]
    public void GivesUpAfterMaxAttempts_UntilASuccess()
    {
        _connection.SetState(LcuConnectionState.Connected);
        var retry = Create();

        for (var i = 0; i < StartupRetry.MaxAttempts; i++)
            Assert.True(retry.OnFailure(NotReady));
        Assert.False(retry.OnFailure(NotReady));

        retry.OnSuccess();
        Assert.True(retry.OnFailure(NotReady));
    }

    [Fact]
    public void Disconnected_DoesNotRefresh()
    {
        var retry = Create();

        retry.OnFailure(NotReady);
        _time.Advance(StartupRetry.Delay);

        Assert.Equal(0, _refreshes);
    }
}
