using System.Globalization;
using System.Windows.Input;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using LeagueCompanion.App.Controls;
using LeagueCompanion.Core.Profile;

namespace LeagueCompanion.App.ViewModels;

/// <summary>
/// Chart colors: validated with the dataviz palette checker for the dark surface (all checks pass).
/// Sides use the diverging blue/red pair; players use the first five categorical slots, one chart per team.
/// </summary>
internal static class ChartColors
{
    public static readonly IBrush BlueSide = Brush("#3987e5");
    public static readonly IBrush RedSide = Brush("#e66767");

    public static readonly IReadOnlyList<IBrush> Players =
        [Brush("#3987e5"), Brush("#d95926"), Brush("#199e70"), Brush("#c98500"), Brush("#d55181")];

    /// <summary>Damage types in the stacked bars, in stack order: physical, magic, true (validated as a set).</summary>
    public static readonly IBrush Physical = Brush("#d95926");
    public static readonly IBrush Magic = Brush("#3987e5");
    public static readonly IBrush True = Brush("#199e70");

    /// <summary>The card the charts sit on, for the ring around dots.</summary>
    public static readonly IBrush Surface = Brush("#1f1f1f");

    public static IBrush Side(int teamId) => teamId == 100 ? BlueSide : RedSide;

    private static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex));
}

public sealed record MetricOption(TimelineMetric Metric, string Name);

/// <summary>A legend entry: the line key, the champion, and who played it.</summary>
public sealed record LegendRow(IBrush Stroke, ChampionTile? Champion, string RiotId, bool IsFocus)
{
    public string ChampionName => Champion?.Name ?? "Unknown";

    public FontWeight Weight => IsFocus ? FontWeight.Bold : FontWeight.Normal;
}

public sealed record TeamChart(string Title, IReadOnlyList<ChartSeries> Series, IReadOnlyList<LegendRow> Legend);

/// <param name="ByType">Split each bar into physical / magic / true; otherwise one bar in the player's side color.</param>
/// <param name="Total">
/// The client's own total, shown as the value. The parts of a split bar can add up a point or two off it
/// (seen live: 60,970 vs 60,972), and the scoreboard shows the client's figure.
/// </param>
public sealed record BarMetricOption(
    string Name, bool ByType, Func<ScoreboardPlayer, double[]> Parts, Func<double, string> Format, Func<ScoreboardPlayer, double>? Total = null);

/// <summary>A key in the damage-type legend: a swatch, since the marks are bars.</summary>
public sealed record SwatchRow(IBrush Fill, string Name);

public sealed record ComparisonRow(
    ChampionTile? Champion, string RiotId, bool IsFocus, IReadOnlyList<BarSegment> Segments, double Max, string ValueText, string Tip)
{
    public string ChampionName => Champion?.Name ?? "Unknown";

    public FontWeight Weight => IsFocus ? FontWeight.Bold : FontWeight.Normal;
}

public sealed record ComparisonGroup(string Title, IReadOnlyList<ComparisonRow> Rows);

public sealed record StatCell(string Text, bool IsLeader);

public sealed record StatLine(string Name, IReadOnlyList<StatCell> Cells);

public sealed record StatSection(string Name, IReadOnlyList<StatLine> Lines);

public sealed record TimelineRow(string TimeText, IBrush Side, ChampionTile? Actor, string Text, ChampionTile? Target, bool IsObjective)
{
    public FontWeight Weight => IsObjective ? FontWeight.SemiBold : FontWeight.Normal;
}

/// <summary>A full game: scoreboard, graphs, detailed stats and the event timeline.</summary>
public sealed partial class GameDetailsViewModel : ObservableObject
{
    private readonly GameDetails _game;
    private readonly IReadOnlyDictionary<int, (ScoreboardPlayer Player, int TeamId, ChampionTile? Champion)> _byParticipant;

    public GameDetailsViewModel(GameDetails game, IconFactory icons, string agoText, Func<string, ICommand> openProfile)
    {
        _game = game;
        Title = $"{game.QueueName} · {(int)game.Duration.TotalMinutes}:{game.Duration.Seconds:00} · {agoText}";
        DateText = game.PlayedAt.ToLocalTime().ToString("ddd d MMM yyyy, HH:mm", CultureInfo.CurrentCulture);
        Teams = game.Teams.Select(t => new ScoreboardTeamRow(t, game.MaxDamage, icons, openProfile)).ToList();

        _byParticipant = game.Teams
            .SelectMany(t => t.Players.Select(p => (p, t.TeamId)))
            .ToDictionary(x => x.p.ParticipantId, x => (x.p, x.TeamId, icons.Champion(x.p.Stats.ChampionId)));

        StatColumns = game.Players.Select(p => _byParticipant[p.ParticipantId].Champion).ToList();
        StatSections = game.Stats.GroupBy(r => r.Section)
            .Select(g => new StatSection(g.Key, g.Select(row => new StatLine(
                row.Name,
                row.Values.Select((v, i) => new StatCell(row.FormatValue(v), i == row.LeaderIndex)).ToList())).ToList()))
            .ToList();

        SelectedBarMetric = BarMetrics[0];

        TimelineProblem = game.TimelineProblem;
        if (game.Timeline is { } timeline)
        {
            Minutes = timeline.Minutes;
            BuildGoldLead(timeline);
            Events = timeline.Events.Select(ToRow).ToList();
            SelectedMetric = Metrics[0];
        }
    }

