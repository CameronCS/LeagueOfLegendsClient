using LeagueCompanion.Core.Lobby;
using LeagueCompanion.Lcu;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.Lcu.Endpoints;
using Microsoft.Extensions.Logging;

namespace LeagueCompanion.Core.GameModes;

public enum PlayCategory
{
    PvP,
    CoopVsAi,
    Training,
}

/// <summary>A queue the player can pick.</summary>
/// <param name="AllowedPartySizes">Party sizes that may queue; empty means any.</param>
public sealed record QueueOption(
    int Id,
    string Name,
    string? Description,
    bool IsRanked,
    bool IsLimitedTime,
    int MinLevel,
    IReadOnlyList<int> AllowedPartySizes);

/// <summary>A tile on the Play screen (Summoner's Rift, ARAM, Arena…) and its queues, best first.</summary>
public sealed record ModeTile(string Key, string Name, PlayCategory Category, IReadOnlyList<QueueOption> Queues)
{
    public bool IsLimitedTime => Queues.Any(q => q.IsLimitedTime);
}

/// <param name="QueueId">The custom queue for this map and pick type; it's what the client goes by.</param>
/// <param name="GameTypeConfigId">19 Blind, 18 Draft, 21 All Random, 6 Tournament Draft.</param>
public sealed record CustomPickType(int QueueId, int GameTypeConfigId, string Name);

/// <summary>A map/mode a custom game can be made on, with the pick types it allows.</summary>
public sealed record CustomMode(string Name, int MapId, string GameMode, IReadOnlyList<CustomPickType> PickTypes, int MaxTeamSize);

/// <summary>
/// The Play screen's catalog: what the official client shows, built from the same queue data
/// (gameSelectCategory / gameSelectModeGroup / gameSelectPriority). Only open, visible queues.
/// </summary>
public sealed class GameModesService : IDisposable
{
    private readonly ILcuConnection _connection;
    private readonly IGameQueuesApi _api;
    private readonly ILogger<GameModesService> _logger;
    private readonly StartupRetry _retry;
    private Dictionary<int, string> _names = [];

    public GameModesService(ILcuConnection connection, IGameQueuesApi api, ILogger<GameModesService> logger)
    {
        _connection = connection;
        _api = api;
        _logger = logger;
        _retry = new StartupRetry(connection, () => RefreshAsync());

        _connection.StateChanged += OnConnectionStateChanged;
        if (_connection.State == LcuConnectionState.Connected)
            _ = RefreshAsync();
    }

    public IReadOnlyList<ModeTile> Tiles { get; private set; } = [];

    public IReadOnlyList<CustomMode> CustomModes { get; private set; } = [];

    /// <summary>The Practice Tool, when the client offers it (a custom game on its own mode).</summary>
    public CustomMode? PracticeTool { get; private set; }

    public FeatureStatus Status { get; private set; } = FeatureStatus.Available;

    /// <summary>Raised on a background thread.</summary>
    public event Action? Changed;

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        var result = await _api.GetQueuesAsync(ct);
        if (!result.IsSuccess)
        {
            if (_retry.OnFailure(result.Error))
                return;
            _logger.LogWarning("Couldn't load game modes: {Error}", result.Error);
            Status = FeatureStatus.Unavailable($"Couldn't load game modes ({result.Error.Message}).");
            Changed?.Invoke();
            return;
        }

