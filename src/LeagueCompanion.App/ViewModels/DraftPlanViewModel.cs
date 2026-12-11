using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LeagueCompanion.App.Services;
using LeagueCompanion.Core.ChampSelect;
using LeagueCompanion.Core.GameData;
using LeagueCompanion.Core.Settings;

namespace LeagueCompanion.App.ViewModels;

/// <summary>One slot of the draft plan: the ban, or one of the three prioritized picks.</summary>
public sealed partial class PlanSlotViewModel(DraftPlanViewModel owner, string label, bool isBan) : ObservableObject
{
    /// <summary>"BAN", "1ST", "2ND", "3RD".</summary>
    public string Label { get; } = label;

    public bool IsBan { get; } = isBan;

    /// <summary>The shared champion picker (search box and filtered grids).</summary>
    public DraftPlanViewModel Picker { get; } = owner;

    /// <summary>The saved champion id; kept even while game data (and so <see cref="Champion"/>) isn't loaded.</summary>
    public int ChampionId { get; internal set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty), nameof(Name), nameof(ShowStrike))]
    public partial ChampionTile? Champion { get; set; }

    public bool IsEmpty => Champion is null;

    /// <summary>A chosen ban is drawn struck through.</summary>
    public bool ShowStrike => IsBan && Champion is not null;

    public string Name => Champion?.Name ?? (IsBan ? "No ban" : "Empty");

    [RelayCommand]
    private void Choose(ChampionTile tile) => Picker.Assign(this, tile);

    [RelayCommand]
    private void Clear() => Picker.Assign(this, null);
}

/// <summary>
/// Edits the pre-planned champ select (one ban, three picks in priority order) and turns the autopilot
/// on and off. Saved to settings on every change, so it carries over between sessions.
/// </summary>
public sealed partial class DraftPlanViewModel : ViewModelBase
{
    private readonly ISettingsStore _settings;
    private readonly GameDataService _gameData;
    private readonly AssetImageCache _images;
    private readonly DraftAutopilot _autopilot;
    private Dictionary<int, ChampionTile> _tiles = [];
    private bool _loading;

    public DraftPlanViewModel(
        ISettingsStore settings, GameDataService gameData, AssetImageCache images, DraftAutopilot autopilot)
    {
        _settings = settings;
        _gameData = gameData;
        _images = images;
        _autopilot = autopilot;

        Ban = new PlanSlotViewModel(this, "BAN", isBan: true);
        Picks = [new(this, "1ST", false), new(this, "2ND", false), new(this, "3RD", false)];

        var plan = settings.Current.DraftPlan;
        _loading = true;
        IsEnabled = plan.Enabled;
        _loading = false;
        Ban.ChampionId = plan.BanChampionId;
        for (var i = 0; i < Picks.Count; i++)
            Picks[i].ChampionId = i < plan.PickChampionIds.Count ? plan.PickChampionIds[i] : 0;

        var loadChampionsCoalesced = Ui.Coalesce(LoadChampions);
        _gameData.Changed += loadChampionsCoalesced;
        _autopilot.Changed += () => Dispatcher.UIThread.Post(() => LastAction = _autopilot.LastAction);
        LoadChampions();
    }

    public PlanSlotViewModel Ban { get; }

    public IReadOnlyList<PlanSlotViewModel> Picks { get; }

    /// <summary>Autopilot on: ban and lock automatically in champ select.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial bool IsEnabled { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    /// <summary>Every champion matching the search (anyone can be banned).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ChampionTile> BanChoices { get; set; } = [];

    /// <summary>Owned or free champions matching the search (only those can be picked).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ChampionTile> PickChoices { get; set; } = [];

    /// <summary>What the autopilot last did in champ select.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLastAction))]
    public partial string? LastAction { get; set; }

    public bool HasLastAction => !string.IsNullOrEmpty(LastAction);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial bool HasPicks { get; set; }

    public string StatusText => !IsEnabled
        ? "Off: you pick and ban yourself."
        : HasPicks
            ? "On: bans and locks in for you, first free pick wins."
            : "On, but add at least one pick.";

    partial void OnIsEnabledChanged(bool value)
    {
        if (!_loading)
            Save();
    }

    partial void OnSearchTextChanged(string value) => Filter();

    /// <summary>Puts <paramref name="tile"/> in <paramref name="slot"/>; a pick already in another slot moves.</summary>
    internal void Assign(PlanSlotViewModel slot, ChampionTile? tile)
    {
        if (tile is not null && !slot.IsBan)
        {
            foreach (var other in Picks.Where(p => p != slot && p.ChampionId == tile.Id))
                Set(other, null);
        }

        Set(slot, tile);
        SearchText = "";
        Save();
    }

    private static void Set(PlanSlotViewModel slot, ChampionTile? tile)
    {
        slot.ChampionId = tile?.Id ?? 0;
        slot.Champion = tile;
    }

    private void LoadChampions()
    {
        // Champion data also holds mode-specific copies of champions under the same name (e.g. the 600xx
        // ids), which the real client never offers. Keep one per name, the lowest id, like champ select does.
        var canonical = _gameData.Champions.GroupBy(c => c.Name).Select(g => g.MinBy(c => c.Id)!).ToList();
        var canonicalByName = canonical.ToDictionary(c => c.Name);

        // One tile per champion for the session, so icons load once.
        _tiles = canonical.ToDictionary(
            c => c.Id, c => _tiles.TryGetValue(c.Id, out var existing) ? existing : new ChampionTile(c, _images));

        // A plan saved with one of those copies points at the real champion instead.
        var fixedIds = false;
        foreach (var slot in Picks.Append(Ban))
        {
            if (slot.ChampionId > 0 && !_tiles.ContainsKey(slot.ChampionId)
                && _gameData.ChampionsById.TryGetValue(slot.ChampionId, out var copy)
                && canonicalByName.TryGetValue(copy.Name, out var real))
            {
                slot.ChampionId = real.Id;
                fixedIds = true;
            }

            slot.Champion = _tiles.GetValueOrDefault(slot.ChampionId);
        }

        if (fixedIds)
            Save();

        HasPicks = Picks.Any(p => p.ChampionId > 0);
        Filter();
    }

    private void Filter()
    {
        var search = SearchText.Trim();
        var matches = _tiles.Values
            .Where(t => search.Length == 0 || t.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
            .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        BanChoices = matches;
        PickChoices = matches.Where(t => t.Info.IsAvailable).ToList();
    }

    private void Save()
    {
        HasPicks = Picks.Any(p => p.ChampionId > 0);
        var plan = new DraftPlan
        {
            Enabled = IsEnabled,
            BanChampionId = Ban.ChampionId,
            PickChampionIds = Picks.Select(p => p.ChampionId).ToList(),
        };
        _settings.Update(s => s with { DraftPlan = plan });
    }
}
