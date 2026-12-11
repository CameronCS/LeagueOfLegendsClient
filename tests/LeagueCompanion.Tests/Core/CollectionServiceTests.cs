using LeagueCompanion.Core.Collection;
using LeagueCompanion.Core.GameData;
using LeagueCompanion.Lcu.Dtos;

namespace LeagueCompanion.Tests.Core;

public class CollectionServiceTests
{
    private static ChampionInfo Champ(int id, string name, bool available = true) => new(id, name, ["mage"], $"/icons/{id}.png", available);

    [Fact]
    public void Build_KeepsOneEntryPerName_TheLowestId()
    {
        var result = CollectionService.Build([Champ(103, "Ahri"), Champ(60103, "Ahri")], null, null);

        Assert.Equal(103, Assert.Single(result).Id);
    }

    [Fact]
    public void Build_UsesInventoryOwnership_AndMastery()
    {
        var owned = new List<OwnedChampion>
        {
            new() { Id = 103, Ownership = new ChampionOwnership { Owned = true } },
            new() { Id = 99, FreeToPlay = true, Ownership = new ChampionOwnership { Owned = false } },
        };
        var mastery = new List<ChampionMasteryDto> { new() { ChampionId = 103, ChampionLevel = 7, ChampionPoints = 120_000 } };

        var result = CollectionService.Build([Champ(103, "Ahri"), Champ(99, "Lux"), Champ(238, "Zed")], owned, mastery)
            .ToDictionary(c => c.Name);

        Assert.True(result["Ahri"].Owned);
        Assert.Equal(7, result["Ahri"].MasteryLevel);
        Assert.Equal(120_000, result["Ahri"].MasteryPoints);
        Assert.False(result["Lux"].Owned);
        Assert.True(result["Lux"].FreeToPlay);
        Assert.False(result["Zed"].Owned);
        Assert.Equal(0, result["Zed"].MasteryLevel);
    }

    [Fact]
    public void Build_WithoutInventory_FallsBackToGameDataAvailability()
    {
        var result = CollectionService.Build([Champ(103, "Ahri", available: true), Champ(99, "Lux", available: false)], null, null)
            .ToDictionary(c => c.Name);

        Assert.True(result["Ahri"].Owned);
        Assert.False(result["Lux"].Owned);
    }

    [Fact]
    public void BuildDetails_PutsBaseFirst_AndAlwaysOwnsIt()
    {
        var details = new ChampionDetails
        {
            Id = 103,
            Title = "the Nine-Tailed Fox",
            Skins =
            [
                new() { Id = 103001, Name = "Dynasty Ahri", Chromas = [new() { Id = 1 }, new() { Id = 2 }] },
                new() { Id = 103000, Name = "Ahri", IsBase = true },
            ],
        };
        var inventory = new List<InventorySkin>
        {
            new() { Id = 103000, Ownership = new SkinOwnership { Owned = false } },
            new() { Id = 103001, Ownership = new SkinOwnership { Owned = true } },
        };

        var result = CollectionService.BuildDetails(details, inventory);

        Assert.Equal("the Nine-Tailed Fox", result.Title);
        Assert.Equal(new[] { 103000, 103001 }, result.Skins.Select(s => s.Id));
        Assert.Equal("Default", result.Skins[0].Name);
        Assert.True(result.Skins[0].Owned);
        Assert.True(result.Skins[1].Owned);
        Assert.Equal(2, result.Skins[1].ChromaCount);
    }

    [Fact]
    public void BuildDetails_WithoutInventory_LeavesOwnershipUnknown()
    {
        var details = new ChampionDetails { Id = 103, Skins = [new() { Id = 103001, Name = "Dynasty Ahri" }] };

        Assert.Null(Assert.Single(CollectionService.BuildDetails(details, null).Skins).Owned);
    }

    [Fact]
    public void BuildItems_MarksOwned_DropsNamelessAndDuplicates()
    {
        var entries = new (int Id, string? Name, string? Detail, string? ImagePath, int ChampionId)[]
        {
            (1, "Poro", "2015", "/a.jpg", 0),
            (1, "Poro again", null, null, 0),
            (2, "  Baron  ", null, "/b.jpg", 0),
            (3, "", null, null, 0),
            (-1, "Placeholder", null, null, 0),
        };
        var inventory = new List<InventoryItem> { new() { ItemId = 2, PurchaseDate = "20240101T000000.000Z" } };

        var result = CollectionService.BuildItems(CollectionKind.Icon, entries, inventory);

        Assert.Equal(new[] { 1, 2 }, result.Select(i => i.Id));
        Assert.False(result[0].Owned);
        Assert.Equal("Poro", result[0].Name);
        Assert.True(result[1].Owned);
        Assert.Equal("Baron", result[1].Name);
        Assert.Equal("20240101T000000.000Z", result[1].AcquiredAt);
    }

    [Theory]
    [InlineData("20261113T172259.000Z", "20261113T172259.000Z")]
    [InlineData("2026-12-11T10:29:07.123Z", "20261211T102907.123Z")] // a rerolled skin's date
    [InlineData(null, "")]
    public void PurchaseDates_SortTheSameWhateverTheirFormat(string? raw, string expected) =>
        Assert.Equal(expected, CollectionService.SortableDate(raw));
}
