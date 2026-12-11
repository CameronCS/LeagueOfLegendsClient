using System.Windows.Input;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LeagueCompanion.App.Services;
using LeagueCompanion.Core.GameData;
using LeagueCompanion.Core.Runes;

namespace LeagueCompanion.App.ViewModels;

/// <summary>A page in the list: its name and its keystone and secondary tree, like the official client.</summary>
public sealed record RunePageRow(RunePageInfo Page, AssetIcon? Keystone, AssetIcon? SubTree)
{
    public string Name => Page.Name;

    public bool IsCurrent => Page.IsCurrent;

    public string Detail => Page.IsEditable ? (Page.IsValid ? "" : "Incomplete") : "Preset (read-only)";
}

/// <summary>One rune (or tree, or shard) to click. Carries its own command so templates stay simple.</summary>
public sealed record RuneChoice(int Id, AssetIcon? Icon, string Name, string? Description, bool IsSelected, ICommand Pick)
{
    public string Tip => string.IsNullOrEmpty(Description) ? Name : $"{Name}\n{Description}";
}

public sealed record RuneRow(IReadOnlyList<RuneChoice> Choices);

/// <summary>
/// Rune pages: pick one to use, or edit, create, rename and delete them. Shown over the current screen.
/// Follows the official client's rules (see <see cref="RunePageDraft"/>).
/// </summary>
public sealed partial class RuneEditorViewModel : ViewModelBase
{
    private readonly RunesService _runes;
    private readonly GameDataService _gameData;
    private readonly AssetImageCache _images;
    private readonly Dictionary<int, AssetIcon?> _icons = [];
    private RunePageDraft? _original;

    public RuneEditorViewModel(RunesService runes, GameDataService gameData, AssetImageCache images)
    {
        _runes = runes;
        _gameData = gameData;
        _images = images;
        var syncPagesCoalesced = Ui.Coalesce(SyncPages);
        _runes.Changed += syncPagesCoalesced;
    }

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<RunePageRow> Pages { get; set; } = [];

    [ObservableProperty]
    public partial RunePageRow? SelectedPage { get; set; }

    [ObservableProperty]
    public partial string PageCountText { get; set; } = "";

    [ObservableProperty]
    public partial bool CanCreatePage { get; set; }

