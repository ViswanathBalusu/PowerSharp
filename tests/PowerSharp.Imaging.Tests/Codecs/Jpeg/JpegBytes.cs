// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;

namespace PowerSharp.Imaging.Tests.Codecs.Jpeg;

/// <summary>
/// Builds JPEG streams byte by byte for the tests of the marker parser (ITU-T T.81 annex B). The builders write what the standard says
/// and share no code with the implementation under test.
/// </summary>
internal static class JpegBytes
{
    internal const byte Sof0 = 0xC0;

    internal const byte Sof1 = 0xC1;

    internal const byte Sof2 = 0xC2;

    internal static byte[] Soi => [0xFF, 0xD8];

    internal static byte[] Eoi => [0xFF, 0xD9];

    /// <summary>The entropy-coded data that the tests use: byte stuffing and two restart markers inside.</summary>
    internal static byte[] Entropy => [0x12, 0xFF, 0x00, 0x34, 0xFF, 0xD0, 0x56, 0xFF, 0x00, 0xFF, 0xD1, 0x78];

    internal static byte[] Concat(params byte[][] parts)
    {
        return [.. parts.SelectMany(static part => part)];
    }

    /// <summary>A segment: 0xFF, the marker, the length and the body.</summary>
    internal static byte[] Segment(byte marker, params byte[] body)
    {
        byte[] segment = new byte[4 + body.Length];
        segment[0] = 0xFF;
        segment[1] = marker;
        BinaryPrimitives.WriteUInt16BigEndian(segment.AsSpan(2), (ushort)(body.Length + 2));
        body.CopyTo(segment, 4);
        return segment;
    }

    /// <summary>A segment that declares <paramref name="declaredLength"/> (which counts the length field) but carries <paramref name="body"/>.</summary>
    internal static byte[] SegmentDeclaring(byte marker, int declaredLength, params byte[] body)
    {
        byte[] segment = Segment(marker, body);
        BinaryPrimitives.WriteUInt16BigEndian(segment.AsSpan(2), (ushort)declaredLength);
        return segment;
    }

    internal static byte[] Component(byte id, int horizontal, int vertical, int quantizationTable)
    {
        return [id, (byte)((horizontal << 4) | vertical), (byte)quantizationTable];
    }

    internal static byte[] Sof(byte marker, int precision, int width, int height, params byte[][] components)
    {
        byte[] body = new byte[6 + (3 * components.Length)];
        body[0] = (byte)precision;
        BinaryPrimitives.WriteUInt16BigEndian(body.AsSpan(1), (ushort)height);
        BinaryPrimitives.WriteUInt16BigEndian(body.AsSpan(3), (ushort)width);
        body[5] = (byte)components.Length;
        for (int i = 0; i < components.Length; i++)
        {
            components[i].CopyTo(body, 6 + (3 * i));
        }

        return Segment(marker, body);
    }

    /// <summary>A DQT segment with one table whose zigzag entry k has the value <c>k + first</c> (8 bit) or <c>(k + first) × 300</c> (16 bit).</summary>
    internal static byte[] Dqt(int slot, bool sixteenBit = false, int first = 1)
    {
        return Segment(0xDB, DqtTable(slot, sixteenBit, first));
    }

    internal static byte[] DqtTable(int slot, bool sixteenBit = false, int first = 1)
    {
        List<byte> body = [(byte)(((sixteenBit ? 1 : 0) << 4) | slot)];
        for (int k = 0; k < 64; k++)
        {
            if (sixteenBit)
            {
                body.Add((byte)((k + first) * 300 >> 8));
                body.Add((byte)((k + first) * 300 & 0xFF));
            }
            else
            {
                body.Add((byte)(k + first));
            }
        }

        return [.. body];
    }

    internal static byte[] DhtTable(bool ac, int slot, byte[] counts, byte[] symbols)
    {
        return [(byte)(((ac ? 1 : 0) << 4) | slot), .. counts, .. symbols];
    }

    internal static byte[] Dht(bool ac, int slot, byte[] counts, byte[] symbols)
    {
        return Segment(0xC4, DhtTable(ac, slot, counts, symbols));
    }

    /// <summary>The DC table of annex K.3.1: symbols 0 to 11, codes 00, 010 to 110 and then 1110 to 111111110.</summary>
    internal static byte[] DcCounts { get; } = [0, 1, 5, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0];

