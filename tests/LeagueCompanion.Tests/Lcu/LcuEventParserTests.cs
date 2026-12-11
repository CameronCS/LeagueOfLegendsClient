using System.Text;
using System.Text.Json;
using LeagueCompanion.Lcu.Events;

namespace LeagueCompanion.Tests.Lcu;

public class LcuEventParserTests
{
    private static ReadOnlyMemory<byte> Utf8(string json) => Encoding.UTF8.GetBytes(json);

    [Fact]
    public void TryParse_EventFrame_ReturnsEvent()
    {
        var json = """[8,"OnJsonApiEvent",{"data":"ChampSelect","eventType":"Update","uri":"/lol-gameflow/v1/gameflow-phase"}]""";

        Assert.True(LcuEventParser.TryParse(Utf8(json), out var evt));
        Assert.Equal("/lol-gameflow/v1/gameflow-phase", evt.Uri);
        Assert.Equal("Update", evt.EventType);
        Assert.Equal("ChampSelect", evt.Data.GetString());
    }

    [Fact]
    public void TryParse_ObjectData_IsUsableAfterSourceBufferChanges()
    {
        var buffer = Encoding.UTF8.GetBytes("""[8,"OnJsonApiEvent",{"data":{"id":42},"eventType":"Create","uri":"/x"}]""");

        Assert.True(LcuEventParser.TryParse(buffer, out var evt));
        Array.Clear(buffer);

        Assert.Equal(42, evt.Data.GetProperty("id").GetInt32());
    }

    [Fact]
    public void TryParse_DeleteWithoutData_HasUndefinedData()
    {
        Assert.True(LcuEventParser.TryParse(Utf8("""[8,"OnJsonApiEvent",{"eventType":"Delete","uri":"/x"}]"""), out var evt));
        Assert.Equal(JsonValueKind.Undefined, evt.Data.ValueKind);
    }

    [Theory]
    [InlineData("")]                                             // subscribe acknowledgement
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""[5,"OnJsonApiEvent"]""")]
    [InlineData("""[8,"OnJsonApiEvent"]""")]                     // missing payload
    [InlineData("""[7,"OnJsonApiEvent",{"uri":"/x"}]""")]        // not an event opcode
    [InlineData("""[8,"OnJsonApiEvent",{"eventType":"Update"}]""")] // missing uri
    [InlineData("""["8","OnJsonApiEvent",{"uri":"/x"}]""")]      // opcode not a number
    public void TryParse_NonEventFrame_ReturnsFalse(string json)
    {
        Assert.False(LcuEventParser.TryParse(Utf8(json), out _));
    }
}
