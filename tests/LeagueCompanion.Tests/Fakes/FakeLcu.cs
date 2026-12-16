using LeagueCompanion.Core.Settings;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Lcu.Endpoints;

namespace LeagueCompanion.Tests.Fakes;

internal sealed class FakeConnection : ILcuConnection
{
    public LcuConnectionState State { get; private set; } = LcuConnectionState.WaitingForClient;

    public event Action<LcuConnectionState>? StateChanged;

    public void SetState(LcuConnectionState state)
    {
        State = state;
        StateChanged?.Invoke(state);
    }
}

internal sealed class FakeGameflowApi : IGameflowApi
{
    /// <summary>What the next GetPhaseAsync returns. Swap in an uncompleted task to simulate a slow request.</summary>
    public Task<LcuResult<string>> NextPhaseResponse { get; set; } = Task.FromResult(LcuResult<string>.Success("None"));

    public int GetPhaseCalls { get; private set; }

    public event Action<string>? PhaseChanged;

    public Task<LcuResult<string>> GetPhaseAsync(CancellationToken ct = default)
    {
        GetPhaseCalls++;
        return NextPhaseResponse;
    }

    public void PushPhase(string phase) => PhaseChanged?.Invoke(phase);
}

internal sealed class FakeLobbyApi : ILobbyApi
{
    public static readonly LcuError NotInLobby = new(LcuErrorKind.HttpError, "Not found", 404);

    public LcuResult<Lobby> NextLobbyResponse { get; set; } = NotInLobby;

    public List<(string First, string Second)> PositionCalls { get; } = [];

    public List<int> CreateCalls { get; } = [];

    public int StartSearchCalls { get; private set; }

    public event Action<Lobby?>? LobbyChanged;

    public Task<LcuResult<Lobby>> GetLobbyAsync(CancellationToken ct = default) => Task.FromResult(NextLobbyResponse);

    public Task<LcuResult> CreateLobbyAsync(int queueId, CancellationToken ct = default)
    {
        CreateCalls.Add(queueId);
        return Task.FromResult(LcuResult.Success());
    }

    public Task<LcuResult> LeaveLobbyAsync(CancellationToken ct = default) => Task.FromResult(LcuResult.Success());

    public Task<LcuResult> SetPositionPreferencesAsync(string first, string second, CancellationToken ct = default)
    {
        PositionCalls.Add((first, second));
        return Task.FromResult(LcuResult.Success());
    }

    public Task<LcuResult> StartSearchAsync(CancellationToken ct = default)
    {
        StartSearchCalls++;
        return Task.FromResult(LcuResult.Success());
    }

    public Task<LcuResult> CancelSearchAsync(CancellationToken ct = default) => Task.FromResult(LcuResult.Success());

    public List<CustomGameSettings> CustomCreated { get; } = [];

    public List<(string PartyId, string? Password)> Joins { get; } = [];

    public List<(int ChampionId, string Difficulty, string TeamId, string Position)> BotsAdded { get; } = [];

    public List<string> TeamSwitches { get; } = [];

    public List<CustomGameListing> CustomGames { get; set; } = [];

    public int RefreshCustomGamesCalls { get; private set; }

    public Task<LcuResult> CreateCustomLobbyAsync(CustomGameSettings settings, CancellationToken ct = default)
    {
        CustomCreated.Add(settings);
        return Task.FromResult(LcuResult.Success());
    }

    public Task<LcuResult<List<CustomGameListing>>> GetCustomGamesAsync(CancellationToken ct = default) =>
        Task.FromResult(LcuResult<List<CustomGameListing>>.Success(CustomGames));

    public Task<LcuResult> RefreshCustomGamesAsync(CancellationToken ct = default)
    {
        RefreshCustomGamesCalls++;
        return Task.FromResult(LcuResult.Success());
    }

    public Task<LcuResult> JoinCustomGameAsync(string partyId, string? password, CancellationToken ct = default)
    {
        Joins.Add((partyId, password));
        return Task.FromResult(LcuResult.Success());
    }

    public Task<LcuResult<List<BotChampion>>> GetAvailableBotsAsync(CancellationToken ct = default) =>
        Task.FromResult(LcuResult<List<BotChampion>>.Success([]));

    public Task<LcuResult> AddBotAsync(int championId, string difficulty, string teamId, string position, CancellationToken ct = default)
    {
        BotsAdded.Add((championId, difficulty, teamId, position));
        return Task.FromResult(LcuResult.Success());
    }

    public List<(string BotName, string BotUuid, int ChampionId, string Difficulty, string TeamId, string Position)> BotUpdates { get; } = [];

