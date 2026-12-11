using LeagueCompanion.Lcu.Dtos;

namespace LeagueCompanion.Lcu.Endpoints;

public interface ILobbyApi
{
    /// <summary>Fails with <see cref="LcuErrorKind.HttpError"/> 404 when not in a lobby.</summary>
    Task<LcuResult<Lobby>> GetLobbyAsync(CancellationToken ct = default);

    /// <summary>Creates a lobby, or switches the current lobby to <paramref name="queueId"/>.</summary>
    Task<LcuResult> CreateLobbyAsync(int queueId, CancellationToken ct = default);

    Task<LcuResult> LeaveLobbyAsync(CancellationToken ct = default);

    /// <param name="first">LCU position string, e.g. "JUNGLE".</param>
    /// <param name="second">LCU position string, e.g. "UNSELECTED".</param>
    Task<LcuResult> SetPositionPreferencesAsync(string first, string second, CancellationToken ct = default);

    Task<LcuResult> StartSearchAsync(CancellationToken ct = default);

    Task<LcuResult> CancelSearchAsync(CancellationToken ct = default);

    /// <summary>Creates a custom game lobby (or switches the current lobby to one).</summary>
    Task<LcuResult> CreateCustomLobbyAsync(CustomGameSettings settings, CancellationToken ct = default);

    Task<LcuResult<List<CustomGameListing>>> GetCustomGamesAsync(CancellationToken ct = default);

    /// <summary>Asks the server for a fresh list of custom games.</summary>
    Task<LcuResult> RefreshCustomGamesAsync(CancellationToken ct = default);

    Task<LcuResult> JoinCustomGameAsync(string partyId, string? password, CancellationToken ct = default);

    Task<LcuResult<List<BotChampion>>> GetAvailableBotsAsync(CancellationToken ct = default);

    /// <param name="teamId">"100" or "200".</param>
    /// <param name="difficulty">"RSINTRO", "RSBEGINNER" or "RSINTERMEDIATE".</param>
    /// <param name="position">"TOP", "JUNGLE", "MIDDLE", "BOTTOM" or "UTILITY". Required: without it the client answers 400.</param>
    Task<LcuResult> AddBotAsync(int championId, string difficulty, string teamId, string position, CancellationToken ct = default);

    /// <summary>
    /// Replaces a bot with new settings (champion, difficulty, team, lane):
    /// <c>POST /lol-lobby/v1/lobby/custom/bots/{summonerInternalName}/{botUuidToDelete}</c>, per the client's own
    /// /help (2026-12-11). Which bot field fills the name part isn't confirmed yet.
    /// </summary>
    Task<LcuResult> UpdateBotAsync(string botName, string botUuid, int championId, string difficulty, string teamId, string position,
        CancellationToken ct = default);

    /// <summary>Removes a bot: <c>DELETE /lol-lobby/v1/lobby/custom/bots/{summonerInternalName}/{botUuidToDelete}/{teamId}</c>.</summary>
    Task<LcuResult> RemoveBotAsync(string botName, string botUuid, string teamId, CancellationToken ct = default);

    /// <summary>Moves me to a custom game's team: "TEAM1" (blue) or "TEAM2" (red). Confirmed live; "100"/"200" give 400.</summary>
    Task<LcuResult> SwitchTeamAsync(string team, CancellationToken ct = default);

    Task<LcuResult> StartCustomGameAsync(CancellationToken ct = default);

    /// <summary>Makes a member the party owner: <c>POST /lol-lobby/v2/lobby/members/{summonerId}/promote</c>. Leader only.</summary>
    Task<LcuResult> PromoteMemberAsync(long summonerId, CancellationToken ct = default);

    /// <summary>Removes a member from the party: <c>POST /lol-lobby/v2/lobby/members/{summonerId}/kick</c>. Leader only.</summary>
    Task<LcuResult> KickMemberAsync(long summonerId, CancellationToken ct = default);

    /// <summary>The lobby after any change, or null when it's gone (left, or the game started).</summary>
    event Action<Lobby?>? LobbyChanged;
}

public sealed class LobbyApi : ILobbyApi
{
    private const string LobbyPath = "/lol-lobby/v2/lobby";
    private const string SearchPath = "/lol-lobby/v2/lobby/matchmaking/search";

