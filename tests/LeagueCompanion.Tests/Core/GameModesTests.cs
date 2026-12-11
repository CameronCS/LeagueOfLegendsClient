using LeagueCompanion.Core.GameModes;
using LeagueCompanion.Core.Lobby;
using LeagueCompanion.Lcu.Dtos;

namespace LeagueCompanion.Tests.Core;

/// <summary>Queue values copied from /lol-game-queues/v1/queues on a live EUW client (2026-11-09).</summary>
public class GameModesTests
{
    private static GameQueue Q(int id, string category, string group, int priority, string gameMode, string description,
        int mapId = 11, string? name = null, bool ranked = false, bool visible = true, string availability = "Available",
        int minLevel = 0, int[]? premade = null, int gtc = 18, bool limited = false, int perTeam = 5) => new()
    {
        Id = id,
        Name = name ?? description,
        Description = description,
        GameSelectCategory = category,
        GameSelectModeGroup = group,
        GameSelectPriority = priority,
        GameMode = gameMode,
        MapId = mapId,
        IsRanked = ranked,
        IsVisible = visible,
        QueueAvailability = availability,
        MinLevel = minLevel,
        AllowablePremadeSizes = [.. premade ?? [0, 1, 2, 3, 4, 5]],
        GameTypeConfig = new GameTypeConfigRef { Id = gtc },
        IsLimitedTimeQueue = limited,
        NumPlayersPerTeam = perTeam,
    };

    private static readonly List<GameQueue> LiveQueues =
    [
        Q(400, "kPvP", "kSummonersRift", 30, "CLASSIC", "Draft Pick", name: "Normal", minLevel: 10),
        Q(420, "kPvP", "kSummonersRift", 20, "CLASSIC", "Ranked Solo/Duo", ranked: true, minLevel: 30, premade: [0, 1, 2]),
        Q(440, "kPvP", "kSummonersRift", 10, "CLASSIC", "Ranked Flex", ranked: true, minLevel: 30, premade: [1, 2, 3, 5]),
        Q(480, "kPvP", "kSummonersRift", 40, "SWIFTPLAY", "Swiftplay", minLevel: 3),
        Q(450, "kPvP", "kARAM", 40, "ARAM", "ARAM", mapId: 12, minLevel: 3),
        Q(2400, "kPvP", "kARAM", 40, "KIWI", "ARAM: Mayhem", mapId: 12, minLevel: 3),
        Q(1750, "kPvP", "kAlternativeLeagueGameModes", 0, "CHERRY", "Arena 3x6", mapId: 30),
        Q(4310, "kPvP", "kJade", 40, "JADE", "Classic 5v5", mapId: 453, name: "", ranked: true, minLevel: 3),
        Q(6110, "kPvP", "kTeamfightTactics", 0, "TFT", "Set 17 (Normal)", mapId: 22, limited: true),
        Q(870, "kVersusAI", "kSummonersRift", 70, "SWIFTPLAY", "Intro"),
        Q(880, "kVersusAI", "kSummonersRift", 60, "SWIFTPLAY", "Beginner"),
        Q(890, "kVersusAI", "kSummonersRift", 50, "SWIFTPLAY", "Intermediate"),
        Q(3140, "kTraining", "kAlternativeLeagueGameModes", 0, "PRACTICETOOL", "Multiplayer Practice Tool Custom", gtc: 19),
        Q(3100, "CreateCustom", "kAlternativeLeagueGameModes", 0, "CLASSIC", "SR Blind Pick Custom", gtc: 19),
        Q(3110, "CreateCustom", "kAlternativeLeagueGameModes", 0, "CLASSIC", "SR Draft Pick Custom", gtc: 18),
        Q(3120, "CreateCustom", "kAlternativeLeagueGameModes", 0, "CLASSIC", "SR All Random", gtc: 21),
        Q(3130, "CreateCustom", "kAlternativeLeagueGameModes", 0, "CLASSIC", "SR Tournament Draft", gtc: 6),
        Q(3200, "CreateCustom", "kAlternativeLeagueGameModes", 0, "ARAM", "Howling Abyss Blind Custom", mapId: 12, gtc: 19),
        Q(3270, "CreateCustom", "kAlternativeLeagueGameModes", 0, "KIWI", "ARAM: Mayhem", mapId: 12, gtc: 19),
        // Not offered: hidden (Clash) and disabled queues.
        Q(700, "kPvP", "kSummonersRift", 0, "CLASSIC", "Clash", ranked: true, visible: false),
        Q(900, "kPvP", "kAlternativeLeagueGameModes", 0, "URF", "ARURF", availability: "PlatformDisabled"),
    ];