    public List<(string BotName, string BotUuid, string TeamId)> BotsRemoved { get; } = [];

    /// <summary>Bot names the fake client refuses (e.g. to make the fallback name kick in).</summary>
    public HashSet<string> RejectedBotNames { get; } = [];

    public Task<LcuResult> UpdateBotAsync(string botName, string botUuid, int championId, string difficulty, string teamId,
        string position, CancellationToken ct = default)
    {
        if (RejectedBotNames.Contains(botName))
            return Task.FromResult<LcuResult>(new LcuError(LcuErrorKind.HttpError, "Not found", 404));
        BotUpdates.Add((botName, botUuid, championId, difficulty, teamId, position));
        return Task.FromResult(LcuResult.Success());
    }

    public Task<LcuResult> RemoveBotAsync(string botName, string botUuid, string teamId, CancellationToken ct = default)
    {
        if (RejectedBotNames.Contains(botName))
            return Task.FromResult<LcuResult>(new LcuError(LcuErrorKind.HttpError, "Not found", 404));
        BotsRemoved.Add((botName, botUuid, teamId));
        return Task.FromResult(LcuResult.Success());
    }

    public Task<LcuResult> SwitchTeamAsync(string teamId, CancellationToken ct = default)
    {
        TeamSwitches.Add(teamId);
        return Task.FromResult(LcuResult.Success());
    }

    public Task<LcuResult> StartCustomGameAsync(CancellationToken ct = default) => Task.FromResult(LcuResult.Success());

    public List<long> Promoted { get; } = [];

    public List<long> Kicked { get; } = [];

    public Task<LcuResult> PromoteMemberAsync(long summonerId, CancellationToken ct = default)
    {
        Promoted.Add(summonerId);
        return Task.FromResult(LcuResult.Success());
    }

    public Task<LcuResult> KickMemberAsync(long summonerId, CancellationToken ct = default)
    {
        Kicked.Add(summonerId);
        return Task.FromResult(LcuResult.Success());
    }

    public void PushLobby(Lobby? lobby) => LobbyChanged?.Invoke(lobby);
}

internal sealed class FakeMatchmakingApi : IMatchmakingApi
{
    public LcuResult<MatchmakingSearch> NextSearchResponse { get; set; } =
        new LcuError(LcuErrorKind.HttpError, "Not found", 404);

    public LcuResult<ReadyCheck> NextReadyCheckResponse { get; set; } =
        new LcuError(LcuErrorKind.HttpError, "Not found", 404);

    public LcuResult NextResponseResult { get; set; } = LcuResult.Success();

    public int AcceptCalls { get; private set; }

    public int DeclineCalls { get; private set; }

    public event Action<MatchmakingSearch?>? SearchChanged;

    public event Action<ReadyCheck?>? ReadyCheckChanged;

    public Task<LcuResult<MatchmakingSearch>> GetSearchAsync(CancellationToken ct = default) =>
        Task.FromResult(NextSearchResponse);

    public Task<LcuResult<ReadyCheck>> GetReadyCheckAsync(CancellationToken ct = default) =>
        Task.FromResult(NextReadyCheckResponse);

    public Task<LcuResult> AcceptReadyCheckAsync(CancellationToken ct = default)
    {
        AcceptCalls++;
        return Task.FromResult(NextResponseResult);
    }

    public Task<LcuResult> DeclineReadyCheckAsync(CancellationToken ct = default)
    {
        DeclineCalls++;
        return Task.FromResult(NextResponseResult);
    }

    public void PushSearch(MatchmakingSearch? search) => SearchChanged?.Invoke(search);

    public void PushReadyCheck(ReadyCheck? check) => ReadyCheckChanged?.Invoke(check);
}

internal sealed class FakeSocialApi : ISocialApi
{
    public LcuResult<List<Friend>> NextFriendsResponse { get; set; } = LcuResult<List<Friend>>.Success([]);

    public List<(long SummonerId, string Puuid)> Invites { get; } = [];

    public List<string> FriendRequests { get; } = [];

    public event Action? FriendRequestsChanged;

    public void PushFriendRequests() => FriendRequestsChanged?.Invoke();

    public Task<LcuResult<List<FriendRequest>>> GetFriendRequestsAsync(CancellationToken ct = default) =>
        Task.FromResult(LcuResult<List<FriendRequest>>.Success([]));

    public Task<LcuResult> RemoveFriendRequestAsync(string requestId, CancellationToken ct = default) =>
        Task.FromResult(LcuResult.Success());

