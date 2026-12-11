using LeagueCompanion.Core.Profile;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Lcu.Endpoints;
using LeagueCompanion.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;

namespace LeagueCompanion.Tests.Core;

internal sealed class FakeProfileApi : IProfileApi
{
    public LcuResult<RankedStats> Ranked { get; set; } = LcuResult<RankedStats>.Success(new RankedStats { Queues = [] });

    public LcuResult<List<ChampionMasteryDto>> Mastery { get; set; } = LcuResult<List<ChampionMasteryDto>>.Success([]);

    public LcuResult<MatchHistory> History { get; set; } =
        LcuResult<MatchHistory>.Success(new MatchHistory { Games = new MatchHistoryPage { Games = [] } });

    public Dictionary<int, QueueDto> QueuesById { get; } = [];

    public Dictionary<long, MatchDto> FullGames { get; } = [];

    public Dictionary<long, MatchTimeline> Timelines { get; } = [];

    public Task<LcuResult<MatchTimeline>> GetTimelineAsync(long gameId, CancellationToken ct = default) =>
        Task.FromResult(Timelines.TryGetValue(gameId, out var timeline)
            ? LcuResult<MatchTimeline>.Success(timeline)
            : new LcuError(LcuErrorKind.HttpError, "Not found", 404));

    public Task<LcuResult<MatchDto>> GetGameAsync(long gameId, CancellationToken ct = default) =>
        Task.FromResult(FullGames.TryGetValue(gameId, out var game)
            ? LcuResult<MatchDto>.Success(game)
            : new LcuError(LcuErrorKind.HttpError, "Not found", 404));

    public int QueueCalls { get; private set; }

    public Task<LcuResult<RankedStats>> GetRankedStatsAsync(string puuid, CancellationToken ct = default) => Task.FromResult(Ranked);

    public Task<LcuResult<List<ChampionMasteryDto>>> GetChampionMasteryAsync(string puuid, CancellationToken ct = default) =>
        Task.FromResult(Mastery);

    public Task<LcuResult<MatchHistory>> GetMatchHistoryAsync(string puuid, int count, CancellationToken ct = default) =>
        Task.FromResult(History);

    public Task<LcuResult<QueueDto>> GetQueueAsync(int queueId, CancellationToken ct = default)
    {
        QueueCalls++;
        return Task.FromResult(QueuesById.TryGetValue(queueId, out var queue)
            ? LcuResult<QueueDto>.Success(queue)
            : new LcuError(LcuErrorKind.HttpError, "Not found", 404));
    }
}

/// <summary>Shapes follow a live client (2026-11-09).</summary>
public class ProfileServiceTests
{
    private const string Puuid = "bbea4805-me";

    private readonly FakeSummonerApi _summoners = new();
    private readonly FakeProfileApi _api = new();

    public ProfileServiceTests()
    {
        _summoners.Profiles[Puuid] = Task.FromResult(LcuResult<SummonerProfile>.Success(new SummonerProfile
        {
            Puuid = Puuid, GameName = "Cammo", TagLine = "EUWST", SummonerLevel = 491, ProfileIconId = 3797,
            XpSinceLastLevel = 111, XpUntilNextLevel = 3360, Privacy = "PUBLIC",
        }));
    }

    private ProfileService CreateService() => new(_summoners, _api, NullLogger<ProfileService>.Instance);

    private static MatchDto Game(long id, int champ, bool win, int queue = 420, long created = 1_794_168_261_187,
        int k = 5, int d = 2, int a = 7, int cs = 150, int jungle = 10) => new()
    {
        GameId = id,
        GameCreation = created,
        GameDuration = 1745,
        QueueId = queue,
        ParticipantIdentities = [new MatchParticipantIdentity { ParticipantId = 9, Player = new MatchPlayer { Puuid = Puuid } }],
        Participants =
        [
            new MatchParticipant
            {
                ParticipantId = 9,
                ChampionId = champ,
                Stats = new MatchStats { Win = win, Kills = k, Deaths = d, Assists = a, TotalMinionsKilled = cs, NeutralMinionsKilled = jungle },
            },
        ],
    };

    private void SetGames(params MatchDto[] games) =>
        _api.History = LcuResult<MatchHistory>.Success(new MatchHistory { Games = new MatchHistoryPage { Games = [.. games] } });

    [Fact]
    public async Task Load_FillsInSummoner()
    {
        var profile = (await CreateService().LoadAsync(Puuid)).Value!;

        Assert.Equal("Cammo#EUWST", profile.RiotId);
        Assert.Equal(491, profile.Level);
        Assert.Equal(3797, profile.IconId);
        Assert.Equal(111.0 / 3471, profile.XpProgress, 3);
        Assert.Empty(profile.Problems);
    }

