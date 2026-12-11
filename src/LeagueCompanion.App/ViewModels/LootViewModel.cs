using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LeagueCompanion.App.Audio;
using LeagueCompanion.App.Services;
using LeagueCompanion.Core.Loot;

namespace LeagueCompanion.App.ViewModels;

/// <summary>A stack of loot in the grid.</summary>
public sealed partial class LootTile(LootEntry entry, RemoteImage? image) : ObservableObject
{
    public LootEntry Entry { get; } = entry;

    public string Name => Entry.Name;

    public RemoteImage? Image { get; } = image;

    public bool HasCount => Entry.Count > 1;

    public string CountText => $"×{Entry.Count.ToString("N0", CultureInfo.CurrentCulture)}";

    /// <summary>"epic", "legendary"... drives the tile's edge colour.</summary>
    public string Rarity => Entry.Rarity;

    public bool IsEpic => Rarity == "epic";

    public bool IsLegendary => Rarity == "legendary";

    public bool IsMythic => Rarity is "mythic" or "ultimate";

    public bool IsNew => Entry.IsNew;

    /// <summary>A shard for something I own: safe to disenchant.</summary>
    public bool IsOwnedAlready => Entry.AlreadyOwned;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>Reroll mode: how many of this stack are in the tray.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPicked), nameof(PickText))]
    public partial int PickCount { get; set; }

    public bool IsPicked => PickCount > 0;

    public string PickText => PickCount > 1 ? $"✓ ×{PickCount}" : "✓";

    /// <summary>Reroll mode: can't go into this reroll.</summary>
    [ObservableProperty]
    public partial bool IsDimmed { get; set; }
}

/// <summary>One place in the reroll tray: a picked shard, or empty.</summary>
public sealed record RerollSlotRow(int Index, LootTile? Tile)
{
    public bool HasTile => Tile is not null;

    public string Number => (Index + 1).ToString(CultureInfo.CurrentCulture);
}

public sealed record LootRarityFilter(string? Rarity, string Name);

public enum LootOwnership
{
    Any,
    Owned,
    NotOwned,
}

public sealed record LootOwnershipFilter(LootOwnership Value, string Name);

public enum LootSort
{
    Rarity,
    Name,
    Count,
    Value,
}

public sealed record LootSortOption(LootSort Value, string Name);

/// <summary>A button in the detail panel: open, disenchant, unlock...</summary>
public sealed partial class LootActionRow(LootAction action) : ObservableObject
{
    public LootAction Action { get; } = action;

    public bool CanDo => Action.CanDo;

    public string? Missing => Action.Missing;

    public bool HasMissing => !Action.CanDo;

    /// <summary>Open, disenchant or forge everything in one go.</summary>
    public bool CanDoAll => Action is { CanDo: true, MaxRepeat: > 1, Kind: LootActionKind.Open or LootActionKind.Disenchant or LootActionKind.Forge };

    public bool IsPrimary => Action.Kind is LootActionKind.Open or LootActionKind.Upgrade or LootActionKind.Forge;

    /// <summary>Asking "are you sure?" for one craft.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText))]
    public partial bool IsConfirming { get; set; }

    /// <summary>Asking "are you sure?" for the lot.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AllText))]
    public partial bool IsConfirmingAll { get; set; }

    public string ButtonText => IsConfirming ? $"Sure? {Action.Label}" : Action.Label;

    public string AllText => IsConfirmingAll ? $"Sure? All {Action.MaxRepeat}" : $"All ({Action.MaxRepeat})";
}

public sealed record LootFilter(LootCategory? Category, string Name);

/// <summary>A shard going into a reroll, fanned out and then merged during the charge.</summary>
/// <param name="Index">Left, middle or right (repeats past three).</param>
public sealed record RerollShardView(RemoteImage? Image, int Index)
{
    public bool IsLeft => Index % 3 == 0;

    public bool IsMiddle => Index % 3 == 1;

    public bool IsRight => Index % 3 == 2;
}

