using LeagueCompanion.Core.GameData;
using LeagueCompanion.Core.Profile;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;

namespace LeagueCompanion.Tests.Core;

/// <summary>Full games and history summaries. Shapes follow game 8040349041 from a live client.</summary>
public class MatchHistoryTests
{
    private const string Me = "me-puuid";

    private readonly FakeSummonerApi _summoners = new();
    private readonly FakeProfileApi _api = new();

    private ProfileService CreateService() => new(_summoners, _api, NullLogger<ProfileService>.Instance);

    private static MatchStats Stats(bool win, int k = 1, int d = 1, int a = 1, int damage = 1000, int item0 = 0) => new()
    {
        Win = win, Kills = k, Deaths = d, Assists = a, TotalDamageDealtToChampions = damage, GoldEarned = 10389,
        TotalMinionsKilled = 150, NeutralMinionsKilled = 4, VisionScore = 13, ChampLevel = 14,
        Item0 = item0, Item6 = 3340, Perk0 = 8437, PerkPrimaryStyle = 8400, PerkSubStyle = 8000,
    };

    /// <summary>Ten players: participant ids 1–5 on blue (100), 6–10 on red (200). I'm participant 7.</summary>
    private static MatchDto FullGame(bool blueWins = false) => new()
    {
        GameId = 8040349041,
        GameCreation = 1_794_168_261_187,
        GameDuration = 1745,
        QueueId = 400,
        ParticipantIdentities = Enumerable.Range(1, 10).Select(i => new MatchParticipantIdentity
        {
            ParticipantId = i,
            Player = new MatchPlayer { Puuid = i == 7 ? Me : $"p{i}", GameName = i == 7 ? "Cammo" : $"Player{i}", TagLine = "EUW" },
        }).ToList(),
        Participants = Enumerable.Range(1, 10).Select(i => new MatchParticipant
        {
            ParticipantId = i,
            ChampionId = i,
            TeamId = i <= 5 ? 100 : 200,
            Spell1Id = 4,
            Spell2Id = 14,
            Stats = Stats(win: (i <= 5) == blueWins, k: i, damage: i * 1000, item0: i == 7 ? 3068 : 0),
        }).ToList(),
        Teams =
        [
            new MatchTeam
            {
                TeamId = 100, Win = blueWins ? "Win" : "Fail", TowerKills = 4, DragonKills = 2,
                Bans = [new MatchBan { ChampionId = 23, PickTurn = 2 }, new MatchBan { ChampionId = 35, PickTurn = 1 }],
            },
            new MatchTeam
            {
                TeamId = 200, Win = blueWins ? "Fail" : "Win", TowerKills = 9, BaronKills = 1, HordeKills = 3,
                Bans = [new MatchBan { ChampionId = -1, PickTurn = 6 }],
            },
        ],
    };

    [Fact]
    public async Task LoadGame_PutsMyTeamFirstAndMarksMe()
    {
        _api.FullGames[8040349041] = FullGame(blueWins: false);

        var game = (await CreateService().LoadGameAsync(8040349041, Me)).Value!;

        Assert.Equal("Normal Draft", game.QueueName);
        Assert.Equal([200, 100], game.Teams.Select(t => t.TeamId));
        var mine = game.Teams[0];
        Assert.True(mine.Win);
        Assert.Equal(5, mine.Players.Count);
        var me = Assert.Single(mine.Players, p => p.IsFocus);
        Assert.Equal("Cammo#EUW", me.RiotId);
        Assert.Equal(3068, me.Stats.Items[0]);
    }

    [Fact]
    public async Task LoadGame_TeamTotalsObjectivesAndBans()
    {
        _api.FullGames[8040349041] = FullGame(blueWins: true);

        var game = (await CreateService().LoadGameAsync(8040349041, Me)).Value!;

        var blue = game.Teams.Single(t => t.TeamId == 100);
        Assert.True(blue.Win);
        Assert.Equal(1 + 2 + 3 + 4 + 5, blue.Kills);
        Assert.Equal((4, 2), (blue.Towers, blue.Dragons));
        Assert.Equal([35, 23], blue.Bans); // by pick turn

        var red = game.Teams.Single(t => t.TeamId == 200);
        Assert.Equal((9, 1, (int?)3), (red.Towers, red.Barons, red.Voidgrubs));
        Assert.Empty(red.Bans); // -1 is "no ban"
        Assert.Equal(10_000, game.MaxDamage);
    }

