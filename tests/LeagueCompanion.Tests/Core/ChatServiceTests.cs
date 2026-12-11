using LeagueCompanion.Core.Chat;
using LeagueCompanion.Core.Summoner;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;

namespace LeagueCompanion.Tests.Core;

/// <summary>Ids and shapes follow captures from a live client (2026-11-08/09).</summary>
public class ChatServiceTests
{
    private const string MyPuuid = "bbea4805-me";
    private const string FriendPuuid = "d06c4a-friend";
    private const string FriendId = FriendPuuid + "@eu1.pvp.net";
    private const string RoomId = "b87af28d-d332-47ac-b25b-edcc00e16b25@lol-champ-select.eu1.pvp.net";

    private readonly FakeConnection _connection = new();
    private readonly FakeChatApi _api = new();
    private readonly FakeSummonerApi _summonerApi = new();

    private ChatService CreateService()
    {
        var summoner = new SummonerService(_connection, _summonerApi, NullLogger<SummonerService>.Instance);
        _summonerApi.PushCurrentSummoner(new SummonerProfile { Puuid = MyPuuid, GameName = "Cammo", TagLine = "EUW" });
        return new ChatService(_connection, _api, summoner, NullLogger<ChatService>.Instance);
    }

    private static ChatConversation Dm(string id = FriendId, int unread = 0) =>
        new() { Id = id, Type = "chat", GameName = "Friendo", GameTag = "EUW", UnreadMessageCount = unread };

    private static ChatConversation Room(string id = RoomId) => new() { Id = id, Type = "championSelect" };

    private static ChatMessageDto Msg(string id, string from, string body = "hi", string type = "chat",
        string time = "2026-11-09T14:49:55.043Z", bool historical = false) =>
        new() { Id = id, FromPuuid = from, Body = body, Type = type, Timestamp = time, IsHistorical = historical };

    [Fact]
    public async Task Refresh_LoadsConversationsWithKindsAndTitles()
    {
        _api.Conversations.Add(Dm(unread: 2));
        _api.Conversations.Add(Room());
        _api.Conversations.Add(new ChatConversation { Id = "2bdf1fae@lol-pre-game.eu1.pvp.net", Type = "customGame" });
        using var service = CreateService();

        await service.RefreshAsync();

        var dm = service.Get(FriendId)!;
        Assert.Equal((ConversationKind.Direct, "Friendo#EUW", 2), (dm.Kind, dm.Title, dm.UnreadCount));
        Assert.Equal(RoomId, service.ChampSelectRoom?.Id);
        Assert.Equal("Lobby", service.Get("2bdf1fae@lol-pre-game.eu1.pvp.net")!.Title);
        Assert.Equal("2bdf1fae@lol-pre-game.eu1.pvp.net", service.LobbyRoom?.Id);
    }

    [Fact]
    public async Task PartyRoom_IsJoinedOnceAndNotWhenAlreadyListed()
    {
        using var service = CreateService();
        await service.RefreshAsync();
        var room = new LeagueCompanion.Core.Lobby.RoomJoin("party@lol-pre-game.eu1.pvp.net", "customGame", "pass", null);

        await service.EnsureJoinedAsync(room);
        await service.EnsureJoinedAsync(room); // too soon to try again

        Assert.Equal("party@lol-pre-game.eu1.pvp.net", Assert.Single(_api.Joined));

        _api.Conversations.Add(new ChatConversation { Id = "listed@lol-pre-game.eu1.pvp.net", Type = "customGame" });
        await service.RefreshAsync();
        await service.EnsureJoinedAsync(room with { Id = "listed@lol-pre-game.eu1.pvp.net" });

        Assert.Single(_api.Joined);
    }

    [Fact]
    public async Task IncomingDm_CountsAsUnreadUntilOpened()
    {
        _api.Conversations.Add(Dm());
        using var service = CreateService();
        await service.RefreshAsync();
        var received = new List<ChatMessage>();
        service.MessageReceived += (_, m) => received.Add(m);

        _api.PushMessage(FriendId, Msg("1:1", FriendPuuid, "yo"));
        _api.PushMessage(FriendId, Msg("1:2", FriendPuuid, "you there?"));

        Assert.Equal(2, service.Get(FriendId)!.UnreadCount);
        Assert.Equal(["yo", "you there?"], received.Select(m => m.Body));
        Assert.Equal("Friendo", received[0].SenderName);

        await service.OpenAsync(FriendId);
        Assert.Equal(0, service.Get(FriendId)!.UnreadCount);
        Assert.Equal([FriendId], _api.Activated);

        // While it's open, new messages aren't unread.
        _api.PushMessage(FriendId, Msg("1:3", FriendPuuid, "ok"));
        Assert.Equal(0, service.Get(FriendId)!.UnreadCount);
    }

    [Fact]
    public async Task MyOwnEcho_IsMineAndNotUnread()
    {
        _api.Conversations.Add(Dm());
        using var service = CreateService();
        await service.RefreshAsync();

        _api.PushMessage(FriendId, Msg("1:1", MyPuuid, "hello"));

        var message = Assert.Single(service.Get(FriendId)!.Messages);
        Assert.True(message.IsMine);
        Assert.Equal("Cammo", message.SenderName);
        Assert.Equal(0, service.Get(FriendId)!.UnreadCount);
    }

