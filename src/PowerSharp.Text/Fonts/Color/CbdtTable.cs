// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text.Fonts.Color;

/// <summary>
/// Reads PNG pictures from the <c>CBLC</c> and <c>CBDT</c> tables (OpenType 1.9.1, "CBLC — Color Bitmap Location Table" and "CBDT — Color
/// Bitmap Data Table"; FR-LYT-337): the index formats 1 to 5 and the image formats 17 to 19.
/// </summary>
internal static class CbdtTable
{
    /// <summary>The tag <c>CBLC</c>.</summary>
    public const uint LocationTag = 0x43424C43;

    private const int StrikeSize = 48;
    private const int MaxStrikes = 256;

    /// <summary>Gets the picture of a glyph.</summary>
    /// <param name="locations">The <c>CBLC</c> table.</param>
    /// <param name="images">The <c>CBDT</c> table.</param>
    /// <param name="glyphId">The glyph.</param>
    /// <param name="unitsPerEm">The font units per em.</param>
    /// <param name="pixelsPerEm">The resolution that is needed.</param>
    /// <returns>The picture of the best strike that has one, or <see langword="null"/>.</returns>
    public static ColorGlyphBitmap? Read(ReadOnlyMemory<byte> locations, ReadOnlyMemory<byte> images, ushort glyphId, int unitsPerEm, float pixelsPerEm)
    {
        ReadOnlySpan<byte> data = locations.Span;
        var header = new FontDataReader(data);
        _ = header.ReadUInt32();
        int count = (int)Math.Min(header.ReadUInt32(), MaxStrikes);
        if (header.IsFaulted || !header.CanRead((long)count * StrikeSize))
        {
            return null;
        }

        int[] sizes = new int[count];
        for (int i = 0; i < count; i++)
        {
            sizes[i] = data[8 + (i * StrikeSize) + 45];
        }

        foreach (int index in StrikeOrder.Sort(sizes, pixelsPerEm))
        {
            ReadOnlySpan<byte> strike = data.Slice(8 + (index * StrikeSize), StrikeSize);
            if (strike[44] > 0 && strike[45] > 0 && FindImage(data, strike, glyphId, out Location location) && ReadImage(images, location, strike[44], strike[45], unitsPerEm) is { } bitmap)
            {
                return bitmap;
            }
        }

        return null;
    }

    private static bool FindImage(ReadOnlySpan<byte> data, ReadOnlySpan<byte> strike, int glyphId, out Location location)
    {
        location = default;
        var reader = new FontDataReader(strike);
        long array = reader.ReadUInt32();
        _ = reader.ReadUInt32();
        uint count = reader.ReadUInt32();
        if (!FontDataReader.IsRangeValid(data.Length, array, 8L * count))
        {
            return false;
        }

        for (int i = 0; i < count; i++)
        {
            var entry = new FontDataReader(data.Slice((int)(array + (8L * i)), 8));
            int first = entry.ReadUInt16();
            int last = entry.ReadUInt16();
            if (glyphId >= first && glyphId <= last)
            {
                long subtable = array + entry.ReadUInt32();
                return subtable < data.Length && FindInSubtable(data[(int)subtable..], glyphId, glyphId - first, out location);
            }
        }

        return false;
    }

    private static bool FindInSubtable(ReadOnlySpan<byte> table, int glyphId, int index, out Location location)
    {
        location = default;
        var reader = new FontDataReader(table);
        int format = reader.ReadUInt16();
        int imageFormat = reader.ReadUInt16();
        long images = reader.ReadUInt32();
        long start;
        long end;
        Metrics metrics = default;
        switch (format)
        {
            case 1:
                _ = reader.Skip(4L * index);
                start = reader.ReadUInt32();
                end = reader.ReadUInt32();
                break;
            case 3:
                _ = reader.Skip(2L * index);
                start = reader.ReadUInt16();
                end = reader.ReadUInt16();
                break;
            case 2 or 5:
                long size = reader.ReadUInt32();
                metrics = Metrics.Read(ref reader);
                _ = reader.Skip(3);
                if (format == 5 && !TryFindGlyph(ref reader, glyphId, 2, out index))
                {
                    return false;
                }

                start = index * size;
                end = start + size;
                break;
            case 4:
                if (!TryFindGlyph(ref reader, glyphId, 4, out _))
                {
                    return false;
                }

                start = reader.ReadUInt16();
                _ = reader.ReadUInt16();
                end = reader.ReadUInt16();
                break;
            default:
                return false;
        }

        location = new Location(imageFormat, images + start, end - start, metrics);
        return !reader.IsFaulted && end > start;
    }

    // Reads the count and the sorted entries that start with a glyph; leaves the reader behind the glyph.
    private static bool TryFindGlyph(ref FontDataReader reader, int glyphId, int entrySize, out int index)
    {
        index = 0;
        uint count = reader.ReadUInt32();
        int entries = reader.Position;
        if (!reader.CheckCount(count, entrySize))
        {
            return false;
        }

        int low = 0;
        int high = (int)count - 1;
        while (low <= high)
        {
            index = (low + high) >>> 1;
            _ = reader.Seek(entries + ((long)index * entrySize));
            int current = reader.ReadUInt16();
            if (current == glyphId)
            {
                return true;
            }

            (low, high) = current < glyphId ? (index + 1, high) : (low, index - 1);
        }

        return false;
    }

    private static ColorGlyphBitmap? ReadImage(ReadOnlyMemory<byte> images, in Location location, int pixelsPerEmX, int pixelsPerEmY, int unitsPerEm)
    {
        if (!FontDataReader.IsRangeValid(images.Length, location.Offset, location.Length))
        {
            return null;
        }

        ReadOnlyMemory<byte> record = images.Slice((int)location.Offset, (int)location.Length);
        var reader = new FontDataReader(record.Span);
        Metrics metrics = location.Metrics;
        switch (location.ImageFormat)
        {
            case 17:
                metrics = Metrics.Read(ref reader);
                break;
            case 18:
                metrics = Metrics.Read(ref reader);
                _ = reader.Skip(3);
                break;
            case 19:
                break;
            default:
                return null;
        }

        uint length = reader.ReadUInt32();
        if (reader.IsFaulted || length == 0 || !reader.CanRead(length) || metrics.Width == 0 || metrics.Height == 0)
        {
            return null;
        }

        float x = (float)unitsPerEm / pixelsPerEmX;
        float y = (float)unitsPerEm / pixelsPerEmY;
        return new ColorGlyphBitmap(
            ColorGlyphFormats.Cbdt,
            record.Slice(reader.Position, (int)length),
            pixelsPerEmY,
            new PointF(metrics.BearingX * x, (metrics.BearingY - metrics.Height) * y),
            new SizeF(metrics.Width * x, metrics.Height * y));
    }

    // The horizontal metrics of a picture in pixels; the first five bytes are the same in the small and the big form.
    private readonly record struct Metrics(int Height, int Width, int BearingX, int BearingY)
    {
        public static Metrics Read(ref FontDataReader reader)
        {
            var metrics = new Metrics(reader.ReadByte(), reader.ReadByte(), reader.ReadSByte(), reader.ReadSByte());
            _ = reader.ReadByte();
            return metrics;
        }
    }

    private readonly record struct Location(int ImageFormat, long Offset, long Length, Metrics Metrics);
}
