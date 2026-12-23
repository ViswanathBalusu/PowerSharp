// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;

namespace PowerSharp.Formats.Ppt.Pictures;

/// <summary>
/// Reads the 8 × 8 bitmap of a pattern fill into a mask of the kind that the preset patterns have: rows from the top in the highest byte, the
/// left cell in the highest bit, a set bit for the foreground (SR-PPT-051). PowerPoint draws the light cells of the bitmap in the fill color and
/// the dark ones in the back color.
/// </summary>
internal static class PatternBitmap
{
    /// <summary>The most bytes that such a bitmap may have; a greater one is a picture.</summary>
    internal const int MaxBytes = 4096;

    private const int Cells = 8;
    private const int MaxRowBytes = 1 + (Cells * 8);

    /// <summary>Reads the mask of a PNG image.</summary>
    /// <param name="png">The image.</param>
    /// <param name="mask">The mask.</param>
    /// <returns><see langword="false"/> when the image is not 8 × 8, not in black and white, or not readable.</returns>
    internal static bool TryReadPng(ReadOnlySpan<byte> png, out ulong mask)
    {
        mask = 0;
        ReadOnlySpan<byte> palette = default;
        byte[] data = new byte[png.Length];
        int dataLength = 0;
        int bits = 0;
        int colorType = 0;
        int position = 8;
        while (position + 12 <= png.Length)
        {
            uint length = BinaryPrimitives.ReadUInt32BigEndian(png[position..]);
            if (length > (uint)(png.Length - position - 12))
            {
                return false;
            }

            ReadOnlySpan<byte> type = png.Slice(position + 4, 4);
            ReadOnlySpan<byte> chunk = png.Slice(position + 8, (int)length);
            if (type.SequenceEqual("IHDR"u8))
            {
                if (chunk.Length < 13 || BinaryPrimitives.ReadUInt32BigEndian(chunk) != Cells || BinaryPrimitives.ReadUInt32BigEndian(chunk[4..]) != Cells || chunk[12] != 0)
                {
                    return false;
                }

                bits = chunk[8];
                colorType = chunk[9];
            }
            else if (type.SequenceEqual("PLTE"u8))
            {
                palette = chunk;
            }
            else if (type.SequenceEqual("IDAT"u8))
            {
                chunk.CopyTo(data.AsSpan(dataLength));
                dataLength += chunk.Length;
            }

            position += (int)length + 12;
        }

        int channels = colorType switch { 0 or 3 => 1, 2 => 3, 4 => 2, 6 => 4, _ => 0 };
        if (channels == 0 || bits is not (1 or 2 or 4 or 8 or 16) || (channels > 1 && bits < 8) || (colorType == 3 && bits == 16))
        {
            return false;
        }

        return TryReadRows(data.AsSpan(0, dataLength), bits, channels, colorType == 3, palette, out mask);
    }

