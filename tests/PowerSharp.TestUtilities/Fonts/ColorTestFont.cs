// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;

namespace PowerSharp.Testing.Fonts;

/// <summary>
/// A tiny TrueType font for color glyphs, made byte by byte: 1000 units per em, every advance 1000, ascender 1000, descender 0. Outlines:
/// glyph 1 is the square from 0, 0 to 1000, 1000, glyph 2 its left half, glyph 3 its lower half; glyphs 0 and 4 are empty and glyphs 5 to 7 are
/// that square again. Characters: A is glyph 1; U+1F600 to U+1F603 are glyphs 4 to 7. The color tables are given by the tests.
/// </summary>
public static class ColorTestFont
{
    /// <summary>The number of glyphs.</summary>
    public const int GlyphCount = 8;

    /// <summary>The palette: 0 red, 1 green, 2 blue, 3 white with half alpha (128 of 255).</summary>
    public static byte[] Palette { get; } = [0, 0, 0, 4, 0, 1, 0, 4, 0, 0, 0, 14, 0, 0, /* BGRA */ 0, 0, 255, 255, 0, 255, 0, 255, 255, 0, 0, 255, 255, 255, 255, 128];

    /// <summary>Builds the font with more tables.</summary>
    /// <param name="tables">The tags and the data of the tables.</param>
    /// <returns>The font.</returns>
    public static byte[] Create(params (string Tag, byte[] Data)[] tables)
    {
        byte[][] glyphs = [[], Box(0, 0, 1000, 1000), Box(0, 0, 500, 1000), Box(0, 0, 1000, 500), [], Box(0, 0, 1000, 1000), Box(0, 0, 1000, 1000), Box(0, 0, 1000, 1000)];
        byte[] loca = U16(0);
        int length = 0;
        foreach (byte[] glyph in glyphs)
        {
            length += glyph.Length;
            loca = [.. loca, .. U16(length / 2)];
        }

        byte[] metrics = [];
        for (int i = 0; i < GlyphCount; i++)
        {
            metrics = [.. metrics, .. U16(1000, 0)];
        }

        (string, byte[])[] all =
        [
            ("head", [.. U16(1, 0), .. U32(0x00010000, 0, 0x5F0F3CF5), .. U16(0, 1000), .. U32(0, 0, 0, 0), .. U16(0, 0, 1000, 1000, 0, 8, 2, 0, 0)]),
            ("maxp", [.. U32(0x00010000), .. U16(GlyphCount, 4, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0)]),
            ("hhea", [.. U16(1, 0, 1000, 0, 0, 1000, 0, 0, 1000, 1, 0, 0, 0, 0, 0, 0, 0, GlyphCount)]),
            ("hmtx", metrics),
            ("cmap", [.. U16(0, 1, 3, 10), .. U32(12), .. U16(12, 0), .. U32(64, 0, 4, 0x31, 0x31, 5, 0x41, 0x41, 1, 0x20E3, 0x20E3, 4, 0x1F600, 0x1F603, 4)]),
            ("name", Names()),
            ("loca", loca),
            ("glyf", [.. glyphs.SelectMany(static glyph => glyph)]),
            .. tables,
        ];
        return Sfnt(all);
    }

    /// <summary>Joins the big-endian 16-bit values.</summary>
    public static byte[] U16(params int[] values)
    {
        byte[] bytes = new byte[values.Length * 2];
        for (int i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(i * 2), unchecked((ushort)values[i]));
        }

