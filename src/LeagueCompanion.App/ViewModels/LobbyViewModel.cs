using System.ComponentModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.Input;
using LeagueCompanion.App.Services;
using LeagueCompanion.Core.GameData;
using LeagueCompanion.Core.GameModes;
using LeagueCompanion.Core.Lobby;
using LeagueCompanion.Core.Matchmaking;

namespace LeagueCompanion.App.ViewModels;

/// <summary>A reason the party can't queue, shown above Find Match.</summary>
/// <param name="Countdown">"4:59" for timers; null otherwise.</param>
/// <param name="IsWarning">Shown, but doesn't stop the queue.</param>
public sealed record QueueBlockerRow(string Title, string Detail, string? Countdown, bool IsWarning)
{
    public bool HasCountdown => Countdown is not null;
}

public sealed record PositionOption(Position Value, string Name)
{
    public Geometry? Icon => PositionIcons.For(Value);
}

/// <param name="Bot">Custom games: the bot this row shows, when the host can edit it.</param>
/// <param name="LaneChoices">Custom games: the five lanes for <paramref name="Bot"/>, its own marked.</param>
/// <summary>An empty place in the party; clicking it opens the friends list when I'm allowed to invite.</summary>
public sealed record OpenSlotRow(bool CanInvite);

public sealed record PartyMemberRow(
    string Name, string Detail, string PositionsText, bool IsLeader, bool IsReady, bool IsLocal,
    RemoteImage? Icon = null, Geometry? FirstRoleIcon = null, Geometry? SecondRoleIcon = null,
    PartyMember? Bot = null, IReadOnlyList<BotLaneChoice>? LaneChoices = null,
    IReadOnlyList<BotDifficultyChoice>? DifficultyChoices = null, string Puuid = "", PartyMember? Manageable = null,
    string? RiotId = null)
{
    public bool CanOpenExternal => RiotId?.Contains('#') == true;

    public bool CanAddFriend => CanOpenExternal && !IsLocal;

    /// <summary>I'm the party owner and this is another player: they can be promoted or removed.</summary>
    public bool CanManage => Manageable is not null;

    /// <summary>Bots have no profile to open.</summary>
    public bool CanViewProfile => Puuid.Length > 0;

    public bool HasRoleIcons => FirstRoleIcon is not null;

    public bool CanEditBot => Bot is not null;
}

/// <summary>One difficulty button on a custom game bot's row.</summary>
public sealed record BotDifficultyChoice(PartyMember Bot, string Value, string Name, bool IsCurrent);

/// <summary>One lane button on a custom game bot's row.</summary>
public sealed record BotLaneChoice(PartyMember Bot, Position Lane, Geometry? Icon, bool IsCurrent)
{
    public string Tip => IsCurrent ? $"Plays {Positions.DisplayName(Lane)}" : $"Move to {Positions.DisplayName(Lane)}";
}

/// <summary>A bot difficulty a custom game offers (the current Riot bots).</summary>
public sealed record BotDifficultyOption(string Value, string Name);

/// <summary>A champion for a new bot; Id 0 means "random".</summary>
public sealed record BotChampionOption(int Id, string Name);

public sealed partial class LobbyViewModel : ScreenViewModel
{
    private readonly LobbyService _lobby;
    private readonly MatchmakingService _matchmaking;
    private readonly GameModesService _modes;
    private readonly GameDataService _gameData;
    private readonly HomeViewModel _play;
    private readonly AssetImageCache _images;
    private readonly ProfileViewModel _profile;
    private readonly ExternalProfileLinks _links;
    private bool _loadedBots;

    private static readonly Position[] BotLanes = [Position.Top, Position.Jungle, Position.Middle, Position.Bottom, Position.Utility];

    // True while copying service state into properties, so the property-changed hooks below
    // don't send those values straight back to the client as if the user had picked them.
    private bool _syncing;

