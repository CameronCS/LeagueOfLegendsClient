using LeagueCompanion.Core.Matchmaking;
using LeagueCompanion.Core.Summoner;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Endpoints;
using Microsoft.Extensions.Logging;
using System.Globalization;
using LeagueCompanion.Lcu.Dtos;
using LobbyDto = LeagueCompanion.Lcu.Dtos.Lobby;
using LcuLobbyMember = LeagueCompanion.Lcu.Dtos.LobbyMember;

namespace LeagueCompanion.Core.Lobby;

/// <summary>Tracks the current lobby (if any) and performs lobby actions.</summary>
public sealed class LobbyService : IDisposable
{
    private readonly ILcuConnection _connection;
    private readonly ILobbyApi _api;
    private readonly SummonerNameResolver _names;
    private readonly ILogger<LobbyService> _logger;
    private readonly Lock _lock = new();

    // Same idea as GameflowService: a push that lands while a GET is in flight is newer than the GET.
    private int _pushVersion;
    private LobbyDto? _lastDto;

    public LobbyService(
        ILcuConnection connection, ILobbyApi api, SummonerNameResolver names, ILogger<LobbyService> logger)
    {
        _connection = connection;
        _api = api;
        _names = names;
        _logger = logger;

        _connection.StateChanged += OnConnectionStateChanged;
        _api.LobbyChanged += OnLobbyPushed;

        if (_connection.State == LcuConnectionState.Connected)
            _ = RefreshAsync();
    }

    /// <summary>The current lobby, or null when not in one.</summary>
    public LobbyState? Lobby { get; private set; }

    public FeatureStatus Status { get; private set; } = FeatureStatus.Available;

    /// <summary>Raised on a background thread.</summary>
    public event Action? Changed;

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        var versionAtStart = Volatile.Read(ref _pushVersion);
        var result = await _api.GetLobbyAsync(ct);

