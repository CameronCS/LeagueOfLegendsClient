using System.ComponentModel;
using Avalonia;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LeagueCompanion.App.Audio;
using LeagueCompanion.App.Services;
using LeagueCompanion.Core.ChampSelect;
using LeagueCompanion.Core.GameData;
using LeagueCompanion.Core.Lobby;
using LeagueCompanion.Core.Summoner;

namespace LeagueCompanion.App.ViewModels;

/// <summary>A swap button on a teammate: ask for it, or (once asked) cancel it.</summary>
public sealed record SwapOption(LaneSwap Swap)
{
    public bool IsSent => Swap.State == LaneSwapState.Sent;

    public string Label => (IsSent ? "✕ " : "") + Swap.Kind switch
    {
        SwapKind.PickOrder => "⇅ Order",
        SwapKind.Champion => "⇄ Trade",
        _ => "⇄ Lane",
    };

    public string Tip => (IsSent ? "Cancel: " : "Ask to ") + Swap.Kind switch
    {
        SwapKind.PickOrder => "swap pick order",
        SwapKind.Champion => "trade champions",
        _ => "swap assigned lanes",
    };
}

/// <param name="Swaps">Allies only: the swaps (lane, pick order, champion) the client offers with this player.</param>
public sealed record TeamSlotRow(
    string Name, string PositionText, ChampionTile? Champion, bool IsLocked, bool IsPicking, bool IsLocal,
    IReadOnlyList<SwapOption>? Swaps = null, Geometry? PositionIcon = null, string? RiotId = null)
{
    public bool CanOpenExternal => RiotId?.Contains('#') == true;

    public bool CanAddFriend => CanOpenExternal && !IsLocal;

    public bool HasPosition => PositionText.Length > 0;

    public bool HasSwaps => Swaps is { Count: > 0 };

    // The swap list is compared by content, so a push that changes nothing doesn't rebuild the row.
    public bool Equals(TeamSlotRow? other) =>
        other is not null && Name == other.Name && PositionText == other.PositionText
        && Equals(Champion, other.Champion) && IsLocked == other.IsLocked && IsPicking == other.IsPicking
        && IsLocal == other.IsLocal && RiotId == other.RiotId && ReferenceEquals(PositionIcon, other.PositionIcon)
        && (Swaps ?? []).SequenceEqual(other.Swaps ?? []);

    public override int GetHashCode() => HashCode.Combine(Name, PositionText, Champion, IsLocked, IsPicking, IsLocal, Swaps?.Count);

    public string ChampionName => Champion?.Name ?? (IsPicking ? "Picking…" : "");

    /// <summary>Hovers and planning intents are drawn faded until locked.</summary>
    public double ChampionOpacity => IsLocked ? 1 : 0.45;
}

public sealed record RoleOption(string? Role, string Name);

/// <summary>A lane in the champion grid's position filter; <see cref="Position"/> null means every lane.</summary>
public sealed record PositionFilterOption(Position? Position, string Name, Geometry? Icon)
{
    public bool IsAll => Position is null;
}

/// <summary>A summoner spell with its icon, for the spell slots and the picker.</summary>
public sealed class SpellOption(long id, string name, string? description, int requiredLevel, AssetIcon? icon)
{
    public long Id { get; } = id;

    public string Name { get; } = name;

    public string? Description { get; } = description;

    public int RequiredLevel { get; } = requiredLevel;

    public AssetIcon? Icon { get; } = icon;

    public string Tip => string.IsNullOrEmpty(Description) ? Name : $"{Name}\n{Description}";
}

/// <param name="Slot">1 (D) or 2 (F): which slot picking this fills.</param>
/// <param name="IsCurrent">Already in this slot.</param>
/// <param name="IsInOtherSlot">In the other slot: picking it swaps the two, like the official client.</param>
/// <param name="LockReason">"Unlocks at level 9" when my level is too low, else null.</param>
/// <param name="Pick">The screen's pick command. Carried here because the picker is a flyout, outside the screen's visual tree.</param>
public sealed record SpellChoice(
    SpellOption Spell, int Slot, bool IsCurrent, bool IsInOtherSlot, string? LockReason, System.Windows.Input.ICommand Pick)
{
    public bool IsAvailable => LockReason is null;

    public string Tip => LockReason is null
        ? IsInOtherSlot ? $"{Spell.Tip}\n(Swaps your spells)" : Spell.Tip
        : $"{Spell.Name}\n{LockReason}";
}