    public LobbyViewModel(
        LobbyService lobby, MatchmakingService matchmaking, GameModesService modes, GameDataService gameData, HomeViewModel play,
        AssetImageCache images, DraftPlanViewModel plan, ChatViewModel chat, ProfileViewModel profile,
        ExternalProfileLinks links)
    {
        _links = links;
        _profile = profile;
        Chat = chat;
        _images = images;
        Plan = plan;
        _lobby = lobby;
        _matchmaking = matchmaking;
        _modes = modes;
        _gameData = gameData;
        _play = play;

        var syncFromServiceCoalesced = Ui.Coalesce(SyncFromService);
        _lobby.Changed += syncFromServiceCoalesced;
        _modes.Changed += syncFromServiceCoalesced;
        var updateFindMatchCoalesced = Ui.Coalesce(UpdateFindMatch);
        _matchmaking.Changed += updateFindMatchCoalesced;

        // Dodge timers and the like count down; once one runs out, Find Match unlocks again.
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) =>
        {
            if (_hasTimedBlock)
                UpdateFindMatch();
        };
        timer.Start();
        SelectedBotDifficulty = BotDifficulties[1];
        SyncFromService();
    }

    public override string Title => "Lobby";

    /// <summary>The lobby chat, shown in the deck (or beside the teams in a custom game).</summary>
    public ChatViewModel Chat { get; }

    /// <summary>The pre-planned ban and picks, edited here before queueing.</summary>
    public DraftPlanViewModel Plan { get; }

    public IReadOnlyList<PositionOption> PositionOptions { get; } =
        Positions.Selectable.Select(p => new PositionOption(p, Positions.DisplayName(p))).ToList();

    [ObservableProperty]
    public partial bool HasLobby { get; set; }

    /// <summary>"Draft Pick", "ARAM", or the custom game's name.</summary>
    [ObservableProperty]
    public partial string QueueName { get; set; } = "";

    // Custom games

    [ObservableProperty]
    public partial bool IsCustom { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<PartyMemberRow> Team100 { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<PartyMemberRow> Team200 { get; set; } = [];

    [ObservableProperty]
    public partial bool IsCustomLeader { get; set; }

    public IReadOnlyList<BotDifficultyOption> BotDifficulties { get; } =
    [
        new("RSINTRO", "Intro"),
        new("RSBEGINNER", "Beginner"),
        new("RSINTERMEDIATE", "Intermediate"),
    ];

    [ObservableProperty]
    public partial BotDifficultyOption? SelectedBotDifficulty { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<BotChampionOption> BotChampions { get; set; } = [new(0, "Random champion")];

    [ObservableProperty]
    public partial BotChampionOption? SelectedBotChampion { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<PartyMemberRow> Members { get; set; } = [];

    /// <summary>The party's empty places, each an "Invite" card in the lineup.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<OpenSlotRow> OpenSlots { get; set; } = [];

    /// <summary>Asks the window to show the friends drawer, to invite someone.</summary>
    public event Action? InviteRequested;

    [RelayCommand]
    private void Invite() => InviteRequested?.Invoke();

    [ObservableProperty]
    public partial bool UsesPositions { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SecondPositionOptions), nameof(IsSecondPositionEnabled))]
    public partial PositionOption? FirstPosition { get; set; }

    [ObservableProperty]
    public partial PositionOption? SecondPosition { get; set; }

    /// <summary>The secondary list never offers the primary pick.</summary>
    public IReadOnlyList<PositionOption> SecondPositionOptions =>
        PositionOptions.Where(o => o.Value != FirstPosition?.Value).ToList();

    public bool IsSecondPositionEnabled => FirstPosition is not null && FirstPosition.Value != Position.Fill;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FindMatchCommand))]
    public partial bool CanFindMatch { get; set; }

    [ObservableProperty]
    public partial string? FindMatchHint { get; set; }

    /// <summary>Dodge timers, overlapping roles and other reasons the client won't queue the party.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBlockers))]
    public partial IReadOnlyList<QueueBlockerRow> Blockers { get; set; } = [];

    public bool HasBlockers => Blockers.Count > 0;

    private bool _hasTimedBlock;


    partial void OnFirstPositionChanged(PositionOption? value)
    {
        if (_syncing || value is null)
            return;

        // Picking the current secondary as primary would leave both the same; clear the secondary.
        if (SecondPosition?.Value == value.Value || value.Value == Position.Fill)
            SecondPosition = null;
        SendPositions();
    }

    partial void OnSecondPositionChanged(PositionOption? value)
    {
        if (_syncing || value is null)
            return;
        SendPositions();
    }

    // IsBusy lives on the base class, so its generated OnIsBusyChanged hook can't be implemented here.
    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(IsBusy))
            UpdateFindMatch();
    }

    [RelayCommand(CanExecute = nameof(CanFindMatch))]
    private Task FindMatchAsync() => RunActionAsync(_matchmaking.StartAsync, "Couldn't start the queue");

    [RelayCommand]
    private Task LeaveAsync() => RunActionAsync(_lobby.LeaveAsync, "Couldn't leave the lobby");

    /// <summary>Opens the Play screen over the lobby to pick another mode.</summary>
    [RelayCommand]
    private void ChangeMode() => _play.BeginChangeMode();

    /// <summary>Opens a lobby member's profile over the lobby.</summary>
    [RelayCommand]
    private Task ViewProfileAsync(PartyMemberRow? member) =>
        member is { CanViewProfile: true } ? _profile.OpenAsync(member.Puuid) : Task.CompletedTask;

    [RelayCommand]
    private Task AddFriendAsync(PartyMemberRow? member) =>
        RunActionAsync(() => _links.AddFriendAsync(member?.RiotId), "Couldn't send the friend request");

    [RelayCommand]
    private Task OpenBlitzAsync(PartyMemberRow? member) => _links.OpenAsync(member?.RiotId, ProfileSite.Blitz);

    [RelayCommand]
    private Task OpenOpGgAsync(PartyMemberRow? member) => _links.OpenAsync(member?.RiotId, ProfileSite.OpGg);

    [RelayCommand]
    private Task PromoteAsync(PartyMemberRow? row) => row?.Manageable is { } member
        ? RunActionAsync(() => _lobby.PromoteAsync(member), "Couldn't make them the party owner")
        : Task.CompletedTask;

    [RelayCommand]
    private Task KickAsync(PartyMemberRow? row) => row?.Manageable is { } member
        ? RunActionAsync(() => _lobby.KickAsync(member), "Couldn't remove them from the party")
        : Task.CompletedTask;

    [RelayCommand]
    private Task SwitchTeamAsync() => RunActionAsync(_lobby.SwitchTeamAsync, "Couldn't switch teams");

    [RelayCommand]
    private Task SetBotLaneAsync(BotLaneChoice choice) => choice.IsCurrent
        ? Task.CompletedTask
        : RunActionAsync(() => _lobby.SetBotLaneAsync(choice.Bot, choice.Lane), "Couldn't change the bot's lane");

    [RelayCommand]
    private Task SetBotDifficultyAsync(BotDifficultyChoice choice) => choice.IsCurrent
        ? Task.CompletedTask
        : RunActionAsync(() => _lobby.SetBotDifficultyAsync(choice.Bot, choice.Value), "Couldn't change the bot's difficulty");

    [RelayCommand]
    private Task MoveBotAsync(PartyMemberRow row) => row.Bot is { } bot
        ? RunActionAsync(() => _lobby.MoveBotToOtherTeamAsync(bot), "Couldn't move the bot")
        : Task.CompletedTask;

    [RelayCommand]
    private Task RemoveBotAsync(PartyMemberRow row) => row.Bot is { } bot
        ? RunActionAsync(() => _lobby.RemoveBotAsync(bot), "Couldn't remove the bot")
        : Task.CompletedTask;

    [RelayCommand]
    private Task StartCustomAsync() => RunActionAsync(_lobby.StartCustomAsync, "Couldn't start the game");

    /// <param name="team">"100" or "200", from the button.</param>
    [RelayCommand]
    private Task AddBotAsync(string team)
    {
        var difficulty = SelectedBotDifficulty?.Value ?? "RSBEGINNER";
        var choices = BotChampions.Where(c => c.Id > 0).ToList();
        var championId = SelectedBotChampion is { Id: > 0 } chosen
            ? chosen.Id
            : choices.Count > 0 ? choices[Random.Shared.Next(choices.Count)].Id : 0;
        if (championId == 0)
        {
            ErrorMessage = "No bot champions are available for this game.";
            return Task.CompletedTask;
        }

        return RunActionAsync(() => _lobby.AddBotAsync(championId, difficulty, team == "200" ? 200 : 100), "Couldn't add a bot");
    }

    private async Task LoadBotChampionsAsync()
    {
        var result = await _lobby.GetBotChampionsAsync();
        if (!result.IsSuccess)
            return;

        BotChampions = [new BotChampionOption(0, "Random champion"),
            .. result.Value.Where(c => c.Active)
                .Select(c => new BotChampionOption(c.Id, _gameData.ChampionsById.TryGetValue(c.Id, out var info) ? info.Name : c.Name ?? $"Champion {c.Id}"))
                .OrderBy(c => c.Name)];
        SelectedBotChampion = BotChampions[0];
    }

    private void SendPositions()
    {
        var first = FirstPosition?.Value ?? Position.Unselected;
        var second = SecondPosition?.Value ?? Position.Unselected;
        _ = RunActionAsync(() => _lobby.SetPositionsAsync(first, second), "Couldn't set positions");
    }

    private void SyncFromService()
    {
        _syncing = true;
        try
        {
            var state = _lobby.Lobby;
            HasLobby = state is not null;
            IsCustom = state?.IsCustom ?? false;
            QueueName = state?.Custom?.Name ?? (state is null ? "" : _modes.NameFor(state.Queue.Id));
            IsCustomLeader = state is { IsCustom: true, LocalMember.IsLeader: true };
            Team100 = Ui.Reuse(Team100, state?.Custom?.Team100.Select(ToRow).ToList() ?? []);
            Team200 = Ui.Reuse(Team200, state?.Custom?.Team200.Select(ToRow).ToList() ?? []);
            SelectedBotChampion ??= BotChampions[0];

            // The bot list only exists inside a custom lobby; fetch it once per lobby.
            if (IsCustom && !_loadedBots)
            {
                _loadedBots = true;
                _ = LoadBotChampionsAsync();
            }
            else if (!IsCustom)
            {
                _loadedBots = false;
            }
            UsesPositions = state?.UsesPositions ?? false;
            Members = Ui.Reuse(Members, state?.Members.Select(ToRow).ToList() ?? []);
            var open = state is { IsCustom: false } ? Math.Max(0, state.MaxPartySize - state.Members.Count) : 0;
            OpenSlots = Ui.Reuse(OpenSlots, Enumerable.Range(0, open).Select(_ => new OpenSlotRow(state!.CanInvite)).ToList());

            var local = state?.LocalMember;
            FirstPosition = PositionOptions.FirstOrDefault(o => o.Value == local?.FirstPosition);
            SecondPosition = PositionOptions.FirstOrDefault(o => o.Value == local?.SecondPosition);
        }
        finally
        {
            _syncing = false;
        }

        UpdateFindMatch();
    }

    private void UpdateFindMatch()
    {
        var state = _lobby.Lobby;
        var now = DateTimeOffset.UtcNow;
        var blocks = state is null || state.IsCustom
            ? new List<QueueBlock>()
            : state.QueueBlocks.Concat(_matchmaking.Blocks).Where(b => b.IsActive(now)).ToList();
        _hasTimedBlock = blocks.Any(b => b.Until is not null);

        var rows = blocks.Select(b => new QueueBlockerRow(
            b.Title,
            WhoFor(b, state) is { } who ? $"{who}: {b.Detail}" : b.Detail,
            b.Until is { } until ? FormatLeft(until - now) : null,
            !b.BlocksQueue)).ToList();
        if (!rows.SequenceEqual(Blockers))
            Blockers = rows;

        FindMatchHint = state switch
        {
            null => "Loading lobby…",
            { IsCustom: true } => null,
            { LocalPositionsComplete: false } => "Pick your positions to queue.",
            { CanStartSearch: false, LocalMember.IsLeader: false } => "Waiting for the party leader to start.",
            { CanStartSearch: false } => "The party can't queue yet (someone may still need to pick positions).",
            _ when blocks.Any(b => b.BlocksQueue) => "Sort out what's above to queue.",
            _ => null,
        };
        CanFindMatch = FindMatchHint is null && !IsBusy;
    }

    /// <summary>"You", a party member's name, or null when the client didn't say who (or it's everyone).</summary>
    private static string? WhoFor(QueueBlock block, LobbyState? state)
    {
        var members = state?.Members ?? [];
        var hit = block.SummonerId != 0
            ? members.Where(m => m.SummonerId == block.SummonerId).ToList()
            : members.Where(m => block.Puuids?.Contains(m.Puuid) == true).ToList();
        if (hit.Count != 1 || (block.Puuids?.Count ?? 1) > 1)
            return null;
        return hit[0].IsLocal ? "You" : hit[0].RiotId?.Split('#')[0];
    }

    private static string FormatLeft(TimeSpan left)
    {
        left = TimeSpan.FromSeconds(Math.Ceiling(Math.Max(0, left.TotalSeconds)));
        return left.TotalHours >= 1 ? left.ToString(@"h\:mm\:ss") : left.ToString(@"m\:ss");
    }

    private PartyMemberRow ToRow(PartyMember member)
    {
        var botInfo = member.IsBot && _gameData.ChampionsById.TryGetValue(member.BotChampionId, out var champion) ? champion : null;
        var botChampion = botInfo?.Name;
        var name = member.RiotId ?? (member.IsBot ? $"{botChampion ?? "Bot"} (bot)" : "Loading…");
        var positions = UsesPositions
            ? member.FirstPosition == Position.Fill || member.SecondPosition == Position.Unselected
                ? Positions.DisplayName(member.FirstPosition)
                : $"{Positions.DisplayName(member.FirstPosition)} / {Positions.DisplayName(member.SecondPosition)}"
            : "";

        static string BotDifficultyName(string? value) => value switch
        {
            "RSINTRO" or "INTRO" => "Intro bot",
            "RSBEGINNER" or "EASY" => "Beginner bot",
            "RSINTERMEDIATE" or "MEDIUM" => "Intermediate bot",
            _ => "Bot",
        };

        var botLane = member.IsBot && member.BotLane != Position.Unselected ? $" · {Positions.DisplayName(member.BotLane)}" : "";
        var editable = member.IsBot && IsCustomLeader;

        return new PartyMemberRow(
            Name: member.IsLocal ? $"{name} (you)" : name,
            Detail: member.IsBot ? BotDifficultyName(member.BotDifficulty) + botLane : $"Level {member.Level}",
            PositionsText: positions,
            IsLeader: member.IsLeader,
            IsReady: member.IsReady,
            IsLocal: member.IsLocal,
            // Bots show their champion; players their profile icon
            Icon: member.IsBot ? _images.Shared(botInfo?.IconPath) : _images.ProfileIcon(member.IconId),
            FirstRoleIcon: UsesPositions ? PositionIcons.For(member.FirstPosition) : null,
            SecondRoleIcon: UsesPositions && member.FirstPosition != Position.Fill ? PositionIcons.For(member.SecondPosition) : null,
            Bot: editable ? member : null,
            LaneChoices: editable
                ? BotLanes.Select(l => new BotLaneChoice(member, l, PositionIcons.For(l), l == member.BotLane)).ToList()
                : null,
            DifficultyChoices: editable
                ? BotDifficulties.Select(d => new BotDifficultyChoice(member, d.Value, d.Name,
                    d.Value == member.BotDifficulty || BotDifficultyName(member.BotDifficulty) == $"{d.Name} bot")).ToList()
                : null,
            RiotId: member.IsBot ? null : member.RiotId,
            Puuid: member.IsBot ? "" : member.Puuid,
            Manageable: !member.IsBot && !member.IsLocal && _lobby.Lobby?.LocalMember is { IsLeader: true } ? member : null);
    }
}
