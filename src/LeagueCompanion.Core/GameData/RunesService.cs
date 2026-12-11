using LeagueCompanion.Core.Runes;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Lcu.Endpoints;
using Microsoft.Extensions.Logging;

namespace LeagueCompanion.Core.GameData;

/// <param name="PerkIds">Keystone, 3 primary runes, 2 secondary runes, 3 shards.</param>
public sealed record RunePageInfo(
    long Id,
    string Name,
    bool IsCurrent,
    bool IsValid,
    bool IsEditable = false,
    bool IsDeletable = false,
    int PrimaryStyleId = 0,
    int SubStyleId = 0,
    IReadOnlyList<int>? PerkIds = null)
{
    public int Keystone => PerkIds is { Count: > 0 } perks ? perks[0] : 0;
}

/// <summary>My rune pages, the rune trees, and creating, editing and deleting pages.</summary>
public sealed class RunesService : IDisposable
{
    private readonly ILcuConnection _connection;
    private readonly IRunesApi _api;
    private readonly ILogger<RunesService> _logger;
    private bool? _canAddPage;

    public RunesService(ILcuConnection connection, IRunesApi api, ILogger<RunesService> logger)
    {
        _connection = connection;
        _api = api;
        _logger = logger;

        _api.PagesChanged += OnPagesPushed;
        _connection.StateChanged += OnConnectionStateChanged;
        if (_connection.State == LcuConnectionState.Connected)
            _ = RefreshAsync();
    }

    /// <summary>In the client's order.</summary>
    public IReadOnlyList<RunePageInfo> Pages { get; private set; } = [];

    /// <summary>Precision, Domination, Sorcery, Resolve, Inspiration.</summary>
    public IReadOnlyList<RuneTree> Trees { get; private set; } = [];

    /// <summary>How many custom pages I may have, when known.</summary>
    public int? MaxPages { get; private set; }

    /// <summary>Pages that count towards <see cref="MaxPages"/> (Riot's presets don't).</summary>
    public int CustomPageCount => Pages.Count(p => p.IsDeletable);

    /// <summary>The client's answer when it gives one; otherwise counted against <see cref="MaxPages"/>.</summary>
    public bool CanCreatePage => _canAddPage ?? (MaxPages is null || CustomPageCount < MaxPages);

    public FeatureStatus Status { get; private set; } = FeatureStatus.Available;

    /// <summary>Raised on a background thread.</summary>
    public event Action? Changed;

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        var pagesTask = _api.GetPagesAsync(ct);
        var stylesTask = Trees.Count == 0 ? _api.GetStylesAsync(ct) : null;
        var inventoryTask = _api.GetInventoryAsync(ct);

        var pages = await pagesTask;
        if (pages.IsSuccess)
        {
            Pages = ToPages(pages.Value);
            Status = FeatureStatus.Available;
        }
        else
        {
            _logger.LogWarning("Couldn't load rune pages: {Error}", pages.Error);
            Status = FeatureStatus.Unavailable($"Couldn't load rune pages ({pages.Error.Message}).");
        }

        if (stylesTask is not null)
        {
            var styles = await stylesTask;
            if (styles.IsSuccess)
                Trees = styles.Value.Select(RuneTree.From).OfType<RuneTree>().ToList();
            else
                _logger.LogWarning("Couldn't load rune trees: {Error}", styles.Error);
        }

        var inventory = await inventoryTask;
        if (inventory.IsSuccess)
        {
            if (inventory.Value.OwnedPageCount > 0)
                MaxPages = inventory.Value.OwnedPageCount;
            _canAddPage = inventory.Value.CanAddCustomPage;
        }

        Changed?.Invoke();
    }

    public async Task<LcuResult> SetCurrentAsync(long pageId)
    {
        var result = await _api.SetCurrentAsync(pageId);
        if (!result.IsSuccess)
            _logger.LogWarning("Couldn't switch rune page: {Error}", result.Error);

        // Re-read either way, so the picker shows what the client actually has.
        await RefreshAsync();
        return result;
    }

    /// <summary>Saves a draft: updates its page, or creates a new one. The saved page becomes current.</summary>
    public async Task<LcuResult> SaveAsync(RunePageDraft draft)
    {
        if (!draft.IsComplete)
            return new LcuError(LcuErrorKind.InvalidRequest, draft.Missing[0] + ".");

        var body = draft.ToBody(Trees.FirstOrDefault(t => t.Id == draft.SubStyleId));
        var result = draft.PageId is { } id
            ? await _api.UpdatePageAsync(id, body)
            : await _api.CreatePageAsync(body);

        if (result.IsSuccess)
            _logger.LogInformation("Saved rune page {Name} ({Action})", body.Name, draft.PageId is null ? "created" : "updated");
        else
            _logger.LogWarning("Couldn't save rune page {Name}: {Error}", body.Name, result.Error);

        await RefreshAsync();
        return result;
    }

    public async Task<LcuResult> DeleteAsync(long pageId)
    {
        var result = await _api.DeletePageAsync(pageId);
        if (!result.IsSuccess)
            _logger.LogWarning("Couldn't delete rune page: {Error}", result.Error);
        await RefreshAsync();
        return result;
    }

    public void Dispose()
    {
        _api.PagesChanged -= OnPagesPushed;
        _connection.StateChanged -= OnConnectionStateChanged;
    }

    internal static IReadOnlyList<RunePageInfo> ToPages(IEnumerable<RunePage> pages) =>
        pages.OrderBy(p => p.Order)
            .Select(p => new RunePageInfo(
                p.Id,
                string.IsNullOrEmpty(p.Name) ? "Unnamed page" : p.Name,
                p.Current,
                p.IsValid,
                p.IsEditable,
                p.IsDeletable,
                p.PrimaryStyleId,
                p.SubStyleId,
                p.SelectedPerkIds ?? []))
            .ToList();

    private void OnPagesPushed(List<RunePage> pages)
    {
        Pages = ToPages(pages);
        Changed?.Invoke();
    }

    private void OnConnectionStateChanged(LcuConnectionState state)
    {
        if (state == LcuConnectionState.Connected)
            _ = RefreshAsync();
    }
}