        if (result.IsSuccess)
            Apply(result.Value, versionAtStart);
        else if (result.Error is { Kind: LcuErrorKind.HttpError, StatusCode: 404 })
            Apply(null, versionAtStart); // not in a lobby
        else
            SetStatus(FeatureStatus.Unavailable($"Couldn't read the lobby ({result.Error.Message})."));
    }

    public Task<LcuResult> CreateAsync(int queueId) => LogFailure(_api.CreateLobbyAsync(queueId), "create lobby");

    public Task<LcuResult> LeaveAsync() => LogFailure(_api.LeaveLobbyAsync(), "leave lobby");

    public Task<LcuResult> CreateCustomAsync(CustomGameSettings settings) =>
        LogResult(_api.CreateCustomLobbyAsync(settings), $"create a custom game on {settings.GameMode}/{settings.MapId}");

    /// <summary>Joins a friend's open party (the same call the client's Join button makes).</summary>
    public Task<LcuResult> JoinPartyAsync(string partyId) =>
        LogResult(_api.JoinCustomGameAsync(partyId, null), "join a friend's party");

    public Task<LcuResult> JoinCustomAsync(string partyId, string? password) =>
        LogResult(_api.JoinCustomGameAsync(partyId, password), "join a custom game");

    public async Task<LcuResult<List<BotChampion>>> GetBotChampionsAsync()
    {
        var result = await _api.GetAvailableBotsAsync();
        if (!result.IsSuccess)
            _logger.LogWarning("Couldn't list bot champions: {Error}", result.Error);
        return result;
    }

    private static readonly string[] BotPositions = ["TOP", "JUNGLE", "MIDDLE", "BOTTOM", "UTILITY"];

    /// <param name="teamId">100 or 200.</param>
    public Task<LcuResult> AddBotAsync(int championId, string difficulty, int teamId)
    {
        // The client needs a position for every bot; use the first one this team's bots don't have yet.
        var team = teamId == 200 ? Lobby?.Custom?.Team200 : Lobby?.Custom?.Team100;
        var taken = team?.Where(m => m.IsBot).Select(m => m.BotPosition).ToHashSet() ?? [];
        var position = BotPositions.FirstOrDefault(p => !taken.Contains(p)) ?? "MIDDLE";

        return LogResult(_api.AddBotAsync(championId, difficulty, teamId.ToString(CultureInfo.InvariantCulture), position),
            $"add a {difficulty} {position} bot to team {teamId}");
    }

    /// <summary>
    /// Puts a bot in another lane. If a bot on the same team already plays that lane, the two swap.
    /// </summary>
    public async Task<LcuResult> SetBotLaneAsync(PartyMember bot, Position lane)
    {
        var team = TeamOf(bot.TeamId);
        foreach (var (who, where) in PlanLaneChange(team, bot, lane))
        {
            var result = await UpdateBotAsync(who, who.TeamId, where);
            if (!result.IsSuccess)
                return result;
        }

        return LcuResult.Success();
    }

    /// <param name="difficulty">"RSINTRO", "RSBEGINNER" or "RSINTERMEDIATE".</param>
    public Task<LcuResult> SetBotDifficultyAsync(PartyMember bot, string difficulty) =>
        UpdateBotAsync(bot with { BotDifficulty = difficulty }, bot.TeamId, bot.BotLane == Position.Unselected ? Position.Middle : bot.BotLane);

    /// <summary>Moves a bot to the other team, keeping its lane if that lane is free there.</summary>
    public Task<LcuResult> MoveBotToOtherTeamAsync(PartyMember bot)
    {
        var target = bot.TeamId == 200 ? 100 : 200;
        var taken = TeamOf(target).Where(m => m.IsBot).Select(m => m.BotLane).ToHashSet();
        var lane = !taken.Contains(bot.BotLane) && bot.BotLane != Position.Unselected
            ? bot.BotLane
            : BotLanes.FirstOrDefault(l => !taken.Contains(l), Position.Middle);
        return UpdateBotAsync(bot, target, lane);
    }

    public Task<LcuResult> RemoveBotAsync(PartyMember bot) =>
        WithBotNameAsync(bot, "Remove bot", (name, uuid) =>
            _api.RemoveBotAsync(name, uuid, bot.TeamId.ToString(CultureInfo.InvariantCulture)));

    private static readonly Position[] BotLanes = [Position.Top, Position.Jungle, Position.Middle, Position.Bottom, Position.Utility];

    /// <summary>The bot updates a lane change needs: the bot itself, plus whoever it swaps with. Pure, for tests.</summary>
    internal static IReadOnlyList<(PartyMember Bot, Position Lane)> PlanLaneChange(
        IReadOnlyList<PartyMember> team, PartyMember bot, Position lane)
    {
        if (bot.BotLane == lane)
            return [];

        var holder = team.FirstOrDefault(m => m.IsBot && m.Puuid != bot.Puuid && m.BotLane == lane);
        return holder is null || bot.BotLane == Position.Unselected
            ? [(bot, lane)]
            : [(bot, lane), (holder, bot.BotLane)];
    }

    private IReadOnlyList<PartyMember> TeamOf(int teamId) =>
        (teamId == 200 ? Lobby?.Custom?.Team200 : Lobby?.Custom?.Team100) ?? [];

    // The bot endpoints' path is /{summonerInternalName}/{botUuid}. Bots' summonerInternalName may be empty
    // now, and which field the client means isn't confirmed, so try botId, then the internal name, then the
    // uuid itself, and log which one worked.
    private static IEnumerable<(string Name, string Kind)> BotNames(PartyMember bot) =>
        new[] { (bot.BotId, "botId"), (bot.BotInternalName, "internal name"), (bot.BotUuid, "uuid") }
            .Where(n => !string.IsNullOrEmpty(n.Item1))
            .Select(n => (n.Item1!, n.Item2))
            .DistinctBy(n => n.Item1);

    private async Task<LcuResult> WithBotNameAsync(PartyMember bot, string what, Func<string, string, Task<LcuResult>> call)
    {
        if (string.IsNullOrEmpty(bot.BotUuid))
            return new LcuError(LcuErrorKind.InvalidRequest, "That bot has no id.");

        LcuResult result = new LcuError(LcuErrorKind.InvalidRequest, "That bot has no id.");
        foreach (var (name, kind) in BotNames(bot))
        {
            result = await call(name, bot.BotUuid);
            _logger.LogInformation("{What} by {Kind}: {Outcome}", what, kind, result.IsSuccess ? "OK" : result.Error.ToString());
            if (result.IsSuccess)
                return result;
        }

        return result;
    }

    private Task<LcuResult> UpdateBotAsync(PartyMember bot, int teamId, Position lane) =>
        WithBotNameAsync(bot, $"Update bot (team {teamId}, {lane}, {bot.BotDifficulty})", (name, uuid) =>
            _api.UpdateBotAsync(name, uuid, bot.BotChampionId, bot.BotDifficulty ?? "RSBEGINNER",
                teamId.ToString(CultureInfo.InvariantCulture), Positions.ToLcu(lane)));

    /// <summary>Moves me to the other custom team.</summary>
    public Task<LcuResult> SwitchTeamAsync()
    {
        var target = Lobby?.Custom?.LocalTeamId == 200 ? "TEAM1" : "TEAM2";
        return LogResult(_api.SwitchTeamAsync(target), $"switch to {target}");
    }

    /// <summary>Hands the party to another player. Only the current owner can.</summary>
    public Task<LcuResult> PromoteAsync(PartyMember member) =>
        member.SummonerId > 0
            ? LogResult(_api.PromoteMemberAsync(member.SummonerId), $"promote {member.RiotId ?? member.Puuid}")
            : Task.FromResult<LcuResult>(new LcuError(LcuErrorKind.InvalidRequest, "That player has no summoner id."));

    /// <summary>Removes a player from the party. Only the owner can.</summary>
    public Task<LcuResult> KickAsync(PartyMember member) =>
        member.SummonerId > 0
            ? LogResult(_api.KickMemberAsync(member.SummonerId), $"kick {member.RiotId ?? member.Puuid}")
            : Task.FromResult<LcuResult>(new LcuError(LcuErrorKind.InvalidRequest, "That player has no summoner id."));

    public Task<LcuResult> StartCustomAsync() => LogResult(_api.StartCustomGameAsync(), "start the custom game");

    public Task<LcuResult> SetPositionsAsync(Position first, Position second)
    {
        // Fill as first choice means no second choice; the client expects UNSELECTED for it.
        if (first == Position.Fill)
            second = Position.Unselected;

        return LogFailure(
            _api.SetPositionPreferencesAsync(Positions.ToLcu(first), Positions.ToLcu(second)), "set positions");
    }

    public void Dispose()
    {
        _connection.StateChanged -= OnConnectionStateChanged;
        _api.LobbyChanged -= OnLobbyPushed;
    }

    /// <summary>Maps the LCU lobby into a UI snapshot. Names come from the cache; missing ones are null.</summary>
    internal static LobbyState ToState(LobbyDto dto, Func<string, string?> lookupName)
    {
        var localPuuid = dto.LocalMember?.Puuid;

        // Bots have no puuid; key them by their uuid so each still gets a row.
        PartyMember ToMember(LcuLobbyMember m) => new(
            Puuid: m.Puuid ?? m.BotUuid ?? "",
            RiotId: m.IsBot ? null : lookupName(m.Puuid!),
            Level: m.SummonerLevel,
            IconId: m.SummonerIconId,
            IsLeader: m.IsLeader,
            IsReady: m.Ready,
            IsLocal: m.Puuid is not null && m.Puuid == localPuuid,
            IsBot: m.IsBot,
            FirstPosition: Positions.FromLcu(m.FirstPositionPreference),
            SecondPosition: Positions.FromLcu(m.SecondPositionPreference),
            TeamId: m.TeamId,
            BotChampionId: m.BotChampionId,
            BotDifficulty: m.BotDifficulty,
            BotPosition: m.BotPosition,
            BotUuid: m.IsBot ? m.BotUuid : null,
            BotInternalName: m.IsBot ? m.SummonerInternalName : null,
            BotId: m.IsBot ? m.BotId : null,
            SummonerId: m.SummonerId);

        var members = (dto.Members ?? [])
            .Where(m => m.Puuid is not null)
            .Select(ToMember)
            .ToList();

        var config = dto.GameConfig;
        CustomLobby? custom = null;
        if (config is { IsCustom: true })
        {
            var team100 = (config.CustomTeam100 ?? []).Where(m => m.Puuid is not null || m.IsBot).Select(ToMember).ToList();
            var team200 = (config.CustomTeam200 ?? []).Where(m => m.Puuid is not null || m.IsBot).Select(ToMember).ToList();
            custom = new CustomLobby(
                string.IsNullOrEmpty(config.CustomLobbyName) ? "Custom game" : config.CustomLobbyName!,
                config.MapId,
                config.GameMode,
                Math.Max(1, config.MaxLobbySize / 2),
                team100,
                team200,
                team200.Any(m => m.IsLocal) ? 200 : 100);
        }

        return new LobbyState(
            Queue: Queues.Get(config?.QueueId ?? 0),
            UsesPositions: config?.ShowPositionSelector ?? false,
            CanStartSearch: dto.CanStartActivity && (dto.LocalMember?.AllowedStartActivity ?? false),
            CanInvite: dto.LocalMember?.AllowedInviteOthers ?? false,
            Members: members,
            LocalMember: members.FirstOrDefault(m => m.IsLocal),
            Custom: custom,
            MaxPartySize: config is { MaxLobbySize: > 0 } ? config.MaxLobbySize : 5,
            Blocks: [.. (dto.Restrictions ?? []).Select(r => ToBlock(r, blocks: true)),
                .. (dto.Warnings ?? []).Select(r => ToBlock(r, blocks: false))],
            ChatRoom: ChatRoomOf(dto));
    }

    /// <summary>"{chat id}@lol-pre-game.eu1.pvp.net", the id the chat service lists the party room under.</summary>
    internal static RoomJoin? ChatRoomOf(LobbyDto dto)
    {
        var name = string.IsNullOrEmpty(dto.MultiUserChatId) ? dto.MucJwtDto?.ChannelClaim : dto.MultiUserChatId;
        var region = dto.MucJwtDto?.TargetRegion;
        if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(region))
            return null;
        var domain = string.IsNullOrEmpty(dto.MucJwtDto?.Domain) ? "lol-pre-game" : dto.MucJwtDto!.Domain;
        return new RoomJoin($"{name}@{domain}.{region}.pvp.net", "customGame", dto.MultiUserChatPassword, dto.MucJwtDto);
    }

    private static QueueBlock ToBlock(LobbyRestriction restriction, bool blocks)
    {
        var args = (restriction.RestrictionArgs ?? []).ToDictionary(
            a => a.Key,
            a => a.Value.ValueKind == System.Text.Json.JsonValueKind.String ? a.Value.GetString() ?? "" : a.Value.GetRawText());

        // Timed ones: an epoch timestamp (milliseconds; seconds on older clients), or a "remainingMillis" argument.
        DateTimeOffset? until = restriction.ExpiredTimestamp switch
        {
            > 100_000_000_000 => DateTimeOffset.FromUnixTimeMilliseconds(restriction.ExpiredTimestamp),
            > 0 => DateTimeOffset.FromUnixTimeSeconds(restriction.ExpiredTimestamp),
            _ => args.TryGetValue("remainingMillis", out var ms) && double.TryParse(ms, CultureInfo.InvariantCulture, out var left) && left > 0
                ? DateTimeOffset.UtcNow.AddMilliseconds(left)
                : null,
        };
        return QueueBlocks.FromRestriction(restriction.RestrictionCode, restriction.Puuids ?? [], args, until, blocks);
    }

    private void OnConnectionStateChanged(LcuConnectionState state)
    {
        if (state == LcuConnectionState.Connected)
            _ = RefreshAsync();
        else
            Apply(null, expectedPushVersion: null);
    }

    private void OnLobbyPushed(LobbyDto? dto)
    {
        Interlocked.Increment(ref _pushVersion);
        Apply(dto, expectedPushVersion: null);
    }

    private void Apply(LobbyDto? dto, int? expectedPushVersion)
    {
        LobbyState? state;
        lock (_lock)
        {
            if (expectedPushVersion is { } expected && expected != _pushVersion)
                return;

            _lastDto = dto;
            state = dto is null ? null : ToState(dto, _names.TryGetCached);
            Lobby = state;
            Status = FeatureStatus.Available;
        }

        Changed?.Invoke();

        foreach (var member in state?.Members ?? [])
        {
            if (member.RiotId is null && !member.IsBot)
                _ = ResolveNameAsync(member.Puuid);
        }
    }

    private async Task ResolveNameAsync(string puuid)
    {
        if (await _names.ResolveAsync(puuid) is null)
            return;

        // Rebuild from the latest lobby so the name appears, without waiting for the next push.
        lock (_lock)
        {
            if (_lastDto is null)
                return;
            Lobby = ToState(_lastDto, _names.TryGetCached);
        }

        Changed?.Invoke();
    }

    private void SetStatus(FeatureStatus status)
    {
        lock (_lock)
            Status = status;
        Changed?.Invoke();
    }

    // Custom game calls are new and not yet seen against a live client: log success too.
    private async Task<LcuResult> LogResult(Task<LcuResult> action, string what)
    {
        var result = await action;
        if (result.IsSuccess)
            _logger.LogInformation("{Action}: OK", what);
        else
            _logger.LogWarning("Couldn't {Action}: {Error}", what, result.Error);
        return result;
    }

    private async Task<LcuResult> LogFailure(Task<LcuResult> action, string what)
    {
        var result = await action;
        if (!result.IsSuccess)
            _logger.LogWarning("Couldn't {Action}: {Error}", what, result.Error);
        return result;
    }
}