        return bytes;
    }

    /// <summary>Joins the big-endian 32-bit values.</summary>
    public static byte[] U32(params long[] values)
    {
        byte[] bytes = new byte[values.Length * 4];
        for (int i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(i * 4), unchecked((uint)values[i]));
        }

        return bytes;
    }

    /// <summary>A big-endian 24-bit value.</summary>
    public static byte[] U24(int value)
    {
        return [(byte)(value >> 16), (byte)(value >> 8), (byte)value];
    }

    /// <summary>A <c>COLR</c> table of version 0; the glyphs are in ascending order.</summary>
    public static byte[] ColrV0(params (int Glyph, (int Glyph, int Color)[] Layers)[] glyphs)
    {
        byte[] records = [];
        byte[] layers = [];
        foreach ((int glyph, (int Glyph, int Color)[] own) in glyphs)
        {
            records = [.. records, .. U16(glyph, layers.Length / 4, own.Length)];
            foreach ((int layer, int color) in own)
            {
                layers = [.. layers, .. U16(layer, color)];
            }
        }

        return [.. U16(0, glyphs.Length), .. U32(14, 14 + records.Length), .. U16(layers.Length / 4), .. records, .. layers];
    }

    /// <summary>A <c>COLR</c> table of version 1. The paints come from the methods below, which put the child paints behind their parents.</summary>
    /// <param name="glyphs">The glyphs in ascending order with their paints.</param>
    /// <param name="layers">The layer list.</param>
    /// <param name="clips">The clip boxes: glyph, xMin, yMin, xMax, yMax.</param>
    /// <param name="variations">An item variation store.</param>
    public static byte[] ColrV1((int Glyph, byte[] Paint)[] glyphs, byte[][]? layers = null, int[][]? clips = null, byte[]? variations = null)
    {
        byte[] baseGlyphs = OffsetList(glyphs.Select(static glyph => glyph.Paint).ToArray(), glyphs.Select(static glyph => U16(glyph.Glyph)).ToArray());
        byte[] layerList = layers is null ? [] : OffsetList(layers, layers.Select(static _ => Array.Empty<byte>()).ToArray());
        byte[] clipList = [];
        if (clips is not null)
        {
            clipList = [1, .. U32(clips.Length)];
            for (int i = 0; i < clips.Length; i++)
            {
                clipList = [.. clipList, .. U16(clips[i][0], clips[i][0]), .. U24(5 + (7 * clips.Length) + (9 * i))];
            }

            foreach (int[] clip in clips)
            {
                clipList = [.. clipList, 1, .. U16(clip[1..])];
            }
        }

        int layerOffset = 34 + baseGlyphs.Length;
        int clipOffset = layerOffset + layerList.Length;
        int storeOffset = clipOffset + clipList.Length;
        return
        [
            .. U16(1, 0), .. U32(0, 0), .. U16(0),
            .. U32(34, layers is null ? 0 : layerOffset, clips is null ? 0 : clipOffset, 0, variations is null ? 0 : storeOffset),
            .. baseGlyphs, .. layerList, .. clipList, .. variations ?? [],
        ];
    }

    /// <summary>PaintColrLayers.</summary>
    public static byte[] Layers(int count, int first)
    {
        return [1, (byte)count, .. U32(first)];
    }

    /// <summary>PaintSolid.</summary>
    public static byte[] Solid(int color, double alpha = 1)
    {
        return [2, .. U16(color, F2Dot14(alpha))];
    }

    /// <summary>PaintLinearGradient, PaintRadialGradient or PaintSweepGradient (format 4, 6 or 8).</summary>
    public static byte[] Gradient(int format, int[] fields, int extend, params (double Offset, int Color)[] stops)
    {
        byte[] line = [(byte)extend, .. U16(stops.Length)];
        foreach ((double offset, int color) in stops)
        {
            line = [.. line, .. U16(F2Dot14(offset), color, F2Dot14(1))];
        }

        return [(byte)format, .. U24(4 + (2 * fields.Length)), .. U16(fields), .. line];
    }

    /// <summary>PaintGlyph.</summary>
    public static byte[] Glyph(int glyph, byte[] child)
    {
        return [10, .. U24(6), .. U16(glyph), .. child];
    }

    /// <summary>PaintColrGlyph.</summary>
    public static byte[] ColrGlyph(int glyph)
    {
        return [11, .. U16(glyph)];
    }

    /// <summary>A transform paint of format 14 to 31 with 16-bit fields.</summary>
    public static byte[] Transform(int format, int[] fields, byte[] child)
    {
        return [(byte)format, .. U24(4 + (2 * fields.Length)), .. U16(fields), .. child];
    }

    /// <summary>PaintTransform: xx, yx, xy, yy, dx, dy.</summary>
    public static byte[] Affine(double[] matrix, byte[] child)
    {
        return [12, .. U24(7 + 24), .. U24(7), .. U32(matrix.Select(static value => (long)(value * 65536)).ToArray()), .. child];
    }

    /// <summary>PaintComposite.</summary>
    public static byte[] Composite(byte[] source, int mode, byte[] backdrop)
    {
        return [32, .. U24(8), (byte)mode, .. U24(8 + source.Length), .. source, .. backdrop];
    }

    /// <summary>Converts to 2.14 fixed point.</summary>
    public static int F2Dot14(double value)
    {
        return (int)Math.Round(value * 16384);
    }

    private static byte[] OffsetList(byte[][] items, byte[][] prefixes)
    {
        int offset = 4 + prefixes.Sum(static prefix => prefix.Length + 4);
        byte[] list = U32(items.Length);
        for (int i = 0; i < items.Length; i++)
        {
            list = [.. list, .. prefixes[i], .. U32(offset)];
            offset += items[i].Length;
        }

        return [.. list, .. items.SelectMany(static item => item)];
    }

    // A clockwise rectangle in 34 bytes: one contour of four points on the curve.
    private static byte[] Box(int left, int bottom, int right, int top)
    {
        return
        [
            .. U16(1, left, bottom, right, top, 3, 0), 1, 1, 1, 1,
            .. U16(left, 0, right - left, 0), .. U16(bottom, top - bottom, 0, bottom - top),
        ];
    }

    private static byte[] Names()
    {
        const string Family = "Color Test";
        byte[] value = System.Text.Encoding.BigEndianUnicode.GetBytes(Family);
        return [.. U16(0, 2, 30), .. U16(3, 1, 0x409, 1, value.Length, 0), .. U16(3, 1, 0x409, 4, value.Length, 0), .. value];
    }

    private static byte[] Sfnt((string Tag, byte[] Data)[] tables)
    {
        Array.Sort(tables, static (left, right) => string.CompareOrdinal(left.Tag, right.Tag));
        int power = System.Numerics.BitOperations.Log2((uint)tables.Length);
        byte[] directory = [.. U32(0x00010000), .. U16(tables.Length, 16 << power, power, (tables.Length * 16) - (16 << power))];
        List<byte> body = [];
        int head = 0;
        foreach ((string tag, byte[] data) in tables)
        {
            int offset = 12 + (16 * tables.Length) + body.Count;
            head = tag == "head" ? offset : head;
            directory = [.. directory, .. System.Text.Encoding.ASCII.GetBytes(tag), .. U32(Checksum(data), offset, data.Length)];
            body.AddRange(data);
            body.AddRange(new byte[(4 - (data.Length % 4)) % 4]);
        }

        byte[] font = [.. directory, .. body];
        BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(head + 8), unchecked(0xB1B0AFBA - Checksum(font)));
        return font;
    }

    private static uint Checksum(byte[] data)
    {
        uint sum = 0;
        for (int i = 0; i < data.Length; i++)
        {
            sum = unchecked(sum + ((uint)data[i] << (24 - (8 * (i % 4)))));
        }

        return sum;
    }
}
