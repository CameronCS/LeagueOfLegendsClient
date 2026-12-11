using LeagueCompanion.Lcu.Assets;
using LeagueCompanion.Lcu.Dtos;

namespace LeagueCompanion.Lcu.Endpoints;

/// <summary>Static game data and my champion inventory. Rune pages live in <see cref="RunesApi"/>.</summary>
public interface IGameDataApi
{
    Task<LcuResult<List<ChampionSummary>>> GetChampionSummaryAsync(CancellationToken ct = default);

    Task<LcuResult<List<OwnedChampion>>> GetOwnedChampionsAsync(CancellationToken ct = default);

    Task<LcuResult<List<SummonerSpell>>> GetSummonerSpellsAsync(CancellationToken ct = default);

    Task<LcuResult<List<ItemData>>> GetItemsAsync(CancellationToken ct = default);

    Task<LcuResult<List<PerkData>>> GetPerksAsync(CancellationToken ct = default);

    Task<LcuResult<PerkStyles>> GetPerkStylesAsync(CancellationToken ct = default);

    /// <summary>
    /// Downloads an image the client serves, e.g. a champion icon. Asset URLs need the client's auth,
    /// so the UI can't load them directly.
    /// </summary>
    Task<LcuResult<byte[]>> GetAssetAsync(string assetPath, CancellationToken ct = default);
}

public sealed class GameDataApi(LcuClient client) : IGameDataApi
{
    private const string Assets = "/lol-game-data/assets/v1";

    public Task<LcuResult<List<ChampionSummary>>> GetChampionSummaryAsync(CancellationToken ct = default) =>
        client.GetAsync<List<ChampionSummary>>($"{Assets}/champion-summary.json", ct);

    public Task<LcuResult<List<OwnedChampion>>> GetOwnedChampionsAsync(CancellationToken ct = default) =>
        client.GetAsync<List<OwnedChampion>>("/lol-champions/v1/owned-champions-minimal", ct);

    public Task<LcuResult<List<SummonerSpell>>> GetSummonerSpellsAsync(CancellationToken ct = default) =>
        client.GetAsync<List<SummonerSpell>>($"{Assets}/summoner-spells.json", ct);

    public Task<LcuResult<List<ItemData>>> GetItemsAsync(CancellationToken ct = default) =>
        client.GetAsync<List<ItemData>>($"{Assets}/items.json", ct);

    public Task<LcuResult<List<PerkData>>> GetPerksAsync(CancellationToken ct = default) =>
        client.GetAsync<List<PerkData>>($"{Assets}/perks.json", ct);

    public Task<LcuResult<PerkStyles>> GetPerkStylesAsync(CancellationToken ct = default) =>
        client.GetAsync<PerkStyles>($"{Assets}/perkstyles.json", ct);

    private readonly PluginAssets _pluginAssets = new(() => client.InstallDirectory);

    /// <summary>
    /// An image or other file by its client path. "/fe/..." paths belong to the official interface, which the
    /// API won't serve (404), so those come from the plugin's archive on disk.
    /// </summary>
    public async Task<LcuResult<byte[]>> GetAssetAsync(string assetPath, CancellationToken ct = default)
    {
        if (!PluginAssets.Handles(assetPath))
            return await client.GetBytesAsync(assetPath, ct);

        var bytes = await Task.Run(() => _pluginAssets.TryRead(assetPath), ct);
        return bytes is not null
            ? LcuResult<byte[]>.Success(bytes)
            : new LcuError(LcuErrorKind.HttpError, $"{assetPath} isn't in the client's plugin files.");
    }
}
