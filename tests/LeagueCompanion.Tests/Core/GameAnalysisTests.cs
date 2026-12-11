using LeagueCompanion.Core.Profile;
using LeagueCompanion.Lcu.Dtos;

namespace LeagueCompanion.Tests.Core;

/// <summary>Event and frame shapes follow the timeline of game 8040349041 from a live client.</summary>
public class GameAnalysisTests
{
    // Participants 1–5 on blue (100), 6–10 on red (200).
    private static readonly IReadOnlyDictionary<int, int> TeamOf =
        Enumerable.Range(1, 10).ToDictionary(i => i, i => i <= 5 ? 100 : 200);

    private static TimelineFrame Frame(long ms, Func<int, int> gold, params TimelineEvent[] events) => new()
    {
        Timestamp = ms,
        ParticipantFrames = Enumerable.Range(1, 10).ToDictionary(
            i => i.ToString(),
            i => new TimelineParticipantFrame { ParticipantId = i, TotalGold = gold(i), Xp = i * 10, Level = 1, MinionsKilled = i, JungleMinionsKilled = 1 }),
        Events = [.. events],
    };

    [Fact]
    public void Frames_BecomeSeriesPerPlayer()
    {
        var data = TimelineData.From(new MatchTimeline
        {
            Frames = [Frame(60_003, _ => 1000), Frame(0, _ => 500), Frame(1_745_954, i => i * 100)],
        }, TeamOf);

        Assert.Equal([0, 60_003 / 60_000.0, 1_745_954 / 60_000.0], data.Minutes);
        Assert.Equal([500, 1000, 300], data.ByParticipant[3].Gold);
        Assert.Equal([4, 4, 4], data.ByParticipant[3].CreepScore); // lane + jungle
        Assert.Equal([30, 30, 30], data.ByParticipant[3].Values(TimelineMetric.Experience));
    }

    [Fact]
    public void GoldLead_IsTeamMinusTeam()
    {
        var data = TimelineData.From(new MatchTimeline
        {
            Frames = [Frame(0, _ => 500), Frame(60_000, i => i <= 5 ? 1000 : 800)],
        }, TeamOf);

        Assert.Equal([0, 1000], data.GoldLead([1, 2, 3, 4, 5], [6, 7, 8, 9, 10]));
        Assert.Equal([0, -1000], data.GoldLead([6, 7, 8, 9, 10], [1, 2, 3, 4, 5]));
    }

    [Fact]
    public void Events_AreCreditedToTheRightTeamAndNamed()
    {
        var data = TimelineData.From(new MatchTimeline
        {
            Frames =
            [
                Frame(0, _ => 0,
                    new TimelineEvent { Type = "CHAMPION_KILL", Timestamp = 99_490, KillerId = 4, VictimId = 9, AssistingParticipantIds = [5] },
                    new TimelineEvent { Type = "ELITE_MONSTER_KILL", Timestamp = 414_423, KillerId = 7, MonsterType = "DRAGON", MonsterSubType = "HEXTECH_DRAGON" },
                    // TeamId on a building is the team that LOST it.
                    new TimelineEvent { Type = "BUILDING_KILL", Timestamp = 845_530, KillerId = 4, TeamId = 200, BuildingType = "TOWER_BUILDING", LaneType = "BOT_LANE", TowerType = "OUTER_TURRET" },
                    new TimelineEvent { Type = "BUILDING_KILL", Timestamp = 900_000, KillerId = 0, TeamId = 100, BuildingType = "INHIBITOR_BUILDING", LaneType = "MID_LANE" },
                    new TimelineEvent { Type = "ELITE_MONSTER_KILL", Timestamp = 360_000, KillerId = 2, MonsterType = "HORDE" },
                    new TimelineEvent { Type = "WARD_PLACED", Timestamp = 1 }),
            ],
        }, TeamOf);

        Assert.Equal(
        [
            (GameEventKind.ChampionKill, 100, ""),
            (GameEventKind.Voidgrubs, 100, "Voidgrub"),
            (GameEventKind.Dragon, 200, "Hextech Drake"),
            (GameEventKind.Tower, 100, "Bot outer tower"),
            (GameEventKind.Inhibitor, 200, "Mid inhibitor"),
        ], data.Events.Select(e => (e.Kind, e.TeamId, e.Detail)));
        Assert.Equal("1:39", data.Events[0].TimeText);
        Assert.Equal([5], data.Events[0].Assists);
    }

    [Fact]
    public void StatRows_HighlightTheBestButNotDeaths()
    {
        var rows = StatRow.From(
        [
            new MatchStats { Kills = 3, Deaths = 9, TimeCCingOthers = 75, FirstBloodKill = true },
            new MatchStats { Kills = 7, Deaths = 1 },
        ]);

        var kills = rows.Single(r => r.Name == "Kills");
        Assert.Equal(1, kills.LeaderIndex);
        Assert.Equal(-1, rows.Single(r => r.Name == "Deaths").LeaderIndex);
        Assert.Equal(-1, rows.Single(r => r.Name == "Penta kills").LeaderIndex); // nobody above zero

        var cc = rows.Single(r => r.Name == "Time crowd-controlling others");
        Assert.Equal("1:15", cc.FormatValue(cc.Values[0]));
        var firstBlood = rows.Single(r => r.Name == "First blood");
        Assert.Equal(["✓", ""], firstBlood.Values.Select(firstBlood.FormatValue));
        Assert.Equal("12,345", kills.FormatValue(12345));
    }
}
