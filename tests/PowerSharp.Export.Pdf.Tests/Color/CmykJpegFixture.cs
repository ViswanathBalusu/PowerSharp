// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;

namespace PowerSharp.Export.Pdf.Tests.Color;

/// <summary>
/// Builds small JPEG streams byte by byte from ITU-T T.81 annex B and annex K.3.1 for the tests of the CMYK policy. Every 8 x 8 block of a
/// component is constant (only a DC coefficient), and the quantization step of the DC coefficient is 8, so that the decoded sample of a block
/// is exactly the value given here: the block of value v has the DC coefficient 8 (v - 128), which the step 8 quantizes to v - 128.
/// </summary>
internal static class CmykJpegFixture
{
    // Code and length of the DC categories 0 to 8 of the table of annex K.3.1; the AC table has the single code 0 (end of block).
    private static readonly (int Code, int Length)[] s_dcCodes = [(0b00, 2), (0b010, 3), (0b011, 3), (0b100, 3), (0b101, 3), (0b110, 3), (0b1110, 4), (0b11110, 5), (0b111110, 6)];

    internal static byte[] Segment(byte marker, params byte[] body)
    {
        byte[] segment = new byte[4 + body.Length];
        segment[0] = 0xFF;
        segment[1] = marker;
        BinaryPrimitives.WriteUInt16BigEndian(segment.AsSpan(2), (ushort)(body.Length + 2));
        body.CopyTo(segment, 4);
        return segment;
    }

    internal static byte[] Adobe(int transform)
    {
        return Segment(0xEE, [.. "Adobe"u8, 0, 100, 0, 0, 0, 0, (byte)transform]);
    }

    internal static byte[] Jfif()
    {
        return Segment(0xE0, [.. "JFIF\0"u8, 1, 2, 1, 0, 96, 0, 96, 0, 0]);
    }

    internal static byte[] Concat(params byte[][] parts)
    {
        return [.. parts.SelectMany(static part => part)];
    }

    /// <summary>
    /// A baseline JPEG of 8 x 8 blocks in a row, one block for each entry of every channel: SOI, <paramref name="segments"/>, DQT, SOF0, DHT
    /// (DC, AC), SOS with one interleaved scan, EOI. The component identifiers are 1 to the channel count, and a channel is a component.
    /// </summary>
    /// <param name="segments">Marker segments between SOI and DQT, for example the Adobe segment.</param>
    /// <param name="channels">The value (0 to 255) of every block of each component; every channel has the same length.</param>
    internal static byte[] Baseline(byte[][] segments, params int[][] channels)
    {
        int blocks = channels[0].Length;
        byte[] dqt = Segment(0xDB, [0, .. Enumerable.Repeat((byte)8, 64)]);
        byte[] sof = Frame(0xC0, 8, 8 * blocks, 8, channels.Length);
        byte[] dcTable = Segment(0xC4, [0x00, .. new byte[] { 0, 1, 5, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0 }, .. Enumerable.Range(0, 12).Select(static i => (byte)i)]);
        byte[] acTable = Segment(0xC4, [0x10, .. new byte[] { 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, 0x00]);
        List<byte> scan = [(byte)channels.Length];
        for (int component = 0; component < channels.Length; component++)
        {
            scan.Add((byte)(component + 1));
            scan.Add(0x00);
        }

        scan.AddRange([0, 63, 0]);
        return Concat([0xFF, 0xD8], Concat(segments), dqt, sof, dcTable, acTable, Segment(0xDA, [.. scan]), Entropy(channels), [0xFF, 0xD9]);
    }

    /// <summary>A frame header with the given coding process marker, precision and component count (1x1 sampling, quantization table 0).</summary>
    internal static byte[] Frame(byte marker, int precision, int width, int height, int components)
    {
        List<byte> body = [(byte)precision, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, (byte)components];
        for (int component = 0; component < components; component++)
        {
            body.AddRange([(byte)(component + 1), 0x11, 0x00]);
        }

        return Segment(marker, [.. body]);
    }

    /// <summary>
    /// A stream that has the marker segments of a CMYK or YCCK file and a scan header with empty data: for tests that read the segments only.
    /// </summary>
    internal static byte[] HeaderOnly(byte[][] segments, byte frameMarker = 0xC0, int precision = 8, int components = 4)
    {
        return Concat([0xFF, 0xD8], Concat(segments), Frame(frameMarker, precision, 8, 8, components), Segment(0xDA, 1, 1, 0, 0, 63, 0), [0xFF, 0xD9]);
    }

    private static byte[] Entropy(int[][] channels)
    {
        List<byte> bytes = [];
        int accumulator = 0;
        int count = 0;

        void Put(int code, int length)
        {
            for (int bit = length - 1; bit >= 0; bit--)
            {
                accumulator = (accumulator << 1) | ((code >> bit) & 1);
                if (++count == 8)
                {
                    bytes.Add((byte)accumulator);
                    if (accumulator == 0xFF)
                    {
                        bytes.Add(0x00);
                    }

                    accumulator = 0;
                    count = 0;
                }
            }
        }

        int[] previous = new int[channels.Length];
        for (int block = 0; block < channels[0].Length; block++)
        {
            for (int component = 0; component < channels.Length; component++)
            {
                int level = channels[component][block] - 128;
                int difference = level - previous[component];
                previous[component] = level;
                int category = difference == 0 ? 0 : 32 - int.LeadingZeroCount(Math.Abs(difference));
                Put(s_dcCodes[category].Code, s_dcCodes[category].Length);
                if (category > 0)
                {
                    Put(difference > 0 ? difference : difference + (1 << category) - 1, category);
                }

                // End of block: the AC code 0.
                Put(0, 1);
            }
        }

        // Pad the last byte with 1 bits.
        while (count != 0)
        {
            Put(1, 1);
        }

        return [.. bytes];
    }
}