/// <param name="Keystone">The page's keystone icon, shown next to its name.</param>
public sealed record RunePageOption(long Id, string Name, AssetIcon? Keystone = null);

/// <summary>A chroma swatch. The first swatch of a skin is the skin itself, without a chroma.</summary>
public sealed record ChromaOption(int Id, string Name, IBrush Swatch);

/// <summary>A skin card in the skin picker.</summary>
public sealed record SkinOption(int Id, string Name, RemoteImage? Tile, string? SplashPath, IReadOnlyList<ChromaOption> Chromas)
{
    public bool HasChromas => Chromas.Count > 1;

    public string? ChromaText => HasChromas ? $"{Chromas.Count - 1} chroma{(Chromas.Count == 2 ? "" : "s")}" : null;

    public static IBrush SwatchFor(IReadOnlyList<string> colors)
    {
        var parsed = colors.Select(c => Color.TryParse(c, out var color) ? color : (Color?)null).OfType<Color>().Distinct().ToList();
        return parsed.Count switch
        {
            0 => new SolidColorBrush(Color.Parse("#6A7A96")),
            1 => new SolidColorBrush(parsed[0]),
            // Two-tone chromas: a hard diagonal split, like the official swatches.
            _ => new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(parsed[0], 0.5), new GradientStop(parsed[1], 0.5) },
            },
        };
    }
}

public sealed partial class ChampSelectViewModel : ScreenViewModel
{
    private readonly ChampSelectService _champSelect;
    private readonly GameDataService _gameData;
    private readonly RunesService _runes;
    private readonly AssetImageCache _images;
    private readonly TimeProvider _time;
    private readonly IconFactory _icons;
    private readonly SummonerService _summoner;
    private readonly ExternalProfileLinks _links;
    private readonly RuneEditorViewModel _runeEditor;
    private readonly ChampionPositionsService _positions;
    private readonly Dictionary<int, AssetIcon?> _keystoneIcons = [];

    private Dictionary<int, ChampionTile> _tiles = [];

    // The service's skin list these options were built from: rebuilt only when it changes, so the
    // picker's cards (and their images) don't flicker on every champ select push.
    private IReadOnlyList<SkinInfo>? _skinSource;

    // Built once per game data load: champ select pushes several times a second, and new icon objects
    // each time would make the spell icons flicker while they reload.
    private Dictionary<long, SpellOption> _spellOptions = [];

    // See LobbyViewModel: stops values copied from the client being sent straight back to it.
    private bool _syncing;

    public ChampSelectViewModel(
        ChampSelectService champSelect,
        GameDataService gameData,
        RunesService runes,
        AssetImageCache images,
        TimeProvider time,
        IconFactory icons,
        SummonerService summoner,
        RuneEditorViewModel runeEditor,
        DraftPlanViewModel plan,
        ChampionPositionsService positions,
        ChatViewModel chat,
        ExternalProfileLinks links)
    {
        _links = links;
        Chat = chat;
        _positions = positions;
        _positions.Changed += () => Dispatcher.UIThread.Post(() =>
        {
            HasPositionData = _positions.ByChampion.Count > 0;
            ApplyFilter();
        });
        HasPositionData = _positions.ByChampion.Count > 0;
        PositionFilters =
        [
            new(null, "All lanes", null),
            .. new[] { Position.Top, Position.Jungle, Position.Middle, Position.Bottom, Position.Utility }
                .Select(p => new PositionFilterOption(p, Positions.DisplayName(p), PositionIcons.For(p))),
        ];

        Plan = plan;
        _runeEditor = runeEditor;
        _champSelect = champSelect;
        _gameData = gameData;
        _runes = runes;
        _images = images;
        _time = time;
        _icons = icons;
        _summoner = summoner;

        var syncFromServicesCoalesced = Ui.Coalesce(SyncFromServices);
        _champSelect.Changed += syncFromServicesCoalesced;
        _champSelect.Started += () =>
        {
            _ = _runes.RefreshAsync();
            _ = _positions.EnsureLoadedAsync();
            // A search or role filter left over from the last game would hide champions in this one. The lane
            // filter starts on my assigned lane instead (one click on "All" shows everything).
            Dispatcher.UIThread.Post(() =>
            {
                SearchText = "";
                SelectedRole = null;
                ErrorMessage = null;
                var myLane = _champSelect.State?.Me?.Position;
                SelectedPositionFilter = PositionFilters.FirstOrDefault(f => f.Position == myLane) ?? PositionFilters[0];
            });
        };
        var rebuildTilesCoalesced = Ui.Coalesce(RebuildTiles);
        _gameData.Changed += rebuildTilesCoalesced;
        var syncRunesCoalesced = Ui.Coalesce(SyncRunes);
        _runes.Changed += syncRunesCoalesced;

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        timer.Tick += (_, _) => UpdateTimeLeft();
        timer.Start();

        SelectedPositionFilter = PositionFilters[0];
        RebuildTiles();
    }

