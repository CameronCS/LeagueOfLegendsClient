using LeagueCompanion.Core.Social;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;

namespace LeagueCompanion.Tests.Core;

public class FriendsServiceTests
{
    private readonly FakeConnection _connection = new();
    private readonly FakeSocialApi _api = new();

    private FriendsService CreateService() => new(_connection, _api, NullLogger<FriendsService>.Instance);

    // Shaped like the friends captured from a live client.
    private static Friend MakeFriend(
        string name,
        string availability = "chat",
        string product = "league_of_legends",
        string? gameStatus = "outOfGame",
        string queueId = "",
        string statusMessage = "") => new()
    {
        Id = $"{name}-puuid@eu1.pvp.net",
        Puuid = $"{name}-puuid",
        GameName = name,
        GameTag = "EUW",
        SummonerId = name.Length,
        Availability = availability,
        Product = product,
        ProductName = product == "league_of_legends" ? "League of Legends" : "",
        StatusMessage = statusMessage,
        Lol = gameStatus is null ? null : new FriendLolPresence { GameStatus = gameStatus, QueueId = queueId },
    };

    [Theory]
    [InlineData("chat", "outOfGame", "", Presence.Online, "Online")]
    [InlineData("away", "outOfGame", "", Presence.Away, "Away")]
    [InlineData("dnd", "outOfGame", "", Presence.Busy, "Busy")]
    [InlineData("dnd", "inGame", "2400", Presence.InGame, "In game · ARAM: Mayhem")]
    [InlineData("dnd", "inGame", "", Presence.InGame, "In game")]
    [InlineData("chat", "inGame", "9999", Presence.InGame, "In game · Queue 9999")]
    [InlineData("chat", "somethingNew", "", Presence.Online, "Online")]
    [InlineData("offline", "", "", Presence.Offline, "Offline")]
    public void FromDto_MapsPresence(string availability, string gameStatus, string queueId, Presence presence, string text)
    {
        var state = FriendState.FromDto(MakeFriend("Mike", availability, gameStatus: gameStatus, queueId: queueId))!;

        Assert.Equal(presence, state.Presence);
        Assert.Equal(text, state.StatusText);
    }

    [Fact]
    public void FromDto_OfflineFriendWithEmptyProduct_IsOffline()
    {
        // Offline friends in the capture have product "" and no lol section.
        var state = FriendState.FromDto(MakeFriend("Old", "offline", product: "", gameStatus: null))!;

        Assert.Equal(Presence.Offline, state.Presence);
        Assert.False(state.CanBeInvited);
    }

    [Fact]
    public void FromDto_OtherRiotGame_IsNotInvitable()
    {
        var friend = MakeFriend("Val", product: "valorant") with { ProductName = "VALORANT" };

        var state = FriendState.FromDto(friend)!;

        Assert.Equal(Presence.OtherGame, state.Presence);
        Assert.Equal("Playing VALORANT", state.StatusText);
        Assert.False(state.CanBeInvited);
    }

    [Fact]
    public void FromDto_InGame_IsNotInvitable()
    {
        Assert.False(FriendState.FromDto(MakeFriend("Busy", "dnd", gameStatus: "inGame"))!.CanBeInvited);
    }

    [Fact]
    public void FromDto_KeepsRiotIdAndStatusMessage()
    {
        var state = FriendState.FromDto(MakeFriend("Mike", statusMessage: "gg ez"))!;

        Assert.Equal("Mike#EUW", state.RiotId);
        Assert.Equal("gg ez", state.StatusMessage);
    }

    [Fact]
    public void FromDto_BlankStatusMessage_IsNull()
    {
        Assert.Null(FriendState.FromDto(MakeFriend("Mike", statusMessage: "  "))!.StatusMessage);
    }

    [Fact]
    public async Task Refresh_SortsMostActiveFirstThenByName()
    {
        _api.NextFriendsResponse = LcuResult<List<Friend>>.Success(
        [
            MakeFriend("zed", "offline", product: "", gameStatus: null),
            MakeFriend("bob", "away"),
            MakeFriend("amy"),
            MakeFriend("cat", "dnd", gameStatus: "inGame"),
            MakeFriend("Abe"),
        ]);
        using var service = CreateService();

        await service.RefreshAsync();

        Assert.Equal(["cat", "Abe", "amy", "bob", "zed"], service.Friends.Select(f => f.RiotId.Split('#')[0]));
    }

    [Fact]
    public async Task Push_UpdatesOneFriendInPlace()
    {
        _api.NextFriendsResponse = LcuResult<List<Friend>>.Success([MakeFriend("Mike"), MakeFriend("Ann")]);
        using var service = CreateService();
        await service.RefreshAsync();

        var mike = MakeFriend("Mike", "dnd", gameStatus: "inGame", queueId: "450");
        _api.PushFriend(mike.Id!, mike);

        Assert.Equal(2, service.Friends.Count);
        Assert.Equal("In game · ARAM", service.Friends.Single(f => f.RiotId == "Mike#EUW").StatusText);
    }

    [Fact]
    public void Push_NewFriend_IsAdded()
    {
        using var service = CreateService();

        var friend = MakeFriend("New");
        _api.PushFriend(friend.Id!, friend);

        Assert.Single(service.Friends);
    }

    [Fact]
    public async Task Push_Delete_RemovesFriend()
    {
        var mike = MakeFriend("Mike");
        _api.NextFriendsResponse = LcuResult<List<Friend>>.Success([mike]);
        using var service = CreateService();
        await service.RefreshAsync();

        _api.PushFriend(mike.Id!, null);

        Assert.Empty(service.Friends);
    }

    [Fact]
    public async Task RefreshFailure_ReportsUnavailable()
    {
        _api.NextFriendsResponse = new LcuError(LcuErrorKind.HttpError, "Chat down", 500);
        using var service = CreateService();

        await service.RefreshAsync();

        Assert.False(service.Status.IsAvailable);
        Assert.Contains("Chat down", service.Status.Message);
    }

    [Fact]
    public async Task ChatNotReadyYet_RetriesQuietly()
    {
        // Seen live right after the client opens.
        _api.NextFriendsResponse = new LcuError(LcuErrorKind.HttpError, "not connected to RC chat yet", 503);
        using var service = CreateService();

        await service.RefreshAsync();

        Assert.True(service.Status.IsAvailable);
    }

    [Fact]
    public async Task Disconnect_ClearsFriends()
    {
        _api.NextFriendsResponse = LcuResult<List<Friend>>.Success([MakeFriend("Mike")]);
        using var service = CreateService();
        await service.RefreshAsync();

        _connection.SetState(LcuConnectionState.Reconnecting);

        Assert.Empty(service.Friends);
    }

    [Fact]
    public async Task Invite_SendsSummonerIdAndPuuid()
    {
        using var service = CreateService();
        var mike = FriendState.FromDto(MakeFriend("Mike"))!;

        await service.InviteAsync(mike);

        Assert.Equal((mike.SummonerId, "Mike-puuid"), Assert.Single(_api.Invites));
    }
}