        _retry.OnSuccess();
        Apply(result.Value);
    }

    /// <summary>How the client names this queue, e.g. 400 → "Draft Pick". Falls back to our own list.</summary>
    public string NameFor(int queueId) =>
        _names.TryGetValue(queueId, out var name) ? name : Queues.Get(queueId).Name;

    /// <summary>Why I can't pick this queue right now, or null if I can.</summary>
    public static string? Blocker(QueueOption queue, int summonerLevel, int partySize)
    {
        if (summonerLevel > 0 && summonerLevel < queue.MinLevel)
            return $"Requires level {queue.MinLevel}";

        // Sizes listed as 0 mean "solo, no party"; treat as 1.
        var allowed = queue.AllowedPartySizes.Select(s => Math.Max(s, 1)).ToHashSet();
        if (partySize > 1 && allowed.Count > 0 && !allowed.Contains(partySize))
        {
            var max = allowed.Max();
            return partySize > max
                ? $"Parties of up to {max} only"
                : $"Not available for a party of {partySize}";
        }

        return null;
    }

    public void Dispose() => _connection.StateChanged -= OnConnectionStateChanged;

    internal void Apply(IReadOnlyList<GameQueue> queues)
    {
        var open = queues.Where(q => q.QueueAvailability == "Available" && q.IsVisible).ToList();

        Tiles = BuildTiles(open);
        (CustomModes, PracticeTool) = BuildCustom(open);
        _names = queues.ToDictionary(q => q.Id, DisplayName);
        Status = FeatureStatus.Available;
        Changed?.Invoke();
    }

    internal static IReadOnlyList<ModeTile> BuildTiles(IEnumerable<GameQueue> open)
    {
        var playable = open.Where(q => Category(q.GameSelectCategory) is not null && q.GameSelectCategory != "kTraining").ToList();

        return playable
            // Alternative modes (Arena, URF…) share a group in the data but are separate tiles in the client.
            .GroupBy(q => (Category: Category(q.GameSelectCategory)!.Value,
                Key: q.GameSelectModeGroup == "kAlternativeLeagueGameModes" ? $"mode:{q.GameMode}" : q.GameSelectModeGroup ?? q.GameMode ?? ""))
            .Select(g => new ModeTile(
                g.Key.Key,
                TileName(g.Key.Key, g.First()),
                g.Key.Category,
                g.OrderByDescending(q => q.GameSelectPriority).ThenBy(q => q.Id).Select(ToOption).ToList()))
            .OrderBy(t => t.Category)
            .ThenBy(t => TileOrder(t.Key))
            .ThenBy(t => t.Name)
            .ToList();
    }

    internal static (IReadOnlyList<CustomMode> Modes, CustomMode? PracticeTool) BuildCustom(IEnumerable<GameQueue> open)
    {
        var list = open.ToList();
        var modes = list.Where(q => q.GameSelectCategory == "CreateCustom" && q.GameTypeConfig is not null)
            .GroupBy(q => (q.MapId, GameMode: q.GameMode ?? ""))
            .Select(g => new CustomMode(
                CustomModeName(g.Key.MapId, g.Key.GameMode),
                g.Key.MapId,
                g.Key.GameMode,
                g.GroupBy(q => q.GameTypeConfig!.Id)
                    .Select(pick => new CustomPickType(pick.Min(q => q.Id), pick.Key, PickTypeName(pick.Key)))
                    .OrderBy(p => PickTypeOrder(p.GameTypeConfigId)).ToList(),
                Math.Max(1, g.Max(q => q.NumPlayersPerTeam))))
            .OrderBy(m => m.MapId == 11 ? 0 : 1).ThenBy(m => m.Name)
            .ToList();

        var practice = list.FirstOrDefault(q => q.GameMode == "PRACTICETOOL");
        var practiceTool = practice is null
            ? null
            : new CustomMode("Practice Tool", practice.MapId, "PRACTICETOOL",
                [new CustomPickType(practice.Id, practice.GameTypeConfig?.Id ?? 19, "Blind Pick")], Math.Max(1, practice.NumPlayersPerTeam));

        return (modes, practiceTool);
    }

    internal static string DisplayName(GameQueue q) =>
        // 400 is named "Normal" with description "Draft Pick"; most others repeat the name in the description.
        !string.IsNullOrWhiteSpace(q.Description) ? q.Description! : q.Name ?? $"Queue {q.Id}";

    private static QueueOption ToOption(GameQueue q) => new(
        q.Id,
        DisplayName(q),
        string.IsNullOrWhiteSpace(q.DetailedDescription) || q.DetailedDescription == DisplayName(q) ? null : q.DetailedDescription,
        q.IsRanked,
        q.IsLimitedTimeQueue,
        q.MinLevel,
        q.AllowablePremadeSizes ?? []);

    private static PlayCategory? Category(string? gameSelectCategory) => gameSelectCategory switch
    {
        "kPvP" => PlayCategory.PvP,
        "kVersusAI" => PlayCategory.CoopVsAi,
        "kTraining" => PlayCategory.Training,
        _ => null,
    };

    private static string TileName(string key, GameQueue sample) => key switch
    {
        "kSummonersRift" => "Summoner's Rift",
        "kARAM" => "ARAM",
        "kJade" => "Classic Rift",
        "kTeamfightTactics" => "Teamfight Tactics",
        "mode:CHERRY" => "Arena",
        "mode:URF" => "URF",
        _ => sample.Name is { Length: > 0 } name ? name : DisplayName(sample),
    };

    private static int TileOrder(string key) => key switch
    {
        "kSummonersRift" => 0,
        "kARAM" => 1,
        _ when key.StartsWith("mode:", StringComparison.Ordinal) => 2,
        "kJade" => 3,
        "kTeamfightTactics" => 4,
        _ => 5,
    };

    private static string CustomModeName(int mapId, string gameMode) => (mapId, gameMode) switch
    {
        (11, "CLASSIC") => "Summoner's Rift",
        (12, "ARAM") => "Howling Abyss (ARAM)",
        (12, "KIWI") => "ARAM: Mayhem",
        (453, _) => "Classic Rift",
        (30, _) => "Arena",
        _ => $"{gameMode} (map {mapId})",
    };

    private static string PickTypeName(int id) => id switch
    {
        19 => "Blind Pick",
        18 => "Draft Pick",
        21 => "All Random",
        6 => "Tournament Draft",
        _ => $"Pick type {id}",
    };

    private static int PickTypeOrder(int id) => id switch { 19 => 0, 18 => 1, 21 => 2, 6 => 3, _ => 4 };

    private void OnConnectionStateChanged(LcuConnectionState state)
    {
        if (state == LcuConnectionState.Connected)
            _ = RefreshAsync();
    }
}
