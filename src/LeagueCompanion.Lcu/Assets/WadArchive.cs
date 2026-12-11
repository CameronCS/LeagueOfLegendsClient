using System.IO.Compression;
using System.Text;

namespace LeagueCompanion.Lcu.Assets;

/// <summary>
/// Reads files out of a Riot WAD archive (version 3), e.g. a client plugin's <c>assets.wad</c>. Only stored
/// (type 0) and gzip (type 1) entries are supported; images are stored, which is what this is for.
/// </summary>
internal sealed class WadArchive
{
    private const int HeaderSize = 272; // "RW", version, 256-byte signature, 8-byte checksum, entry count
    private const int EntrySize = 32;

    private readonly string _path;
    private readonly Dictionary<ulong, Entry> _entries;

    private WadArchive(string path, Dictionary<ulong, Entry> entries)
    {
        _path = path;
        _entries = entries;
    }

    private readonly record struct Entry(uint Offset, uint StoredSize, uint Size, byte Type);

    /// <summary>Reads the table of contents; null if the file is missing or isn't a WAD this understands.</summary>
    public static WadArchive? TryOpen(string path)
    {
        try
        {
            using var file = OpenShared(path);
            using var reader = new BinaryReader(file);
            if (file.Length < HeaderSize || reader.ReadByte() != 'R' || reader.ReadByte() != 'W' || reader.ReadByte() != 3)
                return null;

            file.Position = HeaderSize - 4;
            var count = reader.ReadUInt32();
            if (count > 1_000_000 || HeaderSize + (long)count * EntrySize > file.Length)
                return null;

            var entries = new Dictionary<ulong, Entry>((int)count);
            for (var i = 0; i < count; i++)
            {
                var hash = reader.ReadUInt64();
                var offset = reader.ReadUInt32();
                var stored = reader.ReadUInt32();
                var size = reader.ReadUInt32();
                var type = (byte)(reader.ReadByte() & 0x0F);
                reader.ReadBytes(11); // subchunk count, flags, checksum
                entries[hash] = new Entry(offset, stored, size, type);
            }
            return new WadArchive(path, entries);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EndOfStreamException)
        {
            return null;
        }
    }

    /// <summary>A file's bytes by its path inside the archive (any case); null if it's not there or can't be read.</summary>
    public byte[]? TryRead(string pathInArchive)
    {
        var hash = XxHash64.Hash(Encoding.UTF8.GetBytes(pathInArchive.ToLowerInvariant()));
        if (!_entries.TryGetValue(hash, out var entry))
            return null;

        try
        {
            using var file = OpenShared(_path);
            file.Position = entry.Offset;
            var stored = new byte[entry.StoredSize];
            file.ReadExactly(stored);
            return entry.Type switch
            {
                0 => stored,
                1 => Gunzip(stored),
                _ => null, // zstd and friends: not needed for images
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    // The client keeps its files open; read alongside it.
    private static FileStream OpenShared(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    private static byte[] Gunzip(byte[] data)
    {
        using var input = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
        using var output = new MemoryStream();
        input.CopyTo(output);
        return output.ToArray();
    }
}
