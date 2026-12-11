using System.Buffers.Binary;
using System.Numerics;

namespace LeagueCompanion.Lcu.Assets;

/// <summary>XXH64 (seed 0): how WAD archives key their files, by the hash of the lower-cased path.</summary>
internal static class XxHash64
{
    private const ulong P1 = 11400714785074694791UL;
    private const ulong P2 = 14029467366897019727UL;
    private const ulong P3 = 1609587929392839161UL;
    private const ulong P4 = 9650029242287828579UL;
    private const ulong P5 = 2870177450012600261UL;

    public static ulong Hash(ReadOnlySpan<byte> data)
    {
        var length = data.Length;
        var i = 0;
        ulong h;

        if (length >= 32)
        {
            ulong v1 = unchecked(P1 + P2), v2 = P2, v3 = 0, v4 = unchecked(0 - P1);
            for (; i + 32 <= length; i += 32)
            {
                v1 = Round(v1, BinaryPrimitives.ReadUInt64LittleEndian(data[i..]));
                v2 = Round(v2, BinaryPrimitives.ReadUInt64LittleEndian(data[(i + 8)..]));
                v3 = Round(v3, BinaryPrimitives.ReadUInt64LittleEndian(data[(i + 16)..]));
                v4 = Round(v4, BinaryPrimitives.ReadUInt64LittleEndian(data[(i + 24)..]));
            }
            h = unchecked(BitOperations.RotateLeft(v1, 1) + BitOperations.RotateLeft(v2, 7)
                + BitOperations.RotateLeft(v3, 12) + BitOperations.RotateLeft(v4, 18));
            h = Merge(h, v1);
            h = Merge(h, v2);
            h = Merge(h, v3);
            h = Merge(h, v4);
        }
        else
        {
            h = P5;
        }

        unchecked
        {
            h += (ulong)length;
            for (; i + 8 <= length; i += 8)
            {
                h ^= Round(0, BinaryPrimitives.ReadUInt64LittleEndian(data[i..]));
                h = BitOperations.RotateLeft(h, 27) * P1 + P4;
            }
            if (i + 4 <= length)
            {
                h ^= BinaryPrimitives.ReadUInt32LittleEndian(data[i..]) * P1;
                h = BitOperations.RotateLeft(h, 23) * P2 + P3;
                i += 4;
            }
            for (; i < length; i++)
            {
                h ^= data[i] * P5;
                h = BitOperations.RotateLeft(h, 11) * P1;
            }

            h ^= h >> 33;
            h *= P2;
            h ^= h >> 29;
            h *= P3;
            h ^= h >> 32;
        }
        return h;
    }

    private static ulong Round(ulong acc, ulong input)
    {
        unchecked
        {
            acc += input * P2;
            acc = BitOperations.RotateLeft(acc, 31);
            return acc * P1;
        }
    }

    private static ulong Merge(ulong acc, ulong value)
    {
        unchecked
        {
            acc ^= Round(0, value);
            return acc * P1 + P4;
        }
    }
}
