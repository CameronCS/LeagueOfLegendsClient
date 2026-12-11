using System.Globalization;
using System.Text;
using System.Text.Json;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Lcu.Endpoints;
using Microsoft.Extensions.Logging;

namespace LeagueCompanion.Core.Loot;

/// <summary>The loot screen's tabs.</summary>
public enum LootCategory
{
    Chests,
    Champions,
    Skins,
    Eternals,
    Cosmetics,
    Other,
}

/// <summary>One stack of loot, shaped for the UI.</summary>
/// <param name="Rarity">"epic", "legendary", "mythic", "ultimate", or "" for ordinary items.</param>
/// <param name="AlreadyOwned">A shard for a champion or skin I own already: disenchanting it loses nothing.</param>
/// <param name="Value">Store price in RP, for sorting and for picking cheap shards to reroll.</param>
public sealed record LootEntry(
    string Id,
    string Name,
    LootCategory Category,
    int Count,
    string Rarity,
    string? Description,
    string? TilePath,
    bool AlreadyOwned,
    bool IsNew,
    int Value = 0);

/// <summary>A reroll: trade <paramref name="Picks"/> shards for a random permanent one.</summary>
/// <param name="Eligible">The shards it takes (only ones I own).</param>
public sealed record LootReroll(string RecipeName, IReadOnlyList<string> Eligible, int Picks);

/// <summary>Something a craft gave, with its art, for the reveal.</summary>
/// <param name="Delta">How many came in.</param>
/// <param name="Rarity">As <see cref="LootEntry.Rarity"/>.</param>
public sealed record LootGain(
    string Id,
    string Name,
    int Delta,
    string Rarity,
    LootCategory Category,
    string? TilePath,
    string? SplashPath)
{
    /// <summary>"+270 Orange Essence".</summary>
    public string Text => $"+{Delta.ToString("N0", CultureInfo.CurrentCulture)} {Name}";
}

/// <summary>Everything an item offers: buttons, and a reroll if it can go into one.</summary>
public sealed record LootOptions(IReadOnlyList<LootAction> Actions, LootReroll? Reroll);

/// <summary>Essences, keys and the like, for the header.</summary>
public sealed record LootWallet(int BlueEssence, int OrangeEssence, int MythicEssence, int Keys, int KeyFragments)
{
    public static readonly LootWallet Empty = new(0, 0, 0, 0, 0);
}

public enum LootActionKind
{
    Open,
    Disenchant,
    Upgrade,
    Forge,
    Other,
}

/// <summary>One thing you can do with an item: open it, disenchant it, unlock it...</summary>
/// <param name="LootIds">One per recipe slot, in order: what gets sent to craft.</param>
/// <param name="Label">"Disenchant: +270 Orange Essence".</param>
/// <param name="CanDo">False when something it needs is missing; <paramref name="Missing"/> says what.</param>
/// <param name="NeedsConfirm">Spends or destroys something: the UI asks first.</param>
/// <param name="MaxRepeat">How many times in one go, as far as the item stack and ingredients allow.</param>
public sealed record LootAction(
    string RecipeName,
    LootActionKind Kind,
    string Label,
    IReadOnlyList<string> LootIds,
    bool CanDo,
    string? Missing,
    bool NeedsConfirm,
    int MaxRepeat);

/// <summary>Reads Hextech loot and crafts with it.</summary>
public sealed class LootService(ILootApi api, ICollectionApi collection, ILogger<LootService> logger)
{
    private Dictionary<int, SkinJson>? _skinData;

    private static readonly IReadOnlyDictionary<string, string> CurrencyNames = new Dictionary<string, string>
    {
        ["CURRENCY_champion"] = "Blue Essence",
        ["CURRENCY_cosmetic"] = "Orange Essence",
        ["CURRENCY_mythic"] = "Mythic Essence",
        ["CURRENCY_RP"] = "RP",
        ["MATERIAL_key"] = "Hextech Key",
        ["MATERIAL_key_fragment"] = "Key Fragment",
    };

    private IReadOnlyDictionary<string, int> _counts = new Dictionary<string, int>();
    private IReadOnlyDictionary<string, LootItem> _raw = new Dictionary<string, LootItem>();

    public IReadOnlyList<LootEntry> Items { get; private set; } = [];

    public LootWallet Wallet { get; private set; } = LootWallet.Empty;

