using System.Text.Json;
using LeagueCompanion.Core.Gameflow;
using LeagueCompanion.Core.PostGame;
using LeagueCompanion.Core.Profile;
using LeagueCompanion.Core.Summoner;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Lcu.Endpoints;
using LeagueCompanion.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace LeagueCompanion.Tests.Core;

internal sealed class FakeEndOfGameApi : IEndOfGameApi
{
    public LcuResult<EogStatsBlock> StatsBlock { get; set; } = new LcuError(LcuErrorKind.HttpError, "Not found", 404);

    public LcuResult<HonorBallot> Ballot { get; set; } = LcuResult<HonorBallot>.Success(new HonorBallot());

    public List<(long GameId, string Puuid)> Honors { get; } = [];

    public int PlayAgainCalls { get; private set; }

    public LcuResult<LpChangeNotification> LpChange { get; set; } = new LcuError(LcuErrorKind.InvalidResponse, "The response was empty.");

    public int LpChangeCalls { get; private set; }

    public event Action<EogStatsBlock?>? StatsBlockChanged;

    public event Action<ChampionMasteryUpdate?>? MasteryUpdateChanged;

    public event Action<LpChangeNotification?>? LpChangeChanged;

    public Task<LcuResult<LpChangeNotification>> GetLpChangeAsync(CancellationToken ct = default)
    {
        LpChangeCalls++;
        return Task.FromResult(LpChange);
    }

    public void PushLpChange(LpChangeNotification? change) => LpChangeChanged?.Invoke(change);

    public Task<LcuResult<EogStatsBlock>> GetStatsBlockAsync(CancellationToken ct = default) => Task.FromResult(StatsBlock);

    public Task<LcuResult<ChampionMasteryUpdate>> GetMasteryUpdateAsync(CancellationToken ct = default) =>
        Task.FromResult<LcuResult<ChampionMasteryUpdate>>(new LcuError(LcuErrorKind.HttpError, "Not found", 404));

    public Task<LcuResult<HonorBallot>> GetBallotAsync(CancellationToken ct = default) => Task.FromResult(Ballot);

    public Task<LcuResult> HonorAsync(long gameId, string puuid, long summonerId, CancellationToken ct = default)
    {
        Honors.Add((gameId, puuid));
        return Task.FromResult(LcuResult.Success());
    }

    public List<(long GameId, string Puuid, IReadOnlyList<string> Categories)> Reports { get; } = [];

    public Task<LcuResult> ReportAsync(
        long gameId, string puuid, long summonerId, IReadOnlyList<string> categories, string comment,
        CancellationToken ct = default)
    {
        Reports.Add((gameId, puuid, categories));
        return Task.FromResult(LcuResult.Success());
    }

    public Task<LcuResult> PlayAgainAsync(CancellationToken ct = default)
    {
        PlayAgainCalls++;
        return Task.FromResult(LcuResult.Success());
    }

    public Task<LcuResult> DismissAsync(CancellationToken ct = default) => Task.FromResult(LcuResult.Success());

    public void PushStatsBlock(EogStatsBlock? block) => StatsBlockChanged?.Invoke(block);

    public void PushMastery(ChampionMasteryUpdate? update) => MasteryUpdateChanged?.Invoke(update);
}

/// <summary>Shapes follow the end-of-game stats block of game 8040053768 (ARAM: Mayhem) from a live capture.</summary>
public class PostGameServiceTests
{
    private const string Me = "bbea4805-me";
    private const long GameId = 8040053768;

    private readonly FakeConnection _connection = new();
    private readonly FakeGameflowApi _gameflowApi = new();
    private readonly FakeEndOfGameApi _api = new();
    private readonly FakeProfileApi _profileApi = new();
    private readonly FakeSummonerApi _summonerApi = new();
    private readonly FakeTimeProvider _time = new();

    private PostGameService CreateService(out GameflowService gameflow)
    {
        gameflow = new GameflowService(_connection, _gameflowApi, NullLogger<GameflowService>.Instance);
        var summoner = new SummonerService(_connection, _summonerApi, NullLogger<SummonerService>.Instance);
        _summonerApi.PushCurrentSummoner(new SummonerProfile { Puuid = Me, GameName = "Cammo" });
        var profiles = new ProfileService(_summonerApi, _profileApi, NullLogger<ProfileService>.Instance);
        return new PostGameService(_connection, _api, gameflow, profiles, summoner, _time, NullLogger<PostGameService>.Instance);
    }