/// <summary>A card dealt in the opening animation: what you got, with its art.</summary>
public sealed class LootRevealCard(LootGain gain, RemoteImage? art)
{
    public LootGain Gain { get; } = gain;

    public string Name => Gain.Name;

    public RemoteImage? Art { get; } = art;

    /// <summary>Essence, keys and the like: a small icon, centred, rather than full-bleed splash art.</summary>
    public bool IsIcon => Gain.Category is LootCategory.Chests or LootCategory.Other;

    public bool IsArt => !IsIcon;

    public bool HasCount => Gain.Delta > 1;

    public string CountText => $"×{Gain.Delta.ToString("N0", CultureInfo.CurrentCulture)}";

    public string KindText => Gain.Category switch
    {
        LootCategory.Skins => "SKIN",
        LootCategory.Champions => "CHAMPION",
        LootCategory.Eternals => "ETERNAL",
        LootCategory.Cosmetics => "COSMETIC",
        _ => "LOOT",
    };

    public bool IsEpic => Gain.Rarity == "epic";

    public bool IsLegendary => Gain.Rarity == "legendary";

    public bool IsMythic => Gain.Rarity is "mythic" or "ultimate";

    /// <summary>Epic or better: light rays behind the card.</summary>
    public bool IsSpecial => IsEpic || IsLegendary || IsMythic;
}

/// <summary>One labelled group of tiles in the grid: "Chests &amp; keys", "Skins"...</summary>
/// <param name="category">Null for the single ungrouped section.</param>
public sealed partial class LootSection(LootCategory? category, string? title, IReadOnlyList<LootTile> tiles, bool isExpanded)
    : ObservableObject
{
    public LootCategory? Category { get; } = category;

    public string? Title { get; } = title;

    public bool HasTitle => Title is not null;

    public IReadOnlyList<LootTile> Tiles { get; } = tiles;

    public string CountText => Tiles.Count.ToString("N0", CultureInfo.CurrentCulture);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Chevron))]
    public partial bool IsExpanded { get; set; } = isExpanded;

    public string Chevron => IsExpanded ? "\u25BE" : "\u25B8";
}

/// <summary>Hextech crafting: chests, keys, shards and essence. Drawn over the current screen while open.</summary>
public sealed partial class LootViewModel(LootService loot, AssetImageCache images) : ViewModelBase
{
    private IReadOnlyList<LootTile> _all = [];

    public IReadOnlyList<LootFilter> Filters { get; } =
    [
        new(null, "All"),
        new(LootCategory.Chests, "Chests & keys"),
        new(LootCategory.Champions, "Champions"),
        new(LootCategory.Skins, "Skins"),
        new(LootCategory.Eternals, "Eternals"),
        new(LootCategory.Cosmetics, "Wards, icons & emotes"),
        new(LootCategory.Other, "Other"),
    ];

    public IReadOnlyList<LootRarityFilter> RarityFilters { get; } =
    [
        new(null, "Any rarity"),
        new("", "Standard"),
        new("epic", "Epic"),
        new("legendary", "Legendary"),
        new("mythic", "Mythic & Ultimate"),
    ];

    public IReadOnlyList<LootOwnershipFilter> OwnershipFilters { get; } =
    [
        new(LootOwnership.Any, "Owned or not"),
        new(LootOwnership.Owned, "Already owned"),
        new(LootOwnership.NotOwned, "Not owned yet"),
    ];

    public IReadOnlyList<LootSortOption> Sorts { get; } =
    [
        new(LootSort.Rarity, "Rarity"),
        new(LootSort.Name, "Name"),
        new(LootSort.Count, "Most first"),
        new(LootSort.Value, "Value (RP)"),
    ];

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    public partial LootRarityFilter? SelectedRarity { get; set; }

    [ObservableProperty]
    public partial LootOwnershipFilter? SelectedOwnership { get; set; }

    [ObservableProperty]
    public partial LootSortOption? SelectedSort { get; set; }

