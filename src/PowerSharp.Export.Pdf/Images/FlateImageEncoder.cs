// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace PowerSharp.Export.Pdf.Images;

/// <summary>The samples of an image as a PDF image dictionary describes them.</summary>
/// <param name="Colors">The components of a sample: 1 (gray or palette index) or 3.</param>
/// <param name="Bits">The bits of a component: 1, 2, 4 or 8.</param>
/// <param name="Rows">The samples row by row, each row padded to whole bytes.</param>
/// <param name="Palette">Three bytes per color when the samples are indices, else <see langword="null"/>.</param>
internal readonly record struct ImageSamples(int Colors, int Bits, byte[] Rows, byte[]? Palette = null)
{
    /// <summary>Gets the bytes of one row.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <returns>The bytes.</returns>
    public int RowBytes(int width)
    {
        return (int)((((long)width * Colors * Bits) + 7) / 8);
    }
}

/// <summary>Encodes samples without loss: PNG filters per row and Flate (spec 27 FR-PDF-144, FR-PDF-154).</summary>
internal static class FlateImageEncoder
{
    private const int MaxPaletteColors = 16;

    /// <summary>
    /// Gets the smallest lossless form of RGB pixels: gray when all are gray (with 1, 2 or 4 bits when the levels allow it), indices
    /// when there are few colors, else RGB.
    /// </summary>
    /// <param name="rgb">Three bytes per pixel.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="keepDirect">Whether the samples must stay colors of 8 bits, as a color-key mask needs.</param>
    /// <returns>The samples.</returns>
    public static ImageSamples Pack(ReadOnlySpan<byte> rgb, int width, int height, bool keepDirect = false)
    {
        int count = checked(width * height);
        bool gray = true;
        bool one = true;
        bool two = true;
        bool four = true;
        var palette = new Dictionary<int, int>();
        for (int i = 0; i < count; i++)
        {
            byte r = rgb[3 * i];
            byte g = rgb[(3 * i) + 1];
            byte b = rgb[(3 * i) + 2];
            gray &= r == g && g == b;
            one &= r is 0 or 255;
            two &= r % 85 == 0;
            four &= r % 17 == 0;
            if (palette.Count <= MaxPaletteColors)
            {
                _ = palette.TryAdd((r << 16) | (g << 8) | b, palette.Count);
            }
        }

        if (gray)
        {
            int bits = keepDirect ? 8 : one ? 1 : two ? 2 : four ? 4 : 8;
            byte[] samples = new byte[count];
            int step = 255 / ((1 << bits) - 1);
            for (int i = 0; i < count; i++)
            {
                samples[i] = (byte)(rgb[3 * i] / step);
            }

            return new ImageSamples(1, bits, Pack(samples, width, height, bits));
        }

        if (!keepDirect && palette.Count <= MaxPaletteColors)
        {
            int bits = palette.Count <= 2 ? 1 : palette.Count <= 4 ? 2 : 4;
            byte[] colors = new byte[palette.Count * 3];
            foreach ((int color, int index) in palette)
            {
                colors[3 * index] = (byte)(color >> 16);
                colors[(3 * index) + 1] = (byte)(color >> 8);
                colors[(3 * index) + 2] = (byte)color;
            }

            byte[] indices = new byte[count];
            for (int i = 0; i < count; i++)
            {
                indices[i] = (byte)palette[(rgb[3 * i] << 16) | (rgb[(3 * i) + 1] << 8) | rgb[(3 * i) + 2]];
            }

            return new ImageSamples(1, bits, Pack(indices, width, height, bits), colors);
        }

        return new ImageSamples(3, 8, rgb[..(count * 3)].ToArray());
    }

    /// <summary>Packs one-byte values of fewer bits, the first pixel in the high bits.</summary>
    /// <param name="values">One value per pixel.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="bits">The bits of a value: 1, 2, 4 or 8.</param>
    /// <returns>The rows.</returns>
    public static byte[] Pack(byte[] values, int width, int height, int bits)
    {
        if (bits == 8)
        {
            return values;
        }

        int rowBytes = ((width * bits) + 7) / 8;
        byte[] rows = new byte[rowBytes * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int bit = x * bits;
                rows[(y * rowBytes) + (bit / 8)] |= (byte)(values[(y * width) + x] << (8 - bits - (bit % 8)));
            }
        }

        return rows;
    }

    /// <summary>Filters and compresses the rows of samples.</summary>
    /// <param name="samples">The samples.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="level">The effort of the compression.</param>
    /// <returns>The data of a <c>FlateDecode</c> stream with <c>/Predictor 15</c>.</returns>
    public static byte[] Encode(in ImageSamples samples, int width, int height, CompressionLevel level)
    {
        byte[] filtered = Filter(samples.Rows, samples.RowBytes(width), Math.Max(1, samples.Colors * samples.Bits / 8), height);
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, level, leaveOpen: true))
        {
            zlib.Write(filtered);
        }

        return output.ToArray();
    }

    /// <summary>
    /// Writes each row behind the number of the PNG filter with the smallest sum of the absolute values of its signed bytes; the lower
    /// number wins a tie.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <param name="rowBytes">The bytes of a row.</param>
    /// <param name="pixelBytes">The bytes from a pixel to the next, at least 1.</param>
    /// <param name="height">The number of rows.</param>
    /// <returns>The filtered rows.</returns>
    public static byte[] Filter(ReadOnlySpan<byte> rows, int rowBytes, int pixelBytes, int height)
    {
        byte[] result = new byte[checked((rowBytes + 1) * height)];
        byte[] trial = new byte[rowBytes];
        ReadOnlySpan<byte> previous = new byte[rowBytes];
        for (int y = 0; y < height; y++)
        {
            ReadOnlySpan<byte> row = rows.Slice(y * rowBytes, rowBytes);
            Span<byte> target = result.AsSpan(y * (rowBytes + 1), rowBytes + 1);
            long best = long.MaxValue;
            for (int type = 0; type <= 4; type++)
            {
                long sum = 0;
                for (int i = 0; i < rowBytes; i++)
                {
                    int left = i >= pixelBytes ? row[i - pixelBytes] : 0;
                    int up = previous[i];
                    int corner = i >= pixelBytes ? previous[i - pixelBytes] : 0;
                    int predicted = type switch
                    {
                        1 => left,
                        2 => up,
                        3 => (left + up) / 2,
                        4 => Paeth(left, up, corner),
                        _ => 0,
                    };
                    byte value = (byte)(row[i] - predicted);
                    trial[i] = value;
                    sum += Math.Abs((int)(sbyte)value);
                }

                if (sum < best)
                {
                    best = sum;
                    target[0] = (byte)type;
                    trial.CopyTo(target[1..]);
                }
            }

            previous = row;
        }

        return result;
    }

    private static int Paeth(int left, int up, int corner)
    {
        int estimate = left + up - corner;
        int fromLeft = Math.Abs(estimate - left);
        int fromUp = Math.Abs(estimate - up);
        int fromCorner = Math.Abs(estimate - corner);
        return fromLeft <= fromUp && fromLeft <= fromCorner ? left : fromUp <= fromCorner ? up : corner;
    }
}
