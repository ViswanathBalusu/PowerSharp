// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace PowerSharp.Imaging.Tests.Codecs.Png;

/// <summary>
/// Builds the colour, metadata and animation chunks of PNG 3rd Edition for the tests, and takes a file apart into its chunks. The chunks
/// are written byte by byte from the specification, so that the tests share no code with the decoder or the encoder.
/// </summary>
internal static class PngTestChunks
{
    private const int HeaderEnd = 8 + 25;

    /// <summary>Inserts chunks directly after IHDR.</summary>
    internal static byte[] InsertAfterHeader(byte[] file, params byte[][] chunks)
    {
        return [.. file.AsSpan(0, HeaderEnd), .. chunks.SelectMany(static chunk => chunk), .. file.AsSpan(HeaderEnd)];
    }

    /// <summary>Splits a file into its chunks: the type and the data of each (the CRC is not kept).</summary>
    internal static List<(string Type, byte[] Data)> Parse(byte[] file)
    {
        List<(string, byte[])> chunks = [];
        int offset = 8;
        while (offset + 12 <= file.Length)
        {
            int length = (int)BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(offset));
            string type = Encoding.ASCII.GetString(file, offset + 4, 4);
            chunks.Add((type, file.AsSpan(offset + 8, length).ToArray()));
            offset += 12 + length;
        }

        return chunks;
    }

    internal static byte[] U32(uint value)
    {
        byte[] data = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(data, value);
        return data;
    }

    internal static byte[] Zlib(ReadOnlySpan<byte> data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return output.ToArray();
    }

    internal static byte[] Gama(uint value)
    {
        return PngBytes.Chunk("gAMA", U32(value));
    }

    internal static byte[] Srgb(byte intent = 0)
    {
        return PngBytes.Chunk("sRGB", [intent]);
    }

    internal static byte[] Phys(uint x, uint y, byte unit)
    {
        return PngBytes.Chunk("pHYs", [.. U32(x), .. U32(y), unit]);
    }

    internal static byte[] Cicp(byte primaries, byte transfer, byte matrix = 0, byte range = 1)
    {
        return PngBytes.Chunk("cICP", [primaries, transfer, matrix, range]);
    }

    /// <summary>mDCV with the primaries zeroed; luminance in cd/m2.</summary>
    internal static byte[] Mdcv(double maxLuminance, double minLuminance)
    {
        return PngBytes.Chunk("mDCV", [.. new byte[16], .. U32((uint)(maxLuminance * 10_000)), .. U32((uint)(minLuminance * 10_000))]);
    }

    internal static byte[] Clli(double maxContentLight, double maxFrameAverage)
    {
        return PngBytes.Chunk("cLLI", [.. U32((uint)(maxContentLight * 10_000)), .. U32((uint)(maxFrameAverage * 10_000))]);
    }

    /// <summary>A minimal ICC profile: the 128-byte header with its size, the colour space and the signature "acsp", then zeros.</summary>
    internal static byte[] Profile(string space = "RGB ", int length = 160)
    {
        byte[] profile = new byte[length];
        BinaryPrimitives.WriteUInt32BigEndian(profile, (uint)length);
        Encoding.ASCII.GetBytes(space, profile.AsSpan(16, 4));
        profile[8] = 4;
        Encoding.ASCII.GetBytes("acsp", profile.AsSpan(36, 4));
        return profile;
    }

    internal static byte[] Iccp(byte[] profile, string name = "test")
    {
        return PngBytes.Chunk("iCCP", [.. Encoding.Latin1.GetBytes(name), 0, 0, .. Zlib(profile)]);
    }

    internal static byte[] Text(string keyword, string text)
    {
        return PngBytes.Chunk("tEXt", [.. Encoding.Latin1.GetBytes(keyword), 0, .. Encoding.Latin1.GetBytes(text)]);
    }

    internal static byte[] Ztxt(string keyword, byte[] text)
    {
        return PngBytes.Chunk("zTXt", [.. Encoding.Latin1.GetBytes(keyword), 0, 0, .. Zlib(text)]);
    }

    internal static byte[] Itxt(string keyword, string language, string translated, string text, bool compressed)
    {
        byte[] body = Encoding.UTF8.GetBytes(text);
        return PngBytes.Chunk(
            "iTXt",
            [
                .. Encoding.UTF8.GetBytes(keyword),
                0,
                compressed ? (byte)1 : (byte)0,
                0,
                .. Encoding.ASCII.GetBytes(language),
                0,
                .. Encoding.UTF8.GetBytes(translated),
                0,
                .. (compressed ? Zlib(body) : body),
            ]);
    }

    /// <summary>An eXIf chunk with one IFD holding the entries (tag, type, count 1, value), big- or little-endian.</summary>
    internal static byte[] Exif(bool bigEndian, params (ushort Tag, ushort Type, uint Value)[] entries)
    {
        using var stream = new MemoryStream();
        void Put16(ushort value)
        {
            Span<byte> bytes = stackalloc byte[2];
            if (bigEndian)
            {
                BinaryPrimitives.WriteUInt16BigEndian(bytes, value);
            }
            else
            {
                BinaryPrimitives.WriteUInt16LittleEndian(bytes, value);
            }

            stream.Write(bytes);
        }

        void Put32(uint value)
        {
            Span<byte> bytes = stackalloc byte[4];
            if (bigEndian)
            {
                BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
            }
            else
            {
                BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
            }

            stream.Write(bytes);
        }

        stream.Write(Encoding.ASCII.GetBytes(bigEndian ? "MM" : "II"));
        Put16(42);
        Put32(8);
        Put16((ushort)entries.Length);
        long rational = 8 + 2 + (entries.Length * 12) + 4;
        List<(uint Numerator, uint Denominator)> rationals = [];
        foreach ((ushort tag, ushort type, uint value) in entries)
        {
            Put16(tag);
            Put16(type);
            Put32(1);
            if (type == 5)
            {
                // A rational does not fit the value field: it goes after the IFD.
                Put32((uint)(rational + (rationals.Count * 8)));
                rationals.Add((value, 1));
            }
            else if (type == 3)
            {
                Put16((ushort)value);
                Put16(0);
            }
            else
            {
                Put32(value);
            }
        }

        Put32(0);
        foreach ((uint numerator, uint denominator) in rationals)
        {
            Put32(numerator);
            Put32(denominator);
        }

        return PngBytes.Chunk("eXIf", stream.ToArray());
    }

    internal static byte[] Actl(uint frames, uint plays)
    {
        return PngBytes.Chunk("acTL", [.. U32(frames), .. U32(plays)]);
    }

    internal static byte[] Fctl(uint sequence, uint width, uint height, uint x, uint y, ushort delayNumerator, ushort delayDenominator, byte dispose, byte blend)
    {
        byte[] data = new byte[26];
        BinaryPrimitives.WriteUInt32BigEndian(data, sequence);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(4), width);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(8), height);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(12), x);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(16), y);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(20), delayNumerator);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(22), delayDenominator);
        data[24] = dispose;
        data[25] = blend;
        return PngBytes.Chunk("fcTL", data);
    }

    internal static byte[] Fdat(uint sequence, byte[] compressed)
    {
        return PngBytes.Chunk("fdAT", [.. U32(sequence), .. compressed]);
    }
}