    private readonly LcuClient _client;

    public LobbyApi(LcuClient client)
    {
        _client = client;
        _client.Subscribe<Lobby>(LobbyPath, lobby => LobbyChanged?.Invoke(lobby));
    }

    public event Action<Lobby?>? LobbyChanged;

    public Task<LcuResult<Lobby>> GetLobbyAsync(CancellationToken ct = default) =>
        _client.GetAsync<Lobby>(LobbyPath, ct);

    public Task<LcuResult> CreateLobbyAsync(int queueId, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, LobbyPath, new { queueId }, ct);

    public Task<LcuResult> LeaveLobbyAsync(CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Delete, LobbyPath, ct: ct);

    public Task<LcuResult> SetPositionPreferencesAsync(string first, string second, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Put, $"{LobbyPath}/members/localMember/position-preferences",
            new { firstPreference = first, secondPreference = second }, ct);

    public Task<LcuResult> StartSearchAsync(CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, SearchPath, ct: ct);

    public Task<LcuResult> CancelSearchAsync(CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Delete, SearchPath, ct: ct);

    // Confirmed against a live client: queueId is required, and it decides the pick type.
    public Task<LcuResult> CreateCustomLobbyAsync(CustomGameSettings s, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, LobbyPath, new
        {
            queueId = s.QueueId,
            isCustom = true,
            customGameLobby = new
            {
                lobbyName = s.LobbyName,
                lobbyPassword = s.Password ?? "",
                configuration = new
                {
                    mapId = s.MapId,
                    gameMode = s.GameMode,
                    mutators = new { id = s.GameTypeConfigId },
                    teamSize = s.TeamSize,
                    spectatorPolicy = s.SpectatorPolicy,
                },
            },
        }, ct);

    public Task<LcuResult<List<CustomGameListing>>> GetCustomGamesAsync(CancellationToken ct = default) =>
        _client.GetAsync<List<CustomGameListing>>("/lol-lobby/v1/custom-games", ct);

    public Task<LcuResult> RefreshCustomGamesAsync(CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, "/lol-lobby/v1/custom-games/refresh", ct: ct);

    public Task<LcuResult> JoinCustomGameAsync(string partyId, string? password, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, $"/lol-lobby/v2/party/{Uri.EscapeDataString(partyId)}/join",
            new { lobbyPassword = password ?? "" }, ct);

    public Task<LcuResult<List<BotChampion>>> GetAvailableBotsAsync(CancellationToken ct = default) =>
        _client.GetAsync<List<BotChampion>>($"{LobbyPath}/custom/available-bots", ct);

    public Task<LcuResult> AddBotAsync(int championId, string difficulty, string teamId, string position, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, "/lol-lobby/v1/lobby/custom/bots",
            new { championId, botDifficulty = difficulty, teamId, position }, ct);

    public Task<LcuResult> UpdateBotAsync(string botName, string botUuid, int championId, string difficulty, string teamId,
        string position, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post,
            $"/lol-lobby/v1/lobby/custom/bots/{Uri.EscapeDataString(botName)}/{Uri.EscapeDataString(botUuid)}",
            new { championId, botDifficulty = difficulty, teamId, position, botUuid }, ct);

    public Task<LcuResult> RemoveBotAsync(string botName, string botUuid, string teamId, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Delete,
            $"/lol-lobby/v1/lobby/custom/bots/{Uri.EscapeDataString(botName)}/{Uri.EscapeDataString(botUuid)}/{Uri.EscapeDataString(teamId)}",
            ct: ct);

    public Task<LcuResult> SwitchTeamAsync(string team, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, $"{LobbyPath}/team/{team}", ct: ct);

    public Task<LcuResult> StartCustomGameAsync(CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, "/lol-lobby/v1/lobby/custom/start-champ-select", ct: ct);

    public Task<LcuResult> PromoteMemberAsync(long summonerId, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, $"{LobbyPath}/members/{summonerId}/promote", ct: ct);

    public Task<LcuResult> KickMemberAsync(long summonerId, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, $"{LobbyPath}/members/{summonerId}/kick", ct: ct);
}
