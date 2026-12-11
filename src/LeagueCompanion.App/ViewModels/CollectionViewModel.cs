using System.Globalization;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LeagueCompanion.App.Services;
using LeagueCompanion.Core.Collection;
using LeagueCompanion.Core.Summoner;

namespace LeagueCompanion.App.ViewModels;

/// <summary>A champion card in the Collection grid.</summary>
public sealed class CollectionChampionTile(CollectionChampion champion, RemoteImage? icon)
{
    public CollectionChampion Champion { get; } = champion;

    public int Id => Champion.Id;

    public string Name => Champion.Name;

    public RemoteImage? Icon { get; } = icon;

    public bool IsOwned => Champion.Owned;

    /// <summary>Playable without owning it (Game Pass, or free this week): not greyed, but marked.</summary>
    public bool IsFreeOnly => (Champion.FreeToPlay || Champion.GamePass) && !Champion.Owned;

    /// <summary>The badge over a playable-but-unowned champion.</summary>
    public string BadgeText => Champion.GamePass ? "GAME PASS" : "FREE";

    /// <summary>Not owned and not playable any other way: what's left to buy.</summary>
    public bool IsUnowned => !Champion.Owned && !Champion.GamePass;

    public bool IsDimmed => !Champion.Owned && !Champion.FreeToPlay && !Champion.GamePass;

    public bool HasMastery => Champion.MasteryLevel > 0;

    public string MasteryLevelText => Champion.MasteryLevel.ToString(CultureInfo.CurrentCulture);

    public string StatusText => Champion.Owned
        ? Champion.MasteryPoints > 0 ? $"{Champion.MasteryPoints:N0} pts" : "Owned"
        : Champion.GamePass ? "Game Pass"
        : Champion.FreeToPlay ? "Free this week" : "Not owned";
}

/// <summary>A skin in a champion's skin strip.</summary>
public sealed class SkinTile(CollectionSkin skin, RemoteImage? tile)
{
    public CollectionSkin Skin { get; } = skin;

    public string Name => Skin.Name;

    public RemoteImage? Tile { get; } = tile;

    public bool IsOwned => Skin.Owned == true;

    /// <summary>Known not owned (unknown ownership isn't dimmed).</summary>
    public bool IsLocked => Skin.Owned == false;

    public bool HasChromas => Skin.ChromaCount > 0;

    public string ChromaText => Skin.ChromaCount == 1 ? "1 chroma" : $"{Skin.ChromaCount} chromas";
}

public sealed record CollectionFilter(string Key, string Name);

/// <summary>One segment of the Honor progress bar.</summary>
public sealed record HonorPip(bool Filled);

/// <summary>A cosmetic card (skin, icon, ward, emote) in one of the item tabs.</summary>
public sealed partial class CollectionItemTile(CollectionItem item, RemoteImage? image) : ObservableObject
{
    public CollectionItem Item { get; } = item;

    public string Name => Item.Name;

    public string? Detail => Item.Detail;

    public bool HasDetail => !string.IsNullOrEmpty(Item.Detail);

    public RemoteImage? Image { get; } = image;

    public bool IsOwned => Item.Owned;

    public bool IsDimmed => !Item.Owned;

    /// <summary>Icons: the one I'm using now.</summary>
    [ObservableProperty]
    public partial bool IsCurrent { get; set; }
}