    [Fact]
    public async Task SameMessageTwice_IsKeptOnce()
    {
        _api.Conversations.Add(Dm());
        using var service = CreateService();
        await service.RefreshAsync();

        _api.PushMessage(FriendId, Msg("1:1", FriendPuuid));
        _api.PushMessage(FriendId, Msg("1:1", FriendPuuid));

        Assert.Single(service.Get(FriendId)!.Messages);
    }

    [Fact]
    public async Task ChampSelectRoom_LoadsHistoryAndNamesSendersFromParticipants()
    {
        using var service = CreateService();
        await service.RefreshAsync();
        _api.History[RoomId] = [Msg("m_1", "ally-1", "joined_room", "system", "2026-11-08T19:38:24.394Z")];

        // Seen live: participants arrive, then the room, then join notices and chat.
        _api.PushParticipant(RoomId, new ChatParticipant { Puuid = "ally-1", GameName = "Ally One" });
        _api.PushConversation(RoomId, Room());
        _api.PushMessage(RoomId, Msg("1:27", "ally-1", "gl hf", "groupchat", "2026-11-08T19:38:30.000Z"));

        var room = service.ChampSelectRoom!;
        Assert.Equal(["Ally One joined the chat", "gl hf"], room.Messages.Select(m => m.Body));
        Assert.True(room.Messages[0].IsSystem);
        Assert.Equal("Ally One", room.Messages[1].SenderName);
    }

    [Fact]
    public async Task RoomSenderWithHiddenName_IsTeammate()
    {
        using var service = CreateService();
        _api.PushConversation(RoomId, Room());
        await Task.Yield();

        _api.PushParticipant(RoomId, new ChatParticipant { Puuid = "ally-2", GameName = "" });
        _api.PushMessage(RoomId, Msg("1:28", "ally-2", "mid?", "groupchat"));

        Assert.Equal("Teammate", service.ChampSelectRoom!.Messages.Single().SenderName);
    }

    [Fact]
    public async Task RoomEnds_IsRemoved()
    {
        _api.Conversations.Add(Room());
        using var service = CreateService();
        await service.RefreshAsync();

        _api.PushConversation(RoomId, null);

        Assert.Null(service.ChampSelectRoom);
    }

    [Fact]
    public async Task History_FillsInBeforeMessagesPushedMeanwhile()
    {
        _api.Conversations.Add(Dm());
        _api.History[FriendId] =
        [
            Msg("1:1", FriendPuuid, "old", time: "2026-10-12T21:11:04.760Z", historical: true),
            Msg("1:2", MyPuuid, "older reply", time: "2026-10-12T21:12:00.000Z", historical: true),
        ];
        using var service = CreateService();
        await service.RefreshAsync();
        _api.PushMessage(FriendId, Msg("1:3", FriendPuuid, "new"));

        await service.OpenAsync(FriendId);

        Assert.Equal(["old", "older reply", "new"], service.Get(FriendId)!.Messages.Select(m => m.Body));
    }

    [Fact]
    public async Task Send_UsesChatForDmsAndGroupchatForRooms()
    {
        _api.Conversations.Add(Dm());
        _api.Conversations.Add(Room());
        using var service = CreateService();
        await service.RefreshAsync();

        Assert.True((await service.SendAsync(FriendId, "  hey  ")).IsSuccess);
        Assert.True((await service.SendAsync(RoomId, "gl")).IsSuccess);

        Assert.Equal([(FriendId, "hey", "chat"), (RoomId, "gl", "groupchat")], _api.Sent);
    }

    [Fact]
    public async Task Send_Blank_FailsWithoutCallingClient()
    {
        _api.Conversations.Add(Dm());
        using var service = CreateService();
        await service.RefreshAsync();

        Assert.False((await service.SendAsync(FriendId, "   ")).IsSuccess);
        Assert.Empty(_api.Sent);
    }

    [Fact]
    public async Task OpenDirect_WithNewFriend_StartsConversation()
    {
        using var service = CreateService();
        await service.RefreshAsync();

        var result = await service.OpenDirectAsync(FriendId, "Friendo#EUW");

        Assert.True(result.IsSuccess);
        Assert.Equal([FriendId], _api.Created);
        Assert.Equal(FriendId, service.OpenConversationId);
        Assert.Equal("Friendo#EUW", service.Get(FriendId)!.Title);
    }

    [Fact]
    public async Task OpenDirect_ExistingConversation_DoesNotCreate()
    {
        _api.Conversations.Add(Dm());
        using var service = CreateService();
        await service.RefreshAsync();

        await service.OpenDirectAsync(FriendId, "Friendo#EUW");

        Assert.Empty(_api.Created);
    }

    [Fact]
    public async Task Disconnect_ClearsEverything()
    {
        _api.Conversations.Add(Dm());
        using var service = CreateService();
        await service.RefreshAsync();
        await service.OpenAsync(FriendId);

        _connection.SetState(LcuConnectionState.Reconnecting);

        Assert.Empty(service.Conversations);
        Assert.Null(service.OpenConversationId);
    }

    [Fact]
    public async Task LongConversation_KeepsTheLatestMessages()
    {
        _api.Conversations.Add(Dm());
        using var service = CreateService();
        await service.RefreshAsync();

        for (var i = 0; i < ChatService.MaxMessages + 5; i++)
            _api.PushMessage(FriendId, Msg($"1:{i}", FriendPuuid, $"m{i}"));

        var messages = service.Get(FriendId)!.Messages;
        Assert.Equal(ChatService.MaxMessages, messages.Count);
        Assert.Equal($"m{ChatService.MaxMessages + 4}", messages[^1].Body);
    }
}
