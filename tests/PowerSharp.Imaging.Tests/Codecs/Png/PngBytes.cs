// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;

namespace PowerSharp.Imaging.Tests.Codecs.Png;

/// <summary>
/// Builds PNG files byte by byte for the tests of the chunk reader. The CRC is computed bit by bit from the definition in PNG annex D,
/// so that it does not share code with the implementation under test.
/// </summary>
internal static class PngBytes
{
    internal static byte[] Signature { get; } = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>The CRC-32 of the bytes, bit by bit.</summary>
    internal static uint ReferenceCrc(ReadOnlySpan<byte> bytes)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte value in bytes)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
            }
        }

        return ~crc;
    }

    /// <summary>A chunk with the length of its data, the type, the data and a correct CRC (or one that is wrong in the lowest bit).</summary>
    internal static byte[] Chunk(string type, ReadOnlySpan<byte> data, bool badCrc = false)
    {
        byte[] chunk = new byte[12 + data.Length];
        BinaryPrimitives.WriteUInt32BigEndian(chunk, (uint)data.Length);
        Encoding.ASCII.GetBytes(type, chunk.AsSpan(4, 4));
        data.CopyTo(chunk.AsSpan(8));
        uint crc = ReferenceCrc(chunk.AsSpan(4, 4 + data.Length));
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(8 + data.Length), badCrc ? crc ^ 1 : crc);
        return chunk;
    }

    /// <summary>A chunk that declares <paramref name="declaredLength"/> bytes of data but carries <paramref name="data"/>, with no CRC.</summary>
    internal static byte[] ChunkDeclaring(uint declaredLength, string type, ReadOnlySpan<byte> data)
    {
        byte[] chunk = new byte[8 + data.Length];
        BinaryPrimitives.WriteUInt32BigEndian(chunk, declaredLength);
        Encoding.ASCII.GetBytes(type, chunk.AsSpan(4, 4));
        data.CopyTo(chunk.AsSpan(8));
        return chunk;
    }

    internal static byte[] IhdrData(uint width, uint height, byte depth, byte colorType, byte compression = 0, byte filter = 0, byte interlace = 0)
    {
        byte[] data = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(data, width);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(4), height);
        data[8] = depth;
        data[9] = colorType;
        data[10] = compression;
        data[11] = filter;
        data[12] = interlace;
        return data;
    }

    internal static byte[] Ihdr(uint width, uint height, byte depth, byte colorType, byte interlace = 0, bool badCrc = false)
    {
        return Chunk("IHDR", IhdrData(width, height, depth, colorType, interlace: interlace), badCrc);
    }

    internal static byte[] Idat(int length = 4, bool badCrc = false)
    {
        byte[] data = new byte[length];
        for (int index = 0; index < length; index++)
        {
            data[index] = (byte)(index + 1);
        }

        return Chunk("IDAT", data, badCrc);
    }

    internal static byte[] Iend(bool badCrc = false)
    {
        return Chunk("IEND", [], badCrc);
    }

    internal static byte[] Plte(int entries, bool badCrc = false)
    {
        byte[] data = new byte[entries * 3];
        for (int index = 0; index < data.Length; index++)
        {
            data[index] = (byte)(index * 7);
        }

        return Chunk("PLTE", data, badCrc);
    }

    internal static byte[] Trns(params byte[] data)
    {
        return Chunk("tRNS", data);
    }

    /// <summary>The signature followed by the chunks.</summary>
    internal static byte[] File(params byte[][] parts)
    {
        return [.. Signature, .. parts.SelectMany(static part => part)];
    }
}