    public override string Title => "Champion select";

    /// <summary>The team chat, shown on screen under your team.</summary>
    public ChatViewModel Chat { get; }

    [ObservableProperty]
    public partial bool IsChatOpen { get; set; } = true;

    [RelayCommand]
    private Task AddFriendAsync(TeamSlotRow? row) =>
        RunActionAsync(() => _links.AddFriendAsync(row?.RiotId), "Couldn't send the friend request");

    [RelayCommand]
    private Task OpenBlitzAsync(TeamSlotRow? row) => _links.OpenAsync(row?.RiotId, ProfileSite.Blitz);

    [RelayCommand]
    private Task OpenOpGgAsync(TeamSlotRow? row) => _links.OpenAsync(row?.RiotId, ProfileSite.OpGg);

    [RelayCommand]
    private void ToggleChat() => IsChatOpen = !IsChatOpen;

    /// <summary>The champion you're showing (hovered or locked), written huge behind the stage.</summary>
    [ObservableProperty]
    public partial string FeaturedName { get; set; } = "";

    /// <summary>How much of the phase's time is left, 0 to 1, for the clock's ring.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TimeSweep))]
    public partial double TimeFraction { get; set; }

    /// <summary><see cref="TimeFraction"/> as degrees of the ring.</summary>
    public double TimeSweep => 360 * TimeFraction;

    /// <summary>Ten seconds or less on your turn: the clock goes red.</summary>
    [ObservableProperty]
    public partial bool IsHurry { get; set; }

    private DateTimeOffset? _deadline;
    private double _phaseSeconds = 1;

    /// <summary>The pre-planned ban and picks the autopilot follows.</summary>
    public DraftPlanViewModel Plan { get; }

    public IReadOnlyList<RoleOption> Roles { get; } =
    [
        new(null, "All roles"),
        new("assassin", "Assassin"),
        new("fighter", "Fighter"),
        new("mage", "Mage"),
        new("marksman", "Marksman"),
        new("support", "Support"),
        new("tank", "Tank"),
    ];

    [ObservableProperty]
    public partial string PhaseText { get; set; } = "";

    [ObservableProperty]
    public partial string TimeLeftText { get; set; } = "";

    [ObservableProperty]
    public partial string TurnText { get; set; } = "";