    public string Title { get; }

    public string DateText { get; }

    public IReadOnlyList<ScoreboardTeamRow> Teams { get; }

    public bool HasTimeline => _game.Timeline is not null;

    public string? TimelineProblem { get; }

    // Graphs

    public IReadOnlyList<double> Minutes { get; } = [];

    public IReadOnlyList<ChartSeries> GoldLeadSeries { get; private set; } = [];

    public IReadOnlyList<ChartMarker> ObjectiveMarkers { get; private set; } = [];

    /// <summary>The focus player's side above the zero line, the other below.</summary>
    public IBrush GoldLeadPositive { get; private set; } = ChartColors.BlueSide;

    public IBrush GoldLeadNegative { get; private set; } = ChartColors.RedSide;

    public string GoldLeadCaption { get; private set; } = "";

    public IBrush Surface => ChartColors.Surface;

    public IReadOnlyList<MetricOption> Metrics { get; } =
    [
        new(TimelineMetric.Gold, "Gold"),
        new(TimelineMetric.CreepScore, "CS"),
        new(TimelineMetric.Experience, "Experience"),
        new(TimelineMetric.Level, "Level"),
    ];

    [ObservableProperty]
    public partial MetricOption? SelectedMetric { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<TeamChart> TeamCharts { get; set; } = [];

    /// <summary>Both team charts share one Y scale, so their lines compare directly.</summary>
    [ObservableProperty]
    public partial double? SharedYMax { get; set; }

    [ObservableProperty]
    public partial Func<double, string>? MetricFormat { get; set; }

    /// <summary>10389 → "10.4k", -2500 → "-2.5k".</summary>
    public Func<double, string> GoldFormat { get; } = v => (v < 0 ? "-" : "") + PlayerStatsRow.Thousands((int)Math.Abs(v));

    // Compare players: one bar per player for the chosen total, on one shared axis.

    public IReadOnlyList<BarMetricOption> BarMetrics { get; } =
    [
        new("Damage to champions", true, p => [p.Totals.PhysicalDealt, p.Totals.MagicDealt, p.Totals.TrueDealt], Number,
            p => p.Stats.DamageToChampions),
        new("Damage taken", true, p => [p.Totals.PhysicalTaken, p.Totals.MagicTaken, p.Totals.TrueTaken], Number,
            p => p.Totals.TotalTaken),
        new("Damage mitigated", false, p => [p.Totals.Mitigated], Number),
        new("Healing done", false, p => [p.Totals.Healing], Number),
        new("Damage to objectives", false, p => [p.Totals.ToObjectives], Number),
        new("Damage to turrets", false, p => [p.Totals.ToTurrets], Number),
        new("Gold earned", false, p => [p.Stats.Gold], Number),
        new("CS", false, p => [p.Stats.CreepScore], Number),
        new("Vision score", false, p => [p.Stats.VisionScore], Number),
        new("Wards placed", false, p => [p.Totals.WardsPlaced], Number),
        new("Crowd control time", false, p => [p.Totals.CrowdControlSeconds], v => $"{(int)v / 60}:{(int)v % 60:00}"),
    ];

    public IReadOnlyList<SwatchRow> DamageTypes { get; } =
    [
        new(ChartColors.Physical, "Physical"),
        new(ChartColors.Magic, "Magic"),
        new(ChartColors.True, "True"),
    ];

    [ObservableProperty]
    public partial BarMetricOption? SelectedBarMetric { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<ComparisonGroup> ComparisonGroups { get; set; } = [];

    [ObservableProperty]
    public partial bool ShowDamageTypes { get; set; }

    partial void OnSelectedBarMetricChanged(BarMetricOption? value)
    {
        if (value is null)
            return;

        var totals = _game.Players.ToDictionary(p => p.ParticipantId, p => value.Parts(p));
        var max = totals.Values.Select(parts => parts.Sum()).DefaultIfEmpty(0).Max();
        var types = new[] { ChartColors.Physical, ChartColors.Magic, ChartColors.True };
        string[] typeNames = ["Physical", "Magic", "True"];

        ComparisonGroups = _game.Teams.Select(team => new ComparisonGroup(
            $"{(team.TeamId == 100 ? "Blue" : "Red")} side · {(team.Win ? "Victory" : "Defeat")}",
            team.Players.Select(p =>
            {
                var parts = totals[p.ParticipantId];
                var segments = value.ByType
                    ? parts.Select((v, i) => new BarSegment(v, types[i])).ToList()
                    : [new BarSegment(parts[0], ChartColors.Side(team.TeamId))];
                var total = value.Total?.Invoke(p) ?? parts.Sum();
                var tip = value.ByType
                    ? string.Join(" · ", parts.Select((v, i) => $"{typeNames[i]} {value.Format(v)}"))
                    : $"{value.Name}: {value.Format(total)}";
                return new ComparisonRow(_byParticipant[p.ParticipantId].Champion, p.RiotId, p.IsFocus, segments, max, value.Format(total), tip);
            }).ToList())).ToList();

        ShowDamageTypes = value.ByType;
    }

    private static string Number(double value) => value.ToString("N0", CultureInfo.InvariantCulture);

    // Stats

    public IReadOnlyList<ChampionTile?> StatColumns { get; }

    public IReadOnlyList<StatSection> StatSections { get; }

    // Timeline

    public IReadOnlyList<TimelineRow> Events { get; private set; } = [];

    partial void OnSelectedMetricChanged(MetricOption? value)
    {
        if (value is null || _game.Timeline is not { } timeline)
            return;

        TeamCharts = _game.Teams.Select(team =>
        {
            var rows = team.Players.Select((p, slot) =>
            {
                // Color follows the player (their slot in the team), never their rank.
                var stroke = ChartColors.Players[slot % ChartColors.Players.Count];
                var champion = _byParticipant[p.ParticipantId].Champion;
                var values = timeline.ByParticipant.TryGetValue(p.ParticipantId, out var t)
                    ? t.Values(value.Metric).Select(v => (double)v).ToList()
                    : [];
                return (Series: new ChartSeries(champion?.Name ?? p.RiotId, stroke, values), Legend: new LegendRow(stroke, champion, p.RiotId, p.IsFocus));
            }).ToList();

            var title = $"{(team.TeamId == 100 ? "Blue" : "Red")} side · {(team.Win ? "Victory" : "Defeat")}";
            return new TeamChart(title, rows.Select(r => r.Series).ToList(), rows.Select(r => r.Legend).ToList());
        }).ToList();

        SharedYMax = TeamCharts.SelectMany(c => c.Series).SelectMany(s => s.Values).DefaultIfEmpty(0).Max();
        MetricFormat = value.Metric == TimelineMetric.Gold ? GoldFormat : v => v.ToString("N0", CultureInfo.InvariantCulture);
    }

    private void BuildGoldLead(TimelineData timeline)
    {
        if (_game.Teams is not [var first, var second])
            return;

        var lead = timeline.GoldLead(
            first.Players.Select(p => p.ParticipantId).ToList(),
            second.Players.Select(p => p.ParticipantId).ToList());

        GoldLeadPositive = ChartColors.Side(first.TeamId);
        GoldLeadNegative = ChartColors.Side(second.TeamId);
        GoldLeadSeries = [new ChartSeries("Gold lead", GoldLeadPositive, lead.Select(v => (double)v).ToList())];
        GoldLeadCaption = $"Above the line: {SideName(first.TeamId)} ahead. Below: {SideName(second.TeamId)} ahead.";

        ObjectiveMarkers = timeline.Events
            .Where(e => e.IsObjective && e.Kind is not (GameEventKind.Tower or GameEventKind.Voidgrubs))
            .Select(e => new ChartMarker(e.At.TotalMinutes, ChartColors.Side(e.TeamId), $"{e.TimeText} {SideName(e.TeamId)}: {e.Detail}"))
            .ToList();
    }

    private TimelineRow ToRow(GameEvent e)
    {
        string Champ(int participantId) =>
            _byParticipant.TryGetValue(participantId, out var p) ? p.Champion?.Name ?? p.Player.RiotId : "Minions";
        ChampionTile? Tile(int participantId) => _byParticipant.TryGetValue(participantId, out var p) ? p.Champion : null;

        var side = ChartColors.Side(e.TeamId);
        switch (e.Kind)
        {
            case GameEventKind.ChampionKill:
                var assists = e.Assists.Count > 0 ? $" (assisted by {string.Join(", ", e.Assists.Select(Champ))})" : "";
                return new TimelineRow(e.TimeText, side, Tile(e.KillerId), $"{Champ(e.KillerId)} killed {Champ(e.VictimId)}{assists}", Tile(e.VictimId), false);

            case GameEventKind.Tower or GameEventKind.Inhibitor:
                var by = e.KillerId > 0 ? $" ({Champ(e.KillerId)})" : "";
                return new TimelineRow(e.TimeText, side, Tile(e.KillerId), $"{SideName(e.TeamId)} destroyed the {e.Detail}{by}", null, true);

            default:
                return new TimelineRow(e.TimeText, side, Tile(e.KillerId), $"{SideName(e.TeamId)} took {e.Detail} ({Champ(e.KillerId)})", null, true);
        }
    }

    private static string SideName(int teamId) => teamId switch { 100 => "Blue side", 200 => "Red side", _ => "Nobody" };
}
