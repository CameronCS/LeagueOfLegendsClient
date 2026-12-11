using LeagueCompanion.Core.Lobby;
using LeagueCompanion.Core.Summoner;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;

namespace LeagueCompanion.Tests.Core;

public class LobbyServiceTests
{
    private const string MyPuuid = "me-puuid";
    private const string FriendPuuid = "friend-puuid";

    private readonly FakeConnection _connection = new();
    private readonly FakeLobbyApi _api = new();
    private readonly FakeSummonerApi _summoners = new();

    private LobbyService CreateService() => new(
        _connection, _api,
        new SummonerNameResolver(_summoners, NullLogger<SummonerNameResolver>.Instance),
        NullLogger<LobbyService>.Instance);

    // Shaped like the real Draft lobby captured from the client.
    private static Lobby DraftLobby(
        string? first = "MIDDLE", string? second = "UTILITY", bool canStart = true, bool withFriend = false)
    {
        var me = new LobbyMember
        {
            Puuid = MyPuuid, SummonerLevel = 490, SummonerIconId = 3797, IsLeader = true, Ready = true,
            AllowedStartActivity = true, FirstPositionPreference = first, SecondPositionPreference = second,
        };
        var friend = new LobbyMember
        {
            Puuid = FriendPuuid, SummonerLevel = 120, Ready = true,
            FirstPositionPreference = "JUNGLE", SecondPositionPreference = "TOP",
        };

        return new Lobby
        {
            CanStartActivity = canStart,
            GameConfig = new LobbyGameConfig { QueueId = 400, ShowPositionSelector = true },
            LocalMember = me,
            Members = withFriend ? [me, friend] : [me],
        };
    }

