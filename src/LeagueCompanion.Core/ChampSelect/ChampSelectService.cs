using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Lcu.Endpoints;
using Microsoft.Extensions.Logging;

namespace LeagueCompanion.Core.ChampSelect;

/// <summary>A chroma I can use. <paramref name="Colors"/> are hex strings for its swatch.</summary>
public sealed record ChromaInfo(int Id, string Name, IReadOnlyList<string> Colors);

/// <summary>A skin I can use on my champion, with its art and the chromas I own for it.</summary>
public sealed record SkinInfo(int Id, string Name, string? TilePath = null, string? SplashPath = null, IReadOnlyList<ChromaInfo>? Chromas = null)
{
    public IReadOnlyList<ChromaInfo> OwnedChromas => Chromas ?? [];

    /// <summary>This skin, or one of its chromas, is <paramref name="skinId"/>.</summary>
    public bool Matches(int skinId) => Id == skinId || OwnedChromas.Any(c => c.Id == skinId);
}

public enum LaneSwapAction
{
    Request,
    Accept,
    Decline,
    Cancel,
}

/// <summary>The current champ select (if any), which champions are pickable/bannable, and my actions.</summary>
public sealed class ChampSelectService : IDisposable
{
    private readonly ILcuConnection _connection;
    private readonly IChampSelectApi _api;
    private readonly ILogger<ChampSelectService> _logger;
    private readonly Lock _lock = new();

    // Every champion the client has called bannable during this champ select. The client's list can
    // shrink to a single champion mid-planning (seen live, 2026-11-09), which emptied the ban grid.
    private readonly HashSet<int> _bannableSeen = [];

    // The last "what swaps are offered" line logged, so it's only written when it changes.
    private string _lastOffered = "";

    public ChampSelectService(ILcuConnection connection, IChampSelectApi api, ILogger<ChampSelectService> logger)
    {
        _connection = connection;
        _api = api;
        _logger = logger;

        _connection.StateChanged += OnConnectionStateChanged;
        _api.SessionChanged += OnSessionPushed;
        _api.PickableChampionsChanged += ids => SetIds(ids, pickable: true);
        _api.BannableChampionsChanged += ids => SetIds(ids, pickable: false);
        _api.SkinCarouselChanged += SetSkins;

        if (_connection.State == LcuConnectionState.Connected)
            _ = RefreshAsync();
    }

    /// <summary>The current champ select, or null when not in one.</summary>
    public ChampSelectState? State { get; private set; }

    public IReadOnlySet<int> PickableChampionIds { get; private set; } = new HashSet<int>();

    /// <summary>
    /// What I can ban right now: every champion the client has called bannable this champ select, minus
    /// bans, locked picks, and champions my teammates are showing (the real client blocks those too).
    /// </summary>
    public IReadOnlySet<int> BannableChampionIds { get; private set; } = new HashSet<int>();

    /// <summary>Skins I can use on my current champion.</summary>
    public IReadOnlyList<SkinInfo> Skins { get; private set; } = [];

    public FeatureStatus Status { get; private set; } = FeatureStatus.Available;

    /// <summary>Raised on a background thread.</summary>
    public event Action? Changed;