    public Task<LcuResult> SendFriendRequestAsync(string gameName, string tagLine, CancellationToken ct = default)
    {
        FriendRequests.Add($"{gameName}#{tagLine}");
        return Task.FromResult(LcuResult.Success());
    }

    public event Action<string, Friend?>? FriendChanged;

    public Task<LcuResult<List<Friend>>> GetFriendsAsync(CancellationToken ct = default) =>
        Task.FromResult(NextFriendsResponse);

    public Task<LcuResult> InviteToLobbyAsync(long summonerId, string puuid, CancellationToken ct = default)
    {
        Invites.Add((summonerId, puuid));
        return Task.FromResult(LcuResult.Success());
    }

    public LcuResult<List<ReceivedInvitation>> NextInvitationsResponse { get; set; } =
        LcuResult<List<ReceivedInvitation>>.Success([]);

    public List<string> Accepted { get; } = [];

    public List<string> Declined { get; } = [];

    public event Action<List<ReceivedInvitation>>? InvitationsChanged;

    public Task<LcuResult<List<ReceivedInvitation>>> GetReceivedInvitationsAsync(CancellationToken ct = default) =>
        Task.FromResult(NextInvitationsResponse);

    public Task<LcuResult> AcceptInvitationAsync(string invitationId, CancellationToken ct = default)
    {
        Accepted.Add(invitationId);
        return Task.FromResult(LcuResult.Success());
    }

    public Task<LcuResult> DeclineInvitationAsync(string invitationId, CancellationToken ct = default)
    {
        Declined.Add(invitationId);
        return Task.FromResult(LcuResult.Success());
    }

    public void PushFriend(string id, Friend? friend) => FriendChanged?.Invoke(id, friend);

    public void PushInvitations(List<ReceivedInvitation> invitations) => InvitationsChanged?.Invoke(invitations);
}

internal sealed class FakeChampSelectApi : IChampSelectApi
{
    public LcuResult<ChampSelectSession> NextSessionResponse { get; set; } =
        new LcuError(LcuErrorKind.HttpError, "Not found", 404);

    public LcuResult NextActionResult { get; set; } = LcuResult.Success();

    public List<(long ActionId, int ChampionId)> Hovers { get; } = [];

    public List<(long ActionId, int ChampionId)> Locks { get; } = [];

    public event Action<ChampSelectSession?>? SessionChanged;

    public event Action<List<int>>? PickableChampionsChanged;

    public event Action<List<int>>? BannableChampionsChanged;

    public event Action<List<CarouselSkin>>? SkinCarouselChanged;

    public Task<LcuResult<ChampSelectSession>> GetSessionAsync(CancellationToken ct = default) =>
        Task.FromResult(NextSessionResponse);

    /// <summary>What the GET endpoints return; pushes update these too, like the real client.</summary>
    public List<int> CurrentPickable { get; set; } = [];

    public List<int> CurrentBannable { get; set; } = [];

    public Task<LcuResult<List<int>>> GetPickableChampionIdsAsync(CancellationToken ct = default) =>
        Task.FromResult(LcuResult<List<int>>.Success(CurrentPickable));

    public Task<LcuResult<List<int>>> GetBannableChampionIdsAsync(CancellationToken ct = default) =>
        Task.FromResult(LcuResult<List<int>>.Success(CurrentBannable));

    public Task<LcuResult<List<CarouselSkin>>> GetSkinCarouselAsync(CancellationToken ct = default) =>
        Task.FromResult(LcuResult<List<CarouselSkin>>.Success([]));

    public Task<LcuResult> HoverAsync(long actionId, int championId, CancellationToken ct = default)
    {
        Hovers.Add((actionId, championId));
        return Task.FromResult(NextActionResult);
    }

    public Task<LcuResult> LockAsync(long actionId, int championId, CancellationToken ct = default)
    {
        Locks.Add((actionId, championId));
        return Task.FromResult(NextActionResult);
    }

    public Task<LcuResult> SetSpellsAsync(long spell1Id, long spell2Id, CancellationToken ct = default) =>
        Task.FromResult(LcuResult.Success());

    public Task<LcuResult> SetSkinAsync(int skinId, CancellationToken ct = default) =>
        Task.FromResult(LcuResult.Success());

    public List<(long SwapId, string Action)> PositionSwaps { get; } = [];

    public List<(string Kind, long SwapId, string Action)> Swaps { get; } = [];

    public Task<LcuResult> SwapAsync(string kind, long swapId, string action, CancellationToken ct = default)
    {
        Swaps.Add((kind, swapId, action));
        if (kind == "position-swaps")
            PositionSwaps.Add((swapId, action));
        return Task.FromResult(NextActionResult);
    }