    /// <summary>
    /// A player's stats exactly as the client sends them: UPPER_SNAKE keys plus camelCase copies, flags as
    /// numbers, no camelCase "win", and "magicDamageTaken" rather than match history's "magicalDamageTaken".
    /// </summary>
    private static string PlayerStatsJson(int kills, bool win) => $$"""
        {
          "ASSISTS": 21, "assists": 21,
          "CHAMPIONS_KILLED": {{kills}}, "kills": {{kills}},
          "NUM_DEATHS": 10, "deaths": 10,
          "WIN": {{(win ? "1" : "null")}},
          "LOSE": null,
          "GOLD_EARNED": 18397, "goldEarned": 18397,
          "TOTAL_DAMAGE_DEALT_TO_CHAMPIONS": 55262, "totalDamageDealtToChampions": 55262,
          "physicalDamageDealtToChampions": 50000, "magicDamageDealtToChampions": 5000, "trueDamageDealtToChampions": 262,
          "totalMinionsKilled": 53, "neutralMinionsKilled": 0, "champLevel": 18, "visionScore": 0,
          "dragonKills": 0, "turretKills": 1, "firstBloodKill": 1, "firstTowerKill": 0, "timeCCingOthers": 12,
          "magicDamageTaken": 4321, "MAGIC_DAMAGE_TAKEN": 4321, "totalEnemyJungleMinionsKilled": 3,
          "PERK0": 8008, "PERK_PRIMARY_STYLE": 8000, "PERK_SUB_STYLE": 8200
        }
        """;

    private static EogStatsBlock Block(bool iWon = true, bool ranked = false)
    {
        string Player(int index, int team, bool local) => $$"""
            {
              "puuid": "{{(local ? Me : $"p{index}")}}", "riotIdGameName": "{{(local ? "Cammo" : $"Player{index}")}}", "riotIdTagLine": "EUW",
              "championId": {{index}}, "spell1Id": 32, "spell2Id": 4, "isLocalPlayer": {{(local ? "true" : "false")}},
              "items": [6676, 3006, 6696, 3031, 3036, 3072, 220013],
              "stats": {{PlayerStatsJson(index, team == 100 == iWon)}}
            }
            """;
        string Team(int teamId, bool mine, int first) => $$"""
            {
              "teamId": {{teamId}}, "isPlayerTeam": {{(mine ? "true" : "false")}}, "isWinningTeam": {{(teamId == 100 == iWon ? "true" : "false")}},
              "players": [{{string.Join(",", Enumerable.Range(first, 5).Select(i => Player(i, teamId, mine && i == first)))}}],
              "stats": { "turretKills": 7, "inhibitorKills": 2, "dragonKills": 0, "baronKills": 0, "TURRETS_KILLED": 7 }
            }
            """;

        // Red listed first, so ordering by "my team first" is actually exercised.
        var json = $$"""
            {
              "gameId": {{GameId}}, "gameLength": 978, "gameMode": "KIWI", "queueType": "KIWI", "ranked": {{(ranked ? "true" : "false")}},
              "experienceEarned": 164, "experienceTotal": 1856, "nextLevelXp": 3360, "currentLevel": 490, "leveledUp": false,
              "teams": [{{Team(200, false, 6)}}, {{Team(100, true, 1)}}]
            }
            """;
        return JsonSerializer.Deserialize<EogStatsBlock>(json, LcuJson.Options)!;
    }

    [Fact]
    public void EogStats_ReadsTheCamelCaseHalf_DespiteCaseCollisions()
    {
        var block = Block();
        var stats = EogStats.ToMatchStats(block.Teams![1].Players![0].Stats);

        Assert.Equal((1, 10, 21), (stats.Kills, stats.Deaths, stats.Assists));
        Assert.Equal((18397, 55262, 53, 18), (stats.GoldEarned, stats.TotalDamageDealtToChampions, stats.TotalMinionsKilled, stats.ChampLevel));
        Assert.Equal((8008, 8200), (stats.Perk0, stats.PerkSubStyle));
        Assert.Equal((4321, 3), (stats.MagicalDamageTaken, stats.NeutralMinionsKilledEnemyJungle));
        Assert.True(stats.FirstBloodKill); // sent as 1
    }