    /// <summary>Raised once when a new champ select begins.</summary>
    public event Action? Started;

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        var result = await _api.GetSessionAsync(ct);
        if (result.IsSuccess)
            OnSessionPushed(result.Value);
        else if (result.Error is { Kind: LcuErrorKind.HttpError, StatusCode: 404 })
            OnSessionPushed(null);
        else
        {
            _logger.LogWarning("Couldn't read champ select: {Error}", result.Error);
            lock (_lock)
                Status = FeatureStatus.Unavailable($"Couldn't read champ select ({result.Error.Message}).");
            Changed?.Invoke();
        }
    }

    /// <summary>Hovers a champion on my current action (or declares my pick intent during planning).</summary>
    public Task<LcuResult> HoverAsync(int championId)
    {
        var state = State;
        _logger.LogInformation("Hover {ChampionId} requested; phase {Phase}, my action {Action}",
            championId, state?.RawPhase, state?.MyAction);

        return state?.MyAction is { } action
            ? LogResult(_api.HoverAsync(action.ActionId, championId), $"hover {championId} on {action.Kind} action {action.ActionId}")
            : Task.FromResult<LcuResult>(new LcuError(LcuErrorKind.InvalidRequest, "It's not your turn."));
    }

    /// <summary>Locks in my hovered pick, or confirms my hovered ban.</summary>
    public Task<LcuResult> LockInAsync()
    {
        var state = State;
        _logger.LogInformation("Lock requested; phase {Phase}, my action {Action}", state?.RawPhase, state?.MyAction);

        return state?.MyAction is { IsInProgress: true, ChampionId: > 0 } action
            ? LogResult(_api.LockAsync(action.ActionId, action.ChampionId), $"lock {action.ChampionId} on {action.Kind} action {action.ActionId}")
            : Task.FromResult<LcuResult>(new LcuError(LcuErrorKind.InvalidRequest, "Hover a champion first."));
    }

    /// <summary>Hovers a champion on a specific action (the autopilot's planning intent).</summary>
    public Task<LcuResult> HoverActionAsync(long actionId, int championId) =>
        LogResult(_api.HoverAsync(actionId, championId), $"hover {championId} on action {actionId}");

    /// <summary>Picks and locks (or bans) a champion on a specific action in one step.</summary>
    public Task<LcuResult> LockActionAsync(long actionId, int championId) =>
        LogResult(_api.LockAsync(actionId, championId), $"lock {championId} on action {actionId}");

    public Task<LcuResult> SetSpellsAsync(long spell1Id, long spell2Id) =>
        LogFailure(_api.SetSpellsAsync(spell1Id, spell2Id), "set summoner spells");

    public Task<LcuResult> SetSkinAsync(int skinId) => LogFailure(_api.SetSkinAsync(skinId), "set skin");

    /// <summary>Asks a teammate to swap (lane, pick order or champion), answers their request, or takes mine back.</summary>
    public Task<LcuResult> SwapAsync(LaneSwap swap, LaneSwapAction action) =>
        LogResult(_api.SwapAsync(swap.Collection, swap.Id, action.ToString().ToLowerInvariant()),
            $"{swap.Kind} swap {action} on swap {swap.Id}");

    /// <summary>
    /// Leaves a custom game's champ select. Customs run on team builder like matchmade games, so this uses
    /// team builder's quit, as the real client does. The custom lobby's own cancel-champ-select only clears this
    /// client's state: the server carries on and the game launches anyway (seen in the League client's log,
    /// 2026-12-11), so it's only a fallback for when the quit is refused.
    /// </summary>
    public async Task<LcuResult> QuitCustomAsync()
    {
        var quit = await _api.QuitChampSelectAsync();
        if (quit.IsSuccess)
        {
            _logger.LogInformation("Quit custom champ select (team builder) in {Phase}: OK", State?.RawPhase);
            return quit;
        }

        _logger.LogWarning("Team builder quit failed in {Phase} ({Error}); trying the custom lobby's cancel", State?.RawPhase, quit.Error);
        return await LogResult(_api.CancelCustomChampSelectAsync(), "cancel custom champ select");
    }

    public void Dispose()
    {
        _connection.StateChanged -= OnConnectionStateChanged;
        _api.SessionChanged -= OnSessionPushed;
    }

    internal static IReadOnlyList<SkinInfo> UsableSkins(IEnumerable<CarouselSkin> skins) =>
        skins.Where(s => s is { Unlocked: true, Disabled: false } && !string.IsNullOrEmpty(s.Name))
            .Select(s => new SkinInfo(
                s.Id,
                s.IsBase ? "Default" : s.Name!,
                s.TilePath,
                s.UncenteredSplashPath ?? s.SplashPath,
                (s.Chromas ?? [])
                    .Where(c => c is { Unlocked: true, Disabled: false })
                    .Select(c => new ChromaInfo(c.Id, string.IsNullOrWhiteSpace(c.Name) ? "Chroma" : c.Name, c.Colors ?? []))
                    .ToList()))
            .ToList();

    private void OnConnectionStateChanged(LcuConnectionState state)
    {
        if (state == LcuConnectionState.Connected)
            _ = RefreshAsync();
        else
            OnSessionPushed(null);
    }

    private void OnSessionPushed(ChampSelectSession? session)
    {
        bool started;
        lock (_lock)
        {
            started = State is null && session is not null;
            var previousAction = State?.MyAction;
            var previousSwaps = State?.LaneSwaps;
            State = session is null ? null : ChampSelectState.FromSession(session);

            // Swap requests are the least-verified part of the session, so record what the client sends.
            var interesting = State?.LaneSwaps?.Where(s => s.State is LaneSwapState.Sent or LaneSwapState.Received).ToList();
            var before = previousSwaps?.Where(s => s.State is LaneSwapState.Sent or LaneSwapState.Received).ToList();
            if (interesting is { Count: > 0 } && !interesting.SequenceEqual(before ?? []))
                _logger.LogInformation("Swaps in play: {Swaps}", string.Join("; ", interesting));
            else if (interesting is null or { Count: 0 } && before is { Count: > 0 })
                _logger.LogInformation("Swap requests cleared");
            Status = FeatureStatus.Available;

            // What the client offers, per kind and state, so "no swap buttons" can be read straight off the log.
            var offered = State?.LaneSwaps is { Count: > 0 } all
                ? string.Join(", ", all.GroupBy(s => (s.Kind, s.State)).OrderBy(g => g.Key.Kind).ThenBy(g => g.Key.State)
                    .Select(g => $"{g.Key.Kind} {g.Key.State} x{g.Count()}"))
                : "";
            if (offered != _lastOffered)
            {
                _lastOffered = offered;
                if (offered.Length > 0)
                    _logger.LogInformation("Swaps offered in {Phase}: {Offered}", State?.RawPhase, offered);
            }

            if (State is null)
            {
                PickableChampionIds = new HashSet<int>();
                _bannableSeen.Clear();
                Skins = [];
            }

            BannableChampionIds = ComputeBannable();

            if (State?.MyAction != previousAction || started)
                _logger.LogInformation("Champ select {Phase}: my action {Action}; pickable {Pickable}, bannable {Bannable}",
                    State?.RawPhase ?? "ended", State?.MyAction, PickableChampionIds.Count, BannableChampionIds.Count);
        }

        Changed?.Invoke();

        if (!started)
            return;

        Started?.Invoke();
        // The lists are pushed too, but fetch them once so a late subscriber still has them.
        _ = LoadListsAsync();
    }

    private async Task LoadListsAsync()
    {
        var pickable = await _api.GetPickableChampionIdsAsync();
        if (pickable.IsSuccess)
            SetIds(pickable.Value, pickable: true);

        var bannable = await _api.GetBannableChampionIdsAsync();
        if (bannable.IsSuccess)
            SetIds(bannable.Value, pickable: false);

        var skins = await _api.GetSkinCarouselAsync();
        if (skins.IsSuccess)
            SetSkins(skins.Value);
    }

    private void SetIds(List<int> ids, bool pickable)
    {
        lock (_lock)
        {
            if (pickable)
                PickableChampionIds = ids.ToHashSet();
            else
            {
                // A short list is the odd case we're chasing, so record exactly what it held.
                if (ids.Count < 20)
                    _logger.LogInformation("Client sent a short bannable list ({Count}): [{Ids}]", ids.Count, string.Join(", ", ids));
                _bannableSeen.UnionWith(ids);
                BannableChampionIds = ComputeBannable();
            }
        }

        Changed?.Invoke();
    }

    // Call under _lock.
    private HashSet<int> ComputeBannable()
    {
        var bannable = _bannableSeen.ToHashSet();
        if (State is { } state)
        {
            bannable.ExceptWith(state.MyBans);
            bannable.ExceptWith(state.TheirBans);
            bannable.ExceptWith(state.MyTeam.Select(s => s.ChampionId));
            bannable.ExceptWith(state.TheirTeam.Where(s => s.IsLocked).Select(s => s.ChampionId));
        }

        return bannable;
    }

    private void SetSkins(List<CarouselSkin> skins)
    {
        lock (_lock)
            Skins = UsableSkins(skins);
        Changed?.Invoke();
    }

    private async Task<LcuResult> LogResult(Task<LcuResult> action, string what)
    {
        var result = await action;
        if (result.IsSuccess)
            _logger.LogInformation("{Action}: OK", what);
        else
            _logger.LogWarning("{Action}: failed: {Error}", what, result.Error);
        return result;
    }

    private async Task<LcuResult> LogFailure(Task<LcuResult> action, string what)
    {
        var result = await action;
        if (!result.IsSuccess)
            _logger.LogWarning("Couldn't {Action}: {Error}", what, result.Error);
        return result;
    }
}