    public LcuResult CancelCustomResult { get; set; } = LcuResult.Success();

    public List<string> QuitCalls { get; } = [];

    public Task<LcuResult> CancelCustomChampSelectAsync(CancellationToken ct = default)
    {
        QuitCalls.Add("cancel");
        return Task.FromResult(CancelCustomResult);
    }

    public LcuResult QuitResult { get; set; } = LcuResult.Success();

    public Task<LcuResult> QuitChampSelectAsync(CancellationToken ct = default)
    {
        QuitCalls.Add("quit");
        return Task.FromResult(QuitResult);
    }

    public void PushSession(ChampSelectSession? session) => SessionChanged?.Invoke(session);

    public void PushPickable(List<int> ids)
    {
        CurrentPickable = ids;
        PickableChampionsChanged?.Invoke(ids);
    }

    public void PushBannable(List<int> ids)
    {
        CurrentBannable = ids;
        BannableChampionsChanged?.Invoke(ids);
    }

    public void PushSkins(List<CarouselSkin> skins) => SkinCarouselChanged?.Invoke(skins);
}

internal sealed class FakeGameDataApi : IGameDataApi
{
    public List<ChampionSummary> Champions { get; init; } = [];

    public List<SummonerSpell> Spells { get; init; } = [];

    public Task<LcuResult<List<ChampionSummary>>> GetChampionSummaryAsync(CancellationToken ct = default) =>
        Task.FromResult(LcuResult<List<ChampionSummary>>.Success(Champions));

    public Task<LcuResult<List<OwnedChampion>>> GetOwnedChampionsAsync(CancellationToken ct = default) =>
        Task.FromResult(LcuResult<List<OwnedChampion>>.Success([]));

    public Task<LcuResult<List<SummonerSpell>>> GetSummonerSpellsAsync(CancellationToken ct = default) =>
        Task.FromResult(LcuResult<List<SummonerSpell>>.Success(Spells));

    public List<ItemData> Items { get; init; } = [];

    public List<PerkData> Perks { get; init; } = [];

    public List<PerkData> PerkStyleList { get; init; } = [];

    public Task<LcuResult<List<ItemData>>> GetItemsAsync(CancellationToken ct = default) =>
        Task.FromResult(LcuResult<List<ItemData>>.Success(Items));

    public Task<LcuResult<List<PerkData>>> GetPerksAsync(CancellationToken ct = default) =>
        Task.FromResult(LcuResult<List<PerkData>>.Success(Perks));

    public Task<LcuResult<PerkStyles>> GetPerkStylesAsync(CancellationToken ct = default) =>
        Task.FromResult(LcuResult<PerkStyles>.Success(new PerkStyles { Styles = PerkStyleList }));

    public Task<LcuResult<byte[]>> GetAssetAsync(string assetPath, CancellationToken ct = default) =>
        Task.FromResult(LcuResult<byte[]>.Success([]));
}

internal sealed class FakeSettingsStore(AppSettings? initial = null) : ISettingsStore
{
    public AppSettings Current { get; private set; } = initial ?? new AppSettings();

    public void Update(Func<AppSettings, AppSettings> change) => Current = change(Current);
}

internal sealed class FakeSummonerApi : ISummonerApi
{
    /// <summary>puuid → profile. Unknown puuids fail with 404. Swap in a pending task to simulate a slow lookup.</summary>
    public Dictionary<string, Task<LcuResult<SummonerProfile>>> Profiles { get; } = [];

    public int LookupCalls { get; private set; }

    public event Action<SummonerProfile>? CurrentSummonerChanged;

    public Task<LcuResult<SummonerProfile>> GetCurrentSummonerAsync(CancellationToken ct = default) =>
        Task.FromResult<LcuResult<SummonerProfile>>(new LcuError(LcuErrorKind.NotConnected, "unused"));

    public Task<LcuResult<SummonerProfile>> GetSummonerByPuuidAsync(string puuid, CancellationToken ct = default)
    {
        LookupCalls++;
        return Profiles.TryGetValue(puuid, out var profile)
            ? profile
            : Task.FromResult<LcuResult<SummonerProfile>>(new LcuError(LcuErrorKind.HttpError, "Not found", 404));
    }

    public void Add(string puuid, string gameName, string tagLine) =>
        Profiles[puuid] = Task.FromResult(LcuResult<SummonerProfile>.Success(
            new SummonerProfile { Puuid = puuid, GameName = gameName, TagLine = tagLine }));

    public void PushCurrentSummoner(SummonerProfile profile) => CurrentSummonerChanged?.Invoke(profile);
}
