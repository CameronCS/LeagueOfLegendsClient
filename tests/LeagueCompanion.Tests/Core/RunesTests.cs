using LeagueCompanion.Core.GameData;
using LeagueCompanion.Core.Runes;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Lcu.Endpoints;
using LeagueCompanion.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;

namespace LeagueCompanion.Tests.Core;

internal sealed class FakeRunesApi : IRunesApi
{
    public List<RunePage> Pages { get; set; } = [];

    public List<RuneStyle> Styles { get; set; } = [];

    public int OwnedPageCount { get; set; } = 25;

    public List<RunePageBody> Created { get; } = [];

    public List<(long Id, RunePageBody Page)> Updated { get; } = [];

    public List<long> Deleted { get; } = [];

    public event Action<List<RunePage>>? PagesChanged;

    public Task<LcuResult<List<RunePage>>> GetPagesAsync(CancellationToken ct = default) =>
        Task.FromResult(LcuResult<List<RunePage>>.Success(Pages));

    public Task<LcuResult<List<RuneStyle>>> GetStylesAsync(CancellationToken ct = default) =>
        Task.FromResult(LcuResult<List<RuneStyle>>.Success(Styles));

    public Task<LcuResult<RuneInventory>> GetInventoryAsync(CancellationToken ct = default) =>
        Task.FromResult(LcuResult<RuneInventory>.Success(new RuneInventory { OwnedPageCount = OwnedPageCount }));

    public Task<LcuResult> SetCurrentAsync(long pageId, CancellationToken ct = default) => Task.FromResult(LcuResult.Success());

    public Task<LcuResult> CreatePageAsync(RunePageBody page, CancellationToken ct = default)
    {
        Created.Add(page);
        return Task.FromResult(LcuResult.Success());
    }

    public Task<LcuResult> UpdatePageAsync(long pageId, RunePageBody page, CancellationToken ct = default)
    {
        Updated.Add((pageId, page));
        return Task.FromResult(LcuResult.Success());
    }

    public Task<LcuResult> DeletePageAsync(long pageId, CancellationToken ct = default)
    {
        Deleted.Add(pageId);
        return Task.FromResult(LcuResult.Success());
    }

    public void PushPages(List<RunePage> pages) => PagesChanged?.Invoke(pages);
}

/// <summary>Trees and pages copied from a live client capture (/lol-perks/v1/styles and /pages).</summary>
public class RunesTests
{
    private static RuneSlot Slot(string type, params int[] perks) => new() { Type = type, Perks = [.. perks] };

    private static readonly List<int> Shard1 = [5008, 5005, 5007], Shard2 = [5008, 5010, 5001], Shard3 = [5011, 5013, 5001];

    internal static readonly List<RuneStyle> LiveStyles =
    [
        new()
        {
            Id = 8000, Name = "Precision", AllowedSubStyles = [8200, 8400, 8300, 8100], DefaultSubStyle = 8200,
            DefaultPerks = [8005, 9111, 9104, 8014, 8233, 8236, 5005, 5008, 5001],
            Slots =
            [
                Slot("kKeyStone", 8005, 8008, 8021, 8010),
                Slot("kMixedRegularSplashable", 9101, 9111, 8009),
                Slot("kMixedRegularSplashable", 9104, 9105, 9103),
                Slot("kMixedRegularSplashable", 8014, 8017, 8299),
                Slot("kStatMod", [.. Shard1]), Slot("kStatMod", [.. Shard2]), Slot("kStatMod", [.. Shard3]),
            ],
        },
        new()
        {
            Id = 8200, Name = "Sorcery", AllowedSubStyles = [8000, 8100, 8400, 8300], DefaultSubStyle = 8000,
            DefaultPerks = [8214, 8226, 8210, 8237, 9111, 9104, 5008, 5008, 5001],
            Slots =
            [
                Slot("kKeyStone", 8214, 8229, 8230),
                Slot("kMixedRegularSplashable", 8224, 8226, 8275),
                Slot("kMixedRegularSplashable", 8210, 8234, 8233),
                Slot("kMixedRegularSplashable", 8237, 8232, 8236),
                Slot("kStatMod", [.. Shard1]), Slot("kStatMod", [.. Shard2]), Slot("kStatMod", [.. Shard3]),
            ],
        },
    ];

    private static readonly IReadOnlyList<RuneTree> Trees = LiveStyles.Select(RuneTree.From).OfType<RuneTree>().ToList();

    private static RuneTree Precision => Trees[0];

    private static RuneTree Sorcery => Trees[1];

    // "Blitz: Caitlyn ADC" from the capture: Lethal Tempo, Presence of Mind, Legend: Bloodline… / Sorcery.
    private static RunePageDraft CaitlynPage() =>
        RunePageDraft.FromPage(341846765, "Blitz: Caitlyn ADC", 8000, 8200, [8008, 8009, 9103, 8014, 8233, 8236, 5005, 5008, 5001], Trees);

    [Fact]
    public void Tree_FromStyle()
    {
        Assert.Equal((8000, "Precision", 4, 3, 3), (Precision.Id, Precision.Name, Precision.Keystones.Count, Precision.Rows.Count, Precision.ShardRows.Count));
        Assert.Equal(1, Sorcery.RowOf(8233)); // rows count from 0: the second rune row
        Assert.Equal(-1, Sorcery.RowOf(8008));
    }

    [Fact]
    public void Draft_FromPage_RoundTrips()
    {
        var draft = CaitlynPage();

        Assert.Equal(8008, draft.Keystone);
        Assert.Equal([8009, 9103, 8014], draft.PrimaryRunes);
        Assert.Equal([8233, 8236], draft.SecondaryRunes);
        Assert.Equal([5005, 5008, 5001], draft.Shards);
        Assert.True(draft.IsComplete);
        Assert.Equal([8008, 8009, 9103, 8014, 8233, 8236, 5005, 5008, 5001], draft.ToBody(Sorcery).SelectedPerkIds);
    }