    internal static byte[] DcSymbols { get; } = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11];

    /// <summary>A small AC table: two codes of 2 bits and two of 3 bits.</summary>
    internal static byte[] AcCounts { get; } = [0, 2, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    internal static byte[] AcSymbols { get; } = [0x00, 0x01, 0x02, 0x11];

    internal static byte[] DcTable(int slot = 0)
    {
        return Dht(false, slot, DcCounts, DcSymbols);
    }

    internal static byte[] AcTable(int slot = 0)
    {
        return Dht(true, slot, AcCounts, AcSymbols);
    }

    internal static byte[] Dri(int interval)
    {
        return Segment(0xDD, (byte)(interval >> 8), (byte)interval);
    }

    internal static byte[] Dnl(int lines)
    {
        return Segment(0xDC, (byte)(lines >> 8), (byte)lines);
    }

    internal static byte[] App(int number, params byte[] body)
    {
        return Segment((byte)(0xE0 + number), body);
    }

    internal static byte[] Com(string text)
    {
        return Segment(0xFE, Encoding.Latin1.GetBytes(text));
    }

    /// <summary>A scan header for components of the frame, each given as (component id, DC table, AC table).</summary>
    internal static byte[] Sos(int spectralStart, int spectralEnd, int high, int low, params (byte Id, int Dc, int Ac)[] components)
    {
        List<byte> body = [(byte)components.Length];
        foreach ((byte id, int dc, int ac) in components)
        {
            body.Add(id);
            body.Add((byte)((dc << 4) | ac));
        }

        body.Add((byte)spectralStart);
        body.Add((byte)spectralEnd);
        body.Add((byte)((high << 4) | low));
        return Segment(0xDA, [.. body]);
    }

    /// <summary>A sequential scan header for the components, using table 0 for every component.</summary>
    internal static byte[] SequentialSos(params byte[] ids)
    {
        return Sos(0, 63, 0, 0, [.. ids.Select(static id => (id, 0, 0))]);
    }

    /// <summary>A grayscale baseline file of 8 × 8 pixels: SOI, DQT, SOF0, DHT (DC, AC), SOS, <paramref name="entropy"/>, EOI.</summary>
    internal static byte[] BaselineGray(byte[]? entropy = null)
    {
        return Concat(Soi, Dqt(0), Sof(Sof0, 8, 8, 8, Component(1, 1, 1, 0)), DcTable(), AcTable(), SequentialSos(1), entropy ?? Entropy, Eoi);
    }

    /// <summary>A YCbCr baseline file of 33 × 17 pixels with 4:2:0 sampling, in one interleaved scan.</summary>
    internal static byte[] BaselineYCbCr(byte[]? entropy = null)
    {
        return Concat(
            Soi,
            Dqt(0),
            Dqt(1),
            Sof(Sof0, 8, 33, 17, Component(1, 2, 2, 0), Component(2, 1, 1, 1), Component(3, 1, 1, 1)),
            DcTable(0),
            DcTable(1),
            AcTable(0),
            AcTable(1),
            Sos(0, 63, 0, 0, (1, 0, 0), (2, 1, 1), (3, 1, 1)),
            entropy ?? Entropy,
            Eoi);
    }

    /// <summary>A grayscale progressive file with a DC scan, two AC scans and a refinement scan.</summary>
    internal static byte[] ProgressiveGray()
    {
        return Concat(
            Soi,
            Dqt(0),
            Sof(Sof2, 8, 16, 16, Component(1, 1, 1, 0)),
            DcTable(),
            AcTable(),
            Sos(0, 0, 0, 1, (1, 0, 0)),
            [0x11, 0x22],
            Sos(1, 5, 0, 2, (1, 0, 0)),
            [0x33],
            Sos(1, 63, 2, 1, (1, 0, 0)),
            [0x44, 0xFF, 0x00],
            Sos(0, 0, 1, 0, (1, 0, 0)),
            [0x55],
            Eoi);
    }

    /// <summary>The TIFF stream of an Exif segment: IFD0 with orientation, X and Y resolution and resolution unit (each omitted when null).</summary>
    internal static byte[] Tiff(bool bigEndian, int? orientation, (uint Numerator, uint Denominator)? xResolution, (uint Numerator, uint Denominator)? yResolution, int? unit)
    {
        List<(ushort Tag, ushort Type, uint Count, uint Value, bool Rational)> entries = [];
        if (orientation is { } o)
        {
            entries.Add((0x0112, 3, 1, (uint)o, false));
        }

        if (xResolution is not null)
        {
            entries.Add((0x011A, 5, 1, 0, true));
        }

        if (yResolution is not null)
        {
            entries.Add((0x011B, 5, 1, 0, true));
        }

        if (unit is { } u)
        {
            entries.Add((0x0128, 3, 1, (uint)u, false));
        }

        using MemoryStream stream = new();
        void Write16(int value)
        {
            Span<byte> bytes = stackalloc byte[2];
            if (bigEndian)
            {
                BinaryPrimitives.WriteUInt16BigEndian(bytes, (ushort)value);
            }
            else
            {
                BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)value);
            }

            stream.Write(bytes);
        }

        void Write32(uint value)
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

        stream.Write(bigEndian ? "MM"u8 : "II"u8);
        Write16(42);
        Write32(8);
        Write16(entries.Count);
        uint dataOffset = (uint)(8 + 2 + (12 * entries.Count) + 4);
        uint next = dataOffset;
        List<(uint Numerator, uint Denominator)> rationals = [];
        foreach ((ushort tag, ushort type, uint count, uint value, bool rational) in entries)
        {
            Write16(tag);
            Write16(type);
            Write32(count);
            if (rational)
            {
                Write32(next);
                next += 8;
                rationals.Add(tag == 0x011A ? xResolution!.Value : yResolution!.Value);
            }
            else
            {
                // A SHORT value sits at the start of the 4-byte field, in the byte order of the file.
                Write16((int)value);
                Write16(0);
            }
        }

        Write32(0);
        foreach ((uint numerator, uint denominator) in rationals)
        {
            Write32(numerator);
            Write32(denominator);
        }

        return stream.ToArray();
    }

    internal static byte[] ExifSegment(byte[] tiff)
    {
        return App(1, [.. "Exif\0\0"u8, .. tiff]);
    }

    internal static byte[] Jfif(int unit, int xDensity, int yDensity)
    {
        return App(0, [.. "JFIF\0"u8, 1, 2, (byte)unit, (byte)(xDensity >> 8), (byte)xDensity, (byte)(yDensity >> 8), (byte)yDensity, 0, 0]);
    }

    internal static byte[] Adobe(int transform)
    {
        return App(14, [.. "Adobe"u8, 0, 100, 0, 0, 0, 0, (byte)transform]);
    }

    internal static byte[] IccSegment(int sequence, int count, byte[] part)
    {
        return App(2, [.. "ICC_PROFILE\0"u8, (byte)sequence, (byte)count, .. part]);
    }

    internal static byte[] XmpSegment(string packet)
    {
        return App(1, [.. "http://ns.adobe.com/xap/1.0/\0"u8, .. Encoding.UTF8.GetBytes(packet)]);
    }
}