    [ObservableProperty]
    public partial bool IsMyTurn { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<TeamSlotRow> MyTeam { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<TeamSlotRow> TheirTeam { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<ChampionTile> MyBans { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<ChampionTile> TheirBans { get; set; } = [];

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    public partial RoleOption? SelectedRole { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<ChampionTile> FilteredChampions { get; set; } = [];

    /// <summary>All lanes, then Top to Support: shows champions popular in that lane.</summary>
    public IReadOnlyList<PositionFilterOption> PositionFilters { get; }

    [ObservableProperty]
    public partial PositionFilterOption? SelectedPositionFilter { get; set; }

    /// <summary>The lane filter only shows once the client's position data has loaded.</summary>
    [ObservableProperty]
    public partial bool HasPositionData { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TurnCallout))]
    public partial string LockButtonText { get; set; } = "Lock In";

    /// <summary>The line under the "YOUR TURN" banner.</summary>
    public string TurnCallout => LockButtonText == "Ban" ? "BAN A CHAMPION" : "PICK YOUR CHAMPION";

    /// <summary>Custom games can be left from champ select (the official client has a Quit button there too).</summary>
    [ObservableProperty]
    public partial bool IsCustomGame { get; set; }

    /// <summary>Draft or ranked, where the autopilot plays the plan.</summary>
    [ObservableProperty]
    public partial bool IsAutopilotGame { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LockInCommand))]
    public partial bool CanLockIn { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<RunePageOption> RunePages { get; set; } = [];

    [ObservableProperty]
    public partial RunePageOption? SelectedRunePage { get; set; }

    /// <summary>My D spell.</summary>
    [ObservableProperty]
    public partial SpellOption? Spell1 { get; set; }

    /// <summary>My F spell.</summary>
    [ObservableProperty]
    public partial SpellOption? Spell2 { get; set; }

    /// <summary>What the D slot's picker offers; the F slot's below. Same spells, marked for that slot.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<SpellChoice> Slot1Choices { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<SpellChoice> Slot2Choices { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<SkinOption> Skins { get; set; } = [];

    [ObservableProperty]
    public partial SkinOption? SelectedSkin { get; set; }

    /// <summary>The selected skin's swatches (the skin itself first); empty when it has no chromas I own.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ChromaOption> Chromas { get; set; } = [];

    [ObservableProperty]
    public partial ChromaOption? SelectedChroma { get; set; }

    [ObservableProperty]
    public partial bool ShowSkins { get; set; }

    /// <summary>Drawn faintly behind champ select: my chosen skin once locked, else my champion's base splash.</summary>
    [ObservableProperty]
    public partial RemoteImage? Splash { get; set; }

    /// <summary>A teammate asking me to swap lanes, e.g. "Faker#KR1 (Mid) wants to swap lanes. You'd play Mid."</summary>
    [ObservableProperty]
    public partial string? IncomingSwapText { get; set; }

    /// <summary>The toast's badge: "LANE SWAP", "PICK ORDER" or "TRADE".</summary>
    [ObservableProperty]
    public partial string IncomingSwapKind { get; set; } = "LANE SWAP";

    private LaneSwap? _incomingSwap;

    /// <summary>The "YOUR TURN" banner: shown for a couple of seconds when my pick or ban starts, then removed.</summary>
    [ObservableProperty]
    public partial bool ShowTurnBanner { get; set; }

    /// <summary>The "you're playing Mid" banner shown when champ select opens, like the official client.</summary>
    [ObservableProperty]
    public partial bool ShowLaneBanner { get; set; }

    [ObservableProperty]
    public partial string LaneName { get; set; } = "";

    [ObservableProperty]
    public partial Geometry? LaneIcon { get; set; }

    private bool _laneAnnounced;
    private int _turnBannerToken;
    private int _laneBannerToken;

    private void FlashTurnBanner()
    {
        var token = ++_turnBannerToken;
        ShowTurnBanner = true;
        DispatcherTimer.RunOnce(() =>
        {
            if (token == _turnBannerToken)
                ShowTurnBanner = false;
        }, TimeSpan.FromSeconds(2.2));
    }

    private void AnnounceLane(ChampSelectState? state)
    {
        if (state is null)
        {
            _laneAnnounced = false;
            _laneBannerToken++;
            ShowLaneBanner = false;
            return;
        }

        // Only draft lanes: blind pick, ARAM and the like have none. Announce once per champ select.
        if (_laneAnnounced || state.Me?.Position is not { } lane || lane is Position.Unselected or Position.Fill)
            return;

        _laneAnnounced = true;
        LaneName = Positions.DisplayName(lane).ToUpperInvariant();
        LaneIcon = PositionIcons.For(lane);
        var token = ++_laneBannerToken;
        ShowLaneBanner = true;
        DispatcherTimer.RunOnce(() =>
        {
            if (token == _laneBannerToken)
                ShowLaneBanner = false;
        }, TimeSpan.FromSeconds(4.5));
    }

    // IsBusy lives on the base class, so its generated hook can't be implemented here.
    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(IsBusy))
            ApplyFilter();
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnSelectedRoleChanged(RoleOption? value) => ApplyFilter();

    partial void OnSelectedPositionFilterChanged(PositionFilterOption? value) => ApplyFilter();

    partial void OnSelectedRunePageChanged(RunePageOption? value)
    {
        if (_syncing || value is null || _runes.Pages.Any(p => p.Id == value.Id && p.IsCurrent))
            return;
        _ = RunActionAsync(() => _runes.SetCurrentAsync(value.Id), "Couldn't switch rune page");
    }

    partial void OnSelectedSkinChanged(SkinOption? value)
    {
        Chromas = value is { HasChromas: true } ? value.Chromas : [];
        if (_syncing || value is null)
            return;

        // Picking a skin card wears it without a chroma; the swatches below pick one.
        _syncing = true;
        try
        {
            SelectedChroma = Chromas.FirstOrDefault();
        }
        finally
        {
            _syncing = false;
        }

        UpdateSplash(value);
        if (value.Id != _champSelect.State?.Me?.SkinId)
            _ = RunActionAsync(() => _champSelect.SetSkinAsync(value.Id), "Couldn't change skin");
    }

    partial void OnSelectedChromaChanged(ChromaOption? value)
    {
        if (_syncing || value is null || value.Id == _champSelect.State?.Me?.SkinId)
            return;
        _ = RunActionAsync(() => _champSelect.SetSkinAsync(value.Id), "Couldn't change chroma");
    }

    /// <summary>Asks a teammate for a swap, or takes back one I already asked for.</summary>
    [RelayCommand]
    private Task ToggleSwapAsync(SwapOption option) => RunActionAsync(
        () => _champSelect.SwapAsync(option.Swap, option.IsSent ? LaneSwapAction.Cancel : LaneSwapAction.Request),
        option.IsSent ? "Couldn't cancel the swap" : "Couldn't ask for the swap");

    [RelayCommand]
    private Task AcceptSwapAsync() => _incomingSwap is { } swap
        ? RunActionAsync(() => _champSelect.SwapAsync(swap, LaneSwapAction.Accept), "Couldn't accept the swap")
        : Task.CompletedTask;

    [RelayCommand]
    private Task DeclineSwapAsync() => _incomingSwap is { } swap
        ? RunActionAsync(() => _champSelect.SwapAsync(swap, LaneSwapAction.Decline), "Couldn't decline the swap")
        : Task.CompletedTask;

    [RelayCommand]
    private Task HoverAsync(ChampionTile tile)
    {
        if (tile.IsSelectable)
            return RunActionAsync(() => _champSelect.HoverAsync(tile.Id), $"Couldn't hover {tile.Name}");

        ErrorMessage = _champSelect.State?.MyAction is null
            ? "It's not your turn."
            : $"{tile.Name} can't be {(_champSelect.State.MyAction.Kind == ActionKind.Ban ? "banned" : "picked")} right now.";
        return Task.CompletedTask;
    }

    [RelayCommand]
    private Task EditRunesAsync() => _runeEditor.OpenAsync();

    [RelayCommand]
    private Task QuitCustomAsync() => RunActionAsync(_champSelect.QuitCustomAsync, "Couldn't leave champ select");

    // One icon per keystone: the page list is rebuilt on every rune push.
    private AssetIcon? KeystoneIcon(int id)
    {
        if (!_keystoneIcons.TryGetValue(id, out var icon))
            _keystoneIcons[id] = icon = _icons.Perk(id);
        return icon;
    }

    [RelayCommand(CanExecute = nameof(CanLockIn))]
    private Task LockInAsync() => RunActionAsync(_champSelect.LockInAsync, "Couldn't lock in");

    /// <summary>Puts a spell in a slot. Picking the spell from the other slot swaps them, like the official client.</summary>
    [RelayCommand]
    private Task PickSpellAsync(SpellChoice choice)
    {
        if (!choice.IsAvailable || choice.IsCurrent || _champSelect.State?.Me is not { } me)
            return Task.CompletedTask;

        var (first, second) = SpellSlots.Pick(me.Spell1Id, me.Spell2Id, choice.Slot, choice.Spell.Id);
        return SetSpellsAsync(first, second);
    }

    [RelayCommand]
    private Task SwapSpellsAsync() =>
        _champSelect.State?.Me is { } me ? SetSpellsAsync(me.Spell2Id, me.Spell1Id) : Task.CompletedTask;

    private Task SetSpellsAsync(long first, long second)
    {
        // Show it straight away; the client's push confirms it (or puts it back if it was refused).
        Spell1 = SpellFor(first);
        Spell2 = SpellFor(second);
        RebuildSpellChoices(first, second);
        return RunActionAsync(() => _champSelect.SetSpellsAsync(first, second), "Couldn't change summoner spells");
    }

    private SpellOption? SpellFor(long id) => _spellOptions.GetValueOrDefault(id);

    private void RebuildSpellChoices(long first, long second)
    {
        var level = _summoner.Summoner?.SummonerLevel ?? 0;
        var spells = _gameData.SpellsFor(_champSelect.State?.Queue.GameMode)
            .Select(s => SpellFor(s.Id))
            .OfType<SpellOption>()
            .OrderBy(s => s.RequiredLevel)
            .ThenBy(s => s.Name)
            .ToList();

        IReadOnlyList<SpellChoice> ForSlot(int slot, long current, long other) => spells
            .Select(s => new SpellChoice(s, slot, s.Id == current, s.Id == other,
                level > 0 && s.RequiredLevel > level ? $"Unlocks at level {s.RequiredLevel}" : null, PickSpellCommand))
            .ToList();

        Slot1Choices = ForSlot(1, first, second);
        Slot2Choices = ForSlot(2, second, first);
    }

    private void RebuildTiles()
    {
        _tiles = _gameData.Champions.ToDictionary(c => c.Id, c => new ChampionTile(c, _images));
        _spellOptions = _gameData.Spells.GroupBy(s => s.Id).ToDictionary(g => g.Key, g =>
        {
            var s = g.First();
            return new SpellOption(s.Id, s.Name, s.Description, s.SummonerLevel, _icons.Spell(s.Id));
        });
        SyncFromServices();
    }

    // My action that was in progress at the last sync, to notice when it starts and ends.
    private MyAction? _activeAction;

    /// <summary>Your turn starting chimes; your ban or pick completing hits (whether you or the autopilot locked it).</summary>
    private void PlayTurnSounds(ChampSelectState? state, MyAction? action)
    {
        if (state is null)
        {
            _activeAction = null; // champ select ended (dodge, game start): nothing was locked
            return;
        }

        var active = action is { IsInProgress: true } ? action : null;
        if (_activeAction is { } previous && active?.ActionId != previous.ActionId)
            Sfx.Play(previous.Kind == ActionKind.Ban ? SoundCue.Ban : SoundCue.LockIn);
        if (active is not null && active.ActionId != _activeAction?.ActionId)
        {
            Sfx.Play(SoundCue.YourTurn);
            FlashTurnBanner();
        }
        _activeAction = active;
    }

    private void SyncFromServices()
    {
        var state = _champSelect.State;
        _syncing = true;
        try
        {
            PhaseText = state?.Phase switch
            {
                ChampSelectPhase.Planning => "Planning",
                ChampSelectPhase.BanPick => "Ban & pick",
                ChampSelectPhase.Finalization => "Finalization",
                ChampSelectPhase.GameStarting => "Game starting",
                null => "",
                _ => state.RawPhase,
            };

            var action = state?.MyAction;
            PlayTurnSounds(state, action);
            AnnounceLane(state);
            IsMyTurn = action is { IsInProgress: true };
            // Ban hovers don't show in a team slot, so name the hovered champion here.
            var hovered = action is { ChampionId: > 0 } ? TileFor(action.ChampionId)?.Name : null;
            TurnText = action switch
            {
                { IsInProgress: true, Kind: ActionKind.Ban } => hovered is null ? "Your turn to BAN" : $"Your turn to BAN · {hovered}",
                { IsInProgress: true } => "Your turn to PICK",
                { IsInProgress: false } => "Hover a champion to show your team your pick",
                _ => "",
            };
            LockButtonText = action?.Kind == ActionKind.Ban ? "Ban" : "Lock In";
            IsCustomGame = state?.IsCustomGame ?? false;
            IsAutopilotGame = state is not null && DraftAutopilot.RunsIn(state);

            MyTeam = Ui.Reuse(MyTeam, state is { } current
                ? current.MyTeam.Select(s => ToRow(s) with
                {
                    Swaps = s.IsLocal
                        ? null
                        : current.SwapsWith(s.CellId)
                            .Where(w => w.State is LaneSwapState.Available or LaneSwapState.Sent)
                            .Select(w => new SwapOption(w)).ToList(),
                }).ToList()
                : []);
            SyncIncomingSwap(state);
            TheirTeam = Ui.Reuse(TheirTeam, state?.TheirTeam.Select(ToRow).ToList() ?? []);
            MyBans = Ui.Reuse(MyBans, state?.MyBans.Select(TileFor).OfType<ChampionTile>().ToList() ?? []);
            TheirBans = Ui.Reuse(TheirBans, state?.TheirBans.Select(TileFor).OfType<ChampionTile>().ToList() ?? []);

            SyncLoadout(state);
        }
        finally
        {
            _syncing = false;
        }

        ApplyFilter();
        UpdateTimeLeft();
    }

    private void SyncLoadout(ChampSelectState? state)
    {
        var me = state?.Me;

        Spell1 = SpellFor(me?.Spell1Id ?? 0);
        Spell2 = SpellFor(me?.Spell2Id ?? 0);
        RebuildSpellChoices(me?.Spell1Id ?? 0, me?.Spell2Id ?? 0);

        var source = _champSelect.Skins;
        if (!ReferenceEquals(source, _skinSource))
        {
            _skinSource = source;
            Skins = source.Select(ToSkinOption).ToList();
        }

        // My skin id is the chroma's id when wearing one.
        var skinId = me?.SkinId ?? 0;
        SelectedSkin = Skins.FirstOrDefault(s => s.Id == skinId || s.Chromas.Any(c => c.Id == skinId));
        Chromas = SelectedSkin is { HasChromas: true } ? SelectedSkin.Chromas : [];
        SelectedChroma = Chromas.FirstOrDefault(c => c.Id == skinId) ?? Chromas.FirstOrDefault();
        ShowSkins = state is { AllowSkinSelection: true } && me is { IsLocked: true } && Skins.Count > 0;
        FeaturedName = TileFor(me?.ChampionId ?? 0)?.Name ?? "";
        UpdateSplash(ShowSkins ? SelectedSkin : null);
    }

    private SkinOption ToSkinOption(SkinInfo skin)
    {
        var chromas = skin.OwnedChromas.Count == 0
            ? []
            : skin.OwnedChromas.Select(c => new ChromaOption(c.Id, c.Name, SkinOption.SwatchFor(c.Colors)))
                .Prepend(new ChromaOption(skin.Id, "No chroma", new SolidColorBrush(Color.Parse("#2A3346"))))
                .ToList();
        return new SkinOption(skin.Id, skin.Name, _images.Shared(skin.TilePath, evictable: true), skin.SplashPath, chromas);
    }

    private void UpdateSplash(SkinOption? skin)
    {
        var championId = _champSelect.State?.Me?.ChampionId ?? 0;
        var path = skin?.SplashPath
            ?? (championId > 0 ? $"/lol-game-data/assets/v1/champion-splashes/{championId}/{championId}000.jpg" : null);
        // Shared images are cached per path, so re-setting the same one doesn't reload it.
        Splash = _images.Shared(path, evictable: true);
    }

    private void SyncIncomingSwap(ChampSelectState? state)
    {
        _incomingSwap = state?.IncomingSwap;
        if (_incomingSwap is null || state is null)
        {
            IncomingSwapText = null;
            return;
        }

        var from = state.MyTeam.FirstOrDefault(s => s.CellId == _incomingSwap.CellId);
        var who = from?.Name ?? "A teammate";
        switch (_incomingSwap.Kind)
        {
            case SwapKind.PickOrder:
                IncomingSwapKind = "PICK ORDER";
                IncomingSwapText = $"{who} wants to swap pick order with you.";
                break;
            case SwapKind.Champion:
                var theirs = TileFor(from?.ChampionId ?? 0)?.Name;
                IncomingSwapKind = "TRADE";
                IncomingSwapText = theirs is null
                    ? $"{who} wants to trade champions with you."
                    : $"{who} wants to trade champions. You'd get {theirs}.";
                break;
            default:
                var theirLane = from is null || from.Position == Position.Unselected ? null : Positions.DisplayName(from.Position);
                IncomingSwapKind = "LANE SWAP";
                IncomingSwapText = theirLane is null
                    ? $"{who} wants to swap lanes with you."
                    : $"{who} wants to swap lanes. You'd play {theirLane}.";
                break;
        }
    }

    private void SyncRunes()
    {
        _syncing = true;
        try
        {
            RunePages = _runes.Pages.Select(p => new RunePageOption(p.Id, p.Name, KeystoneIcon(p.Keystone))).ToList();
            var current = _runes.Pages.FirstOrDefault(p => p.IsCurrent);
            SelectedRunePage = RunePages.FirstOrDefault(p => p.Id == current?.Id);
        }
        finally
        {
            _syncing = false;
        }
    }

    private void ApplyFilter()
    {
        var state = _champSelect.State;
        var action = state?.MyAction;
        var banning = action?.Kind == ActionKind.Ban;
        var allowed = banning ? _champSelect.BannableChampionIds : _champSelect.PickableChampionIds;

        // The grid shows every champion I could use (all of them when banning, owned/free when picking),
        // and greys out what isn't allowed right now, so bans and locked picks stay visible instead of
        // vanishing. Champion data also contains mode-specific copies (e.g. 81 "Jade_" champions with
        // ids 600xx and the same names): keep one per name, preferring the id the client says is valid
        // (some modes use the copies), else the lowest id.
        var byName = _tiles.Values
            .Where(t => banning || t.Info.IsAvailable)
            .GroupBy(t => t.Name)
            .ToDictionary(g => g.Key, g => g.MinBy(t => t.Id)!);
        foreach (var tile in allowed.Select(TileFor).OfType<ChampionTile>())
            byName[tile.Name] = tile;
        IEnumerable<ChampionTile> candidates = byName.Values;

        var banned = state is null ? new HashSet<int>() : state.MyBans.Concat(state.TheirBans).ToHashSet();
        // Locked picks (mine, allies', enemies'): nobody else can take these in draft.
        var picked = state is null
            ? new HashSet<int>()
            : state.MyTeam.Concat(state.TheirTeam).Where(s => s.IsLocked && s.ChampionId > 0).Select(s => s.ChampionId).ToHashSet();

        if (!string.IsNullOrWhiteSpace(SearchText))
            candidates = candidates.Where(t => t.Name.Contains(SearchText.Trim(), StringComparison.OrdinalIgnoreCase));
        if (SelectedRole?.Role is { } role)
            candidates = candidates.Where(t => t.Info.Roles.Contains(role));
        if (SelectedPositionFilter?.Position is { } lane && _positions.ByChampion is { Count: > 0 } lanes)
        {
            // Champions with no data (e.g. just released) stay visible rather than vanish.
            candidates = candidates.Where(t => lanes.GetValueOrDefault(t.Id) is not { } theirs || theirs.Contains(lane));
        }

        foreach (var tile in _tiles.Values)
        {
            tile.IsSelectable = action is not null && (allowed.Count == 0 || allowed.Contains(tile.Id));
            tile.IsHovered = action is not null && tile.Id == action.ChampionId;
            tile.IsBanned = banned.Contains(tile.Id);
            tile.IsPicked = picked.Contains(tile.Id);
        }

        // Same champions in the same order (the usual case: a hover or timer update): keep the list, so the
        // grid doesn't tear down and rebuild every tile.
        FilteredChampions = Ui.Reuse(FilteredChampions, candidates.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToList());
        CanLockIn = action is { IsInProgress: true, ChampionId: > 0 } && !IsBusy
            && (allowed.Count == 0 || allowed.Contains(action.ChampionId));
    }

    private void UpdateTimeLeft()
    {
        if (_champSelect.State?.Deadline is not { } deadline)
        {
            TimeLeftText = "";
            TimeFraction = 0;
            IsHurry = false;
            _deadline = null;
            return;
        }

        var left = deadline - _time.GetUtcNow();
        TimeLeftText = left > TimeSpan.Zero ? $"{(int)Math.Ceiling(left.TotalSeconds)}" : "0";

        // The client re-sends the deadline with small corrections; only a real jump is a new phase.
        if (_deadline is not { } previous || Math.Abs((deadline - previous).TotalSeconds) > 2 || left.TotalSeconds > _phaseSeconds)
            _phaseSeconds = Math.Max(1, left.TotalSeconds);
        _deadline = deadline;
        TimeFraction = Math.Clamp(left.TotalSeconds / _phaseSeconds, 0, 1);
        IsHurry = IsMyTurn && left.TotalSeconds <= 10;
    }

    internal ChampionTile? TileFor(int championId) => _tiles.GetValueOrDefault(championId);

    private TeamSlotRow ToRow(TeamSlot slot) => new(
        Name: slot.IsLocal ? $"{slot.Name ?? "You"} (you)" : slot.Name ?? "",
        PositionText: slot.Position == Position.Unselected ? "" : Positions.DisplayName(slot.Position),
        PositionIcon: PositionIcons.For(slot.Position),
        Champion: TileFor(slot.ChampionId),
        IsLocked: slot.IsLocked,
        IsPicking: slot.IsPicking,
        IsLocal: slot.IsLocal,
        RiotId: slot.Name);
}
