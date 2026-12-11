using System.Globalization;
using Avalonia.Threading;
using LeagueCompanion.App.Audio;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LeagueCompanion.Core.PostGame;
using LeagueCompanion.Core.Profile;
using LeagueCompanion.Lcu.Dtos;
using LeagueCompanion.App.Services;

namespace LeagueCompanion.App.ViewModels;

public sealed record HonorCandidateRow(HonorEligiblePlayer Player, ChampionTile? Champion)
{
    public string ChampionName => Champion?.Name ?? Player.ChampionName ?? "Teammate";

    /// <summary>Riot clients now send empty summoner names; fall back to nothing rather than "".</summary>
    public string? PlayerName => string.IsNullOrEmpty(Player.SummonerName) ? null : Player.SummonerName;
}

/// <summary>The post-game lobby: result, XP and mastery, honor, then the full game in tabs.</summary>
public sealed partial class PostGameViewModel : ScreenViewModel
{
    private readonly PostGameService _postGame;
    private readonly IconFactory _icons;
    private readonly ProfileViewModel _profile;
    private GameDetails? _shownGame;

    public PostGameViewModel(PostGameService postGame, IconFactory icons, ProfileViewModel profile)
    {
        _postGame = postGame;
        _icons = icons;
        _profile = profile;
        var syncCoalesced = Ui.Coalesce(Sync);
        _postGame.Changed += syncCoalesced;
        Sync();
    }

    public override string Title => "Post-game";

    [ObservableProperty]
    public partial bool HasSummary { get; set; }

    [ObservableProperty]
    public partial bool IsWin { get; set; }

    [ObservableProperty]
    public partial string ResultText { get; set; } = "";

    [ObservableProperty]
    public partial string SubtitleText { get; set; } = "";

    [ObservableProperty]
    public partial string XpText { get; set; } = "";

    [ObservableProperty]
    public partial string LevelText { get; set; } = "";

    /// <summary>0–100 through the current level.</summary>
    [ObservableProperty]
    public partial double LevelPercent { get; set; }

    [ObservableProperty]
    public partial bool HasMastery { get; set; }

    [ObservableProperty]
    public partial ChampionTile? MasteryChampion { get; set; }

    [ObservableProperty]
    public partial string MasteryText { get; set; } = "";

    [ObservableProperty]
    public partial bool HasRanked { get; set; }

    /// <summary>"Ranked Solo/Duo · Gold IV · 67 LP".</summary>
    [ObservableProperty]
    public partial string RankedText { get; set; } = "";

    [ObservableProperty]
    public partial string LpDeltaText { get; set; } = "";

    [ObservableProperty]
    public partial bool LpGained { get; set; }

    /// <summary>"Promoted!", "Demoted", or an AFK penalty; empty otherwise.</summary>
    [ObservableProperty]
    public partial string? RankedNote { get; set; }

    // Honor

