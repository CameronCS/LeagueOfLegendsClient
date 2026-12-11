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
        CachedAsync<List<ChampionSummary>>("champion-summary", $"{Assets}/champion-summary.json", ct);

    public Task<LcuResult<List<OwnedChampion>>> GetOwnedChampionsAsync(CancellationToken ct = default) =>
        client.GetAsync<List<OwnedChampion>>("/lol-champions/v1/owned-champions-minimal", ct);

    public Task<LcuResult<List<SummonerSpell>>> GetSummonerSpellsAsync(CancellationToken ct = default) =>
        CachedAsync<List<SummonerSpell>>("summoner-spells", $"{Assets}/summoner-spells.json", ct);

    public Task<LcuResult<List<ItemData>>> GetItemsAsync(CancellationToken ct = default) =>
        CachedAsync<List<ItemData>>("items", $"{Assets}/items.json", ct);

    public Task<LcuResult<List<PerkData>>> GetPerksAsync(CancellationToken ct = default) =>
        CachedAsync<List<PerkData>>("perks", $"{Assets}/perks.json", ct);

    public Task<LcuResult<PerkStyles>> GetPerkStylesAsync(CancellationToken ct = default) =>
        CachedAsync<PerkStyles>("perkstyles", $"{Assets}/perkstyles.json", ct);

    // The static lists (champions, items, runes...) only change with a patch, so a copy on disk saves re-downloading
    // them on every connect. A copy is trusted only while the client reports the game version it was saved under.
    private static readonly string CacheDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LeagueCompanion", "cache");

    private readonly SemaphoreSlim _versionGate = new(1, 1);
    private string? _version;

    private async Task<string?> GameVersionAsync(CancellationToken ct)
    {
        if (_version is not null)
            return _version;

        await _versionGate.WaitAsync(ct);
        try
        {
            if (_version is null)
            {
                var result = await client.GetAsync<string>("/lol-patch/v1/game-version", ct);
                if (result.IsSuccess && !string.IsNullOrWhiteSpace(result.Value))
                    _version = result.Value;
            }
            return _version;
        }
        finally
        {
            _versionGate.Release();
        }
    }

    private async Task<LcuResult<T>> CachedAsync<T>(string name, string path, CancellationToken ct)
    {
        var version = await GameVersionAsync(ct);
        if (version is null)
            return await client.GetAsync<T>(path, ct); // no version, no safe cache

        var file = Path.Combine(CacheDirectory, $"{name}.json");
        var stamp = Path.Combine(CacheDirectory, $"{name}.version");

        try
        {
            if (File.Exists(file) && File.Exists(stamp) && await File.ReadAllTextAsync(stamp, ct) == version)
            {
                await using var stream = File.OpenRead(file);
                var cached = await System.Text.Json.JsonSerializer.DeserializeAsync<T>(stream, LcuJson.Options, ct);
                if (cached is not null)
                    return LcuResult<T>.Success(cached);
            }
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            // A damaged or unreadable copy just means we download it again.
        }

        var fresh = await client.GetAsync<T>(path, ct);
        if (fresh.IsSuccess)
        {
            try
            {
                Directory.CreateDirectory(CacheDirectory);
                // Write to a temp file and swap it in, so a crash can't leave half a file behind.
                var temp = file + ".tmp";
                await using (var stream = File.Create(temp))
                    await System.Text.Json.JsonSerializer.SerializeAsync(stream, fresh.Value, LcuJson.Options, ct);
                File.Move(temp, file, overwrite: true);
                await File.WriteAllTextAsync(stamp, version, ct);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Caching is a bonus; never fail the load because of it.
            }
        }
        return fresh;
    }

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
