using System.Text.Json;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LeagueCompanion.App.Services;
using LeagueCompanion.Core.Gameflow;
using LeagueCompanion.Core.Lobby;
using LeagueCompanion.Core.Summoner;
using LeagueCompanion.Lcu.Endpoints;

namespace LeagueCompanion.App.ViewModels;

/// <summary>
/// The players of the current (or last) match, kept after champ select ends so you can still open them on OP.GG or Blitz,
/// or add them. Allies come from champ select; once the game loads, both teams (with names) come from the gameflow session.
/// </summary>
public sealed partial class RosterViewModel : ViewModelBase
{
    private readonly ChampSelectViewModel _champSelect;
    private readonly GameflowService _gameflow;
    private readonly IGameSessionApi _session;
    private readonly SummonerService _summoner;
    private readonly SummonerNameResolver _names;
    private readonly ExternalProfileLinks _links;
    private readonly BrowserViewModel _browser;
    private bool _loadedThisGame;

    public RosterViewModel(
        ChampSelectViewModel champSelect, GameflowService gameflow, IGameSessionApi session, SummonerService summoner,
        SummonerNameResolver names, ExternalProfileLinks links, BrowserViewModel browser)
    {
        _browser = browser;
        _browser.PlayerOpener = (row, site) => links.OpenAsync(row.RiotId, site);
        _champSelect = champSelect;
        _gameflow = gameflow;
        _session = session;
        _summoner = summoner;
        _names = names;
        _links = links;

        _champSelect.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ChampSelectViewModel.MyTeam) or nameof(ChampSelectViewModel.TheirTeam))
                SnapshotChampSelect();
        };
        _gameflow.Changed += () => Dispatcher.UIThread.Post(OnPhaseChanged);
    }

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRoster))]
    public partial IReadOnlyList<TeamSlotRow> Allies { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRoster))]
    public partial IReadOnlyList<TeamSlotRow> Enemies { get; set; } = [];

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    partial void OnAlliesChanged(IReadOnlyList<TeamSlotRow> value) => SyncBrowserPlayers();

    partial void OnEnemiesChanged(IReadOnlyList<TeamSlotRow> value) => SyncBrowserPlayers();

    // The browser lists everyone whose profile can be opened, so you can hop between players from there.
    private void SyncBrowserPlayers() =>
        _browser.Players = Allies.Concat(Enemies).Where(r => r.CanOpenExternal).ToList();

    public bool HasRoster => Allies.Count > 0 || Enemies.Count > 0;

    [RelayCommand]
    private void Open() => IsOpen = true;

    [RelayCommand]
    private void Close() => IsOpen = false;

    [RelayCommand]
    private async Task AddFriendAsync(TeamSlotRow? row)
    {
        var result = await _links.AddFriendAsync(row?.RiotId);
        ErrorMessage = result.IsSuccess ? null : $"Couldn't send the friend request: {result.Error.Message}";
    }

    [RelayCommand]
    private Task OpenBlitzAsync(TeamSlotRow? row) => _links.OpenAsync(row?.RiotId, ProfileSite.Blitz);

    [RelayCommand]
    private Task OpenOpGgAsync(TeamSlotRow? row) => _links.OpenAsync(row?.RiotId, ProfileSite.OpGg);

    // Champ select is the first source: keep its teams after it ends (it clears its own lists).
    private void SnapshotChampSelect()
    {
        if (_champSelect.MyTeam.Count == 0)
            return;

        _loadedThisGame = false;
        Allies = _champSelect.MyTeam.Select(r => r with { Swaps = null, IsPicking = false }).ToList();
        Enemies = _champSelect.TheirTeam.Select(r => r with { IsPicking = false }).ToList();
    }

    private void OnPhaseChanged()
    {
        if (_gameflow.Phase is GameflowPhase.GameStart or GameflowPhase.InProgress or GameflowPhase.Reconnect && !_loadedThisGame)
            _ = LoadSessionAsync();
    }

    private async Task LoadSessionAsync()
    {
        var result = await _session.GetSessionAsync();
        if (!result.IsSuccess || !result.Value.TryGetProperty("gameData", out var data))
            return;

        var one = ReadTeam(data, "teamOne");
        var two = ReadTeam(data, "teamTwo");
        if (one.Count == 0 && two.Count == 0)
            return;

        _loadedThisGame = true;
        var mine = _summoner.Summoner?.Puuid;
        var iAmOnTwo = two.Any(p => p.Puuid == mine);
        var allies = iAmOnTwo ? two : one;
        var enemies = iAmOnTwo ? one : two;

        Allies = allies.Select(p => ToRow(p)).ToList();
        Enemies = enemies.Select(p => ToRow(p)).ToList();

        // Names come as plain game names; resolve full Riot IDs so the profile links work.
        var resolved = await Task.WhenAll(allies.Concat(enemies).Select(async p => (p.Puuid, Id: await ResolveAsync(p.Puuid))));
        var ids = resolved.Where(r => r.Id is not null).ToDictionary(r => r.Puuid, r => r.Id!);
        if (ids.Count > 0)
        {
            Allies = allies.Select(p => ToRow(p, ids.GetValueOrDefault(p.Puuid))).ToList();
            Enemies = enemies.Select(p => ToRow(p, ids.GetValueOrDefault(p.Puuid))).ToList();
        }
    }

    private async Task<string?> ResolveAsync(string puuid) =>
        puuid.Length == 0 || puuid.All(c => c is '0' or '-') ? null : await _names.ResolveAsync(puuid);

    private TeamSlotRow ToRow(SessionPlayer p, string? riotId = null)
    {
        var position = Enum.TryParse<Position>(p.Position, ignoreCase: true, out var parsed) ? parsed : Position.Unselected;
        return new TeamSlotRow(
            Name: p.Puuid == _summoner.Summoner?.Puuid ? $"{p.Name} (you)" : p.Name,
            PositionText: position == Position.Unselected ? "" : Positions.DisplayName(position),
            Champion: _champSelect.TileFor(p.ChampionId),
            IsLocked: true,
            IsPicking: false,
            IsLocal: p.Puuid == _summoner.Summoner?.Puuid,
            PositionIcon: PositionIcons.For(position),
            RiotId: riotId);
    }

    private static List<SessionPlayer> ReadTeam(JsonElement data, string key)
    {
        var players = new List<SessionPlayer>();
        if (!data.TryGetProperty(key, out var team) || team.ValueKind != JsonValueKind.Array)
            return players;

        foreach (var p in team.EnumerateArray())
        {
            players.Add(new SessionPlayer(
                Str(p, "puuid"),
                Str(p, "summonerName") is { Length: > 0 } name ? name : Str(p, "gameName"),
                p.TryGetProperty("championId", out var c) && c.TryGetInt32(out var id) ? id : 0,
                Str(p, "selectedPosition")));
        }

        return players;
    }

    private static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private sealed record SessionPlayer(string Puuid, string Name, int ChampionId, string Position);
}