    /// <summary>"12 of 23 items".</summary>
    [ObservableProperty]
    public partial string ResultText { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmptyNoLoot), nameof(IsEmptyFiltered))]
    public partial bool IsFiltered { get; set; }

    /// <summary>The grid in sections by kind (the default), or one flat list.</summary>
    [ObservableProperty]
    public partial bool IsGrouped { get; set; } = true;

    [ObservableProperty]
    public partial IReadOnlyList<LootSection> Sections { get; set; } = [];

    // Remembered across reloads and filter changes, so a folded section stays folded.
    private readonly HashSet<LootCategory> _collapsed = [];

    partial void OnIsGroupedChanged(bool value) => ApplyFilter();

    [RelayCommand]
    private void ToggleSection(LootSection section)
    {
        section.IsExpanded = !section.IsExpanded;
        if (section.Category is not { } category)
            return;
        if (section.IsExpanded)
            _collapsed.Remove(category);
        else
            _collapsed.Add(category);
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnSelectedRarityChanged(LootRarityFilter? value) => ApplyFilter();

    partial void OnSelectedOwnershipChanged(LootOwnershipFilter? value) => ApplyFilter();

    partial void OnSelectedSortChanged(LootSortOption? value) => ApplyFilter();

    [RelayCommand]
    private void ClearFilters()
    {
        SearchText = "";
        SelectedRarity = RarityFilters[0];
        SelectedOwnership = OwnershipFilters[0];
        SelectedFilter = Filters[0];
    }

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorMessage { get; set; }

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    [ObservableProperty]
    public partial LootWallet Wallet { get; set; } = LootWallet.Empty;

    [ObservableProperty]
    public partial LootFilter? SelectedFilter { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty), nameof(IsEmptyNoLoot), nameof(IsEmptyFiltered))]
    public partial IReadOnlyList<LootTile> Tiles { get; set; } = [];

    public bool IsEmpty => !IsLoading && Tiles.Count == 0;

    /// <summary>No loot at all, versus filters hiding everything: different messages.</summary>
    public bool IsEmptyNoLoot => IsEmpty && !IsFiltered;

    public bool IsEmptyFiltered => IsEmpty && IsFiltered;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(ShowDetail), nameof(ShowPlaceholder))]
    public partial LootTile? Selected { get; set; }

    public bool HasSelection => Selected is not null;

    /// <summary>The right panel shows one of: the item, the reroll tray, or "pick something".</summary>
    public bool ShowDetail => HasSelection && !IsRerolling;

    public bool ShowPlaceholder => !HasSelection && !IsRerolling;

    [ObservableProperty]
    public partial RemoteImage? SelectedSplash { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoActions))]
    public partial IReadOnlyList<LootActionRow> Actions { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoActions))]
    public partial bool IsLoadingActions { get; set; }

    public bool HasNoActions => !IsLoadingActions && Actions.Count == 0;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunCommand), nameof(RunAllCommand))]
    public partial bool IsCrafting { get; set; }

    /// <summary>What the last craft gave: "+270 Orange Essence".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasResult))]
    public partial IReadOnlyList<string> ResultLines { get; set; } = [];

    public bool HasResult => ResultLines.Count > 0;

    // ============ Opening animation ============

    /// <summary>The reveal overlay is up.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCards))]
    public partial bool IsRevealing { get; set; }

    /// <summary>First beat: the chest (or shards) glowing and shaking.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCards))]
    public partial bool IsCharging { get; set; }

    /// <summary>Second beat: the burst, and the cards dealt in.</summary>
    public bool ShowCards => IsRevealing && !IsCharging;

    /// <summary>All cards are out: the Continue button shows.</summary>
    [ObservableProperty]
    public partial bool IsRevealed { get; set; }

    /// <summary>"Opening Hextech Chest".</summary>
    [ObservableProperty]
    public partial string RevealTitle { get; set; } = "";

    /// <summary>"YOU GOT" or "UNLOCKED".</summary>
    [ObservableProperty]
    public partial string RevealHeadline { get; set; } = "";

    /// <summary>What's being opened, shown while it charges; null shows the crystal instead.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRevealSource))]
    public partial RemoteImage? RevealSource { get; set; }

    public bool HasRevealSource => RevealSource is not null;

    /// <summary>Rerolls: the shards being traded in, shown merging instead of a single box.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRevealShards), nameof(ShowChargeBox))]
    public partial IReadOnlyList<RerollShardView> RevealShards { get; set; } = [];

    public bool HasRevealShards => RevealShards.Count > 0;

    public bool ShowChargeBox => !HasRevealShards;

    public System.Collections.ObjectModel.ObservableCollection<LootRevealCard> RevealCards { get; } = [];

    private CancellationTokenSource? _revealSkip;

    /// <summary>A click while it plays skips to the end; once it's all out, it closes.</summary>
    [RelayCommand]
    private void AdvanceReveal()
    {
        if (!IsRevealed)
        {
            _revealSkip?.Cancel();
            return;
        }
        IsRevealing = false;
        Sfx.Play(SoundCue.Close);
    }

    private async Task PlayRevealAsync(
        string title, string headline, RemoteImage? source, IReadOnlyList<LootGain> gains,
        IReadOnlyList<RemoteImage?>? shards = null)
    {
        if (gains.Count == 0)
            return;

        _revealSkip?.Cancel();
        _revealSkip = new CancellationTokenSource();
        var skip = _revealSkip.Token;

        RevealCards.Clear();
        RevealTitle = title;
        RevealHeadline = headline;
        RevealSource = source;
        RevealShards = [.. (shards ?? []).Select((image, i) => new RerollShardView(image, i))];
        IsRevealed = false;
        IsCharging = true;
        IsRevealing = true;
        Sfx.Play(SoundCue.QueueStart);

        // The merge needs a beat longer to read: fan out, wobble, pull together.
        await Pause(HasRevealShards ? 1900 : 1300, skip);
        IsCharging = false;
        Sfx.Play(SoundCue.MatchFound);
        await Pause(250, skip);

        // Rarest last, so the best one lands at the end.
        foreach (var gain in gains.Take(12).Reverse())
        {
            var card = new LootRevealCard(gain, images.Shared(gain.SplashPath ?? gain.TilePath));
            RevealCards.Add(card);
            Sfx.Play(card.IsLegendary || card.IsMythic ? SoundCue.Victory : card.IsSpecial ? SoundCue.LockIn : SoundCue.Accept);
            await Pause(gains.Count == 1 ? 0 : 420, skip);
        }
        IsRevealed = true;
    }

    // Skipping cancels the token, which turns every remaining pause into no pause.
    private static async Task Pause(int milliseconds, CancellationToken skip)
    {
        try
        {
            await Task.Delay(milliseconds, skip);
        }
        catch (TaskCanceledException)
        {
        }
    }

    public async Task OpenAsync()
    {
        IsOpen = true;
        SelectedFilter ??= Filters[0];
        SelectedRarity ??= RarityFilters[0];
        SelectedOwnership ??= OwnershipFilters[0];
        SelectedSort ??= Sorts[0];
        await ReloadAsync();
    }

    [RelayCommand]
    private void Close()
    {
        _revealSkip?.Cancel();
        IsRevealing = false;
        EndReroll();
        IsOpen = false;
    }

    [RelayCommand]
    private Task RefreshAsync() => ReloadAsync();

    partial void OnSelectedFilterChanged(LootFilter? value) => ApplyFilter();

    partial void OnIsLoadingChanged(bool value)
    {
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(IsEmptyNoLoot));
        OnPropertyChanged(nameof(IsEmptyFiltered));
    }

    /// <summary>Shows a tile, or in reroll mode adds it to the tray (or takes it out when it can't add more).</summary>
    [RelayCommand]
    private Task SelectAsync(LootTile tile)
    {
        if (!IsRerolling)
            return ShowAsync(tile);
        TogglePick(tile);
        return Task.CompletedTask;
    }

    // ============ Reroll ============

    /// <summary>The reroll the selected item can go into, if any.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanReroll), nameof(RerollStartText))]
    public partial LootReroll? Reroll { get; set; }

    public bool CanReroll => Reroll is not null && !IsRerolling;

    public string RerollStartText => Reroll is { } r ? $"Reroll: {r.Picks} shards → 1 permanent" : "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanReroll), nameof(ShowDetail), nameof(ShowPlaceholder))]
    public partial bool IsRerolling { get; set; }

    private readonly List<LootTile> _picks = [];

    [ObservableProperty]
    public partial IReadOnlyList<RerollSlotRow> RerollSlots { get; set; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmRerollCommand))]
    public partial bool IsRerollReady { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RerollButtonText))]
    public partial bool IsConfirmingReroll { get; set; }

    public string RerollButtonText => IsConfirmingReroll ? "Sure? Reroll them" : "Reroll";

    /// <summary>"Pick 2 more shards" / "Ready: 3 shards for a random permanent one".</summary>
    [ObservableProperty]
    public partial string RerollHint { get; set; } = "";

    [RelayCommand]
    private void StartReroll()
    {
        if (Reroll is not { } reroll)
            return;
        IsRerolling = true;
        _picks.Clear();
        if (Selected is { } selected && reroll.Eligible.Contains(selected.Entry.Id))
            _picks.Add(selected);
        // Only shards that fit, in the grid, while picking.
        SelectedFilter = Filters[0];
        ApplyFilter();
        UpdateRerollTray();
    }

    [RelayCommand]
    private void CancelReroll() => EndReroll();

    /// <summary>Fills the empty places with the cheapest shards you own already, then the cheapest others.</summary>
    [RelayCommand]
    private void AutoFillReroll()
    {
        if (Reroll is not { } reroll)
            return;
        var candidates = _all
            .Where(t => reroll.Eligible.Contains(t.Entry.Id))
            .OrderByDescending(t => t.Entry.AlreadyOwned)
            .ThenBy(t => t.Entry.Value)
            .ThenBy(t => t.Name, StringComparer.CurrentCulture);
        foreach (var tile in candidates)
            while (_picks.Count < reroll.Picks && PicksOf(tile) < tile.Entry.Count)
                _picks.Add(tile);
        UpdateRerollTray();
    }

    [RelayCommand]
    private void RemovePick(RerollSlotRow slot)
    {
        if (slot.Index < _picks.Count)
            _picks.RemoveAt(slot.Index);
        UpdateRerollTray();
    }

    [RelayCommand(CanExecute = nameof(IsRerollReady))]
    private async Task ConfirmRerollAsync()
    {
        if (Reroll is not { } reroll)
            return;
        if (!IsConfirmingReroll)
        {
            IsConfirmingReroll = true;
            return;
        }

        IsCrafting = true;
        ErrorMessage = null;
        try
        {
            // Kept for the animation: the picks are cleared once the reroll is done.
            IReadOnlyList<RemoteImage?> shardArt = [.. _picks.Select(p => p.Image)];
            var result = await loot.RerollAsync(reroll, [.. _picks.Select(p => p.Entry.Id)]);
            if (!result.IsSuccess)
            {
                ErrorMessage = $"Couldn't reroll: {result.Error.Message}";
                Sfx.Play(SoundCue.Error);
                IsConfirmingReroll = false;
                return;
            }

            ResultLines = result.Value.Count > 0 ? [.. result.Value.Select(g => g.Text)] : ["Rerolled."];
            EndReroll();
            Rebuild();
            ClearSelection();
            await PlayRevealAsync($"Rerolling {reroll.Picks} shards", "YOU GOT", null, result.Value, shardArt);
        }
        finally
        {
            IsCrafting = false;
        }
    }

    private int PicksOf(LootTile tile) => _picks.Count(p => p == tile);

    private void TogglePick(LootTile tile)
    {
        if (Reroll is not { } reroll || !reroll.Eligible.Contains(tile.Entry.Id))
            return;
        if (_picks.Count < reroll.Picks && PicksOf(tile) < tile.Entry.Count)
            _picks.Add(tile);
        else
            _picks.Remove(tile);
        UpdateRerollTray();
    }

    private void UpdateRerollTray()
    {
        var need = Reroll?.Picks ?? 0;
        RerollSlots = [.. Enumerable.Range(0, need).Select(i => new RerollSlotRow(i, i < _picks.Count ? _picks[i] : null))];
        foreach (var tile in _all)
        {
            tile.PickCount = IsRerolling ? PicksOf(tile) : 0;
            tile.IsDimmed = IsRerolling && Reroll?.Eligible.Contains(tile.Entry.Id) != true;
        }
        IsRerollReady = IsRerolling && _picks.Count == need && need > 0;
        IsConfirmingReroll = false;
        var left = need - _picks.Count;
        RerollHint = left > 0
            ? $"Pick {left} more shard{(left == 1 ? "" : "s")} in the grid, or auto-fill."
            : $"Ready: {need} shards for a random permanent unlock.";
    }

    private void EndReroll()
    {
        IsRerolling = false;
        _picks.Clear();
        UpdateRerollTray();
    }

    /// <summary>First click asks, second click crafts (for disenchants and unlocks; opening goes straight away).</summary>
    [RelayCommand(CanExecute = nameof(CanCraft))]
    private async Task RunAsync(LootActionRow row)
    {
        if (row.Action.NeedsConfirm && !row.IsConfirming)
        {
            foreach (var other in Actions)
                other.IsConfirming = other.IsConfirmingAll = false;
            row.IsConfirming = true;
            return;
        }
        await CraftAsync(row.Action, 1);
    }

    /// <summary>The whole stack in one go; always asks first.</summary>
    [RelayCommand(CanExecute = nameof(CanCraft))]
    private async Task RunAllAsync(LootActionRow row)
    {
        if (!row.IsConfirmingAll)
        {
            foreach (var other in Actions)
                other.IsConfirming = other.IsConfirmingAll = false;
            row.IsConfirmingAll = true;
            return;
        }
        await CraftAsync(row.Action, row.Action.MaxRepeat);
    }

    private bool CanCraft(LootActionRow? row) => !IsCrafting && row is { CanDo: true };

    private async Task CraftAsync(LootAction action, int repeat)
    {
        IsCrafting = true;
        ErrorMessage = null;

        // Taken before crafting: an unlocked shard is gone from the loot afterwards.
        var source = Selected;
        var unlocked = action.Kind == LootActionKind.Upgrade && source is not null ? loot.GainFor(source.Entry) : null;
        try
        {
            var result = await loot.CraftAsync(action, repeat);
            if (!result.IsSuccess)
            {
                ErrorMessage = $"Couldn't craft: {result.Error.Message}";
                Sfx.Play(SoundCue.Error);
                return;
            }

            ResultLines = unlocked is not null ? [$"Unlocked {unlocked.Name}"]
                : result.Value.Count > 0 ? [.. result.Value.Select(g => g.Text)]
                : ["Done."];
            if (action.Kind is LootActionKind.Disenchant)
                Sfx.Play(SoundCue.LockIn);
            var keep = Selected?.Entry.Id;
            Rebuild();
            var again = _all.FirstOrDefault(t => t.Entry.Id == keep);
            if (again is not null)
                await ShowAsync(again, keepResult: true);
            else
                ClearSelection();

            // The show: opening, forging and unlocking get the reveal; disenchanting just counts up.
            if (unlocked is not null)
                await PlayRevealAsync($"Unlocking {unlocked.Name}", "UNLOCKED", source?.Image, [unlocked]);
            else if (action.Kind is LootActionKind.Open or LootActionKind.Forge)
                await PlayRevealAsync($"{(action.Kind == LootActionKind.Open ? "Opening" : "Forging")} {source?.Entry.Name ?? "loot"}",
                    "YOU GOT", source?.Image, result.Value);
        }
        finally
        {
            IsCrafting = false;
        }
    }

    private async Task ReloadAsync()
    {
        IsLoading = true;
        ErrorMessage = null;
        try
        {
            var result = await loot.RefreshAsync();
            if (!result.IsSuccess)
            {
                ErrorMessage = $"Couldn't load your loot: {result.Error.Message}";
                return;
            }
            Rebuild();
            var keep = Selected?.Entry.Id;
            var again = _all.FirstOrDefault(t => t.Entry.Id == keep);
            if (again is not null)
                await ShowAsync(again);
            else
                ClearSelection();
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void Rebuild()
    {
        Wallet = loot.Wallet;
        _all = [.. loot.Items.Select(e => new LootTile(e, images.Shared(e.TilePath)))];
        _picks.Clear();
        ApplyFilter();
        UpdateRerollTray();
    }

    private void ApplyFilter()
    {
        var category = SelectedFilter?.Category;
        var rarity = SelectedRarity?.Rarity;
        var ownership = SelectedOwnership?.Value ?? LootOwnership.Any;
        var search = SearchText.Trim();
        var reroll = IsRerolling ? Reroll : null;

        var shown = _all.Where(t =>
            (category is null || t.Entry.Category == category)
            && (rarity is null || t.Rarity == rarity || (rarity == "mythic" && t.IsMythic))
            && (ownership switch
            {
                LootOwnership.Owned => t.Entry.AlreadyOwned,
                LootOwnership.NotOwned => !t.Entry.AlreadyOwned,
                _ => true,
            })
            && (search.Length == 0 || t.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase))
            && (reroll is null || reroll.Eligible.Contains(t.Entry.Id)));

        shown = (SelectedSort?.Value ?? LootSort.Rarity) switch
        {
            LootSort.Name => shown.OrderBy(t => t.Name, StringComparer.CurrentCulture),
            LootSort.Count => shown.OrderByDescending(t => t.Entry.Count).ThenBy(t => t.Name, StringComparer.CurrentCulture),
            LootSort.Value => shown.OrderByDescending(t => t.Entry.Value).ThenBy(t => t.Name, StringComparer.CurrentCulture),
            _ => shown, // the service's order: category, then rarity, then name
        };

        Tiles = [.. shown];
        Sections = IsGrouped
            ? [.. Tiles.GroupBy(t => t.Entry.Category)
                .OrderBy(g => g.Key)
                .Select(g => new LootSection(g.Key, SectionTitle(g.Key), [.. g], !_collapsed.Contains(g.Key)))]
            : [new LootSection(null, null, Tiles, true)];
        IsFiltered = search.Length > 0 || rarity is not null || ownership != LootOwnership.Any || category is not null;
        ResultText = IsFiltered
            ? $"{Tiles.Count} of {_all.Count} items"
            : $"{_all.Count} item{(_all.Count == 1 ? "" : "s")}";
        if (Selected is { } selected)
            foreach (var tile in _all)
                tile.IsSelected = tile.Entry.Id == selected.Entry.Id;
    }

    private string SectionTitle(LootCategory category) =>
        Filters.FirstOrDefault(f => f.Category == category)?.Name ?? category.ToString();

    private void ClearSelection()
    {
        Selected = null;
        SelectedSplash = null;
        Actions = [];
        Reroll = null;
    }

    private async Task ShowAsync(LootTile tile, bool keepResult = false)
    {
        foreach (var other in _all)
            other.IsSelected = other == tile;
        Selected = tile;
        SelectedSplash = tile.Image;
        if (!keepResult)
            ResultLines = [];

        IsLoadingActions = true;
        Actions = [];
        Reroll = null;
        try
        {
            var result = await loot.GetOptionsAsync(tile.Entry);
            if (Selected != tile)
                return; // picked something else meanwhile
            if (!result.IsSuccess)
            {
                ErrorMessage = $"Couldn't load what you can craft: {result.Error.Message}";
                return;
            }
            Actions = [.. result.Value.Actions.OrderByDescending(a => a.CanDo).Select(a => new LootActionRow(a))];
            Reroll = result.Value.Reroll;
        }
        finally
        {
            IsLoadingActions = false;
        }
    }
}
