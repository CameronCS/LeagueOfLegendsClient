using System.Text.Json;
using LeagueCompanion.Core.GameData;
using LeagueCompanion.Core.Lobby;

namespace LeagueCompanion.Tests.Core;

public class ChampionPositionsServiceTests
{
    private static Dictionary<string, JsonElement> Raw(string json) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!;

    [Fact]
    public void Parse_ReadsObjectsAndBareArrays_InOrder()
    {
        var result = ChampionPositionsService.Parse(Raw("""
            {
              "103": { "recommendedPositions": ["MIDDLE"] },
              "64": ["JUNGLE", "TOP"],
              "238": { "recommendedPositions": ["middle", "MIDDLE", "FILL"] }
            }
            """));

        Assert.Equal(new[] { Position.Middle }, result[103]);
        Assert.Equal(new[] { Position.Jungle, Position.Top }, result[64]);
        Assert.Equal(new[] { Position.Middle }, result[238]);
    }

    [Fact]
    public void Parse_SkipsBadKeysAndUnknownShapes()
    {
        var result = ChampionPositionsService.Parse(Raw("""
            { "abc": ["TOP"], "1": { "other": 1 }, "2": "TOP", "3": [] }
            """));

        Assert.Empty(result);
    }
}
