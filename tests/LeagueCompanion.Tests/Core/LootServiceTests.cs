using System.Globalization;
using System.Text.Json;
using LeagueCompanion.Core.Loot;
using LeagueCompanion.Lcu.Dtos;

namespace LeagueCompanion.Tests.Core;

public class LootServiceTests
{
    private const string Shard = "CHAMPION_SKIN_RENTAL_142033";

    // Labels format numbers for the player's region; pin it so "1,050" reads the same on every machine.
    public LootServiceTests() => CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

    private static readonly LootItem ShardItem = new()
    {
        LootId = Shard,
        LootName = Shard,
        Type = "SKIN_RENTAL",
        DisplayCategories = "SKIN",
        Count = 2,
        ItemDesc = "Dark Star Zoe",
        Rarity = "EPIC",
        DisenchantValue = 270,
        DisenchantLootName = "CURRENCY_cosmetic",
        UpgradeEssenceValue = 1050,
        ItemStatus = "NONE",
        ParentItemStatus = "OWNED", // I own Zoe, not the skin
    };

    private static LootEntry Entry => LootService.ToEntry(ShardItem);

    private static LootRecipe Recipe(string name, string type, params (string[] Ids, int Quantity)[] slots) => new()
    {
        RecipeName = name,
        Type = type,
        Slots = [.. slots.Select((s, i) => new LootRecipeSlot { SlotNumber = i, LootIds = [.. s.Ids], Quantity = s.Quantity })],
    };

    [Fact]
    public void Shard_IsNamedAndSortedAsASkin()
    {
        Assert.Equal("Dark Star Zoe shard", Entry.Name);
        Assert.Equal(LootCategory.Skins, Entry.Category);
        Assert.Equal("epic", Entry.Rarity);
        Assert.False(Entry.AlreadyOwned); // owning the champion doesn't mean owning the skin
    }

    [Fact]
    public void Shard_ForASkinIOwn_IsAlreadyOwned() =>
        Assert.True(LootService.ToEntry(ShardItem with { ItemStatus = "OWNED" }).AlreadyOwned);

    [Fact]
    public void Disenchant_SaysWhatItGives_AndAsksFirst()
    {
        var counts = new Dictionary<string, int> { [Shard] = 2 };

        var action = LootService.ToAction(Recipe("SKIN_RENTAL_disenchant", "DISENCHANT", ([Shard], 1)), Entry, ShardItem, counts)!;

        Assert.Equal("Disenchant: +270 Orange Essence", action.Label);
        Assert.Equal(new[] { Shard }, action.LootIds);
        Assert.True(action.CanDo);
        Assert.True(action.NeedsConfirm);
        Assert.Equal(2, action.MaxRepeat);
    }

    [Fact]
    public void Upgrade_WithoutEnoughEssence_IsDisabledWithAReason()
    {
        var counts = new Dictionary<string, int> { [Shard] = 2, ["CURRENCY_cosmetic"] = 695 };

        var action = LootService.ToAction(
            Recipe("SKIN_upgrade", "UPGRADE", ([Shard], 1), (["CURRENCY_cosmetic"], 1050)), Entry, ShardItem, counts)!;

        Assert.Equal("Unlock: 1,050 Orange Essence", action.Label);
        Assert.False(action.CanDo);
        Assert.Equal("Needs 1,050 Orange Essence", action.Missing);
    }

    [Fact]
    public void Upgrade_WithEnoughEssence_SendsBothIds()
    {
        var counts = new Dictionary<string, int> { [Shard] = 1, ["CURRENCY_cosmetic"] = 5000 };

        var action = LootService.ToAction(
            Recipe("SKIN_upgrade", "UPGRADE", ([Shard], 1), (["CURRENCY_cosmetic"], 1050)), Entry, ShardItem, counts)!;

        Assert.True(action.CanDo);
        Assert.Equal(new[] { Shard, "CURRENCY_cosmetic" }, action.LootIds);
    }

    [Fact]
    public void Reroll_IsLeftOut() =>
        Assert.Null(LootService.ToAction(Recipe("SKIN_reroll", "REROLL", ([Shard], 1), ([Shard], 1), ([Shard], 1)),
            Entry, ShardItem, new Dictionary<string, int> { [Shard] = 3 }));

    [Fact]
    public void Reroll_ReadsEligibleShardsAndPickCount()
    {
        var reroll = LootService.ToReroll(Recipe("SKIN_reroll", "REROLL", ([Shard, "B"], 1), ([Shard, "B"], 1), ([Shard, "B"], 1)))!;

        Assert.Equal("SKIN_reroll", reroll.RecipeName);
        Assert.Equal(3, reroll.Picks);
        Assert.Equal(new[] { Shard, "B" }, reroll.Eligible);
    }

    [Fact]
    public void Reroll_NotARerollRecipe_IsNull() =>
        Assert.Null(LootService.ToReroll(Recipe("SKIN_RENTAL_disenchant", "DISENCHANT", ([Shard], 1))));

