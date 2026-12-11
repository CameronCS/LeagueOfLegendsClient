using LeagueCompanion.Core.Social;
using LeagueCompanion.Core.Summoner;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;

namespace LeagueCompanion.Tests.Core;

public class InvitationsServiceTests
{
    private const string MikePuuid = "d7c057c1-43a7-5918-b347-04cf3d2b3790";

    private readonly FakeConnection _connection = new();
    private readonly FakeSocialApi _api = new();
    private readonly FakeSummonerApi _summoners = new();

    private InvitationsService CreateService() => new(
        _connection, _api,
        new SummonerNameResolver(_summoners, NullLogger<SummonerNameResolver>.Instance),
        NullLogger<InvitationsService>.Instance);

    // The invite captured from a live client.
    private static ReceivedInvitation CapturedInvite(string state = "Pending") => new()
    {
        InvitationId = "66698eaf-4571-46c6-8371-14e917028b89",
        FromPuuid = MikePuuid,
        FromSummonerId = 60373442,
        State = state,
        CanAcceptInvitation = true,
        InvitationType = "party",
        GameConfig = new InvitationGameConfig { QueueId = 400, GameMode = "CLASSIC" },
    };

    [Fact]
    public void PendingInvite_IsShownWithQueueAndResolvedName()
    {
        _summoners.Add(MikePuuid, "muffing man ", "EUW");
        using var service = CreateService();

        _api.PushInvitations([CapturedInvite()]);

        var invite = Assert.Single(service.Pending);
        Assert.Equal("Normal Draft", invite.Queue.Name);
        Assert.Equal("muffing man #EUW", invite.FromName);
        Assert.True(invite.CanAccept);
    }

    [Fact]
    public void NameLookupFailure_StillShowsInvite()
    {
        using var service = CreateService();

        _api.PushInvitations([CapturedInvite()]);

        Assert.Null(Assert.Single(service.Pending).FromName);
    }

    [Fact]
    public void NonPendingInvites_AreHidden()
    {
        using var service = CreateService();

        _api.PushInvitations([CapturedInvite("Accepted"), CapturedInvite("Declined")]);

        Assert.Empty(service.Pending);
    }

    [Fact]
    public void EmptyPush_ClearsInvites()
    {
        // After accepting, the client pushes [] on the same URI.
        using var service = CreateService();
        _api.PushInvitations([CapturedInvite()]);

        _api.PushInvitations([]);

        Assert.Empty(service.Pending);
    }

    [Fact]
    public async Task Accept_And_Decline_UseInvitationId()
    {
        using var service = CreateService();
        _api.PushInvitations([CapturedInvite()]);
        var invite = service.Pending[0];

        await service.AcceptAsync(invite);
        await service.DeclineAsync(invite);

        Assert.Equal([invite.Id], _api.Accepted);
        Assert.Equal([invite.Id], _api.Declined);
    }

    [Fact]
    public async Task Refresh_LoadsInvitesPendingBeforeWeConnected()
    {
        _api.NextInvitationsResponse = LcuResult<List<ReceivedInvitation>>.Success([CapturedInvite()]);
        using var service = CreateService();

        await service.RefreshAsync();

        Assert.Single(service.Pending);
    }

    [Fact]
    public void Disconnect_ClearsInvites()
    {
        using var service = CreateService();
        _api.PushInvitations([CapturedInvite()]);

        _connection.SetState(LcuConnectionState.Reconnecting);

        Assert.Empty(service.Pending);
    }
}
