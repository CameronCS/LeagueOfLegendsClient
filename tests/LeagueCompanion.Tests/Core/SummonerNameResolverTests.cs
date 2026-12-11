using LeagueCompanion.Core.Summoner;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;

namespace LeagueCompanion.Tests.Core;

public class SummonerNameResolverTests
{
    private readonly FakeSummonerApi _api = new();

    private SummonerNameResolver CreateResolver() => new(_api, NullLogger<SummonerNameResolver>.Instance);

    [Fact]
    public async Task Resolve_ReturnsRiotIdAndCachesIt()
    {
        _api.Add("p1", "Cammo", "EUWST");
        var resolver = CreateResolver();

        Assert.Equal("Cammo#EUWST", await resolver.ResolveAsync("p1"));
        Assert.Equal("Cammo#EUWST", await resolver.ResolveAsync("p1"));
        Assert.Equal("Cammo#EUWST", resolver.TryGetCached("p1"));
        Assert.Equal(1, _api.LookupCalls);
    }

    [Fact]
    public async Task ConcurrentResolves_ShareOneRequest()
    {
        var pending = new TaskCompletionSource<LcuResult<SummonerProfile>>();
        _api.Profiles["p1"] = pending.Task;
        var resolver = CreateResolver();

        var first = resolver.ResolveAsync("p1");
        var second = resolver.ResolveAsync("p1");
        Assert.Null(resolver.TryGetCached("p1"));

        pending.SetResult(LcuResult<SummonerProfile>.Success(new SummonerProfile { GameName = "A", TagLine = "B" }));

        Assert.Equal("A#B", await first);
        Assert.Equal("A#B", await second);
        Assert.Equal(1, _api.LookupCalls);
    }

    [Fact]
    public async Task Failure_IsNotCachedSoNextCallRetries()
    {
        var resolver = CreateResolver();

        Assert.Null(await resolver.ResolveAsync("p1"));

        _api.Add("p1", "Late", "TAG");
        Assert.Equal("Late#TAG", await resolver.ResolveAsync("p1"));
        Assert.Equal(2, _api.LookupCalls);
    }

    [Fact]
    public async Task SlowFailure_IsNotCachedEither()
    {
        var pending = new TaskCompletionSource<LcuResult<SummonerProfile>>();
        _api.Profiles["p1"] = pending.Task;
        var resolver = CreateResolver();

        var resolve = resolver.ResolveAsync("p1");
        pending.SetResult(new LcuError(LcuErrorKind.Timeout, "slow"));
        Assert.Null(await resolve);

        _api.Add("p1", "Now", "OK");
        Assert.Equal("Now#OK", await resolver.ResolveAsync("p1"));
    }
}