    public async Task<LcuResult> RefreshAsync(CancellationToken ct = default)
    {
        var result = await api.GetPlayerLootAsync(ct);
        if (!result.IsSuccess)
        {
            logger.LogWarning("Couldn't load loot: {Error}", result.Error);
            return result.Error;
        }

        var loot = result.Value.Where(i => !string.IsNullOrEmpty(i.LootId) && i.Count > 0).ToList();
        _counts = loot.GroupBy(i => i.LootId!).ToDictionary(g => g.Key, g => g.Sum(i => i.Count));
        _raw = loot.GroupBy(i => i.LootId!).ToDictionary(g => g.Key, g => g.First());
        Wallet = new LootWallet(
            CountOf("CURRENCY_champion"), CountOf("CURRENCY_cosmetic"), CountOf("CURRENCY_mythic"),
            CountOf("MATERIAL_key"), CountOf("MATERIAL_key_fragment"));
        Items = [.. loot.Where(i => i.Type != "CURRENCY")
            .Select(ToEntry)
            .OrderBy(e => e.Category)
            .ThenByDescending(e => RarityRank(e.Rarity))
            .ThenBy(e => e.Name, StringComparer.CurrentCulture)];
        return LcuResult.Success();
    }

    /// <summary>What can be done with an item: its buttons, plus the reroll it can go into (picked by hand).</summary>
    public async Task<LcuResult<LootOptions>> GetOptionsAsync(LootEntry entry, CancellationToken ct = default)
    {
        var result = await api.GetRecipesAsync(entry.Id, ct);
        if (!result.IsSuccess)
            return result.Error;

        var item = _raw.GetValueOrDefault(entry.Id);
        return LcuResult<LootOptions>.Success(new LootOptions(
            [.. result.Value.Select(r => ToAction(r, entry, item, _counts)).OfType<LootAction>()],
            result.Value.Select(ToReroll).OfType<LootReroll>().FirstOrDefault()));
    }

    /// <summary>How many of an item I have, for picking the same shard more than once.</summary>
    public int CountOf(string id) => _counts.GetValueOrDefault(id);

    /// <summary>Crafts, then reloads. Returns what it gave, e.g. ["+270 Orange Essence"]; empty if the client didn't say.</summary>
    public Task<LcuResult<IReadOnlyList<LootGain>>> CraftAsync(LootAction action, int repeat = 1, CancellationToken ct = default) =>
        CraftCoreAsync(action.RecipeName, action.LootIds, Math.Clamp(repeat, 1, Math.Max(1, action.MaxRepeat)), ct);

    /// <summary>Rerolls the picked shards (one id per pick; the same id twice uses two of a stack).</summary>
    public Task<LcuResult<IReadOnlyList<LootGain>>> RerollAsync(LootReroll reroll, IReadOnlyList<string> picks, CancellationToken ct = default)
    {
        if (CheckPicks(reroll, picks, _counts) is { } problem)
            return Task.FromResult<LcuResult<IReadOnlyList<LootGain>>>(new LcuError(LcuErrorKind.InvalidRequest, problem));
        return CraftCoreAsync(reroll.RecipeName, picks, 1, ct, checkCollection: true);
    }

    /// <summary>Null when the picks make a valid reroll; otherwise what's wrong with them.</summary>
    internal static string? CheckPicks(LootReroll reroll, IReadOnlyList<string> picks, IReadOnlyDictionary<string, int> counts)
    {
        if (picks.Count != reroll.Picks)
            return $"Pick {reroll.Picks} shards to reroll.";
        if (picks.FirstOrDefault(p => !reroll.Eligible.Contains(p)) is { } wrong)
            return $"{wrong} can't go into this reroll.";
        if (picks.GroupBy(p => p).FirstOrDefault(g => g.Count() > counts.GetValueOrDefault(g.Key)) is { } tooMany)
            return $"You only have {counts.GetValueOrDefault(tooMany.Key)} of one of those shards.";
        return null;
    }

    internal static LootReroll? ToReroll(LootRecipe recipe)
    {
        if (recipe.Type != "REROLL" || string.IsNullOrEmpty(recipe.RecipeName) || recipe.Slots is not { Count: > 0 } slots)
            return null;
        var eligible = slots.SelectMany(s => s.LootIds ?? []).Distinct().ToList();
        var picks = slots.Sum(s => Math.Max(1, s.Quantity));
        return eligible.Count == 0 ? null : new LootReroll(recipe.RecipeName!, eligible, picks);
    }