/// <summary>
/// One item tab (Skins, Icons, Wards, Emotes): loads on first view, then filters locally. Only the first
/// <see cref="MaxShown"/> matches are drawn (there are thousands of icons), and only those load images.
/// </summary>
public sealed partial class CollectionGridViewModel(
    CollectionKind kind, string noun, CollectionService collection, AssetImageCache images) : ObservableObject
{
    private const int MaxShown = 240;
    private IReadOnlyList<CollectionItem> _all = [];
    private readonly Dictionary<int, CollectionItemTile> _tiles = [];
    private int _currentIconId = -1;

    public CollectionKind Kind { get; } = kind;

    public bool IsSkins => Kind == CollectionKind.Skin;

    public bool IsLoaded { get; private set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    public IReadOnlyList<CollectionFilter> Ownerships { get; } = [new("owned", "Owned"), new("all", "All")];

    public IReadOnlyList<CollectionFilter> Sorts { get; } = [new("name", "Sort: A–Z"), new("newest", "Sort: Newest")];

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    public partial CollectionFilter? SelectedOwnership { get; set; }

    [ObservableProperty]
    public partial CollectionFilter? SelectedSort { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<CollectionItemTile> Items { get; set; } = [];

    /// <summary>e.g. "312 of 1,904 icons owned".</summary>
    [ObservableProperty]
    public partial string CountText { get; set; } = "";

    /// <summary>Shown when the list is cut short, e.g. "Showing 240 of 1,904. Search to narrow it down."</summary>
    [ObservableProperty]
    public partial string? CapText { get; set; }

    /// <summary>Loads on next show: something may have been unlocked since (a reroll, a purchase).</summary>
    public void Invalidate() => IsLoaded = false;

    public async Task EnsureLoadedAsync()
    {
        if (IsLoaded || IsLoading)
            return;

        SelectedOwnership ??= Ownerships[0];
        SelectedSort ??= Sorts[0];

        IsLoading = true;
        var result = await collection.LoadItemsAsync(Kind);
        IsLoading = false;

        if (!result.IsSuccess)
        {
            ErrorMessage = $"Couldn't load your {noun}s: {result.Error.Message}";
            return;
        }

        ErrorMessage = null;
        IsLoaded = true;
        _all = result.Value;
        _tiles.Clear(); // tiles hold their item, ownership included: rebuild them from the fresh list
        CountText = $"{_all.Count(i => i.Owned):N0} of {_all.Count:N0} {noun}s owned";
        Filter();
    }

    /// <summary>Icons: marks which one is in use.</summary>
    public void SetCurrentIcon(int iconId)
    {
        _currentIconId = iconId;
        foreach (var tile in _tiles.Values)
            tile.IsCurrent = tile.Item.Id == iconId;
    }

    partial void OnSearchTextChanged(string value) => Filter();

    partial void OnSelectedOwnershipChanged(CollectionFilter? value) => Filter();

    partial void OnSelectedSortChanged(CollectionFilter? value) => Filter();

    private void Filter()
    {
        IEnumerable<CollectionItem> items = _all;
        var search = SearchText.Trim();
        if (search.Length > 0)
            items = items.Where(i => i.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                || (i.Detail?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false));
        if (SelectedOwnership?.Key != "all")
            items = items.Where(i => i.Owned);

        items = SelectedSort?.Key == "newest"
            // Owned first, newest first; the timestamps sort as text.
            ? items.OrderByDescending(i => i.AcquiredAt ?? "", StringComparer.Ordinal).ThenBy(i => i.Name)
            : IsSkins
                ? items.OrderBy(i => i.Detail, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Id)
                : items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase);

        var matches = items.ToList();
        Items = matches.Take(MaxShown).Select(Tile).ToList();
        CapText = matches.Count > MaxShown
            ? $"Showing {MaxShown} of {matches.Count:N0}. Search to narrow it down."
            : null;
    }

    private CollectionItemTile Tile(CollectionItem item)
    {
        // Asked for every time the tile is shown: its image may have been evicted since, and this reloads it.
        var image = images.Shared(item.ImagePath, evictable: true);
        if (!_tiles.TryGetValue(item.Id, out var tile))
        {
            tile = new CollectionItemTile(item, image) { IsCurrent = item.Id == _currentIconId };
            _tiles[item.Id] = tile;
        }

        return tile;
    }
}

/// <summary>
/// The Collection: every champion with ownership and mastery, filterable and sortable, and a champion's
/// page with its skins and full splash art. Drawn over the current screen while open.
/// </summary>
public sealed partial class CollectionViewModel : ViewModelBase
{
    private readonly CollectionService collection;
    private readonly AssetImageCache images;
    private readonly SummonerService _summoner;
    private IReadOnlyList<CollectionChampionTile> _all = [];
    private int _detailsRequest;

    public CollectionViewModel(CollectionService collection, AssetImageCache images, SummonerService summoner)
    {
        this.collection = collection;
        this.images = images;
        _summoner = summoner;

        Skins = new CollectionGridViewModel(CollectionKind.Skin, "skin", collection, images);
        Icons = new CollectionGridViewModel(CollectionKind.Icon, "icon", collection, images);
        Wards = new CollectionGridViewModel(CollectionKind.Ward, "ward skin", collection, images);
        Emotes = new CollectionGridViewModel(CollectionKind.Emote, "emote", collection, images);
        Tabs = [new("champions", "Champions"), new("skins", "Skins"), new("icons", "Icons"), new("wards", "Wards"), new("emotes", "Emotes"), new("honor", "Honor")];
        SelectedTab = Tabs[0];

        var syncCurrentIconCoalesced = Ui.Coalesce(SyncCurrentIcon);
        _summoner.Changed += syncCurrentIconCoalesced;
    }

    // ---------- Tabs ----------

    public IReadOnlyList<CollectionFilter> Tabs { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChampionsTab), nameof(ShowingChampionGrid), nameof(ShowingItemGrid), nameof(ShowingHonor), nameof(TabTitle))]
    public partial CollectionFilter? SelectedTab { get; set; }

    public CollectionGridViewModel Skins { get; }

    public CollectionGridViewModel Icons { get; }

    public CollectionGridViewModel Wards { get; }

    public CollectionGridViewModel Emotes { get; }

    /// <summary>The item tab being shown, or null on Champions.</summary>
    [ObservableProperty]
    public partial CollectionGridViewModel? CurrentGrid { get; set; }

    public bool IsChampionsTab => SelectedTab?.Key is null or "champions";

    public bool ShowingChampionGrid => IsChampionsTab && SelectedChampion is null;

    public bool ShowingItemGrid => CurrentGrid is not null && SelectedChampion is null;

    public bool ShowingHonor => SelectedTab?.Key == "honor" && SelectedChampion is null;

    // ---------- Honor ----------

    [ObservableProperty]
    public partial bool IsHonorLoading { get; set; }

    [ObservableProperty]
    public partial string? HonorError { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHonor), nameof(HonorLevelText), nameof(HonorBlurb), nameof(HonorLocked), nameof(HonorPips))]
    public partial HonorStatus? Honor { get; set; }

    public bool HasHonor => Honor is not null;

    public string HonorLevelText => Honor?.Level.ToString(CultureInfo.CurrentCulture) ?? "";

    public bool HonorLocked => Honor?.RewardsLocked == true;

    public string HonorBlurb => Honor?.Level switch
    {
        null => "",
        0 => "Honor rewards are locked. Clean games and honors from teammates bring you back up.",
        1 => "Recovering. Keep games clean to climb back to the starting level.",
        2 => "The level everyone starts at. Keep it up to earn honor rewards.",
        5 => "The top level: you're one of the most honorable players around.",
        _ => "You're earning honor rewards. Keep collecting honors from your teammates.",
    };

    /// <summary>Progress through the level: three checkpoints (more if the client reports more).</summary>
    public IReadOnlyList<HonorPip> HonorPips => Honor is { } h
        ? Enumerable.Range(0, Math.Max(3, h.Checkpoint)).Select(i => new HonorPip(i < h.Checkpoint)).ToList()
        : [];

    private async Task LoadHonorAsync()
    {
        IsHonorLoading = true;
        var result = await collection.LoadHonorAsync();
        IsHonorLoading = false;
        if (result.IsSuccess)
        {
            Honor = result.Value;
            HonorError = null;
        }
        else
        {
            HonorError = $"Couldn't load your honor: {result.Error.Message}";
        }
    }

    public string TabTitle => SelectedTab?.Name ?? "Champions";

    /// <summary>Feedback from clicking an item, e.g. "Profile icon changed."</summary>
    [ObservableProperty]
    public partial string? ItemMessage { get; set; }

    partial void OnSelectedTabChanged(CollectionFilter? value)
    {
        ItemMessage = null;
        CurrentGrid = value?.Key switch
        {
            "skins" => Skins,
            "icons" => Icons,
            "wards" => Wards,
            "emotes" => Emotes,
            _ => null,
        };
        OnPropertyChanged(nameof(ShowingItemGrid));
        if (IsOpen && CurrentGrid is { } grid)
            _ = LoadGridAsync(grid);
        if (IsOpen && value?.Key == "honor")
            _ = LoadHonorAsync();
    }

    private async Task LoadGridAsync(CollectionGridViewModel grid)
    {
        await grid.EnsureLoadedAsync();
        SyncCurrentIcon();
    }

    private void SyncCurrentIcon() => Icons.SetCurrentIcon(_summoner.Summoner?.ProfileIconId ?? -1);

    /// <summary>Skins open that champion's page on the skin; owned icons become my profile icon.</summary>
    [RelayCommand]
    private async Task ItemClickedAsync(CollectionItemTile tile)
    {
        switch (tile.Item.Kind)
        {
            case CollectionKind.Skin:
                if (_all.Count == 0)
                    await LoadChampionsAsync();
                if (_all.FirstOrDefault(c => c.Id == tile.Item.ChampionId) is { } champion)
                    await ShowChampionAsync(champion, tile.Item.Id);
                break;

            case CollectionKind.Icon when tile.IsOwned:
                ItemMessage = null;
                var result = await collection.SetProfileIconAsync(tile.Item.Id);
                ItemMessage = result.IsSuccess ? $"Profile icon set to {tile.Name}." : $"Couldn't change icon: {result.Error.Message}";
                if (result.IsSuccess)
                    Icons.SetCurrentIcon(tile.Item.Id);
                break;

            case CollectionKind.Icon:
                ItemMessage = "You don't own that icon.";
                break;
        }
    }

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    // ---------- Grid ----------

    public IReadOnlyList<RoleOption> Roles { get; } =
    [
        new(null, "All classes"),
        new("assassin", "Assassin"),
        new("fighter", "Fighter"),
        new("mage", "Mage"),
        new("marksman", "Marksman"),
        new("support", "Support"),
        new("tank", "Tank"),
    ];

    public IReadOnlyList<CollectionFilter> Ownerships { get; } =
        [new("all", "All"), new("owned", "Owned"), new("unowned", "Not owned")];

    public IReadOnlyList<CollectionFilter> Sorts { get; } =
        [new("name", "Sort: A–Z"), new("mastery", "Sort: Mastery"), new("recent", "Sort: Recent")];

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    public partial RoleOption? SelectedRole { get; set; }

    [ObservableProperty]
    public partial CollectionFilter? SelectedOwnership { get; set; }

    [ObservableProperty]
    public partial CollectionFilter? SelectedSort { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<CollectionChampionTile> Champions { get; set; } = [];

    /// <summary>e.g. "142 of 170 owned".</summary>
    [ObservableProperty]
    public partial string CountText { get; set; } = "";

    [ObservableProperty]
    public partial string MasteryText { get; set; } = "";

    // ---------- Champion page ----------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowingDetail), nameof(ShowingChampionGrid), nameof(ShowingItemGrid), nameof(ShowingHonor))]
    public partial CollectionChampionTile? SelectedChampion { get; set; }

    public bool ShowingDetail => SelectedChampion is not null;


    [ObservableProperty]
    public partial string ChampionTitle { get; set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<SkinTile> ChampionSkins { get; set; } = [];

    [ObservableProperty]
    public partial string SkinCountText { get; set; } = "";

    [ObservableProperty]
    public partial bool IsDetailLoading { get; set; }

    [ObservableProperty]
    public partial SkinTile? SelectedSkin { get; set; }

    /// <summary>The selected skin's full splash art, loaded only when that skin is shown.</summary>
    [ObservableProperty]
    public partial RemoteImage? Splash { get; set; }

    public async Task OpenAsync()
    {
        IsOpen = true;
        // Fresh on every open: a skin from a reroll or the store should be there (and newest).
        foreach (var stale in new[] { Skins, Icons, Wards, Emotes })
            stale.Invalidate();
        SelectedChampion = null;
        SelectedRole ??= Roles[0];
        SelectedOwnership ??= Ownerships[0];
        SelectedSort ??= Sorts[0];

        if (CurrentGrid is { } grid)
            _ = LoadGridAsync(grid);
        if (SelectedTab?.Key == "honor")
            _ = LoadHonorAsync();
        await LoadChampionsAsync();
    }

    private async Task LoadChampionsAsync()
    {
        IsLoading = true;
        var result = await collection.LoadChampionsAsync();
        IsLoading = false;

        if (!result.IsSuccess)
        {
            ErrorMessage = $"Couldn't load your collection: {result.Error.Message}";
            return;
        }

        ErrorMessage = null;
        _all = result.Value.Select(c => new CollectionChampionTile(c, images.Shared(c.IconPath))).ToList();

        var owned = _all.Count(t => t.IsOwned);
        CountText = $"{owned} of {_all.Count} owned";
        var totalPoints = _all.Sum(t => t.Champion.MasteryPoints);
        MasteryText = totalPoints > 0 ? $"{totalPoints:N0} mastery points" : "";
        Filter();
    }

    [RelayCommand]
    private void Close() => IsOpen = false;

    [RelayCommand]
    private Task OpenChampionAsync(CollectionChampionTile tile) => ShowChampionAsync(tile, null);

    private async Task ShowChampionAsync(CollectionChampionTile tile, int? skinId)
    {
        SelectedChampion = tile;
        ChampionTitle = "";
        ChampionSkins = [];
        SkinCountText = "";
        SelectedSkin = null;
        Splash = null;

        // Clicking through champions quickly: only the latest request may fill the page.
        var request = ++_detailsRequest;
        IsDetailLoading = true;
        var result = await collection.LoadDetailsAsync(tile.Id);
        if (request != _detailsRequest)
            return;
        IsDetailLoading = false;

        if (!result.IsSuccess)
        {
            ErrorMessage = $"Couldn't load {tile.Name}: {result.Error.Message}";
            return;
        }

        ErrorMessage = null;
        var details = result.Value;
        ChampionTitle = details.Title;
        ChampionSkins = details.Skins.Select(s => new SkinTile(s, images.Shared(s.TilePath, evictable: true))).ToList();

        var known = details.Skins.Any(s => s.Owned is not null && !s.IsBase);
        var ownedSkins = details.Skins.Count(s => s.Owned == true && !s.IsBase);
        var total = details.Skins.Count(s => !s.IsBase);
        SkinCountText = known ? $"{ownedSkins} of {total} skins owned" : $"{total} skins";
        SelectedSkin = ChampionSkins.FirstOrDefault(t => t.Skin.Id == skinId) ?? ChampionSkins.FirstOrDefault();
    }

    [RelayCommand]
    private void Back()
    {
        _detailsRequest++;
        SelectedChampion = null;
        Splash = null;
    }

    partial void OnSelectedSkinChanged(SkinTile? value) => Splash = images.Shared(value?.Skin.SplashPath, evictable: true);

    partial void OnSearchTextChanged(string value) => Filter();

    partial void OnSelectedRoleChanged(RoleOption? value) => Filter();

    partial void OnSelectedOwnershipChanged(CollectionFilter? value) => Filter();

    partial void OnSelectedSortChanged(CollectionFilter? value) => Filter();

    private void Filter()
    {
        IEnumerable<CollectionChampionTile> tiles = _all;

        var search = SearchText.Trim();
        if (search.Length > 0)
            tiles = tiles.Where(t => t.Name.Contains(search, StringComparison.OrdinalIgnoreCase));
        if (SelectedRole?.Role is { } role)
            tiles = tiles.Where(t => t.Champion.Roles.Contains(role));
        tiles = SelectedOwnership?.Key switch
        {
            "owned" => tiles.Where(t => t.IsOwned),
            // Game Pass champions are playable, so they're not on the buy list.
            "unowned" => tiles.Where(t => t.IsUnowned),
            _ => tiles,
        };
        tiles = SelectedSort?.Key switch
        {
            "mastery" => tiles.OrderByDescending(t => t.Champion.MasteryPoints).ThenBy(t => t.Name),
            "recent" => tiles.OrderByDescending(t => t.Champion.LastPlayed ?? DateTimeOffset.MinValue).ThenBy(t => t.Name),
            _ => tiles.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase),
        };

        Champions = tiles.ToList();
    }
}