    // The page being edited

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDraft))]
    public partial RunePageDraft? Draft { get; set; }

    public bool HasDraft => Draft is not null;

    [ObservableProperty]
    public partial bool CanEdit { get; set; }

    [ObservableProperty]
    public partial bool IsNewPage { get; set; }

    [ObservableProperty]
    public partial string DraftName { get; set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<RuneChoice> PrimaryTrees { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<RuneChoice> Keystones { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<RuneRow> PrimaryRows { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<RuneChoice> SecondaryTrees { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<RuneRow> SecondaryRows { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<RuneRow> ShardRows { get; set; } = [];

    [ObservableProperty]
    public partial string? MissingText { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool CanSave { get; set; }

    [ObservableProperty]
    public partial bool IsDirty { get; set; }

    [ObservableProperty]
    public partial string? StatusText { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    public async Task OpenAsync()
    {
        IsOpen = true;
        ErrorMessage = null;
        StatusText = null;
        await _runes.RefreshAsync();
        SyncPages();
        SelectedPage = Pages.FirstOrDefault(p => p.IsCurrent) ?? Pages.FirstOrDefault();
    }

    partial void OnSelectedPageChanged(RunePageRow? value)
    {
        if (value is null || _runes.Trees.Count == 0)
            return;

        IsNewPage = false;
        CanEdit = value.Page.IsEditable;
        Load(RunePageDraft.FromPage(value.Page.Id, value.Page.Name, value.Page.PrimaryStyleId, value.Page.SubStyleId,
            value.Page.PerkIds ?? [], _runes.Trees));
    }

    partial void OnDraftNameChanged(string value)
    {
        if (Draft is not null && Draft.Name != value)
            Edit(Draft.WithName(value));
    }

    [RelayCommand]
    private void Close() => IsOpen = false;

    [RelayCommand]
    private void NewPage()
    {
        if (_runes.Trees.Count == 0)
            return;

        SelectedPage = null;
        IsNewPage = true;
        CanEdit = true;
        Load(RunePageDraft.New(_runes.Trees, NextPageName()));
        _original = null; // a new page is unsaved by definition
        Refresh();
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (Draft is null)
            return;

        await Run(() => _runes.SaveAsync(Draft), "Couldn't save the page");
        if (ErrorMessage is null)
        {
            StatusText = "Saved, and set as your current page.";
            var saved = _runes.Pages.FirstOrDefault(p => p.Id == Draft.PageId)
                        ?? _runes.Pages.FirstOrDefault(p => p.IsCurrent);
            SelectedPage = Pages.FirstOrDefault(p => p.Page.Id == saved?.Id);
        }
    }

    [RelayCommand]
    private async Task UseThisPageAsync()
    {
        if (SelectedPage is not { } page)
            return;
        await Run(() => _runes.SetCurrentAsync(page.Page.Id), "Couldn't switch rune page");
        if (ErrorMessage is null)
            StatusText = $"Using \"{page.Name}\".";
    }

    [RelayCommand]
    private async Task DeletePageAsync()
    {
        if (SelectedPage is not { Page.IsDeletable: true } page)
            return;
        await Run(() => _runes.DeleteAsync(page.Page.Id), $"Couldn't delete \"{page.Name}\"");
        if (ErrorMessage is null)
        {
            StatusText = $"Deleted \"{page.Name}\".";
            SelectedPage = Pages.FirstOrDefault(p => p.IsCurrent) ?? Pages.FirstOrDefault();
        }
    }

    [RelayCommand]
    private void Revert()
    {
        if (_original is not null)
            Load(_original);
    }

    private async Task Run(Func<Task<Lcu.LcuResult>> action, string failure)
    {
        IsBusy = true;
        try
        {
            var result = await action();
            ErrorMessage = result.IsSuccess ? null : $"{failure}: {result.Error.Message}";
        }
        finally
        {
            IsBusy = false;
            Refresh();
        }
    }

    private void Load(RunePageDraft draft)
    {
        _original = draft;
        Draft = draft;
        DraftName = draft.Name;
        StatusText = null;
        Refresh();
    }

    private void Edit(RunePageDraft draft)
    {
        if (!CanEdit)
            return;
        Draft = draft;
        StatusText = null;
        Refresh();
    }

    private string NextPageName()
    {
        var names = _runes.Pages.Select(p => p.Name).ToHashSet();
        for (var i = 1; ; i++)
        {
            var name = $"Rune page {i}";
            if (!names.Contains(name))
                return name;
        }
    }

    private void SyncPages()
    {
        var keep = SelectedPage?.Page.Id;
        Pages = _runes.Pages.Select(p => new RunePageRow(p, Icon(p.Keystone), Icon(p.SubStyleId))).ToList();
        PageCountText = _runes.MaxPages is { } max ? $"{_runes.CustomPageCount}/{max} pages" : $"{_runes.CustomPageCount} pages";
        CanCreatePage = _runes.CanCreatePage;

        // Keep the selection on the same page without reloading the editor (that would drop unsaved edits).
        if (keep is not null && Pages.FirstOrDefault(p => p.Page.Id == keep) is { } same && !IsDirty)
            SelectedPage = same;
    }

    // Rebuilds every clickable rune from the draft. Cheap: a couple of dozen small records.
    private void Refresh()
    {
        var draft = Draft;
        var trees = _runes.Trees;
        if (draft is null || trees.Count == 0)
            return;

        var primary = trees.FirstOrDefault(t => t.Id == draft.PrimaryStyleId) ?? trees[0];
        var secondary = trees.FirstOrDefault(t => t.Id == draft.SubStyleId);

        PrimaryTrees = trees.Select(t => Choice(t.Id, t.Id == primary.Id, () => Edit(draft.WithPrimary(t)), t.Name)).ToList();
        Keystones = primary.Keystones.Select(id => Choice(id, id == draft.Keystone, () => Edit(draft.WithKeystone(id)))).ToList();
        PrimaryRows = primary.Rows.Select((row, r) => new RuneRow(
            row.Select(id => Choice(id, r < draft.PrimaryRunes.Count && draft.PrimaryRunes[r] == id, () => Edit(draft.WithPrimaryRune(r, id)))).ToList()))
            .ToList();

        SecondaryTrees = trees.Where(t => t.Id != primary.Id && primary.AllowedSubStyles.Contains(t.Id))
            .Select(t => Choice(t.Id, t.Id == draft.SubStyleId, () => Edit(draft.WithSecondary(t)), t.Name))
            .ToList();
        SecondaryRows = secondary?.Rows.Select(row => new RuneRow(
            row.Select(id => Choice(id, draft.SecondaryRunes.Contains(id), () => Edit(draft.WithSecondaryRune(secondary, id)))).ToList()))
            .ToList() ?? [];

        ShardRows = primary.ShardRows.Select((row, r) => new RuneRow(
            row.Select(id => Choice(id, r < draft.Shards.Count && draft.Shards[r] == id, () => Edit(draft.WithShard(r, id)))).ToList()))
            .ToList();

        IsDirty = _original is null || draft != _original && !SameContent(draft, _original);
        MissingText = draft.IsComplete ? null : string.Join(" · ", draft.Missing);
        CanSave = CanEdit && draft.IsComplete && IsDirty && !IsBusy;
    }

    // Records compare lists by reference; compare the actual picks.
    private static bool SameContent(RunePageDraft a, RunePageDraft b) =>
        a.Name == b.Name && a.PrimaryStyleId == b.PrimaryStyleId && a.Keystone == b.Keystone && a.SubStyleId == b.SubStyleId
        && a.PrimaryRunes.SequenceEqual(b.PrimaryRunes) && a.Shards.SequenceEqual(b.Shards)
        && a.SecondaryRunes.Order().SequenceEqual(b.SecondaryRunes.Order());

    private RuneChoice Choice(int id, bool selected, Action pick, string? name = null)
    {
        var info = _gameData.PerksById.GetValueOrDefault(id);
        return new RuneChoice(id, Icon(id), name ?? info?.Name ?? $"Rune {id}", info?.Description, selected, new RelayCommand(pick));
    }

    // One icon object per rune for the session, so rebuilding rows doesn't reload images.
    private AssetIcon? Icon(int id)
    {
        if (id <= 0)
            return null;
        if (!_icons.TryGetValue(id, out var icon))
        {
            var info = _gameData.PerksById.GetValueOrDefault(id);
            icon = info is null ? null : new AssetIcon(info.Name, info.IconPath, _images);
            if (icon is not null)
                _icons[id] = icon;
        }

        return icon;
    }
}