    private async Task<LcuResult<IReadOnlyList<LootGain>>> CraftCoreAsync(
        string recipeName, IReadOnlyList<string> lootIds, int repeat, CancellationToken ct, bool checkCollection = false)
    {
        var before = _counts;
        // Rerolls put the permanent skin straight into the collection, never into loot.
        var skinsBefore = checkCollection ? await OwnedSkinsAsync(ct) : null;
        var result = await api.CraftAsync(recipeName, lootIds, repeat, ct);

        // A craft that worked but replied with nothing (or something unexpected) still worked.
        IReadOnlyList<LootGain> fromReply;
        if (result.IsSuccess)
            fromReply = Gains(result.Value);
        else if (result.Error.Kind == LcuErrorKind.InvalidResponse)
            fromReply = [];
        else
        {
            logger.LogWarning("Craft {Recipe} failed: {Error}", recipeName, result.Error);
            return result.Error;
        }

        logger.LogInformation("Crafted {Recipe} x{Repeat}", recipeName, repeat);
        await RefreshAsync(ct);

        // What actually went up in the loot is the surest answer, but not the whole answer: a reroll's skin
        // goes to the collection (and comes with essence, which does show in loot). So everything is merged.
        var gains = Merge(Diff(before, _counts, _raw), fromReply);
        if (skinsBefore is not null)
            gains = Merge(gains, await NewSkinsAsync(skinsBefore, ct));
        return LcuResult<IReadOnlyList<LootGain>>.Success(gains);
    }

    /// <summary>Both lists, without repeating an item; the rarest first, essence and keys last.</summary>
    internal static IReadOnlyList<LootGain> Merge(IReadOnlyList<LootGain> first, IReadOnlyList<LootGain> second)
    {
        var ids = first.Select(g => g.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. first.Concat(second.Where(g => !ids.Contains(g.Id)))
            .OrderByDescending(g => g.Category == LootCategory.Other ? -1 : RarityRank(g.Rarity))];
    }

    private async Task<HashSet<int>?> OwnedSkinsAsync(CancellationToken ct)
    {
        var result = await collection.GetInventoryAsync("CHAMPION_SKIN", ct);
        return result.IsSuccess ? result.Value.Select(i => i.ItemId).ToHashSet() : null;
    }