    [Fact]
    public void ToGame_MyTeamFirst_WithItemsRunesAndObjectives()
    {
        var game = PostGameService.ToGame(Block(iWon: true), Me);

        Assert.Equal("ARAM: Mayhem", game.QueueName);
        Assert.Equal([100, 200], game.Teams.Select(t => t.TeamId));
        var mine = game.Teams[0];
        Assert.True(mine.Win);
        Assert.Equal((7, 2, (int?)null), (mine.Towers, mine.Inhibitors, mine.Voidgrubs));

        var me = Assert.Single(mine.Players, p => p.IsFocus);
        Assert.Equal("Cammo#EUW", me.RiotId);
        Assert.Equal(1, game.Stats.Single(r => r.Name == "First blood").Values[0]);
        Assert.Equal([6676, 3006, 6696, 3031, 3036, 3072, 220013], me.Stats.Items);
        Assert.Equal((8008, 8200, 32L), (me.Stats.KeystoneId, me.Stats.SubStyleId, me.Stats.Spell1Id));
        Assert.Equal((50000, 5000, 262), (me.Totals.PhysicalDealt, me.Totals.MagicDealt, me.Totals.TrueDealt));

        Assert.Null(game.Timeline);
        Assert.Equal(10, game.Stats.Single(r => r.Name == "Kills").Values.Count);
        Assert.Equal(10, game.Players.Select(p => p.ParticipantId).Distinct().Count());
    }

    [Theory]
    [InlineData("RANKED_SOLO_5x5", "CLASSIC", "Ranked Solo/Duo")]
    [InlineData("NORMAL", "CLASSIC", "Summoner's Rift")]
    [InlineData("ARAM_UNRANKED_5x5", "ARAM", "ARAM")]
    [InlineData("SOMETHING", "NEW_MODE", "New_Mode")]
    public void ModeName(string queueType, string gameMode, string expected) =>
        Assert.Equal(expected, PostGameService.ModeName(new EogStatsBlock { QueueType = queueType, GameMode = gameMode }));

    [Fact]
    public void StatsBlock_GivesSummaryAndScoreboard_ThenTheFullGameReplacesIt()
    {
        using var service = CreateService(out _);

        _api.PushStatsBlock(Block(iWon: true));

        var summary = service.Summary!;
        Assert.Equal((GameId, true, 164, 490), (summary.GameId, summary.Win, summary.XpEarned, summary.Level));
        Assert.Equal(1856.0 / 3360, summary.LevelProgress, 3);
        Assert.False(service.HasFullGame);
        Assert.Null(service.Game!.Timeline);

        // Match history doesn't have the game yet; the service keeps asking.
        _profileApi.FullGames[GameId] = new MatchDto
        {
            GameId = GameId,
            QueueId = 2400,
            ParticipantIdentities = [new MatchParticipantIdentity { ParticipantId = 1, Player = new MatchPlayer { Puuid = Me, GameName = "Cammo" } }],
            Participants = [new MatchParticipant { ParticipantId = 1, TeamId = 100, Stats = new MatchStats { Win = true } }],
            Teams = [new MatchTeam { TeamId = 100, Win = "Win" }],
        };
        _time.Advance(PostGameService.FullGameRetryDelay);

        Assert.True(SpinUntil(() => service.HasFullGame));
        Assert.Equal("ARAM: Mayhem", service.Game!.QueueName);
    }

    [Fact]
    public void FullGame_GivesUpAfterTheRetryWindow()
    {
        using var service = CreateService(out _);
        _api.PushStatsBlock(Block());

        for (var waited = TimeSpan.Zero; waited <= PostGameService.FullGameRetryWindow; waited += PostGameService.FullGameRetryDelay)
            _time.Advance(PostGameService.FullGameRetryDelay);

        Assert.False(service.HasFullGame);
        Assert.NotNull(service.Game); // the end-of-game scoreboard stays
    }

    [Fact]
    public async Task Honor_PollsTheBallotDuringPreEndOfGame_ThenHonors()
    {
        using var service = CreateService(out _);
        _api.PushStatsBlock(Block());
        _api.Ballot = LcuResult<HonorBallot>.Success(new HonorBallot
        {
            GameId = GameId,
            EligibleAllies = [new HonorEligiblePlayer { Puuid = "p2", ChampionId = 2, ChampionName = "Ally" }],
        });

        _gameflowApi.PushPhase("PreEndOfGame");

        Assert.True(SpinUntil(() => service.Honor == HonorState.Voting));
        var ally = Assert.Single(service.HonorCandidates);

        Assert.True((await service.HonorAsync(ally)).IsSuccess);
        Assert.Equal([(GameId, "p2")], _api.Honors);
        Assert.Equal(HonorState.Honored, service.Honor);
        Assert.Equal("p2", service.HonoredPuuid);
    }