    private static (IReadOnlyList<ModeTile> Tiles, IReadOnlyList<CustomMode> Custom, CustomMode? Practice) Build()
    {
        var open = LiveQueues.Where(q => q.QueueAvailability == "Available" && q.IsVisible).ToList();
        var (custom, practice) = GameModesService.BuildCustom(open);
        return (GameModesService.BuildTiles(open), custom, practice);
    }

    [Fact]
    public void Tiles_FollowTheClientsGrouping()
    {
        var (tiles, _, _) = Build();

        Assert.Equal(
            [
                (PlayCategory.PvP, "Summoner's Rift"), (PlayCategory.PvP, "ARAM"), (PlayCategory.PvP, "Arena"),
                (PlayCategory.PvP, "Classic Rift"), (PlayCategory.PvP, "Teamfight Tactics"), (PlayCategory.CoopVsAi, "Summoner's Rift"),
            ],
            tiles.Select(t => (t.Category, t.Name)));
    }

    [Fact]
    public void Queues_AreOrderedLikeTheClient_HighestPriorityFirst()
    {
        var (tiles, _, _) = Build();

        Assert.Equal(["Swiftplay", "Draft Pick", "Ranked Solo/Duo", "Ranked Flex"], tiles[0].Queues.Select(q => q.Name));
        Assert.Equal(["Intro", "Beginner", "Intermediate"], tiles.Single(t => t.Category == PlayCategory.CoopVsAi).Queues.Select(q => q.Name));
        Assert.True(tiles.Single(t => t.Name == "Teamfight Tactics").IsLimitedTime);
    }

    [Fact]
    public void HiddenAndDisabledQueues_AreLeftOut()
    {
        var (tiles, _, _) = Build();

        var ids = tiles.SelectMany(t => t.Queues).Select(q => q.Id).ToList();
        Assert.DoesNotContain(700, ids);
        Assert.DoesNotContain(900, ids);
        Assert.DoesNotContain(3140, ids); // training lives on its own tab
    }

    [Fact]
    public void CustomModes_GroupedByMap_WithPickTypes()
    {
        var (_, custom, practice) = Build();

        Assert.Equal(["Summoner's Rift", "ARAM: Mayhem", "Howling Abyss (ARAM)"], custom.Select(m => m.Name));
        var rift = custom[0];
        Assert.Equal((11, "CLASSIC", 5), (rift.MapId, rift.GameMode, rift.MaxTeamSize));
        Assert.Equal([(3100, 19, "Blind Pick"), (3110, 18, "Draft Pick"), (3120, 21, "All Random"), (3130, 6, "Tournament Draft")],
            rift.PickTypes.Select(p => (p.QueueId, p.GameTypeConfigId, p.Name)));

        Assert.NotNull(practice);
        Assert.Equal(("PRACTICETOOL", 11, 3140), (practice.GameMode, practice.MapId, practice.PickTypes[0].QueueId));
    }