    /// <summary>Skins owned now that weren't before. The client adds them a moment after the craft returns.</summary>
    private async Task<IReadOnlyList<LootGain>> NewSkinsAsync(HashSet<int> before, CancellationToken ct)
    {
        List<int> fresh = [];
        for (var attempt = 0; attempt < 6 && fresh.Count == 0; attempt++)
        {
            if (attempt > 0)
                await Task.Delay(400, ct);
            if (await OwnedSkinsAsync(ct) is { } after)
                fresh = [.. after.Except(before)];
        }
        if (fresh.Count == 0)
            return [];

        if (_skinData is null)
        {
            var data = await collection.GetAllSkinsAsync(ct);
            if (data.IsSuccess)
                _skinData = data.Value.Values.GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.First());
        }
        logger.LogInformation("Reroll unlocked skin(s) {Skins}", string.Join(", ", fresh));
        return [.. fresh.Select(id => SkinGain(id, _skinData?.GetValueOrDefault(id)))];
    }

    internal static LootGain SkinGain(int skinId, SkinJson? skin) => new(
        $"CHAMPION_SKIN_{skinId}",
        skin?.Name ?? "New skin",
        1,
        skin?.Rarity switch
        {
            "kEpic" => "epic",
            "kLegendary" => "legendary",
            "kMythic" or "kTranscendent" => "mythic",
            "kUltimate" or "kExalted" => "ultimate",
            _ => "",
        },
        LootCategory.Skins,
        skin?.TilePath,
        skin?.SplashPath ?? skin?.TilePath);

    /// <summary>Stacks that grew (or appeared) between two inventory snapshots.</summary>
    internal static IReadOnlyList<LootGain> Diff(
        IReadOnlyDictionary<string, int> before, IReadOnlyDictionary<string, int> after, IReadOnlyDictionary<string, LootItem> items) =>
        [.. after
            .Select(kv => (Id: kv.Key, Delta: kv.Value - before.GetValueOrDefault(kv.Key)))
            .Where(x => x.Delta > 0 && items.ContainsKey(x.Id))
            .Select(x => ToGain(items[x.Id], x.Delta))
            .OrderByDescending(g => g.Category == LootCategory.Other ? -1 : RarityRank(g.Rarity))];

    /// <summary>A gain from one loot item: used for the reveal of an unlock too, from the shard itself.</summary>
    public LootGain? GainFor(LootEntry entry) =>
        _raw.TryGetValue(entry.Id, out var item) ? ToGain(item, 1) with { Name = NameOf(item with { Type = "" }) } : null;

    internal static LootGain ToGain(LootItem item, int delta) => new(
        item.LootId ?? "",
        NameOf(item),
        delta,
        item.Rarity is null or "DEFAULT" or "NONE" ? "" : item.Rarity.ToLowerInvariant(),
        CategoryOf(item),
        string.IsNullOrEmpty(item.TilePath) ? null : item.TilePath,
        string.IsNullOrEmpty(item.SplashPath) ? item.TilePath : item.SplashPath);

    internal static LootAction? ToAction(LootRecipe recipe, LootEntry entry, LootItem? item, IReadOnlyDictionary<string, int> counts)
    {
        var kind = recipe.Type switch
        {
            "OPEN" => LootActionKind.Open,
            "DISENCHANT" => LootActionKind.Disenchant,
            "UPGRADE" => LootActionKind.Upgrade,
            "FORGE" => LootActionKind.Forge,
            "REROLL" => (LootActionKind?)null,
            _ => LootActionKind.Other,
        };
        if (kind is null || string.IsNullOrEmpty(recipe.RecipeName))
            return null;

        // Fill each slot: the item itself where it fits, otherwise the first thing I have enough of.
        var ids = new List<string>();
        string? missing = null;
        var maxRepeat = int.MaxValue;
        var slots = (recipe.Slots ?? []).OrderBy(s => s.SlotNumber).ToList();
        foreach (var slot in slots)
        {
            var need = Math.Max(1, slot.Quantity);
            var fits = slot.LootIds ?? [];
            var pick = fits.Contains(entry.Id) ? entry.Id : fits.FirstOrDefault(id => counts.GetValueOrDefault(id) >= need);
            if (pick is null)
            {
                // The first slot is what the recipe works on. Nothing of mine fits it (a key lists every kind of
                // chest): not worth a disabled button.
                if (fits.Count == 0 && slot == slots[0])
                    return null;
                missing ??= fits.Count > 0 ? $"Needs {need:N0} {NameOfId(fits[0])}"
                    : kind == LootActionKind.Open ? "Needs a Hextech Key"
                    : "Needs something you don't have";
                continue;
            }
            ids.Add(pick);
            maxRepeat = Math.Min(maxRepeat, counts.GetValueOrDefault(pick) / need);
        }

        var currencySlot = (recipe.Slots ?? []).FirstOrDefault(s => s.LootIds?.Any(id => id.StartsWith("CURRENCY_", StringComparison.Ordinal)) == true);
        var label = kind switch
        {
            LootActionKind.Open => recipe.Slots?.Any(s => s.LootIds?.Contains("MATERIAL_key") == true) == true ? "Open with a key" : "Open",
            LootActionKind.Disenchant => item is { DisenchantValue: > 0 }
                ? $"Disenchant: +{item.DisenchantValue:N0} {NameOfId(item.DisenchantLootName ?? recipe.Outputs?.FirstOrDefault()?.LootName)}"
                : "Disenchant",
            LootActionKind.Upgrade => currencySlot is not null
                ? $"Unlock: {currencySlot.Quantity:N0} {NameOfId(currencySlot.LootIds![0])}"
                : "Unlock",
            LootActionKind.Forge => recipe.RecipeName!.Contains("key", StringComparison.OrdinalIgnoreCase) ? "Forge a key" : "Forge",
            _ => !string.IsNullOrWhiteSpace(recipe.ContextMenuText) ? recipe.ContextMenuText! : Humanize(recipe.Type ?? "Craft"),
        };

        var canDo = missing is null && ids.Count > 0;
        return new LootAction(
            recipe.RecipeName!,
            kind.Value,
            label,
            ids,
            canDo,
            canDo ? null : missing ?? "Can't craft this right now",
            NeedsConfirm: kind is LootActionKind.Disenchant or LootActionKind.Upgrade,
            MaxRepeat: canDo ? Math.Max(1, maxRepeat == int.MaxValue ? 1 : maxRepeat) : 0);
    }

    /// <summary>What a craft reply says came in: {"added" / "redeemed": [{"deltaCount", "playerLoot"}]}.</summary>
    internal static IReadOnlyList<LootGain> Gains(JsonElement reply)
    {
        if (reply.ValueKind != JsonValueKind.Object)
            return [];

        var gains = new List<LootGain>();
        foreach (var listName in new[] { "added", "redeemed" })
        {
            if (!reply.TryGetProperty(listName, out var list) || list.ValueKind != JsonValueKind.Array)
                continue;
            foreach (var change in list.EnumerateArray())
            {
                if (change.ValueKind != JsonValueKind.Object)
                    continue;
                var delta = change.TryGetProperty("deltaCount", out var d) && d.TryGetInt32(out var n) ? n : 1;
                if (delta <= 0 || !change.TryGetProperty("playerLoot", out var loot) || loot.ValueKind != JsonValueKind.Object)
                    continue;
                var item = loot.Deserialize<LootItem>(LcuJsonOptions);
                if (item?.LootId is { Length: > 0 })
                    gains.Add(ToGain(item, delta));
            }
        }
        return gains;
    }

    private static readonly JsonSerializerOptions LcuJsonOptions = new(JsonSerializerDefaults.Web);

    internal static LootEntry ToEntry(LootItem item) => new(
        item.LootId!,
        NameOf(item),
        CategoryOf(item),
        item.Count,
        item.Rarity is null or "DEFAULT" or "NONE" ? "" : item.Rarity.ToLowerInvariant(),
        string.IsNullOrWhiteSpace(item.LocalizedDescription) ? null : item.LocalizedDescription,
        string.IsNullOrEmpty(item.TilePath) ? null : item.TilePath,
        // ItemStatus is the thing itself (the skin); ParentItemStatus is its champion, which says nothing
        // about whether you own the skin.
        item.ItemStatus == "OWNED",
        item.IsNew,
        item.Value);

    internal static string NameOf(LootItem item)
    {
        if (CurrencyNames.TryGetValue(item.LootId ?? "", out var known))
            return known;
        var name = !string.IsNullOrWhiteSpace(item.LocalizedName) ? item.LocalizedName!
            : !string.IsNullOrWhiteSpace(item.ItemDesc) ? item.ItemDesc!
            : Humanize(item.LootName ?? item.LootId ?? "Item");
        return item.Type?.EndsWith("_RENTAL", StringComparison.Ordinal) == true ? $"{name} shard" : name;
    }

    private static string NameOfId(string? id) =>
        id is not null && CurrencyNames.TryGetValue(id, out var name) ? name : Humanize(id ?? "item");

    internal static LootCategory CategoryOf(LootItem item) => (item.DisplayCategories, item.Type) switch
    {
        ("CHEST", _) or (_, "CHEST") or (_, "MATERIAL") => LootCategory.Chests,
        ("CHAMPION", _) or (_, "CHAMPION" or "CHAMPION_RENTAL") => LootCategory.Champions,
        ("SKIN", _) or (_, "SKIN" or "SKIN_RENTAL") => LootCategory.Skins,
        ("ETERNALS", _) or (_, "STATSTONE" or "STATSTONE_SHARD") => LootCategory.Eternals,
        ("WARDSKIN" or "SUMMONERICON" or "EMOTE" or "COMPANION", _) => LootCategory.Cosmetics,
        (_, "WARDSKIN" or "WARDSKIN_RENTAL" or "SUMMONERICON" or "EMOTE" or "COMPANION") => LootCategory.Cosmetics,
        _ => LootCategory.Other,
    };

    private static int RarityRank(string rarity) => rarity switch
    {
        "ultimate" => 4,
        "mythic" => 3,
        "legendary" => 2,
        "epic" => 1,
        _ => 0,
    };

    /// <summary>"CHEST_generic_OPEN" → "Chest generic open".</summary>
    internal static string Humanize(string code)
    {
        var text = new StringBuilder();
        foreach (var ch in code)
            text.Append(ch == '_' ? ' ' : char.ToLowerInvariant(ch));
        var result = text.ToString().Trim();
        return result.Length == 0 ? "Item" : char.ToUpper(result[0], CultureInfo.InvariantCulture) + result[1..];
    }
}
