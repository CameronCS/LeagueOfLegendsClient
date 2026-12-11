using System.Text;
using LeagueCompanion.Lcu.Assets;

namespace LeagueCompanion.Tests.Lcu;

public class PluginAssetsTests
{
    private const string KeyEntry = "plugins/rcp-fe-lol-loot/global/default/assets/loot_item_icons/material_key.png";

    [Theory]
    [InlineData("", 0xEF46DB3751D8E999UL)]
    [InlineData("abc", 0x44BC2CF5AD770999UL)]
    [InlineData(KeyEntry, 0xBFFA0FA1C166353CUL)] // the hash a real loot archive files the key icon under
    public void XxHash64_MatchesReference(string text, ulong expected) =>
        Assert.Equal(expected, XxHash64.Hash(Encoding.UTF8.GetBytes(text)));

    [Fact]
    public void FePath_MapsToThePluginArchiveEntry()
    {
        Assert.True(PluginAssets.TryMap("/fe/lol-loot/assets/loot_item_icons/material_key.png", out var plugin, out var entry));
        Assert.Equal("rcp-fe-lol-loot", plugin);
        Assert.Equal(KeyEntry, entry);
    }

    [Theory]
    [InlineData("/lol-game-data/assets/x.png")]
    [InlineData("/fe/lol-loot")]
    [InlineData("/fe/lol-loot/../../secret")]
    public void OtherPaths_AreNotMapped(string path) => Assert.False(PluginAssets.TryMap(path, out _, out _));

    [Fact]
    public void Archive_ReadsAStoredEntry_AndMissesUnknownOnes()
    {
        var png = new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 1, 2, 3 };
        var path = Path.Combine(Path.GetTempPath(), $"wad-test-{Guid.NewGuid():N}.wad");
        try
        {
            File.WriteAllBytes(path, BuildWad(KeyEntry, png));
            var archive = WadArchive.TryOpen(path);

            Assert.NotNull(archive);
            Assert.Equal(png, archive!.TryRead(KeyEntry.ToUpperInvariant())); // paths are matched lower-cased
            Assert.Null(archive.TryRead("plugins/rcp-fe-lol-loot/global/default/assets/nope.png"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void NotAWad_IsNull()
    {
        var path = Path.Combine(Path.GetTempPath(), $"wad-test-{Guid.NewGuid():N}.wad");
        try
        {
            File.WriteAllBytes(path, new byte[400]);
            Assert.Null(WadArchive.TryOpen(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    // Version 3 layout: "RW" 3.4, 256-byte signature, 8-byte checksum, entry count, 32-byte entries, data.
    private static byte[] BuildWad(string entryPath, byte[] data)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((byte)'R');
        writer.Write((byte)'W');
        writer.Write((byte)3);
        writer.Write((byte)4);
        writer.Write(new byte[256 + 8]);
        writer.Write(1u);
        const uint dataOffset = 272 + 32;
        writer.Write(XxHash64.Hash(Encoding.UTF8.GetBytes(entryPath.ToLowerInvariant())));
        writer.Write(dataOffset);
        writer.Write((uint)data.Length);
        writer.Write((uint)data.Length);
        writer.Write((byte)0); // stored
        writer.Write(new byte[11]);
        writer.Write(data);
        return stream.ToArray();
    }
}
