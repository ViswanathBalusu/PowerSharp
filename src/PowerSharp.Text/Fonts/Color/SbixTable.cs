// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text.Fonts.Color;

/// <summary>Reads pictures from an <c>sbix</c> table (OpenType 1.9.1, "sbix — Standard Bitmap Graphics Table"; FR-LYT-337).</summary>
internal static class SbixTable
{
    private const uint Png = 0x706E6720;
    private const uint Jpeg = 0x6A706720;
    private const uint Tiff = 0x74696666;
    private const uint Duplicate = 0x64757065;

    // A strike per size: fonts have about ten.
    private const int MaxStrikes = 256;

    /// <summary>Gets the picture of a glyph.</summary>
    /// <param name="table">The table.</param>
    /// <param name="glyphId">The glyph.</param>
    /// <param name="glyphCount">The number of glyphs of the face.</param>
    /// <param name="unitsPerEm">The font units per em.</param>
    /// <param name="pixelsPerEm">The resolution that is needed.</param>
    /// <returns>The picture of the best strike that has one, or <see langword="null"/>.</returns>
    public static ColorGlyphBitmap? Read(ReadOnlyMemory<byte> table, ushort glyphId, int glyphCount, int unitsPerEm, float pixelsPerEm)
    {
        var header = new FontDataReader(table.Span);
        _ = header.Skip(4);
        int count = (int)Math.Min(header.ReadUInt32(), MaxStrikes);
        if (header.IsFaulted || !header.CanRead(4L * count))
        {
            return null;
        }

        uint[] offsets = new uint[count];
        int[] sizes = new int[count];
        for (int i = 0; i < count; i++)
        {
            offsets[i] = header.ReadUInt32();
            sizes[i] = FontDataReader.IsRangeValid(table.Length, offsets[i], 4) ? new FontDataReader(table.Span[(int)offsets[i]..]).ReadUInt16() : 0;
        }

        foreach (int index in StrikeOrder.Sort(sizes, pixelsPerEm))
        {
            if (sizes[index] > 0 && ReadGlyph(table[(int)offsets[index]..], glyphId, glyphCount, unitsPerEm, sizes[index], isDuplicate: false) is { } bitmap)
            {
                return bitmap;
            }
        }

        return null;
    }

    private static ColorGlyphBitmap? ReadGlyph(ReadOnlyMemory<byte> strike, int glyphId, int glyphCount, int unitsPerEm, int size, bool isDuplicate)
    {
        var reader = new FontDataReader(strike.Span);
        if (glyphId >= glyphCount || !reader.Skip(4 + (4L * glyphId)))
        {
            return null;
        }

        uint start = reader.ReadUInt32();
        uint end = reader.ReadUInt32();
        if (reader.IsFaulted || end <= start || end - start <= 8 || !FontDataReader.IsRangeValid(strike.Length, start, end - start))
        {
            return null;
        }

        ReadOnlyMemory<byte> data = strike[(int)start..(int)end];
        var glyph = new FontDataReader(data.Span);
        int x = glyph.ReadInt16();
        int y = glyph.ReadInt16();
        uint type = glyph.ReadTag();
        if (type == Duplicate)
        {
            // One step only, so that glyphs cannot refer to each other forever.
            int other = glyph.ReadUInt16();
            return isDuplicate || glyph.IsFaulted ? null : ReadGlyph(strike, other, glyphCount, unitsPerEm, size, isDuplicate: true);
        }

        float scale = (float)unitsPerEm / size;
        return type is Png or Jpeg or Tiff
            ? new ColorGlyphBitmap(ColorGlyphFormats.Sbix, data[8..], size, new PointF(x * scale, y * scale), null)
            : null;
    }
}