    [Fact]
    public async Task Load_ShowsSoloAndFlexOnly_UnrankedWhenMissing()
    {
        _api.Ranked = LcuResult<RankedStats>.Success(new RankedStats
        {
            Queues =
            [
                new RankedQueueStats { QueueType = "RANKED_SOLO_5x5", Tier = "GOLD", Division = "IV", LeaguePoints = 46, Wins = 30, Losses = 34 },
                new RankedQueueStats { QueueType = "RANKED_TFT", Tier = "", Division = "NA", IsProvisional = true, ProvisionalGamesRemaining = 5 },
            ],
        });

        var ranked = (await CreateService().LoadAsync(Puuid)).Value!.Ranked;

        Assert.Equal(["Ranked Solo/Duo", "Ranked Flex"], ranked.Select(r => r.QueueName));
        Assert.Equal("Gold IV · 46 LP", ranked[0].RankText);
        Assert.Equal("30W 34L · 47%", ranked[0].RecordText);
        Assert.Equal("Unranked", ranked[1].RankText);
        Assert.Equal("", ranked[1].RecordText);
    }

    [Theory]
    [InlineData("MASTER", "NA", 120, false, 0, "Master · 120 LP")]
    [InlineData("", "NA", 0, true, 5, "Unranked")]
    [InlineData("NONE", "NA", 0, false, 0, "Unranked")]
    [InlineData("SILVER", "I", 20, false, 0, "Silver I · 20 LP")]
    public void RankText(string tier, string division, int lp, bool provisional, int remaining, string expected) =>
        Assert.Equal(expected, new RankedEntry("Q", tier, division, lp, 0, 0, provisional, remaining).RankText);

    [Fact]
    public async Task Load_TopMasteryByPoints()
    {
        _api.Mastery = LcuResult<List<ChampionMasteryDto>>.Success(Enumerable.Range(1, 10)
            .Select(i => new ChampionMasteryDto { ChampionId = i, ChampionLevel = i, ChampionPoints = i * 1000 }).ToList());

        var profile = (await CreateService().LoadAsync(Puuid)).Value!;

        Assert.Equal([10, 9, 8, 7, 6, 5], profile.TopMastery.Select(m => m.ChampionId));
        Assert.Equal(55_000, profile.TotalMasteryPoints);
    }

    [Fact]
    public async Task Load_SummarisesGamesNewestFirst()
    {
        SetGames(
            Game(1, 51, win: false, created: 1_000_000, k: 1, d: 0, a: 3),
            Game(2, 53, win: true, created: 2_000_000, cs: 150, jungle: 10));

        var profile = (await CreateService().LoadAsync(Puuid)).Value!;

        Assert.Equal([2L, 1L], profile.RecentGames.Select(g => g.GameId));
        var newest = profile.RecentGames[0];
        Assert.Equal((53, true, 160, "Ranked Solo/Duo"), (newest.ChampionId, newest.Win, newest.CreepScore, newest.QueueName));
        Assert.Equal(TimeSpan.FromSeconds(1745), newest.Duration);
        Assert.Equal("6.00", newest.KdaRatio);
        Assert.Equal("Perfect", profile.RecentGames[1].KdaRatio);
        Assert.Equal("1W 1L · 50%", profile.RecentRecordText);
    }

    [Fact]
    public async Task Load_NamesQueuesWeDontList_AndCachesThem()
    {
        _api.QueuesById[3100] = new QueueDto { Name = "SR Blind Pick Custom", Description = "SR Blind Pick Custom", Category = "Custom", GameMode = "CLASSIC" };
        _api.QueuesById[3140] = new QueueDto { Name = "Multiplayer Practice Tool Custom", Category = "Custom", GameMode = "PRACTICETOOL" };
        _api.QueuesById[1700] = new QueueDto { Name = "Arena", Description = "Arena", Category = "PvP", GameMode = "CHERRY" };
        SetGames(Game(1, 1, true, 3100, 3), Game(2, 1, true, 3140, 2), Game(3, 1, true, 1700, 1), Game(4, 1, true, 3100, 0));
        var service = CreateService();

        var games = (await service.LoadAsync(Puuid)).Value!.RecentGames;
        await service.LoadAsync(Puuid);

        Assert.Equal(["Custom", "Practice Tool", "Arena", "Custom"], games.Select(g => g.QueueName));
        Assert.Equal(3, _api.QueueCalls);
    }

    [Fact]
    public async Task Load_SectionFails_RestStillShows()
    {
        _api.Mastery = new LcuError(LcuErrorKind.Timeout, "slow");
        SetGames(Game(1, 51, true));

        var profile = (await CreateService().LoadAsync(Puuid)).Value!;

        Assert.Single(profile.RecentGames);
        Assert.Empty(profile.TopMastery);
        Assert.Contains("champion mastery", Assert.Single(profile.Problems));
    }

    [Fact]
    public async Task Load_UnknownPlayer_Fails()
    {
        var result = await CreateService().LoadAsync("nobody");

        Assert.False(result.IsSuccess);
    }
}
