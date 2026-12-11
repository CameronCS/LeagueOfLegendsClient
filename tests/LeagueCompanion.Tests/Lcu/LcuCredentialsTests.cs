using LeagueCompanion.Lcu.Connection;

namespace LeagueCompanion.Tests.Lcu;

public class LcuCredentialsTests
{
    [Fact]
    public void TryParse_ValidLockfile_ReturnsCredentials()
    {
        var ok = LcuCredentials.TryParse("LeagueClient:12345:54321:s3cr3t-Pa_ss:https", out var credentials);

        Assert.True(ok);
        Assert.Equal(new LcuCredentials(12345, 54321, "s3cr3t-Pa_ss", "https"), credentials);
    }

    [Fact]
    public void TryParse_TrailingWhitespace_IsIgnored()
    {
        Assert.True(LcuCredentials.TryParse("LeagueClient:1:2:pw:https\r\n", out var credentials));
        Assert.Equal("https", credentials.Protocol);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("LeagueClient:1:2:pw")]              // too few parts
    [InlineData("LeagueClient:1:2:pw:https:extra")]  // too many parts
    [InlineData("LeagueClient:abc:2:pw:https")]      // pid not a number
    [InlineData("LeagueClient:1:0:pw:https")]        // port out of range
    [InlineData("LeagueClient:1:70000:pw:https")]    // port out of range
    [InlineData("LeagueClient:1:2::https")]          // empty password
    public void TryParse_InvalidLockfile_ReturnsFalse(string? contents)
    {
        Assert.False(LcuCredentials.TryParse(contents, out _));
    }

    [Fact]
    public void ToString_DoesNotContainPassword()
    {
        var credentials = new LcuCredentials(1, 2, "hunter2", "https");

        Assert.DoesNotContain("hunter2", credentials.ToString());
    }
}