    [Theory]
    [InlineData(420, 25, 1, "Requires level 30")]
    [InlineData(420, 491, 2, null)]
    [InlineData(420, 491, 3, "Parties of up to 2 only")]
    [InlineData(440, 491, 4, "Not available for a party of 4")]
    [InlineData(440, 491, 5, null)]
    [InlineData(400, 491, 1, null)]
    [InlineData(400, 0, 1, null)] // level not known yet: don't lock anything
    public void Blocker_LevelAndPartySize(int queueId, int level, int partySize, string? expected)
    {
        var (tiles, _, _) = Build();
        var queue = tiles.SelectMany(t => t.Queues).First(q => q.Id == queueId);

        Assert.Equal(expected, GameModesService.Blocker(queue, level, partySize));
    }

    [Fact]
    public void DisplayName_UsesTheDescription()
    {
        Assert.Equal("Draft Pick", GameModesService.DisplayName(LiveQueues[0]));
    }

    [Fact]
    public void CustomGames_RowsAndFilter()
    {
        var rows = CustomGamesService.ToRows(
        [
            new CustomGameListing { PartyId = "a", LobbyName = "Spiel von LowLevClapper", OwnerDisplayName = "LowLevClapper #EUW", MapId = 11, FilledPlayerSlots = 2, MaxPlayerSlots = 10 },
            new CustomGameListing { PartyId = "b", LobbyName = "  1v1 mid  ", OwnerDisplayName = "Someone", MapId = 12, FilledPlayerSlots = 2, MaxPlayerSlots = 2 },
            new CustomGameListing { PartyId = "c", LobbyName = "private", MapId = 11, FilledPlayerSlots = 1, MaxPlayerSlots = 10, HasPassword = true },
            new CustomGameListing { PartyId = null, LobbyName = "broken" },
        ]);

        Assert.Equal(3, rows.Count);
        Assert.Equal(("1v1 mid", "Howling Abyss", "2/2", true), (rows[1].Name, rows[1].MapName, rows[1].PlayersText, rows[1].IsFull));

        Assert.Equal(["a", "c"], CustomGamesService.Filter(rows, null, hidePassworded: false, hideFull: true).Select(r => r.PartyId));
        Assert.Equal(["a"], CustomGamesService.Filter(rows, null, hidePassworded: true, hideFull: true).Select(r => r.PartyId));
        Assert.Equal(["a"], CustomGamesService.Filter(rows, "lowlev", false, false).Select(r => r.PartyId));
    }

    [Fact]
    public void CustomLobby_TeamsWithBots()
    {
        var dto = new Lobby
        {
            LocalMember = new LobbyMember { Puuid = "me", IsLeader = true },
            Members = [new LobbyMember { Puuid = "me", IsLeader = true, TeamId = 200 }, new LobbyMember { Puuid = "friend", TeamId = 100 }],
            GameConfig = new LobbyGameConfig
            {
                IsCustom = true,
                MapId = 11,
                GameMode = "CLASSIC",
                MaxLobbySize = 10,
                CustomLobbyName = "Cammo's game",
                CustomTeam100 = [new LobbyMember { Puuid = "friend", TeamId = 100 }, new LobbyMember { IsBot = true, BotUuid = "bot-1", BotChampionId = 22, BotDifficulty = "RSBEGINNER", TeamId = 100 }],
                CustomTeam200 = [new LobbyMember { Puuid = "me", IsLeader = true, TeamId = 200 }],
            },
        };

        var state = LobbyService.ToState(dto, puuid => puuid == "me" ? "Cammo#EUW" : null);

        Assert.True(state.IsCustom);
        var custom = state.Custom!;
        Assert.Equal(("Cammo's game", 5, 200), (custom.Name, custom.TeamSize, custom.LocalTeamId));
        Assert.Equal(2, custom.Team100.Count);
        var bot = custom.Team100[1];
        Assert.Equal((true, 22, "RSBEGINNER", "bot-1"), (bot.IsBot, bot.BotChampionId, bot.BotDifficulty, bot.Puuid));
        Assert.True(Assert.Single(custom.Team200).IsLocal);
    }
}