    /// <summary>Reads the mask of a device-independent bitmap.</summary>
    /// <param name="bitmap">The bitmap with its header.</param>
    /// <param name="mask">The mask.</param>
    /// <returns><see langword="false"/> when the bitmap is not 8 × 8, not in black and white, or compressed.</returns>
    internal static bool TryReadDib(ReadOnlySpan<byte> bitmap, out ulong mask)
    {
        mask = 0;
        if (bitmap.Length < BitmapBlip.PrefixSize
            || BinaryPrimitives.ReadUInt32LittleEndian(bitmap) < BitmapBlip.PrefixSize
            || BinaryPrimitives.ReadInt32LittleEndian(bitmap[4..]) != Cells
            || BinaryPrimitives.ReadInt32LittleEndian(bitmap[8..]) is not Cells and not -Cells
            || BinaryPrimitives.ReadUInt32LittleEndian(bitmap[16..]) != 0
            || !BitmapBlip.TryGetPixelOffset(bitmap, bitmap.Length, out uint offset))
        {
            return false;
        }

        int bits = BinaryPrimitives.ReadUInt16LittleEndian(bitmap[14..]);
        int stride = ((Cells * bits) + 31) / 32 * 4;
        if (bits is not (1 or 4 or 8 or 24 or 32) || bitmap.Length - offset < (long)stride * Cells)
        {
            return false;
        }

        bool isBottomUp = BinaryPrimitives.ReadInt32LittleEndian(bitmap[8..]) > 0;
        ReadOnlySpan<byte> palette = bitmap[..(int)offset][(int)BinaryPrimitives.ReadUInt32LittleEndian(bitmap)..];
        for (int y = 0; y < Cells; y++)
        {
            ReadOnlySpan<byte> row = bitmap.Slice((int)offset + (stride * (isBottomUp ? Cells - 1 - y : y)), stride);
            for (int x = 0; x < Cells; x++)
            {
                ReadOnlySpan<byte> color;
                if (bits <= 8)
                {
                    int entry = Sample(row, x, bits) * 4;
                    if (entry + 3 > palette.Length)
                    {
                        return false;
                    }

                    color = palette.Slice(entry, 3);
                }
                else
                {
                    color = row.Slice(x * bits / 8, 3);
                }

                if (!TryAddCell(color[0], color[1], color[2], ref mask))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool TryReadRows(ReadOnlySpan<byte> data, int bits, int channels, bool isIndexed, ReadOnlySpan<byte> palette, out ulong mask)
    {
        mask = 0;
        int stride = ((Cells * bits * channels) + 7) / 8;
        int step = Math.Max(1, bits * channels / 8);
        Span<byte> rows = stackalloc byte[MaxRowBytes * Cells];
        rows = rows[..((stride + 1) * Cells)];
        try
        {
            using var source = new MemoryStream(data.ToArray(), false);
            using var inflated = new ZLibStream(source, CompressionMode.Decompress);
            inflated.ReadExactly(rows);
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException)
        {
            return false;
        }

        Span<byte> before = stackalloc byte[MaxRowBytes];
        before.Clear();
        for (int y = 0; y < Cells; y++)
        {
            int filter = rows[y * (stride + 1)];
            Span<byte> row = rows.Slice((y * (stride + 1)) + 1, stride);
            Unfilter(filter, row, before, step);
            row.CopyTo(before);
            for (int x = 0; x < Cells; x++)
            {
                byte red;
                byte green;
                byte blue;
                if (isIndexed)
                {
                    int entry = Sample(row, x, bits) * 3;
                    if (entry + 3 > palette.Length)
                    {
                        return false;
                    }

                    (red, green, blue) = (palette[entry], palette[entry + 1], palette[entry + 2]);
                }
                else if (bits < 8)
                {
                    red = green = blue = (byte)(Sample(row, x, bits) * 255 / ((1 << bits) - 1));
                }
                else
                {
                    int width = bits / 8;
                    ReadOnlySpan<byte> pixel = row.Slice(x * step, step);
                    red = pixel[0];
                    (green, blue) = channels >= 3 ? (pixel[width], pixel[2 * width]) : (red, red);
                }

                if (!TryAddCell(red, green, blue, ref mask))
                {
                    return false;
                }
            }
        }

        return true;
    }

    // The five filters of a PNG row (ISO/IEC 15948 section 9.2).
    private static void Unfilter(int filter, Span<byte> row, ReadOnlySpan<byte> above, int step)
    {
        for (int i = 0; i < row.Length; i++)
        {
            int left = i >= step ? row[i - step] : 0;
            int up = above[i];
            int corner = i >= step ? above[i - step] : 0;
            int prediction = filter switch
            {
                1 => left,
                2 => up,
                3 => (left + up) / 2,
                4 => Paeth(left, up, corner),
                _ => 0,
            };
            row[i] = (byte)(row[i] + prediction);
        }
    }

    private static int Paeth(int left, int up, int corner)
    {
        int estimate = left + up - corner;
        int toLeft = Math.Abs(estimate - left);
        int toUp = Math.Abs(estimate - up);
        int toCorner = Math.Abs(estimate - corner);
        return toLeft <= toUp && toLeft <= toCorner ? left : toUp <= toCorner ? up : corner;
    }

    private static int Sample(ReadOnlySpan<byte> row, int x, int bits)
    {
        return bits == 8 ? row[x] : (row[x * bits / 8] >> (8 - bits - (x * bits % 8))) & ((1 << bits) - 1);
    }

    private static bool TryAddCell(byte red, byte green, byte blue, ref ulong mask)
    {
        mask <<= 1;
        int sum = red + green + blue;
        if (sum == 3 * 255)
        {
            mask |= 1;
            return true;
        }

        return sum == 0;
    }
}