    [Fact]
    public async Task LoadGame_StatsColumnsFollowTheScoreboard_AndTimelineIsOptional()
    {
        _api.FullGames[8040349041] = FullGame(blueWins: false);

        var game = (await CreateService().LoadGameAsync(8040349041, Me)).Value!;

        // My team (red, participants 6–10) first, so kills read 6..10 then 1..5.
        Assert.Equal([6.0, 7, 8, 9, 10, 1, 2, 3, 4, 5], game.Stats.Single(r => r.Name == "Kills").Values);
        Assert.Null(game.Timeline);
        Assert.NotNull(game.TimelineProblem);
    }

    [Fact]
    public async Task LoadGame_WithTimeline()
    {
        _api.FullGames[8040349041] = FullGame();
        _api.Timelines[8040349041] = new MatchTimeline
        {
            Frames = [new TimelineFrame { Timestamp = 0 }, new TimelineFrame { Timestamp = 60_000 }],
        };

        var game = (await CreateService().LoadGameAsync(8040349041, Me)).Value!;

        Assert.Equal([0.0, 1.0], game.Timeline!.Minutes);
        Assert.Equal(10, game.Timeline.ByParticipant.Count);
        Assert.Null(game.TimelineProblem);
    }

    [Fact]
    public async Task LoadGame_Fails_ReturnsError()
    {
        Assert.False((await CreateService().LoadGameAsync(1, Me)).IsSuccess);
    }

    [Fact]
    public void PlayerStats_FromMatch()
    {
        var stats = PlayerStats.From(
            new MatchParticipant { ChampionId = 51, Spell1Id = 4, Spell2Id = 7 },
            Stats(win: true, k: 4, d: 5, a: 8, item0: 3031));

        Assert.Equal((51, 14, 4L, 7L, 8437, 8000), (stats.ChampionId, stats.ChampLevel, stats.Spell1Id, stats.Spell2Id, stats.KeystoneId, stats.SubStyleId));
        Assert.Equal(154, stats.CreepScore);
        Assert.Equal([3031, 0, 0, 0, 0, 0, 3340], stats.Items);
        Assert.Equal("2.40", stats.KdaRatio);
    }

    private static GameSummary Summary(int champ, bool win, int k, int d, int a) => new(
        champ, win, PlayerStats.From(new MatchParticipant { ChampionId = champ }, Stats(win, k, d, a)),
        TimeSpan.FromMinutes(30), DateTimeOffset.UnixEpoch, 420, "Ranked Solo/Duo");

    [Fact]
    public void HistorySummary_AveragesAndTopChampions()
    {
        var summary = HistorySummary.From(
        [
            Summary(51, true, 10, 2, 5),
            Summary(51, false, 2, 6, 3),
            Summary(81, true, 6, 1, 10),
            Summary(53, false, 0, 4, 12),
            Summary(81, true, 3, 3, 3),
            Summary(22, true, 3, 2, 1),
        ]);

        Assert.Equal("4W 2L · 67%", summary.RecordText);
        Assert.Equal("4.0 / 3.0 / 5.7", summary.AverageKdaText);
        Assert.Equal("3.22", summary.KdaRatio);
        // Most games first; ties broken by wins.
        Assert.Equal([81, 51, 22], summary.TopChampions.Select(c => c.ChampionId));
        Assert.Equal("2W 0L · 100%", summary.TopChampions[0].RecordText);
    }

    [Fact]
    public void HistorySummary_NoGames_IsEmpty()
    {
        var summary = HistorySummary.From([]);

        Assert.Equal("", summary.RecordText);
        Assert.Empty(summary.TopChampions);
    }

    [Fact]
    public async Task GameData_LoadsItemsAndRunesWithTrees()
    {
        var api = new FakeGameDataApi
        {
            Items = [new ItemData { Id = 1001, Name = "Boots", IconPath = "/boots.png" }, new ItemData { Id = 0, Name = "nothing" }],
            Perks = [new PerkData { Id = 8437, Name = "Grasp of the Undying", IconPath = "/grasp.png" }],
            PerkStyleList = [new PerkData { Id = 8400, Name = "Resolve", IconPath = "/resolve.png" }],
        };
        using var service = new GameDataService(new FakeConnection(), api, NullLogger<GameDataService>.Instance);

        await service.RefreshAsync();

        Assert.Equal("Boots", Assert.Single(service.ItemsById).Value.Name);
        Assert.Equal(["Grasp of the Undying", "Resolve"], service.PerksById.Values.Select(p => p.Name).Order());
    }
}
