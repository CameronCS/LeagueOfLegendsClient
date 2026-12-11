using System.Globalization;
using LeagueCompanion.Core.GameData;
using LeagueCompanion.Core.Summoner;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Lcu.Endpoints;
using Microsoft.Extensions.Logging;

namespace LeagueCompanion.Core.Collection;

/// <summary>A champion as the Collection shows it: ownership and my mastery.</summary>
/// <param name="LastPlayed">Null if never played.</param>
public sealed record CollectionChampion(
    int Id,
    string Name,
    IReadOnlyList<string> Roles,
    string? IconPath,
    bool Owned,
    bool FreeToPlay,
    int MasteryLevel,
    long MasteryPoints,
    DateTimeOffset? LastPlayed,
    bool GamePass = false);

/// <param name="Owned">Null when ownership couldn't be loaded (the skin is still shown).</param>
public sealed record CollectionSkin(
    int Id,
    string Name,
    bool IsBase,
    bool? Owned,
    string? SplashPath,
    string? TilePath,
    int ChromaCount);

public enum CollectionKind
{
    Skin,
    Icon,
    Ward,
    Emote,
}

/// <summary>A cosmetic in one of the Collection's item tabs.</summary>
/// <param name="Detail">Skins: the champion's name. Icons: the release year.</param>
/// <param name="AcquiredAt">When I got it, as the client's sortable timestamp text; null if not owned.</param>
/// <param name="ChampionId">Skins only.</param>
public sealed record CollectionItem(
    CollectionKind Kind,
    int Id,
    string Name,
    string? Detail,
    string? ImagePath,
    bool Owned,
    string? AcquiredAt,
    int ChampionId = 0);

/// <summary>My Honor standing.</summary>
/// <param name="Level">0–5.</param>
/// <param name="Checkpoint">Progress within the level.</param>
public sealed record HonorStatus(int Level, int Checkpoint, bool RewardsLocked);

/// <summary>A champion's page in the Collection: title and skins, base skin first.</summary>
public sealed record ChampionCollectionDetails(int ChampionId, string Title, IReadOnlyList<CollectionSkin> Skins);

