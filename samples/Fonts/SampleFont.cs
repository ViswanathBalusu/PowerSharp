// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;

namespace PowerSharp.Samples.Fonts;

/// <summary>
/// Writes a small TrueType font for the font samples, which PowerSharp does not ship one for: the characters U+0020 to U+007E, each half as wide as the font size and drawn as a box. Your application
/// reads the file of a font that it may use instead.
/// </summary>
internal static class SampleFont
{
    private const int First = 0x20;
    private const int Last = 0x7E;
    private const int Glyphs = Last - First + 2;

    /// <summary>Makes the font file.</summary>
    /// <param name="family">The name of the family.</param>
    /// <returns>The bytes of the file.</returns>
    public static byte[] Create(string family)
    {
        byte[] metrics = new byte[Glyphs * 4];
        for (int i = 0; i < Glyphs; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(metrics.AsSpan(i * 4), 500);
        }

        (byte[] outlines, byte[] places) = Outlines();
        (string Tag, byte[] Data)[] tables =
        [
            ("OS/2", Words([4, 500, 400, 5, 0, .. new int[11], 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x40, First, Last, 800, -200, 0, 800, 200, 0, 0, 0, 0, 500, 700, 0, 0x20, 0])),
            ("cmap", Words([0, 1, 3, 1, 0, 12, 4, 32, 0, 4, 0, 0, 0, Last, 0xFFFF, 0, First, 0xFFFF, 1 - First, 1, 0, 0])),
            ("glyf", outlines),
            ("head", Words([1, 0, 1, 0, 0, 0, 0x5F0F, 0x3CF5, 0, 1000, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 450, 700, 0, 8, 2, 0, 0])),
            ("hhea", Words([1, 0, 800, -200, 0, 500, 0, 0, 500, 1, 0, 0, 0, 0, 0, 0, 0, Glyphs])),
            ("hmtx", metrics),
            ("loca", places),
            ("maxp", Words([1, 0, Glyphs, 4, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0])),
            ("name", Name(family)),
            ("post", Words([3, .. new int[15]])),
        ];
        var directory = new List<byte>(Words([1, 0, tables.Length, 0, 0, 0]));
        var body = new List<byte>();
        foreach ((string tag, byte[] data) in tables)
        {
            byte[] record = new byte[16];
            _ = Encoding.ASCII.GetBytes(tag, record);
            BinaryPrimitives.WriteInt32BigEndian(record.AsSpan(8), 12 + (16 * tables.Length) + body.Count);
            BinaryPrimitives.WriteInt32BigEndian(record.AsSpan(12), data.Length);
            directory.AddRange(record);
            body.AddRange(data);
            body.AddRange(new byte[-body.Count & 3]);
        }

        return [.. directory, .. body];
    }

    // One box for each character but the space, 300 to 700 units high.
    private static (byte[] Outlines, byte[] Places) Outlines()
    {
        var outlines = new List<byte>();
        var places = new List<int> { 0 };
        for (int glyph = 0; glyph < Glyphs; glyph++)
        {
            if (glyph != 1)
            {
                int height = 300 + (glyph % 5 * 100);
                outlines.AddRange(Words([1, 50, 0, 450, height, 3, 0, 0x0101, 0x0101, 50, 0, 400, 0, 0, height, 0, -height]));
            }

            places.Add(outlines.Count / 2);
        }

        return ([.. outlines], Words([.. places]));
    }

    private static byte[] Name(string family)
    {
        byte[] text = Encoding.BigEndianUnicode.GetBytes(family);
        byte[] style = Encoding.BigEndianUnicode.GetBytes("Regular");
        return [.. Words([0, 2, 30, 3, 1, 0x409, 1, text.Length, 0, 3, 1, 0x409, 2, style.Length, text.Length]), .. text, .. style];
    }

    private static byte[] Words(int[] values)
    {
        byte[] bytes = new byte[values.Length * 2];
        for (int i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(i * 2), unchecked((ushort)values[i]));
        }

        return bytes;
    }
}