    [Fact]
    public void Honor_VoteEndsWhenTheClientMovesOn()
    {
        using var service = CreateService(out _);
        _api.PushStatsBlock(Block());
        _api.Ballot = LcuResult<HonorBallot>.Success(new HonorBallot
        {
            GameId = GameId,
            EligibleAllies = [new HonorEligiblePlayer { Puuid = "p2", ChampionId = 2 }],
        });
        _gameflowApi.PushPhase("PreEndOfGame");
        Assert.True(SpinUntil(() => service.Honor == HonorState.Voting));

        _gameflowApi.PushPhase("EndOfGame");

        Assert.Equal(HonorState.None, service.Honor);
        Assert.NotNull(service.Summary); // still on the post-game screen
    }

    [Fact]
    public void Honor_NobodyToHonor_StaysHidden()
    {
        using var service = CreateService(out _);

        _gameflowApi.PushPhase("PreEndOfGame");

        Assert.Equal(HonorState.None, service.Honor);
    }

    [Fact]
    public void LeavingThePostGame_ClearsEverything()
    {
        using var service = CreateService(out _);
        _gameflowApi.PushPhase("EndOfGame");
        _api.PushStatsBlock(Block());
        _api.PushMastery(new ChampionMasteryUpdate { ChampionId = 21, PointsGained = 1013, Grade = "S", Level = 5 });
        Assert.Equal(1013, service.Mastery!.PointsGained);

        _gameflowApi.PushPhase("Lobby");

        Assert.Null(service.Summary);
        Assert.Null(service.Game);
        Assert.Null(service.Mastery);
    }

    [Fact]
    public void LpChange_ShowsForThisGameOnly_WhicheverArrivesFirst()
    {
        using var service = CreateService(out _);

        // A result for an older game is never shown.
        _api.PushLpChange(new LpChangeNotification { GameId = 1, LeaguePointsDelta = 99 });
        _api.PushStatsBlock(Block(ranked: true));
        Assert.Null(service.Ranked);

        _api.PushLpChange(new LpChangeNotification
        {
            GameId = GameId, QueueType = "RANKED_SOLO_5x5", Tier = "GOLD", Division = "III", LeaguePoints = 7,
            LeaguePointsDelta = 21, ChangeReason = "PROMOTED",
        });

        var ranked = service.Ranked!;
        Assert.Equal(("Ranked Solo/Duo", "Gold III · 7 LP", "+21 LP", "Promoted!"), (ranked.QueueName, ranked.RankText, ranked.DeltaText, ranked.Reason));
        Assert.True(ranked.Gained);
    }

    [Fact]
    public void LpChange_ArrivingBeforeTheStats_StillMatches()
    {
        using var service = CreateService(out _);
        _api.PushLpChange(new LpChangeNotification { GameId = GameId, QueueType = "RANKED_FLEX_SR", Tier = "SILVER", Division = "I", LeaguePoints = 2, LeaguePointsDelta = -18 });

        _api.PushStatsBlock(Block(ranked: true));

        Assert.Equal(("Ranked Flex", "-18 LP", false), (service.Ranked!.QueueName, service.Ranked.DeltaText, service.Ranked.Gained));
    }

    [Fact]
    public void LpChange_IsOnlyAskedForAfterRankedGames()
    {
        using var service = CreateService(out _);

        _api.PushStatsBlock(Block(ranked: false));
        Assert.Equal(0, _api.LpChangeCalls);

        _api.LpChange = LcuResult<LpChangeNotification>.Success(new LpChangeNotification { GameId = GameId + 1, LeaguePointsDelta = 15 });
        _api.PushStatsBlock(Block(ranked: true) with { GameId = GameId + 1 });
        Assert.True(SpinUntil(() => service.Ranked is not null));
        Assert.Equal(1, _api.LpChangeCalls);
    }

    [Fact]
    public async Task PlayAgain_CallsTheClient()
    {
        using var service = CreateService(out _);

        Assert.True((await service.PlayAgainAsync()).IsSuccess);
        Assert.Equal(1, _api.PlayAgainCalls);
    }

    // Retries and polling run as background tasks after the fake clock moves; give them a moment.
    private static bool SpinUntil(Func<bool> condition) => SpinWait.SpinUntil(condition, TimeSpan.FromSeconds(2));
}