/// <summary>Loads the Collection: every champion with ownership and mastery, and a champion's skins on demand.</summary>
public sealed class CollectionService(
    IGameDataApi gameDataApi,
    ICollectionApi api,
    IProfileApi profileApi,
    GameDataService gameData,
    SummonerService summoner,
    ILogger<CollectionService> logger)
{
    public async Task<LcuResult<IReadOnlyList<CollectionChampion>>> LoadChampionsAsync(CancellationToken ct = default)
    {
        if (gameData.Champions.Count == 0)
            await gameData.RefreshAsync(ct);
        if (gameData.Champions.Count == 0)
            return new LcuError(LcuErrorKind.InvalidRequest, "Champion data isn't loaded yet.");

        var ownedTask = gameDataApi.GetOwnedChampionsAsync(ct);
        var puuid = summoner.Summoner?.Puuid;
        var masteryTask = string.IsNullOrEmpty(puuid)
            ? Task.FromResult<LcuResult<List<ChampionMasteryDto>>>(new LcuError(LcuErrorKind.InvalidRequest, "Not signed in."))
            : profileApi.GetChampionMasteryAsync(puuid, ct);
        await Task.WhenAll(ownedTask, masteryTask);

        var owned = ownedTask.Result;
        if (!owned.IsSuccess)
            logger.LogWarning("Collection: couldn't load owned champions: {Error}", owned.Error);
        if (owned.IsSuccess)
            LogOwnershipShapes(owned.Value);
        var mastery = masteryTask.Result;
        if (!mastery.IsSuccess)
            logger.LogWarning("Collection: couldn't load mastery: {Error}", mastery.Error);

        return LcuResult<IReadOnlyList<CollectionChampion>>.Success(
            Build(gameData.Champions, owned.IsSuccess ? owned.Value : null, mastery.IsSuccess ? mastery.Value : null));
    }

    // Game Pass isn't confirmed against a live client: log which ownership shapes exist (and how many champions
    // have each), plus the extra fields, so the real flag can be found in the log.
    private void LogOwnershipShapes(IReadOnlyList<OwnedChampion> owned)
    {
        var shapes = owned.GroupBy(o => (o.Ownership?.Owned, o.Ownership?.XboxGPReward, o.FreeToPlay,
                Extra: string.Join(",", o.Ownership?.AdditionalData?.Select(kv => $"{kv.Key}={kv.Value}") ?? [])))
            .Select(g => $"owned={g.Key.Owned} xboxGP={g.Key.XboxGPReward} f2p={g.Key.FreeToPlay} [{g.Key.Extra}] x{g.Count()}");
        logger.LogInformation("Collection: ownership shapes:\n{Shapes}", string.Join("\n", shapes));
    }

    public async Task<LcuResult<ChampionCollectionDetails>> LoadDetailsAsync(int championId, CancellationToken ct = default)
    {
        var detailsTask = api.GetChampionDetailsAsync(championId, ct);
        var summonerId = summoner.Summoner?.SummonerId ?? 0;
        var inventoryTask = summonerId > 0
            ? api.GetSkinInventoryAsync(summonerId, championId, ct)
            : Task.FromResult<LcuResult<List<InventorySkin>>>(new LcuError(LcuErrorKind.InvalidRequest, "Not signed in."));
        await Task.WhenAll(detailsTask, inventoryTask);

        var details = detailsTask.Result;
        if (!details.IsSuccess)
        {
            logger.LogWarning("Collection: couldn't load champion {ChampionId}: {Error}", championId, details.Error);
            return details.Error;
        }

        var inventory = inventoryTask.Result;
        if (!inventory.IsSuccess)
            logger.LogWarning("Collection: couldn't load skin ownership for {ChampionId}: {Error}", championId, inventory.Error);

        return LcuResult<ChampionCollectionDetails>.Success(
            BuildDetails(details.Value, inventory.IsSuccess ? inventory.Value : null));
    }

    public Task<LcuResult<IReadOnlyList<CollectionItem>>> LoadItemsAsync(CollectionKind kind, CancellationToken ct = default) =>
        kind switch
        {
            CollectionKind.Skin => LoadSkinsAsync(ct),
            CollectionKind.Icon => LoadAsync(kind, "SUMMONER_ICON", api.GetSummonerIconsAsync(ct),
                (List<SummonerIconJson> icons) => icons.Select(i => (i.Id, i.Title, i.YearReleased > 0 ? i.YearReleased.ToString(System.Globalization.CultureInfo.InvariantCulture) : null,
                    (string?)$"/lol-game-data/assets/v1/profile-icons/{i.Id}.jpg", 0)), ct),
            CollectionKind.Ward => LoadAsync(kind, "WARD_SKIN", api.GetWardSkinsAsync(ct),
                (List<WardSkinJson> wards) => wards.Select(w => (w.Id, w.Name, (string?)null, w.WardImagePath, 0)), ct),
            _ => LoadAsync(kind, "EMOTE", api.GetEmotesAsync(ct),
                (List<EmoteJson> emotes) => emotes.Select(e => (e.Id, e.Name, (string?)null, e.InventoryIcon, 0)), ct),
        };

    public async Task<LcuResult<HonorStatus>> LoadHonorAsync(CancellationToken ct = default)
    {
        var result = await api.GetHonorProfileAsync(ct);
        if (!result.IsSuccess)
        {
            logger.LogWarning("Collection: couldn't load honor: {Error}", result.Error);
            return result.Error;
        }

        // Logged in full until the shape is confirmed against a live client.
        logger.LogInformation("Collection: honor profile {Profile}", result.Value);
        var p = result.Value;
        return LcuResult<HonorStatus>.Success(new HonorStatus(Math.Clamp(p.HonorLevel, 0, 5), Math.Max(0, p.Checkpoint), p.RewardsLocked));
    }

    /// <summary>Sets my profile icon. The summoner update is pushed back, so the header follows.</summary>
    public async Task<LcuResult> SetProfileIconAsync(int iconId)
    {
        var result = await api.SetProfileIconAsync(iconId);
        if (!result.IsSuccess)
            logger.LogWarning("Collection: couldn't set profile icon {IconId}: {Error}", iconId, result.Error);
        else
            await summoner.RefreshAsync();
        return result;
    }

    private async Task<LcuResult<IReadOnlyList<CollectionItem>>> LoadSkinsAsync(CancellationToken ct)
    {
        if (gameData.Champions.Count == 0)
            await gameData.RefreshAsync(ct);

        // Champion names, and which champion ids are real (not mode-specific copies).
        var champions = gameData.Champions.GroupBy(c => c.Name).Select(g => g.MinBy(c => c.Id)!)
            .ToDictionary(c => c.Id, c => c.Name);

        return await LoadAsync(CollectionKind.Skin, "CHAMPION_SKIN", api.GetAllSkinsAsync(ct),
            (Dictionary<string, SkinJson> skins) => skins.Values
                // Skin ids are championId * 1000 + n; base skins aren't collectibles.
                .Where(s => !s.IsBase && champions.ContainsKey(s.Id / 1000))
                .Select(s => (s.Id, s.Name, (string?)champions[s.Id / 1000], s.TilePath, s.Id / 1000)), ct);
    }

    private async Task<LcuResult<IReadOnlyList<CollectionItem>>> LoadAsync<T>(
        CollectionKind kind,
        string inventoryType,
        Task<LcuResult<T>> catalogTask,
        Func<T, IEnumerable<(int Id, string? Name, string? Detail, string? ImagePath, int ChampionId)>> entries,
        CancellationToken ct)
    {
        var inventoryTask = api.GetInventoryAsync(inventoryType, ct);
        await Task.WhenAll(catalogTask, inventoryTask);

        var catalog = catalogTask.Result;
        if (!catalog.IsSuccess)
        {
            logger.LogWarning("Collection: couldn't load the {Kind} list: {Error}", kind, catalog.Error);
            return catalog.Error;
        }

        var inventory = inventoryTask.Result;
        if (!inventory.IsSuccess)
        {
            // Without ownership the tab would claim you own nothing, so say so instead.
            logger.LogWarning("Collection: couldn't load owned {Kind}s: {Error}", kind, inventory.Error);
            return inventory.Error;
        }

        return LcuResult<IReadOnlyList<CollectionItem>>.Success(BuildItems(kind, entries(catalog.Value), inventory.Value));
    }

    /// <summary>
    /// The client's purchase dates come as "20261113T172259.000Z", but things granted outside the store (a
    /// rerolled skin) come as ISO "2026-12-11T10:29:07.123Z". As text those sort wrong against each other,
    /// so both become the compact form.
    /// </summary>
    internal static string SortableDate(string? date)
    {
        if (string.IsNullOrWhiteSpace(date))
            return "";
        if (!date.Contains('-', StringComparison.Ordinal))
            return date;
        return DateTimeOffset.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
            ? parsed.UtcDateTime.ToString("yyyyMMdd'T'HHmmss.fff'Z'", CultureInfo.InvariantCulture)
            : date;
    }

    internal static IReadOnlyList<CollectionItem> BuildItems(
        CollectionKind kind,
        IEnumerable<(int Id, string? Name, string? Detail, string? ImagePath, int ChampionId)> entries,
        IReadOnlyList<InventoryItem> inventory)
    {
        var acquired = inventory.GroupBy(i => i.ItemId).ToDictionary(g => g.Key, g => SortableDate(g.First().PurchaseDate));

        return entries
            .Where(e => e.Id >= 0 && !string.IsNullOrWhiteSpace(e.Name))
            .GroupBy(e => e.Id)
            .Select(g => g.First())
            .Select(e => new CollectionItem(
                kind,
                e.Id,
                e.Name!.Trim(),
                e.Detail,
                e.ImagePath,
                acquired.ContainsKey(e.Id),
                acquired.GetValueOrDefault(e.Id),
                e.ChampionId))
            .ToList();
    }

    internal static IReadOnlyList<CollectionChampion> Build(
        IEnumerable<ChampionInfo> champions, IReadOnlyList<OwnedChampion>? owned, IReadOnlyList<ChampionMasteryDto>? mastery)
    {
        var ownedById = owned?.GroupBy(o => o.Id).ToDictionary(g => g.Key, g => g.First()) ?? [];
        var masteryById = mastery?.GroupBy(m => m.ChampionId).ToDictionary(g => g.Key, g => g.First()) ?? [];

        // Champion data holds mode-specific copies under the same names (e.g. ids 600xx): one per name, lowest id.
        return champions.GroupBy(c => c.Name).Select(g => g.MinBy(c => c.Id)!)
            .Select(c =>
            {
                var o = ownedById.GetValueOrDefault(c.Id);
                var m = masteryById.GetValueOrDefault(c.Id);
                return new CollectionChampion(
                    c.Id,
                    c.Name,
                    c.Roles,
                    c.IconPath,
                    // Without inventory data, fall back to what game data already knows.
                    Owned: owned is null ? c.IsAvailable : o?.Ownership?.Owned == true,
                    FreeToPlay: o?.FreeToPlay == true,
                    m?.ChampionLevel ?? 0,
                    m?.ChampionPoints ?? 0,
                    m is { LastPlayTime: > 0 } ? DateTimeOffset.FromUnixTimeMilliseconds(m.LastPlayTime) : null,
                    GamePass: o?.Ownership?.XboxGPReward == true);
            })
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    internal static ChampionCollectionDetails BuildDetails(ChampionDetails details, IReadOnlyList<InventorySkin>? inventory)
    {
        var ownedIds = inventory?.Where(s => s.Ownership?.Owned == true).Select(s => s.Id).ToHashSet();

        var skins = (details.Skins ?? [])
            .Where(s => !string.IsNullOrEmpty(s.Name))
            .Select(s => new CollectionSkin(
                s.Id,
                s.IsBase ? "Default" : s.Name!,
                s.IsBase,
                // Everyone owning a champion owns its base skin, whatever the inventory says.
                Owned: s.IsBase ? true : ownedIds?.Contains(s.Id),
                s.SplashPath ?? s.UncenteredSplashPath,
                s.TilePath ?? s.LoadScreenPath,
                s.Chromas?.Count ?? 0))
            .OrderByDescending(s => s.IsBase)
            .ThenBy(s => s.Id)
            .ToList();

        return new ChampionCollectionDetails(details.Id, details.Title ?? "", skins);
    }
}
