using LeagueCompanion.Lcu.Dtos;

namespace LeagueCompanion.Lcu.Endpoints;

/// <summary>What the Collection screen needs beyond <see cref="IGameDataApi"/>: champion details and skin ownership.</summary>
public interface ICollectionApi
{
    /// <summary>The champion's title and all of its skins (with art), owned or not.</summary>
    Task<LcuResult<ChampionDetails>> GetChampionDetailsAsync(int championId, CancellationToken ct = default);

    /// <summary>The champion's skins with my ownership.</summary>
    Task<LcuResult<List<InventorySkin>>> GetSkinInventoryAsync(long summonerId, int championId, CancellationToken ct = default);

    /// <summary>Items I own of one type: "CHAMPION_SKIN", "SUMMONER_ICON", "WARD_SKIN", "EMOTE".</summary>
    Task<LcuResult<List<InventoryItem>>> GetInventoryAsync(string inventoryType, CancellationToken ct = default);

    Task<LcuResult<Dictionary<string, SkinJson>>> GetAllSkinsAsync(CancellationToken ct = default);

    Task<LcuResult<List<SummonerIconJson>>> GetSummonerIconsAsync(CancellationToken ct = default);

    Task<LcuResult<List<WardSkinJson>>> GetWardSkinsAsync(CancellationToken ct = default);

    Task<LcuResult<List<EmoteJson>>> GetEmotesAsync(CancellationToken ct = default);

    Task<LcuResult<HonorProfile>> GetHonorProfileAsync(CancellationToken ct = default);

    /// <summary>Changes my profile icon.</summary>
    Task<LcuResult> SetProfileIconAsync(int iconId, CancellationToken ct = default);
}

public sealed class CollectionApi(LcuClient client) : ICollectionApi
{
    private const string Assets = "/lol-game-data/assets/v1";

    public Task<LcuResult<ChampionDetails>> GetChampionDetailsAsync(int championId, CancellationToken ct = default) =>
        client.GetAsync<ChampionDetails>($"/lol-game-data/assets/v1/champions/{championId}.json", ct);

    public Task<LcuResult<List<InventorySkin>>> GetSkinInventoryAsync(long summonerId, int championId, CancellationToken ct = default) =>
        client.GetAsync<List<InventorySkin>>($"/lol-champions/v1/inventories/{summonerId}/champions/{championId}/skins", ct);

    public Task<LcuResult<List<InventoryItem>>> GetInventoryAsync(string inventoryType, CancellationToken ct = default) =>
        client.GetAsync<List<InventoryItem>>($"/lol-inventory/v2/inventory/{Uri.EscapeDataString(inventoryType)}", ct);

    public Task<LcuResult<Dictionary<string, SkinJson>>> GetAllSkinsAsync(CancellationToken ct = default) =>
        client.GetAsync<Dictionary<string, SkinJson>>($"{Assets}/skins.json", ct);

    public Task<LcuResult<List<SummonerIconJson>>> GetSummonerIconsAsync(CancellationToken ct = default) =>
        client.GetAsync<List<SummonerIconJson>>($"{Assets}/summoner-icons.json", ct);

    public Task<LcuResult<List<WardSkinJson>>> GetWardSkinsAsync(CancellationToken ct = default) =>
        client.GetAsync<List<WardSkinJson>>($"{Assets}/ward-skins.json", ct);

    public Task<LcuResult<List<EmoteJson>>> GetEmotesAsync(CancellationToken ct = default) =>
        client.GetAsync<List<EmoteJson>>($"{Assets}/summoner-emotes.json", ct);

    public Task<LcuResult<HonorProfile>> GetHonorProfileAsync(CancellationToken ct = default) =>
        client.GetAsync<HonorProfile>("/lol-honor-v2/v1/profile", ct);

    public Task<LcuResult> SetProfileIconAsync(int iconId, CancellationToken ct = default) =>
        client.SendAsync(HttpMethod.Put, "/lol-summoner/v1/current-summoner/icon", new { profileIconId = iconId }, ct);
}