    [Fact]
    public void ToState_MapsMembersPositionsAndQueue()
    {
        var state = LobbyService.ToState(DraftLobby(withFriend: true), _ => null);

        Assert.Equal("Normal Draft", state.Queue.Name);
        Assert.True(state.UsesPositions);
        Assert.True(state.CanStartSearch);
        Assert.Equal(2, state.Members.Count);

        var me = Assert.Single(state.Members, m => m.IsLocal);
        Assert.Same(me, state.LocalMember);
        Assert.Equal(Position.Middle, me.FirstPosition);
        Assert.Equal(Position.Utility, me.SecondPosition);
        Assert.True(me.IsLeader);

        var friend = Assert.Single(state.Members, m => !m.IsLocal);
        Assert.Equal(Position.Jungle, friend.FirstPosition);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ToState_CanInvite_FollowsLocalMemberPermission(bool allowed)
    {
        var dto = DraftLobby() with { LocalMember = DraftLobby().LocalMember! with { AllowedInviteOthers = allowed } };

        Assert.Equal(allowed, LobbyService.ToState(dto, _ => null).CanInvite);
    }

    [Fact]
    public void ToState_OverlappingRoles_IsABlocker()
    {
        var dto = DraftLobby(withFriend: true) with
        {
            Restrictions = [new LobbyRestriction { RestrictionCode = "QPPartyPositionCoverageRestriction", Puuids = [MyPuuid, "friend"] }],
        };

        var block = Assert.Single(LobbyService.ToState(dto, _ => null).QueueBlocks);
        Assert.Equal("Pick different roles", block.Title);
        Assert.True(block.BlocksQueue);
        Assert.Null(block.Until);
    }

    [Fact]
    public void ToState_TimedWarning_HasCountdownButDoesNotBlock()
    {
        var ends = DateTimeOffset.UtcNow.AddMinutes(5);
        var dto = DraftLobby() with
        {
            Warnings = [new LobbyRestriction { RestrictionCode = "SomeNewThingRestriction", ExpiredTimestamp = ends.ToUnixTimeMilliseconds() }],
        };

        var block = Assert.Single(LobbyService.ToState(dto, _ => null).QueueBlocks);
        Assert.False(block.BlocksQueue);
        Assert.Equal("Some new thing", block.Title);
        Assert.Equal(ends.ToUnixTimeMilliseconds(), block.Until!.Value.ToUnixTimeMilliseconds());
    }

    [Fact]
    public void ToState_PartyChatRoom_IdMatchesTheChatList()
    {
        var dto = DraftLobby() with
        {
            MultiUserChatId = "room-1",
            MultiUserChatPassword = "pass",
            MucJwtDto = new MucJwt { Jwt = "jwt", ChannelClaim = "room-1", Domain = "lol-pre-game", TargetRegion = "eu1" },
        };

        var room = LobbyService.ToState(dto, _ => null).ChatRoom;

        Assert.NotNull(room);
        Assert.Equal("room-1@lol-pre-game.eu1.pvp.net", room!.Id);
        Assert.Equal("customGame", room.Type);
    }

    [Fact]
    public void ToState_NoChatDetails_NoRoom() => Assert.Null(LobbyService.ToState(DraftLobby(), _ => null).ChatRoom);

    [Fact]
    public void ToState_UnknownQueue_StillMaps()
    {
        var dto = DraftLobby() with { GameConfig = new LobbyGameConfig { QueueId = 9999 } };

        Assert.Equal("Queue 9999", LobbyService.ToState(dto, _ => null).Queue.Name);
    }

    [Fact]
    public void ToState_NonLeaderCannotStartEvenIfPartyCan()
    {
        var dto = DraftLobby() with { LocalMember = DraftLobby().LocalMember! with { AllowedStartActivity = false } };

        Assert.False(LobbyService.ToState(dto, _ => null).CanStartSearch);
    }

    [Theory]
    [InlineData("MIDDLE", "UTILITY", true)]
    [InlineData("FILL", "UNSELECTED", true)]
    [InlineData("MIDDLE", "UNSELECTED", false)]
    [InlineData("UNSELECTED", "UNSELECTED", false)]
    [InlineData(null, null, false)]
    public void LocalPositionsComplete_FollowsClientRules(string? first, string? second, bool expected)
    {
        var state = LobbyService.ToState(DraftLobby(first, second), _ => null);

        Assert.Equal(expected, state.LocalPositionsComplete);
    }

    [Fact]
    public void LocalPositionsComplete_TrueForQueuesWithoutPositions()
    {
        var dto = DraftLobby(null, null) with { GameConfig = new LobbyGameConfig { QueueId = 450 } };

        Assert.True(LobbyService.ToState(dto, _ => null).LocalPositionsComplete);
    }

    [Fact]
    public async Task NotInLobby_404_MeansNoLobbyNotAnError()
    {
        using var service = CreateService();

        await service.RefreshAsync();

        Assert.Null(service.Lobby);
        Assert.True(service.Status.IsAvailable);
    }

    [Fact]
    public async Task OtherFailure_ReportsUnavailable()
    {
        _api.NextLobbyResponse = new LcuError(LcuErrorKind.Timeout, "slow");
        using var service = CreateService();

        await service.RefreshAsync();

        Assert.False(service.Status.IsAvailable);
    }

    [Fact]
    public void PushedLobby_ThenDelete_ClearsLobby()
    {
        using var service = CreateService();

        _api.PushLobby(DraftLobby());
        Assert.NotNull(service.Lobby);

        _api.PushLobby(null);
        Assert.Null(service.Lobby);
    }

    [Fact]
    public void Names_AreResolvedAndFilledIn()
    {
        _summoners.Add(MyPuuid, "Cammo", "EUWST");
        _summoners.Add(FriendPuuid, "Buddy", "EUW");
        using var service = CreateService();

        _api.PushLobby(DraftLobby(withFriend: true));

        // The fake completes lookups synchronously, so names are in by now.
        Assert.Equal("Cammo#EUWST", service.Lobby!.LocalMember!.RiotId);
        Assert.Contains(service.Lobby.Members, m => m.RiotId == "Buddy#EUW");
    }

    [Fact]
    public void Names_AreLookedUpOncePerPlayer()
    {
        _summoners.Add(MyPuuid, "Cammo", "EUWST");
        using var service = CreateService();

        _api.PushLobby(DraftLobby());
        _api.PushLobby(DraftLobby());
        _api.PushLobby(DraftLobby());

        Assert.Equal(1, _summoners.LookupCalls);
    }

    [Fact]
    public async Task SetPositions_FillFirst_SendsUnselectedSecond()
    {
        using var service = CreateService();

        await service.SetPositionsAsync(Position.Fill, Position.Top);

        Assert.Equal(("FILL", "UNSELECTED"), Assert.Single(_api.PositionCalls));
    }

    [Fact]
    public async Task SetPositions_SendsLcuValues()
    {
        using var service = CreateService();

        await service.SetPositionsAsync(Position.Jungle, Position.Utility);

        Assert.Equal(("JUNGLE", "UTILITY"), Assert.Single(_api.PositionCalls));
    }

    [Fact]
    public void Disconnect_ClearsLobby()
    {
        using var service = CreateService();
        _api.PushLobby(DraftLobby());

        _connection.SetState(LcuConnectionState.Reconnecting);

        Assert.Null(service.Lobby);
    }

    [Fact]
    public async Task CustomActions_ReachTheClient()
    {
        using var service = CreateService();
        _api.PushLobby(new Lobby
        {
            LocalMember = new LobbyMember { Puuid = "me", IsLeader = true },
            Members = [new LobbyMember { Puuid = "me", IsLeader = true }],
            GameConfig = new LobbyGameConfig
            {
                IsCustom = true,
                MaxLobbySize = 10,
                CustomTeam100 = [new LobbyMember { Puuid = "me", IsLeader = true, TeamId = 100 }],
                CustomTeam200 = [new LobbyMember { IsBot = true, BotUuid = "b1", BotChampionId = 1, BotPosition = "TOP", TeamId = 200 }],
            },
        });

        var settings = new CustomGameSettings(3100, "Cammo's game", null, 11, "CLASSIC", 19, 5, "AllAllowed");
        Assert.True((await service.CreateCustomAsync(settings)).IsSuccess);
        Assert.True((await service.AddBotAsync(22, "RSBEGINNER", 200)).IsSuccess);
        Assert.True((await service.SwitchTeamAsync()).IsSuccess);
        Assert.True((await service.JoinCustomAsync("party-1", "pw")).IsSuccess);

        Assert.Equal([settings], _api.CustomCreated);
        // Red already has a TOP bot, so the new one goes JUNGLE. Teams are TEAM1/TEAM2 for switching (both seen live).
        Assert.Equal([(22, "RSBEGINNER", "200", "JUNGLE")], _api.BotsAdded);
        Assert.Equal(["TEAM2"], _api.TeamSwitches); // I'm on blue, so switch to red
        Assert.Equal([("party-1", (string?)"pw")], _api.Joins);
    }

    private void PushCustomWithBots()
    {
        _api.PushLobby(new Lobby
        {
            LocalMember = new LobbyMember { Puuid = "me", IsLeader = true },
            Members = [new LobbyMember { Puuid = "me", IsLeader = true }],
            GameConfig = new LobbyGameConfig
            {
                IsCustom = true,
                MaxLobbySize = 10,
                CustomTeam100 =
                [
                    new LobbyMember { Puuid = "me", IsLeader = true, TeamId = 100 },
                    new LobbyMember { IsBot = true, BotUuid = "b3", BotId = "Bot3", BotChampionId = 3, BotPosition = "TOP", TeamId = 100 },
                ],
                CustomTeam200 =
                [
                    new LobbyMember { IsBot = true, BotUuid = "b1", BotId = "Bot1", BotChampionId = 1, BotPosition = "TOP", BotDifficulty = "RSINTRO", TeamId = 200 },
                    new LobbyMember { IsBot = true, BotUuid = "b2", BotId = "Bot2", SummonerInternalName = "internal2", BotChampionId = 2, BotPosition = "MIDDLE", TeamId = 200 },
                ],
            },
        });
    }

    [Fact]
    public async Task SetBotLane_SwapsWithTheBotAlreadyThere()
    {
        using var service = CreateService();
        PushCustomWithBots();
        var top = service.Lobby!.Custom!.Team200[0];

        Assert.True((await service.SetBotLaneAsync(top, Position.Middle)).IsSuccess);

        Assert.Equal([("Bot1", "b1", 1, "RSINTRO", "200", "MIDDLE"), ("Bot2", "b2", 2, "RSBEGINNER", "200", "TOP")], _api.BotUpdates);
    }

    [Fact]
    public async Task MoveBot_KeepsItsLaneUnlessTaken_AndFallsBackToTheNextName()
    {
        using var service = CreateService();
        PushCustomWithBots();
        _api.RejectedBotNames.Add("Bot2");
        var mid = service.Lobby!.Custom!.Team200[1];
        var top = service.Lobby.Custom.Team200[0];

        Assert.True((await service.MoveBotToOtherTeamAsync(mid)).IsSuccess);
        Assert.True((await service.MoveBotToOtherTeamAsync(top)).IsSuccess);

        // Mid is free on blue, so it stays mid (by internal name, as its botId was refused). Blue already has a top bot.
        Assert.Equal([("internal2", "b2", 2, "RSBEGINNER", "100", "MIDDLE"), ("Bot1", "b1", 1, "RSINTRO", "100", "JUNGLE")], _api.BotUpdates);
    }

    [Fact]
    public async Task RemoveBot_ReachesTheClient()
    {
        using var service = CreateService();
        PushCustomWithBots();

        Assert.True((await service.RemoveBotAsync(service.Lobby!.Custom!.Team200[0])).IsSuccess);

        Assert.Equal([("Bot1", "b1", "200")], _api.BotsRemoved);
    }

    [Fact]
    public async Task SetBotDifficulty_KeepsTeamAndLane()
    {
        using var service = CreateService();
        PushCustomWithBots();

        Assert.True((await service.SetBotDifficultyAsync(service.Lobby!.Custom!.Team200[1], "RSINTERMEDIATE")).IsSuccess);

        Assert.Equal([("Bot2", "b2", 2, "RSINTERMEDIATE", "200", "MIDDLE")], _api.BotUpdates);
    }
}
