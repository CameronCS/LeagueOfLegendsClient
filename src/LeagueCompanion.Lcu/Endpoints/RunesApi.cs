using LeagueCompanion.Lcu.Dtos;

namespace LeagueCompanion.Lcu.Endpoints;

/// <summary>My rune pages, the rune trees, and page edits.</summary>
public interface IRunesApi
{
    Task<LcuResult<List<RunePage>>> GetPagesAsync(CancellationToken ct = default);

    Task<LcuResult<List<RuneStyle>>> GetStylesAsync(CancellationToken ct = default);

    Task<LcuResult<RuneInventory>> GetInventoryAsync(CancellationToken ct = default);

    Task<LcuResult> SetCurrentAsync(long pageId, CancellationToken ct = default);

    /// <summary>Creates a page and makes it current.</summary>
    Task<LcuResult> CreatePageAsync(RunePageBody page, CancellationToken ct = default);

    Task<LcuResult> UpdatePageAsync(long pageId, RunePageBody page, CancellationToken ct = default);

    Task<LcuResult> DeletePageAsync(long pageId, CancellationToken ct = default);

    /// <summary>The full list of pages after any change.</summary>
    event Action<List<RunePage>>? PagesChanged;
}

public sealed class RunesApi : IRunesApi
{
    private const string Perks = "/lol-perks/v1";

    private readonly LcuClient _client;

    public RunesApi(LcuClient client)
    {
        _client = client;
        _client.Subscribe<List<RunePage>>($"{Perks}/pages", pages => PagesChanged?.Invoke(pages ?? []));
    }

    public event Action<List<RunePage>>? PagesChanged;

    public Task<LcuResult<List<RunePage>>> GetPagesAsync(CancellationToken ct = default) =>
        _client.GetAsync<List<RunePage>>($"{Perks}/pages", ct);

    public Task<LcuResult<List<RuneStyle>>> GetStylesAsync(CancellationToken ct = default) =>
        _client.GetAsync<List<RuneStyle>>($"{Perks}/styles", ct);

    public Task<LcuResult<RuneInventory>> GetInventoryAsync(CancellationToken ct = default) =>
        _client.GetAsync<RuneInventory>($"{Perks}/inventory", ct);

    // The client expects the bare page id as the JSON body.
    public Task<LcuResult> SetCurrentAsync(long pageId, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Put, $"{Perks}/currentpage", pageId, ct);

    public Task<LcuResult> CreatePageAsync(RunePageBody page, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Post, $"{Perks}/pages", new
        {
            name = page.Name,
            primaryStyleId = page.PrimaryStyleId,
            subStyleId = page.SubStyleId,
            selectedPerkIds = page.SelectedPerkIds,
            current = true,
        }, ct);

    public Task<LcuResult> UpdatePageAsync(long pageId, RunePageBody page, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Put, $"{Perks}/pages/{pageId}", new
        {
            id = pageId,
            name = page.Name,
            primaryStyleId = page.PrimaryStyleId,
            subStyleId = page.SubStyleId,
            selectedPerkIds = page.SelectedPerkIds,
            current = true,
        }, ct);

    public Task<LcuResult> DeletePageAsync(long pageId, CancellationToken ct = default) =>
        _client.SendAsync(HttpMethod.Delete, $"{Perks}/pages/{pageId}", ct: ct);
}
