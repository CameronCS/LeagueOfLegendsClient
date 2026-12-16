using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LeagueCompanion.App.Services;
using LeagueCompanion.Core.ChampSelect;
using LeagueCompanion.Core.GameData;
using LeagueCompanion.Core.Lobby;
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

/// <summary>One choice in the role selector: the general plan (<see cref="Role"/> null) or one lane's.</summary>
public sealed class PlanRoleOption(DraftPlanViewModel owner, Position? role, string name) : ObservableObject
{
    private bool _isSelected;

    public Position? Role { get; } = role;

    public string Name { get; } = name;

    /// <summary>Two-way for the toggle button. Unchecking the current role does nothing: one is always selected.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (value)
                owner.SelectRole(this);
            else
                OnPropertyChanged();
        }
    }

    internal void SetSelected(bool selected)
    {
        _isSelected = selected;
        OnPropertyChanged(nameof(IsSelected));
    }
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
    private readonly ChampionPositionsService _positions;
    private Dictionary<int, ChampionTile> _tiles = [];
    private bool _loading;

    // The slots show one plan at a time: the general one, or a lane's. The others wait here until saved.
    private PlanRoleOption _selectedRole;
    private int _generalBan;
    private IReadOnlyList<int> _generalPicks = [];
    private Dictionary<string, RolePlan> _rolePlans = [];

    public DraftPlanViewModel(
        ISettingsStore settings, GameDataService gameData, AssetImageCache images, DraftAutopilot autopilot,
        ChampionPositionsService positions)
    {
        _positions = positions;
        _positions.Changed += () => Dispatcher.UIThread.Post(Filter);
        _ = _positions.EnsureLoadedAsync();
        _settings = settings;
        _gameData = gameData;
        _images = images;
        _autopilot = autopilot;

        Ban = new PlanSlotViewModel(this, "BAN", isBan: true);
        Picks = [new(this, "1ST", false), new(this, "2ND", false), new(this, "3RD", false)];

        RoleOptions = Positions.Selectable.Where(p => p != Position.Fill)
            .Select(p => new PlanRoleOption(this, p, Positions.DisplayName(p))).ToList();
        _selectedRole = RoleOptions[0];
        _selectedRole.SetSelected(true);
        SelectedClassFilter = ClassFilters[0];

        var plan = settings.Current.DraftPlan;
        _loading = true;
        IsEnabled = plan.Enabled;
        AutoBan = plan.AutoBan;
        _loading = false;
        _generalBan = plan.BanChampionId;
        _generalPicks = plan.PickChampionIds;
        _rolePlans = plan.Roles.ToDictionary(kv => kv.Key, kv => kv.Value);
        if (_selectedRole.Role is { } first && _rolePlans.TryGetValue(first.ToString(), out var firstPlan))
            ShowPlan(firstPlan.BanChampionId, firstPlan.PickChampionIds);
        else
            ShowPlan(0, []);

        var loadChampionsCoalesced = Ui.Coalesce(LoadChampions);
        _gameData.Changed += loadChampionsCoalesced;
        _autopilot.Changed += () => Dispatcher.UIThread.Post(() => LastAction = _autopilot.LastAction);
        LoadChampions();
    }

    public PlanSlotViewModel Ban { get; }

    public IReadOnlyList<PlanSlotViewModel> Picks { get; }

    /// <summary>Each lane: pick which plan the slots below edit.</summary>
    public IReadOnlyList<PlanRoleOption> RoleOptions { get; }

    /// <summary>Champion class filters for the picker.</summary>
    public IReadOnlyList<RoleOption> ClassFilters { get; } =
    [
        new(null, "All classes"),
        new("assassin", "Assassin"),
        new("fighter", "Fighter"),
        new("mage", "Mage"),
        new("marksman", "Marksman"),
        new("support", "Support"),
        new("tank", "Tank"),
    ];

    [ObservableProperty]
    public partial RoleOption? SelectedClassFilter { get; set; }

    /// <summary>Only champions who play the selected lane (champions with no lane data stay).</summary>
    [ObservableProperty]
    public partial bool LaneOnly { get; set; }

    /// <summary>Offer every champion as a pick, not just owned or free ones (a stopgap while Game Pass isn't detected).</summary>
    [ObservableProperty]
    public partial bool ShowAllChampions { get; set; }

    partial void OnShowAllChampionsChanged(bool value) => Filter();

    public string RoleHint => _selectedRole.Role is { } role
        ? $"Used when you're assigned {Positions.DisplayName(role)}."
        : "";

    /// <summary>Autopilot on: declare and lock in picks automatically in champ select.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial bool IsEnabled { get; set; }

    /// <summary>Auto ban on: ban the planned champion on your ban turn.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial bool AutoBan { get; set; }

    partial void OnAutoBanChanged(bool value)
    {
        if (!_loading)
            Save();
    }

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

    public string StatusText => (IsEnabled, AutoBan) switch
    {
        (false, false) => "Off: you pick and ban yourself.",
        (false, true) => "Auto ban on: bans for you, you pick yourself.",
        (true, false) => "Autopilot on: locks in your first free pick, you ban yourself.",
        _ => HasPicks
            ? "Autopilot and auto ban on: bans and locks in for you, first free pick wins."
            : "On, but add a ban or a pick.",
    };

    internal void SelectRole(PlanRoleOption option)
    {
        if (option == _selectedRole)
            return;

        Save(); // keeps the plan being left
        _selectedRole.SetSelected(false);
        _selectedRole = option;
        option.SetSelected(true);

        if (option.Role is { } role && _rolePlans.TryGetValue(role.ToString(), out var plan))
            ShowPlan(plan.BanChampionId, plan.PickChampionIds);
        else if (option.Role is null)
            ShowPlan(_generalBan, _generalPicks);
        else
            ShowPlan(0, []);

        OnPropertyChanged(nameof(RoleHint));
        Filter();
    }

    /// <summary>Fills the slots from a saved plan.</summary>
    private void ShowPlan(int ban, IReadOnlyList<int> picks)
    {
        Ban.ChampionId = ban;
        Ban.Champion = _tiles.GetValueOrDefault(ban);
        for (var i = 0; i < Picks.Count; i++)
        {
            Picks[i].ChampionId = i < picks.Count ? picks[i] : 0;
            Picks[i].Champion = _tiles.GetValueOrDefault(Picks[i].ChampionId);
        }
    }

    partial void OnIsEnabledChanged(bool value)
    {
        if (!_loading)
            Save();
    }

    partial void OnSearchTextChanged(string value) => Filter();

    partial void OnSelectedClassFilterChanged(RoleOption? value) => Filter();

    partial void OnLaneOnlyChanged(bool value) => Filter();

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

        HasPicks = HasAnyPlan();
        Filter();
    }

    private void Filter()
    {
        var search = SearchText.Trim();
        var matches = _tiles.Values
            .Where(t => search.Length == 0 || t.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
            .Where(t => SelectedClassFilter?.Role is not { } cls || t.Info.Roles.Contains(cls))
            .Where(t => !LaneOnly || _selectedRole.Role is not { } lane || _positions.ByChampion.Count == 0
                        || _positions.ByChampion.GetValueOrDefault(t.Id) is not { } theirs || theirs.Contains(lane))
            .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        BanChoices = matches;
        PickChoices = ShowAllChampions ? matches : matches.Where(t => t.Info.IsAvailable).ToList();
    }

    // A ban alone is a plan too: the autopilot bans even when no pick is set.
    private bool HasAnyPlan() =>
        _generalBan > 0 || _generalPicks.Any(id => id > 0)
        || _rolePlans.Values.Any(r => r.BanChampionId > 0 || r.PickChampionIds.Any(id => id > 0));

    private void Save()
    {
        // The slots belong to whichever plan is showing; write them back to it first.
        var picks = Picks.Select(p => p.ChampionId).ToList();
        if (_selectedRole.Role is { } role)
        {
            if (Ban.ChampionId > 0 || picks.Any(id => id > 0))
                _rolePlans[role.ToString()] = new RolePlan { BanChampionId = Ban.ChampionId, PickChampionIds = picks };
            else
                _rolePlans.Remove(role.ToString());
        }
        else
        {
            _generalBan = Ban.ChampionId;
            _generalPicks = picks;
        }

        HasPicks = HasAnyPlan();
        var plan = new DraftPlan
        {
            Enabled = IsEnabled,
            AutoBan = AutoBan,
            BanChampionId = _generalBan,
            PickChampionIds = _generalPicks,
            Roles = new Dictionary<string, RolePlan>(_rolePlans),
        };
        _settings.Update(s => s with { DraftPlan = plan });
    }
}