    [ObservableProperty]
    public partial bool IsHonorVoting { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<HonorCandidateRow> HonorCandidates { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<HonorCandidateRow> HonorOpponents { get; set; } = [];

    [ObservableProperty]
    public partial bool HasHonorOpponents { get; set; }

    [ObservableProperty]
    public partial int HonorVotesLeft { get; set; }

    [ObservableProperty]
    public partial string HonorHeading { get; set; } = "Honor a player";

    [ObservableProperty]
    public partial string? HonorDoneText { get; set; }

    // Every honor candidate seen this game, so the closing line can name who was honored.
    private readonly Dictionary<string, HonorCandidateRow> _honorRows = [];

    partial void OnHonorOpponentsChanged(IReadOnlyList<HonorCandidateRow> value) => HasHonorOpponents = value.Count > 0;

    private HonorCandidateRow Row(HonorEligiblePlayer p)
    {
        var row = new HonorCandidateRow(p, _icons.Champion(p.ChampionId));
        _honorRows[p.Puuid ?? ""] = row;
        return row;
    }

    // The game

    [ObservableProperty]
    public partial GameDetailsViewModel? Game { get; set; }

    [ObservableProperty]
    public partial string? FullGameNote { get; set; }

    [RelayCommand]
    private Task HonorAsync(HonorCandidateRow row) =>
        RunActionAsync(() => _postGame.HonorAsync(row.Player), $"Couldn't honor {row.ChampionName}");

    [RelayCommand]
    private void SkipHonor() => _postGame.SkipHonor();

    [RelayCommand]
    private Task PlayAgainAsync() => RunActionAsync(_postGame.PlayAgainAsync, "Couldn't go back to the lobby");

    [RelayCommand]
    private Task LeaveAsync() => RunActionAsync(_postGame.LeaveAsync, "Couldn't leave the post-game screen");

    // The result already announced with a victory or defeat sound.
    private object? _announced;

    private void Sync()
    {
        var summary = _postGame.Summary;
        HasSummary = summary is not null;
        if (summary is not null)
        {
            if (!ReferenceEquals(summary, _announced))
            {
                _announced = summary;
                Sfx.Play(summary.Win ? SoundCue.Victory : SoundCue.Defeat);
            }

            IsWin = summary.Win;
            ResultText = summary.Win ? "Victory" : "Defeat";
            SubtitleText = $"{summary.ModeName} · {(int)summary.Duration.TotalMinutes}:{summary.Duration.Seconds:00}";
            XpText = summary.XpEarned > 0 ? $"+{summary.XpEarned} XP" : "";
            LevelText = summary.LeveledUp ? $"Level up! Now level {summary.Level}" : $"Level {summary.Level}";
            LevelPercent = summary.LevelProgress * 100;
        }

        var mastery = _postGame.Mastery;
        HasMastery = mastery is { PointsGained: > 0 };
        if (mastery is not null)
        {
            if (MasteryChampion?.Id != mastery.ChampionId)
                MasteryChampion = _icons.Champion(mastery.ChampionId);
            var grade = string.IsNullOrEmpty(mastery.Grade) ? "" : $"Grade {mastery.Grade} · ";
            var level = mastery.LeveledUp ? $" · Mastery {mastery.Level} reached!" : $" · Mastery {mastery.Level}";
            MasteryText = $"{grade}+{mastery.PointsGained.ToString("N0", CultureInfo.InvariantCulture)} mastery{level}";
        }

        var ranked = _postGame.Ranked;
        HasRanked = ranked is not null;
        if (ranked is not null)
        {
            RankedText = $"{ranked.QueueName} · {ranked.RankText}";
            LpDeltaText = ranked.DeltaText;
            LpGained = ranked.Gained;
            RankedNote = ranked.AfkPenalty > 0 ? $"{ranked.Reason} AFK penalty: -{ranked.AfkPenalty} LP".Trim() : ranked.Reason;
        }

        IsHonorVoting = _postGame.Honor == HonorState.Voting;
        HonorVotesLeft = _postGame.HonorVotesLeft;
        HonorHeading = HonorVotesLeft > 1 ? $"Honor players · {HonorVotesLeft} honors left" : "Honor a player";
        if (IsHonorVoting)
        {
            if (HonorCandidates.Count != _postGame.HonorCandidates.Count)
                HonorCandidates = _postGame.HonorCandidates.Select(Row).ToList();
            if (HonorOpponents.Count != _postGame.HonorOpponents.Count)
                HonorOpponents = _postGame.HonorOpponents.Select(Row).ToList();
        }

        var honoredNames = _postGame.HonoredPuuids
            .Select(id => _honorRows.GetValueOrDefault(id)?.ChampionName ?? "a player")
            .ToList();
        HonorDoneText = _postGame.Honor == HonorState.Honored && honoredNames.Count > 0
            ? $"You honored {string.Join(", ", honoredNames)}."
            : null;

        // Rebuild the tabs only when the game itself changes (end-of-game stats, then the full game).
        var game = _postGame.Game;
        if (!ReferenceEquals(game, _shownGame))
        {
            _shownGame = game;
            Game = game is null
                ? null
                : new GameDetailsViewModel(game, _icons, "just now", puuid => new AsyncRelayCommand(() => _profile.OpenAsync(puuid), () => puuid.Length > 0));
        }

        FullGameNote = game is not null && !_postGame.HasFullGame
            ? "Graphs and the timeline load in once match history has this game."
            : null;
    }
}
