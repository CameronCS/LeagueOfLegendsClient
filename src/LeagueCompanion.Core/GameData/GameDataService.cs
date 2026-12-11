using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Lcu.Endpoints;
using Microsoft.Extensions.Logging;

namespace LeagueCompanion.Core.GameData;

/// <param name="IsAvailable">Owned or free to play this week, so it can be picked (bans don't need this).</param>
public sealed record ChampionInfo(int Id, string Name, IReadOnlyList<string> Roles, string? IconPath, bool IsAvailable);

public sealed record SpellInfo(
    long Id, string Name, IReadOnlyList<string> GameModes, string? IconPath, string? Description = null, int SummonerLevel = 0);

/// <summary>An item, rune or rune tree: what's needed to draw it, and for runes what it does.</summary>
public sealed record IconInfo(int Id, string Name, string? IconPath, string? Description = null);

/// <summary>Champions (with my ownership), summoner spells, items and runes. Loaded once per connection.</summary>
public sealed class GameDataService : IDisposable
{
    private readonly ILcuConnection _connection;
    private readonly IGameDataApi _api;
    private readonly ILogger<GameDataService> _logger;

    public GameDataService(ILcuConnection connection, IGameDataApi api, ILogger<GameDataService> logger)
    {
        _connection = connection;
        _api = api;
        _logger = logger;

        _connection.StateChanged += OnConnectionStateChanged;
        if (_connection.State == LcuConnectionState.Connected)
            _ = RefreshAsync();
    }

    /// <summary>Sorted by name. Excludes the "None" placeholder (id -1).</summary>
    public IReadOnlyList<ChampionInfo> Champions { get; private set; } = [];

    public IReadOnlyDictionary<int, ChampionInfo> ChampionsById { get; private set; } = new Dictionary<int, ChampionInfo>();

    public IReadOnlyList<SpellInfo> Spells { get; private set; } = [];

    public IReadOnlyDictionary<int, IconInfo> ItemsById { get; private set; } = new Dictionary<int, IconInfo>();

    /// <summary>Runes and rune trees (their ids don't overlap: trees are 8000, 8100, …, runes 8005, 8112, …).</summary>
    public IReadOnlyDictionary<int, IconInfo> PerksById { get; private set; } = new Dictionary<int, IconInfo>();

    public FeatureStatus Status { get; private set; } = FeatureStatus.Available;

    /// <summary>Raised on a background thread.</summary>
    public event Action? Changed;

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        var summaryTask = _api.GetChampionSummaryAsync(ct);
        var ownedTask = _api.GetOwnedChampionsAsync(ct);
        var spellsTask = _api.GetSummonerSpellsAsync(ct);
        var itemsTask = _api.GetItemsAsync(ct);
        var perksTask = _api.GetPerksAsync(ct);
        var stylesTask = _api.GetPerkStylesAsync(ct);

        // Champions and spells are what champ select needs, so publish them as soon as they arrive instead of
        // waiting on the big item and rune lists, which are only decoration. All six requests are already in flight.
        await Task.WhenAll(summaryTask, ownedTask, spellsTask);

        var summary = summaryTask.Result;
        var owned = ownedTask.Result;
        var spells = spellsTask.Result;

        if (summary.IsSuccess)
        {
            // If the inventory call fails, still show every champion, just without ownership info.
            var available = owned.IsSuccess
                ? owned.Value.Where(c => c.FreeToPlay || c.Ownership?.Owned == true).Select(c => c.Id).ToHashSet()
                : null;

            Champions = BuildChampions(summary.Value, available);
            ChampionsById = Champions.ToDictionary(c => c.Id);
        }

        if (spells.IsSuccess)
            Spells = BuildSpells(spells.Value);

        var errors = new[] { summary.Error, owned.Error, spells.Error }.OfType<LcuError>().ToList();
        foreach (var error in errors)
            _logger.LogWarning("Couldn't load game data: {Error}", error);

        Status = errors.Count == 0
            ? FeatureStatus.Available
            : FeatureStatus.Unavailable($"Couldn't load champion data ({errors[0].Message}). Champ select may be incomplete.");
        Changed?.Invoke();

        await Task.WhenAll(itemsTask, perksTask, stylesTask);

        // Items and runes are only decoration (match history icons), so a failure is logged, not shown.
        if (itemsTask.Result.IsSuccess)
            ItemsById = ToIcons(itemsTask.Result.Value.Select(i => (i.Id, i.Name, i.IconPath, (string?)null)));
        else
            _logger.LogWarning("Couldn't load items: {Error}", itemsTask.Result.Error);

        if (perksTask.Result.IsSuccess && stylesTask.Result.IsSuccess)
            PerksById = ToIcons(perksTask.Result.Value.Concat(stylesTask.Result.Value.Styles ?? [])
                .Select(p => (p.Id, p.Name, p.IconPath, (string?)Runes.RuneText.Plain(p.ShortDesc))));
        else
            _logger.LogWarning("Couldn't load runes: {Error}", perksTask.Result.Error ?? stylesTask.Result.Error);

        Changed?.Invoke();
    }

    /// <summary>Spells allowed in <paramref name="gameMode"/>; CLASSIC's when the mode is unknown.</summary>
    public IReadOnlyList<SpellInfo> SpellsFor(string? gameMode)
    {
        var mode = gameMode ?? "CLASSIC";
        var spells = Spells.Where(s => s.GameModes.Contains(mode)).ToList();
        return spells.Count > 0 ? spells : Spells.Where(s => s.GameModes.Contains("CLASSIC")).ToList();
    }

    public void Dispose() => _connection.StateChanged -= OnConnectionStateChanged;

    internal static IReadOnlyList<ChampionInfo> BuildChampions(IEnumerable<ChampionSummary> summary, IReadOnlySet<int>? available) =>
        summary.Where(c => c.Id > 0 && !string.IsNullOrEmpty(c.Name))
            .Select(c => new ChampionInfo(
                c.Id, c.Name!, c.Roles ?? [], c.SquarePortraitPath, available?.Contains(c.Id) ?? true))
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

    internal static IReadOnlyDictionary<int, IconInfo> ToIcons(IEnumerable<(int Id, string? Name, string? IconPath, string? Description)> entries) =>
        entries.Where(e => e.Id > 0)
            .GroupBy(e => e.Id)
            .ToDictionary(g => g.Key, g => new IconInfo(g.Key, g.First().Name ?? "", g.First().IconPath,
                string.IsNullOrEmpty(g.First().Description) ? null : g.First().Description));

    // Some entries are unnamed placeholders (e.g. id 5) or internal test spells.
    internal static IReadOnlyList<SpellInfo> BuildSpells(IEnumerable<SummonerSpell> spells) =>
        spells.Where(s => !string.IsNullOrEmpty(s.Name) && s.GameModes is { Count: > 0 })
            .Select(s => new SpellInfo(s.Id, s.Name!, s.GameModes!, s.IconPath, s.Description, s.SummonerLevel))
            .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private void OnConnectionStateChanged(LcuConnectionState state)
    {
        if (state == LcuConnectionState.Connected)
            _ = RefreshAsync();
    }
}
