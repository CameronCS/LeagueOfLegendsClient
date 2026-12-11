namespace LeagueCompanion.Lcu.Dtos;

/// <summary>
/// One stack of Hextech loot from <c>GET /lol-loot/v1/player-loot</c>: a chest, a key, an essence, a shard...
/// Confirmed against a live client.
/// </summary>
public sealed record LootItem
{
    /// <summary>"CHAMPION_SKIN_RENTAL_142033", "MATERIAL_key", "CURRENCY_cosmetic"... Empty for a placeholder entry.</summary>
    public string? LootId { get; init; }

    public string? LootName { get; init; }

    /// <summary>"SKIN_RENTAL", "CHAMPION_RENTAL", "CHEST", "MATERIAL", "CURRENCY"...</summary>
    public string? Type { get; init; }

    /// <summary>The client's tab: "CHEST", "CHAMPION", "SKIN", "WARDSKIN", "SUMMONERICON", "EMOTE", "ETERNALS"... or empty.</summary>
    public string? DisplayCategories { get; init; }

    public int Count { get; init; }

    /// <summary>Set for chests and currencies; often empty for shards (see <see cref="ItemDesc"/>).</summary>
    public string? LocalizedName { get; init; }

    public string? LocalizedDescription { get; init; }

    /// <summary>The shard's item, e.g. "Dark Star Zoe".</summary>
    public string? ItemDesc { get; init; }

    /// <summary>"DEFAULT", "EPIC", "LEGENDARY", "MYTHIC", "ULTIMATE".</summary>
    public string? Rarity { get; init; }

    public int DisenchantValue { get; init; }

    /// <summary>What disenchanting gives, e.g. "CURRENCY_cosmetic".</summary>
    public string? DisenchantLootName { get; init; }

    public int UpgradeEssenceValue { get; init; }

    /// <summary>The essence unlocking costs, e.g. "CURRENCY_cosmetic".</summary>
    public string? UpgradeEssenceName { get; init; }

    /// <summary>Store value in RP.</summary>
    public int Value { get; init; }

    /// <summary>"OWNED" when the champion a skin shard belongs to is owned. Not the skin itself: see <see cref="ItemStatus"/>.</summary>
    public string? ParentItemStatus { get; init; }

    /// <summary>"OWNED" when what the shard unlocks (the skin, the champion...) is owned already; "NONE" otherwise.</summary>
    public string? ItemStatus { get; init; }

    public string? TilePath { get; init; }

    public string? SplashPath { get; init; }

    public bool IsRental { get; init; }

    public bool IsNew { get; init; }
}

/// <summary>One way to craft with an item, from <c>GET /lol-loot/v1/recipes/initial-item/{lootId}</c>.</summary>
public sealed record LootRecipe
{
    /// <summary>"SKIN_RENTAL_disenchant", "SKIN_upgrade", "CHEST_generic_OPEN"...</summary>
    public string? RecipeName { get; init; }

    /// <summary>"OPEN", "DISENCHANT", "UPGRADE", "REROLL", "FORGE"...</summary>
    public string? Type { get; init; }

    /// <summary>Set for some (chests): "Hextech Chest".</summary>
    public string? ContextMenuText { get; init; }

    public string? RequirementText { get; init; }

    public string? Description { get; init; }

    /// <summary>What goes in. One loot id per slot is sent when crafting.</summary>
    public List<LootRecipeSlot>? Slots { get; init; }

    public List<LootRecipeOutput>? Outputs { get; init; }
}

public sealed record LootRecipeSlot
{
    public int SlotNumber { get; init; }

    /// <summary>The items that fit this slot (only ones I own). Empty when I own none.</summary>
    public List<string>? LootIds { get; init; }

    public int Quantity { get; init; }
}

public sealed record LootRecipeOutput
{
    public string? LootName { get; init; }

    public int Quantity { get; init; }
}
