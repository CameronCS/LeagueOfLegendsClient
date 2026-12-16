using LeagueCompanion.Core.GameData;
using LeagueCompanion.Core.Lobby;
using LeagueCompanion.Core.Settings;
using LeagueCompanion.Lcu;
using Microsoft.Extensions.Logging;

namespace LeagueCompanion.Core.ChampSelect;

/// <summary>
/// Plays your champ select from the <see cref="DraftPlan"/> while it's enabled: declares your first
/// available pick during planning, bans your planned ban on your ban turn, and locks the first of your
/// picks that's still free on your pick turn. If nothing in the plan is free it does nothing, and the
/// pick is left to you. Only runs in Normal Draft and ranked (never customs, ARAM or Swiftplay).
/// </summary>
public sealed class DraftAutopilot : IDisposable
{
    // Each action gets a few tries (a lock can fail if the list was stale), then it's left alone.
    private const int MaxAttempts = 3;

    /// <summary>Normal Draft, Ranked Solo/Duo, Ranked Flex.</summary>
    private static readonly HashSet<int> DraftQueues = [400, 420, 440];

    private readonly ChampSelectService _champSelect;
    private readonly GameDataService _gameData;
    private readonly ISettingsStore _settings;
    private readonly ILogger<DraftAutopilot> _logger;
    private readonly Lock _lock = new();

    // Keyed by action and whether it was in progress: planning's hover and the later lock are separate steps.
    private readonly Dictionary<(long ActionId, bool InProgress), int> _attempts = [];
    private readonly HashSet<(long ActionId, bool InProgress)> _running = [];

    public DraftAutopilot(
        ChampSelectService champSelect, GameDataService gameData, ISettingsStore settings, ILogger<DraftAutopilot> logger)
    {
        _champSelect = champSelect;
        _gameData = gameData;
        _settings = settings;
        _logger = logger;

        _champSelect.Started += OnStarted;
        _champSelect.Changed += OnChanged;
    }

    /// <summary>What the autopilot last did this champ select, e.g. "Banned Yasuo". Null when it hasn't acted.</summary>
    public string? LastAction { get; private set; }

    /// <summary>Raised on a background thread when <see cref="LastAction"/> changes.</summary>
    public event Action? Changed;

    public void Dispose()
    {
        _champSelect.Started -= OnStarted;
        _champSelect.Changed -= OnChanged;
    }

    /// <summary>
    /// The champion to use on <paramref name="action"/>, or null to leave it alone. Pure, for tests.
    /// </summary>
    internal static int? Choose(
        DraftPlan plan, ChampSelectState state, MyAction action, IReadOnlySet<int> pickable, IReadOnlySet<int> bannable)
    {
        if (!RunsIn(state))
            return null;

        // Filled into a lane you don't play: use that role's plan, if you made one.
        plan = plan.ForRole(state.Me is { Position: not (Position.Unselected or Position.Fill) } me ? me.Position.ToString() : null);

        if (action.Kind == ActionKind.Ban)
        {
            // Bans only open in BAN_PICK. The bannable set already leaves out bans, locks and allies' hovers.
            return action.IsInProgress && plan.BanChampionId > 0 && bannable.Contains(plan.BanChampionId)
                ? plan.BanChampionId
                : null;
        }

        // During planning only declare intent, and never over something the player chose themselves.
        if (!action.IsInProgress && action.ChampionId > 0)
            return null;

        // Before the client sends the pickable list we can't tell what's owned or free: wait for it.
        if (pickable.Count == 0)
            return null;

        var taken = state.MyTeam.Where(s => !s.IsLocal && s.ChampionId > 0).Select(s => s.ChampionId)
            .Concat(state.TheirTeam.Where(s => s.IsLocked).Select(s => s.ChampionId))
            .Concat(state.MyBans)
            .Concat(state.TheirBans)
            .ToHashSet();

        foreach (var id in plan.PickChampionIds)
        {
            if (id > 0 && pickable.Contains(id) && !taken.Contains(id))
                return id;
        }

        return null;
    }

    /// <summary>Draft and ranked only: customs (even draft-mode ones) and other modes are left to the player.</summary>
    public static bool RunsIn(ChampSelectState state) => !state.IsCustomGame && IsDraftQueue(state.Queue.Id);

    public static bool IsDraftQueue(int queueId) => DraftQueues.Contains(queueId);

    private void OnStarted()
    {
        lock (_lock)
        {
            _attempts.Clear();
            _running.Clear();
            LastAction = null;
        }

        var plan = _settings.Current.DraftPlan;
        var state = _champSelect.State;
        var on = state is not null && RunsIn(state);
        _logger.LogInformation("Autopilot {State} / auto ban {Ban2} for this champ select ({Queue}{Custom}): ban {Ban}, picks [{Picks}]",
            on && plan.Enabled ? "on" : "off", on && plan.AutoBan ? "on" : "off", state?.Queue.Name ?? "unknown queue", state?.IsCustomGame == true ? ", custom" : "",
            plan.BanChampionId, string.Join(", ", plan.PickChampionIds));

        Changed?.Invoke();
    }

    private void OnChanged()
    {
        var plan = _settings.Current.DraftPlan;
        if (_champSelect.State is not { MyAction: { } action } state)
            return;

        // Bans and picks are separate switches: auto ban handles bans, autopilot handles picks.
        if (action.Kind == ActionKind.Ban ? !plan.AutoBan : !plan.Enabled)
            return;

        var championId = Choose(plan, state, action, _champSelect.PickableChampionIds, _champSelect.BannableChampionIds);
        if (championId is not { } chosen)
            return;

        var key = (action.ActionId, action.IsInProgress);
        lock (_lock)
        {
            if (_running.Contains(key) || _attempts.GetValueOrDefault(key) >= MaxAttempts)
                return;
            _attempts[key] = _attempts.GetValueOrDefault(key) + 1;
            _running.Add(key);
        }

        _ = RunAsync(action, chosen, key);
    }

    private async Task RunAsync(MyAction action, int championId, (long, bool) key)
    {
        var name = _gameData.ChampionsById.TryGetValue(championId, out var info) ? info.Name : $"champion {championId}";
        try
        {
            LcuResult result;
            string verb;
            if (!action.IsInProgress)
            {
                verb = "Planned";
                result = await _champSelect.HoverActionAsync(action.ActionId, championId);
            }
            else
            {
                verb = action.Kind == ActionKind.Ban ? "Banned" : "Locked in";
                result = await _champSelect.LockActionAsync(action.ActionId, championId);
            }

            _logger.LogInformation("Autopilot: {Verb} {Champion}: {Outcome}", verb, name, result.IsSuccess ? "OK" : result.Error.Message);
            lock (_lock)
                LastAction = result.IsSuccess ? $"{verb} {name}" : $"Couldn't {verb.ToLowerInvariant()} {name}: {result.Error.Message}";
            Changed?.Invoke();
        }
        finally
        {
            lock (_lock)
                _running.Remove(key);
        }
    }
}
