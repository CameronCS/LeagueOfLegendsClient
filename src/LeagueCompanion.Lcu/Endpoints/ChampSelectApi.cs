using LeagueCompanion.Lcu.Dtos;

namespace LeagueCompanion.Lcu.Endpoints;

public interface IChampSelectApi
{
    /// <summary>Fails with 404 outside champ select.</summary>
    Task<LcuResult<ChampSelectSession>> GetSessionAsync(CancellationToken ct = default);

    Task<LcuResult<List<int>>> GetPickableChampionIdsAsync(CancellationToken ct = default);

    Task<LcuResult<List<int>>> GetBannableChampionIdsAsync(CancellationToken ct = default);

    Task<LcuResult<List<CarouselSkin>>> GetSkinCarouselAsync(CancellationToken ct = default);

    /// <summary>Hovers <paramref name="championId"/> on a pick or ban action without locking it.</summary>
    Task<LcuResult> HoverAsync(long actionId, int championId, CancellationToken ct = default);

    /// <summary>Locks in a pick, or confirms a ban.</summary>
    Task<LcuResult> LockAsync(long actionId, int championId, CancellationToken ct = default);

    Task<LcuResult> SetSpellsAsync(long spell1Id, long spell2Id, CancellationToken ct = default);

    Task<LcuResult> SetSkinAsync(int skinId, CancellationToken ct = default);

    /// <summary>
    /// Swaps with a teammate. <paramref name="kind"/> is the session collection: "position-swaps" (lanes),
    /// "pick-order-swaps" (who picks when) or "trades" (champions). <paramref name="action"/> is "request",
    /// "accept", "decline" or "cancel".
    /// </summary>
    Task<LcuResult> SwapAsync(string kind, long swapId, string action, CancellationToken ct = default);

    /// <summary>Custom games: the host sends everyone back to the custom lobby.</summary>
    Task<LcuResult> CancelCustomChampSelectAsync(CancellationToken ct = default);

    /// <summary>Leaves champ select myself (custom games have no dodge penalty).</summary>
    Task<LcuResult> QuitChampSelectAsync(CancellationToken ct = default);

    /// <summary>The session after any change, or null when champ select ends.</summary>
    event Action<ChampSelectSession?>? SessionChanged;

    event Action<List<int>>? PickableChampionsChanged;

    event Action<List<int>>? BannableChampionsChanged;

    event Action<List<CarouselSkin>>? SkinCarouselChanged;
}

public sealed class ChampSelectApi : IChampSelectApi
{
    private const string Base = "/lol-champ-select/v1";

    private readonly LcuClient _client;

    public ChampSelectApi(LcuClient client)
    {
        _client = client;
        _client.Subscribe<ChampSelectSession>($"{Base}/session", s => SessionChanged?.Invoke(s));
        _client.Subscribe<List<int>>($"{Base}/pickable-champion-ids", ids => PickableChampionsChanged?.Invoke(ids ?? []));
        _client.Subscribe<List<int>>($"{Base}/bannable-champion-ids", ids => BannableChampionsChanged?.Invoke(ids ?? []));
        _client.Subscribe<List<CarouselSkin>>($"{Base}/skin-carousel-skins", s => SkinCarouselChanged?.Invoke(s ?? []));
    }

    public event Action<ChampSelectSession?>? SessionChanged;

    public event Action<List<int>>? PickableChampionsChanged;

    public event Action<List<int>>? BannableChampionsChanged;

    public event Action<List<CarouselSkin>>? SkinCarouselChanged;

    public Task<LcuResult<ChampSelectSession>> GetSessionAsync(CancellationToken ct = default) =>
        _client.GetAsync<ChampSelectSession>($"{Base}/session", ct);

    public Task<LcuResult<List<int>>> GetPickableChampionIdsAsync(CancellationToken ct = default) =>
        _client.GetAsync<List<int>>($"{Base}/pickable-champion-ids", ct);

    public Task<LcuResult<List<int>>> GetBannableChampionIdsAsync(CancellationToken ct = default) =>
        _client.GetAsync<List<int>>($"{Base}/bannable-champion-ids", ct);

    public Task<LcuResult<List<CarouselSkin>>> GetSkinCarouselAsync(CancellationToken ct = default) =>
        _client.GetAsync<List<CarouselSkin>>($"{Base}/skin-carousel-skins", ct);

    public Task<LcuResult> HoverAsync(long actionId, int championId, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Patch, $"{Base}/session/actions/{actionId}", new { championId }, ct);

    public Task<LcuResult> LockAsync(long actionId, int championId, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Patch, $"{Base}/session/actions/{actionId}",
            new { championId, completed = true }, ct);

    public Task<LcuResult> SetSpellsAsync(long spell1Id, long spell2Id, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Patch, $"{Base}/session/my-selection", new { spell1Id, spell2Id }, ct);

    public Task<LcuResult> CancelCustomChampSelectAsync(CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, "/lol-lobby/v1/lobby/custom/cancel-champ-select", ct: ct);

    public Task<LcuResult> QuitChampSelectAsync(CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, "/lol-lobby-team-builder/champ-select/v1/session/quit", ct: ct);

    public Task<LcuResult> SetSkinAsync(int skinId, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Patch, $"{Base}/session/my-selection", new { selectedSkinId = skinId }, ct);

    public Task<LcuResult> SwapAsync(string kind, long swapId, string action, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, $"{Base}/session/{kind}/{swapId}/{action}", ct: ct);
}