    [Theory]
    [InlineData(new[] { "A", "A", "B" }, null)]
    [InlineData(new[] { "A", "B" }, "Pick 3 shards to reroll.")]
    [InlineData(new[] { "A", "B", "X" }, "X can't go into this reroll.")]
    [InlineData(new[] { "B", "B", "A" }, "You only have 1 of one of those shards.")]
    public void RerollPicks_AreChecked(string[] picks, string? problem)
    {
        var reroll = new LootReroll("SKIN_reroll", ["A", "B"], 3);
        var counts = new Dictionary<string, int> { ["A"] = 2, ["B"] = 1 };

        Assert.Equal(problem, LootService.CheckPicks(reroll, picks, counts));
    }

    [Fact]
    public void KeyRecipeForAChestINeverHad_IsHidden()
    {
        var key = new LootItem { LootId = "MATERIAL_key", Type = "MATERIAL", Count = 23 };

        var action = LootService.ToAction(Recipe("CHEST_224_OPEN", "OPEN", ([], 1), (["MATERIAL_key"], 1)),
            LootService.ToEntry(key), key, new Dictionary<string, int> { ["MATERIAL_key"] = 23 });

        Assert.Null(action);
    }

    [Fact]
    public void ChestWithoutKeys_ShowsWhatsMissing()
    {
        var chest = new LootItem { LootId = "CHEST_generic", Type = "CHEST", Count = 2, LocalizedName = "Hextech Chest" };

        var action = LootService.ToAction(Recipe("CHEST_generic_OPEN", "OPEN", (["CHEST_generic"], 1), ([], 1)),
            LootService.ToEntry(chest), chest, new Dictionary<string, int> { ["CHEST_generic"] = 2 })!;

        Assert.False(action.CanDo);
        Assert.Equal("Needs a Hextech Key", action.Missing);
    }

    [Fact]
    public void ChestWithKeys_CanOpenAsManyAsBothAllow()
    {
        var chest = new LootItem { LootId = "CHEST_generic", Type = "CHEST", Count = 5, LocalizedName = "Hextech Chest" };

        var action = LootService.ToAction(Recipe("CHEST_generic_OPEN", "OPEN", (["CHEST_generic"], 1), (["MATERIAL_key"], 1)),
            LootService.ToEntry(chest), chest, new Dictionary<string, int> { ["CHEST_generic"] = 5, ["MATERIAL_key"] = 3 })!;

        Assert.True(action.CanDo);
        Assert.False(action.NeedsConfirm);
        Assert.Equal(3, action.MaxRepeat);
        Assert.Equal("Open with a key", action.Label);
    }

    [Fact]
    public void Gains_ReadsAddedItems()
    {
        using var doc = JsonDocument.Parse("""
            {"added":[{"deltaCount":270,"playerLoot":{"lootId":"CURRENCY_cosmetic","type":"CURRENCY"}}],"removed":[]}
            """);

        Assert.Equal("+270 Orange Essence", Assert.Single(LootService.Gains(doc.RootElement)).Text);
    }

    [Fact]
    public void Diff_FindsWhatCameIn_RarestFirst_WithArt()
    {
        var legendary = ShardItem with { LootId = "L", Rarity = "LEGENDARY", SplashPath = "/splash.jpg" };
        var essence = new LootItem { LootId = "CURRENCY_cosmetic", Type = "CURRENCY", Count = 965 };
        var items = new Dictionary<string, LootItem> { ["L"] = legendary, ["CURRENCY_cosmetic"] = essence, ["K"] = new() { LootId = "K" } };
        var before = new Dictionary<string, int> { ["CURRENCY_cosmetic"] = 695, ["K"] = 3 };
        var after = new Dictionary<string, int> { ["CURRENCY_cosmetic"] = 965, ["K"] = 2, ["L"] = 1 };

        var gains = LootService.Diff(before, after, items);

        Assert.Equal(2, gains.Count); // the key that went down isn't a gain
        Assert.Equal("L", gains[0].Id);
        Assert.Equal("/splash.jpg", gains[0].SplashPath);
        Assert.Equal("+270 Orange Essence", gains[1].Text);
    }

    [Fact]
    public void Merge_KeepsTheRerolledSkin_AlongsideTheEssence()
    {
        var essence = new LootGain("CURRENCY_cosmetic", "Orange Essence", 100, "", LootCategory.Other, null, null);
        var skin = LootService.SkinGain(142033,
            new SkinJson { Id = 142033, Name = "Dark Star Zoe", Rarity = "kEpic", SplashPath = "/zoe.jpg" });

        var gains = LootService.Merge([essence], [skin, essence]);

        Assert.Equal(2, gains.Count); // the essence isn't counted twice
        Assert.Equal("Dark Star Zoe", gains[0].Name); // the skin before the essence
        Assert.Equal("epic", gains[0].Rarity);
        Assert.Equal(LootCategory.Skins, gains[0].Category);
        Assert.Equal("/zoe.jpg", gains[0].SplashPath);
    }

    [Fact]
    public void SkinGain_WithoutGameData_StillShowsSomething()
    {
        var gain = LootService.SkinGain(7, null);

        Assert.Equal("New skin", gain.Name);
        Assert.Equal("CHAMPION_SKIN_7", gain.Id);
    }

    [Fact]
    public void Gains_UnexpectedReply_IsEmptyNotAnError()
    {
        using var doc = JsonDocument.Parse("[]");

        Assert.Empty(LootService.Gains(doc.RootElement));
    }
}
