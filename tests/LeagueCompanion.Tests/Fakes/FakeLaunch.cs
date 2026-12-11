using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Lcu.Endpoints;
using LeagueCompanion.Lcu.Launch;

namespace LeagueCompanion.Tests.Fakes;

internal sealed class FakeSignInApi : IRiotSignInApi
{
    /// <summary>What the background-mode Riot Client answers for every endpoint it doesn't serve.</summary>
    public static readonly LcuError BackgroundMode = new(LcuErrorKind.HttpError, "Invalid URI format", 404);

    public LcuResult<RsoSession> NextSession { get; set; } = BackgroundMode;

    public int ShowWindowCalls { get; private set; }

    public void SetSession(string type) => NextSession = LcuResult<RsoSession>.Success(new RsoSession(type, false, ""));

    public Task<LcuResult<RsoSession>> GetSessionAsync(CancellationToken ct = default) => Task.FromResult(NextSession);

    public Task<LcuResult> ShowWindowAsync(CancellationToken ct = default)
    {
        ShowWindowCalls++;
        return Task.FromResult(LcuResult.Success());
    }
}

internal sealed class FakeLauncher : IRiotClientLauncher
{
    public LcuResult NextResult { get; set; } = LcuResult.Success();

    public int LaunchCalls { get; private set; }

    public LcuResult LaunchLeague()
    {
        LaunchCalls++;
        return NextResult;
    }
}