    [Fact]
    public void SwitchingPrimary_FillsThatTreesDefaults_AndMovesSecondaryOffIt()
    {
        // Primary Precision with Sorcery secondary; switching primary to Sorcery can't keep Sorcery as secondary.
        var draft = CaitlynPage().WithPrimary(Sorcery);

        Assert.Equal((8200, 8214), (draft.PrimaryStyleId, draft.Keystone));
        Assert.Equal([8226, 8210, 8237], draft.PrimaryRunes);
        Assert.Equal(8000, draft.SubStyleId);
        Assert.Equal([9111, 9104], draft.SecondaryRunes);
        Assert.Equal([5005, 5008, 5001], draft.Shards); // kept
        Assert.True(draft.IsComplete);
    }

    [Fact]
    public void SecondaryRunes_OnePerRow_OldestPickGoes()
    {
        var draft = CaitlynPage(); // secondary: 8233 (row 2), 8236 (row 3)

        // Same row as 8233: replaces it.
        var sameRow = draft.WithSecondaryRune(Sorcery, 8210);
        Assert.Equal([8236, 8210], sameRow.SecondaryRunes);

        // A new row, with two picked already: the oldest (8233) goes.
        var newRow = draft.WithSecondaryRune(Sorcery, 8224);
        Assert.Equal([8236, 8224], newRow.SecondaryRunes);

        // Saved in row order whatever order they were picked in.
        Assert.Equal([8224, 8236], newRow.ToBody(Sorcery).SelectedPerkIds.Skip(4).Take(2));

        // Already picked, or not in this tree: no change.
        Assert.Same(draft, draft.WithSecondaryRune(Sorcery, 8233));
        Assert.Same(draft, draft.WithSecondaryRune(Sorcery, 8008));
    }

    [Fact]
    public void NewSecondaryTree_NeedsTwoPicks()
    {
        var draft = CaitlynPage().WithSecondary(Trees.Single(t => t.Id == 8200)); // same tree: no change
        Assert.True(draft.IsComplete);

        var precisionAsSecondary = RunePageDraft.FromPage(1, "x", 8200, 8000, [8214, 8226, 8210, 8237, 9111, 9104, 5008, 5008, 5001], Trees)
            .WithSecondary(Sorcery); // Sorcery is the primary: not allowed
        Assert.Equal(8000, precisionAsSecondary.SubStyleId);
    }

    [Fact]
    public void Missing_ListsWhatsLeft()
    {
        var draft = new RunePageDraft(null, " ", 8000, 0, [8009, 0, 8014], 8200, [8233], [5005, 0, 5001]);

        Assert.Equal(
            ["Give the page a name", "Pick a keystone", "Pick a rune in primary row 2", "Pick 1 more secondary rune", "Pick all three shards"],
            draft.Missing);
        Assert.False(draft.IsComplete);
    }

    [Fact]
    public void NewPage_StartsComplete()
    {
        var draft = RunePageDraft.New(Trees, "Rune page 1");

        Assert.Null(draft.PageId);
        Assert.True(draft.IsComplete);
        Assert.Equal(8000, draft.PrimaryStyleId);
    }

    [Theory]
    [InlineData("+9 <lol-uikit-tooltipped-keyword key='LinkTooltip_Description_Adaptive'><font color='#48C4B7'>Adaptive Force</font></lol-uikit-tooltipped-keyword>", "+9 Adaptive Force")]
    [InlineData("Line one<br>Line two", "Line one\nLine two")]
    [InlineData("Deals &amp; heals", "Deals & heals")]
    [InlineData(null, "")]
    public void RuneText_StripsTheClientsMarkup(string? html, string expected) => Assert.Equal(expected, RuneText.Plain(html));

    [Fact]
    public async Task Service_SaveUpdatesOrCreates_AndRejectsIncompletePages()
    {
        var api = new FakeRunesApi
        {
            Styles = LiveStyles,
            Pages =
            [
                new RunePage { Id = 1, Name = "Mine", IsEditable = true, IsDeletable = true, Current = true, PrimaryStyleId = 8000, SubStyleId = 8200,
                    SelectedPerkIds = [8008, 8009, 9103, 8014, 8233, 8236, 5005, 5008, 5001], Order = 1 },
                new RunePage { Id = 2, Name = "Preset", IsEditable = false, IsDeletable = false, Order = 0 },
            ],
            OwnedPageCount = 1,
        };
        var connection = new FakeConnection();
        using var service = new RunesService(connection, api, NullLogger<RunesService>.Instance);
        await service.RefreshAsync();

        Assert.Equal(["Preset", "Mine"], service.Pages.Select(p => p.Name)); // client order
        Assert.Equal(8008, service.Pages[1].Keystone);
        Assert.Equal(2, service.Trees.Count);
        Assert.False(service.CanCreatePage); // 1 custom page of 1 allowed; presets don't count

        var edited = CaitlynPage().WithKeystone(8021);
        Assert.True((await service.SaveAsync(edited)).IsSuccess);
        Assert.Equal(8021, Assert.Single(api.Updated).Page.SelectedPerkIds[0]);

        Assert.True((await service.SaveAsync(RunePageDraft.New(service.Trees, "Fresh"))).IsSuccess);
        Assert.Equal("Fresh", Assert.Single(api.Created).Name);

        var incomplete = edited.WithKeystone(0);
        Assert.False((await service.SaveAsync(incomplete)).IsSuccess);
        Assert.Single(api.Updated);

        Assert.True((await service.DeleteAsync(1)).IsSuccess);
        Assert.Equal([1L], api.Deleted);
    }
}
