// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Codecs.Jpx;

namespace PowerSharp.Import.Pdf.Codecs.Jbig2;

/// <summary>A pattern dictionary (ITU-T T.88 sections 6.7 and 7.4.4): bitmaps of one size, one for each gray value of a halftone region.</summary>
/// <param name="patterns">The patterns.</param>
internal sealed class PatternDictionary(Jbig2Bitmap[] patterns)
{
    /// <summary>Gets the patterns; at least one.</summary>
    public ReadOnlySpan<Jbig2Bitmap> Patterns => patterns;

    /// <summary>Decodes the data of a pattern dictionary segment.</summary>
    /// <param name="data">The data.</param>
    /// <param name="work">Pays for the patterns.</param>
    /// <returns>The dictionary, or <see langword="null"/> when the data is invalid or a limit is reached.</returns>
    public static PatternDictionary? Read(ReadOnlyMemory<byte> data, Jbig2Work work)
    {
        var reader = new Jbig2BitReader(data);
        uint flags = reader.Read(8);
        int template = (int)(flags >> 1) & 3;
        int width = (int)reader.Read(8);
        int height = (int)reader.Read(8);
        long count = reader.Read(32) + 1L;
        if (reader.HasFailed || width == 0 || height == 0 || !work.Pay(count * Jbig2Work.ObjectPrice))
        {
            return null;
        }

        Jbig2Bitmap? all;
        if ((flags & 1) != 0)
        {
            all = GenericRegion.DecodeMmr(reader.Rest.Span, count * width, height, work, out _, out bool damaged);
            if (damaged)
            {
                return null;
            }
        }
        else
        {
            // Table 27.
            AdaptivePixel[] pixels = GenericRegion.NominalPixels(template).ToArray();
            pixels[0] = new AdaptivePixel(-width, 0);
            all = GenericRegion.Decode(
                new MqDecoder(reader.Rest),
                new byte[GenericRegion.ContextCount],
                count * width,
                height,
                template,
                pixels,
                typicalPrediction: false,
                null,
                work);
        }

        if (all is null)
        {
            return null;
        }

        var patterns = new Jbig2Bitmap[count];
        for (int i = 0; i < patterns.Length; i++)
        {
            if (work.Create(width, height) is not { } pattern)
            {
                return null;
            }

            pattern.Draw(all, -(long)i * width, 0, Jbig2Operator.Replace);
            patterns[i] = pattern;
        }

        return new PatternDictionary(patterns);
    }
}

/// <summary>
/// The halftone region decoding procedure (ITU-T T.88 section 6.6) with the gray-scale image of annex C: a grid of gray values in bit planes, each of which is
/// drawn as a pattern.
/// </summary>
internal static class HalftoneRegion
{
    /// <summary>Decodes the data of a halftone region segment behind its region information.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="width">The width of the region.</param>
    /// <param name="height">The height of the region.</param>
    /// <param name="dictionary">The patterns.</param>
    /// <param name="work">Pays for the bitmaps and the cells.</param>
    /// <param name="damaged">Whether the data was invalid.</param>
    /// <returns>The region, or <see langword="null"/> when a limit is reached.</returns>
    public static Jbig2Bitmap? Decode(Jbig2BitReader reader, long width, long height, PatternDictionary dictionary, Jbig2Work work, out bool damaged)
    {
        damaged = true;
        uint flags = reader.Read(8);
        var grid = new Grid(reader.Read(32), reader.Read(32), reader.ReadSigned(), reader.ReadSigned(), (int)reader.Read(16), (int)reader.Read(16));
        ReadOnlySpan<Jbig2Bitmap> patterns = dictionary.Patterns;
        var combination = (Jbig2Operator)((flags >> 4) & 7);
        if (reader.HasFailed || combination > Jbig2Operator.Replace || work.Create(width, height) is not { } region)
        {
            return null;
        }

        region.Fill((flags & 0x80) != 0);
        if (grid.Width == 0 || grid.Height == 0)
        {
            damaged = false;
            return region;
        }

        // The memory of the gray values and the drawing of the patterns.
        int patternWidth = patterns[0].Width;
        int patternHeight = patterns[0].Height;
        if (grid.Width > work.MaxPixels || grid.Height > work.MaxPixels / grid.Width)
        {
            work.Refuse();
            return null;
        }

        if (!work.Pay(grid.Width * grid.Height * (Jbig2Work.InstancePrice + (patterns[0].Stride * patternHeight))))
        {
            return null;
        }

        bool mmr = (flags & 1) != 0;
        Jbig2Bitmap? skip = null;
        if (!mmr && (flags & 8) != 0)
        {
            skip = work.Create(grid.Width, grid.Height);
            if (skip is null)
            {
                return null;
            }

            for (int row = 0; row < skip.Height; row++)
            {
                Span<byte> bits = skip.Row(row);
                for (int column = 0; column < skip.Width; column++)
                {
                    (long x, long y) = grid.Cell(column, row);
                    if (x + patternWidth <= 0 || x >= width || y + patternHeight <= 0 || y >= height)
                    {
                        bits[column >> 3] |= (byte)(0x80 >> (column & 7));
                    }
                }
            }
        }

        int planes = HuffmanTables.BitsFor(patterns.Length);
        int[]? values = mmr
            ? ReadMmr(reader.Rest, grid, planes, work)
            : ReadArithmetic(new MqDecoder(reader.Rest), (int)(flags >> 1) & 3, skip, grid, planes, work);
        if (values is null)
        {
            return region;
        }

        damaged = false;
        for (int row = 0, i = 0; row < grid.Height; row++)
        {
            work.Guard.Tick();
            for (int column = 0; column < grid.Width; column++, i++)
            {
                int value = values[i];
                if (value >= patterns.Length)
                {
                    value = patterns.Length - 1;
                    damaged = true;
                }

                (long x, long y) = grid.Cell(column, row);
                region.Draw(patterns[value], x, y, combination);
            }
        }

        return region;
    }

    private static int[]? ReadArithmetic(MqDecoder decoder, int template, Jbig2Bitmap? skip, Grid grid, int planes, Jbig2Work work)
    {
        byte[] contexts = new byte[GenericRegion.ContextCount];
        return ReadPlanes(
            () => GenericRegion.Decode(
                decoder,
                contexts,
                grid.Width,
                grid.Height,
                template,
                GenericRegion.NominalPixels(template),
                typicalPrediction: false,
                skip,
                work),
            grid,
            planes);
    }

    private static int[]? ReadMmr(ReadOnlyMemory<byte> data, Grid grid, int planes, Jbig2Work work)
    {
        return ReadPlanes(
            () =>
            {
                Jbig2Bitmap? plane = GenericRegion.DecodeMmr(data.Span, grid.Width, grid.Height, work, out int consumed, out bool damaged);
                data = data[consumed..];
                return damaged ? null : plane;
            },
            grid,
            planes);
    }

    // Annex C.5: the highest plane first, and each plane below it as the difference to the one above (a Gray code).
    private static int[]? ReadPlanes(Func<Jbig2Bitmap?> next, Grid grid, int planes)
    {
        int[] values = new int[grid.Width * grid.Height];
        for (int plane = 0; plane < planes; plane++)
        {
            if (next() is not { } bitmap)
            {
                return null;
            }

            for (int row = 0, i = 0; row < bitmap.Height; row++)
            {
                ReadOnlySpan<byte> bits = bitmap.Row(row);
                for (int column = 0; column < bitmap.Width; column++, i++)
                {
                    int bit = (bits[column >> 3] >> (7 - (column & 7))) & 1;
                    values[i] = (values[i] << 1) | (bit ^ (values[i] & 1));
                }
            }
        }

        return values;
    }

    // The grid of section 7.4.5.1.2, with 8 bits after the binary point.
    private readonly record struct Grid(long Width, long Height, long X, long Y, int StepX, int StepY)
    {
        public (long X, long Y) Cell(int column, int row)
        {
            return ((X + ((long)row * StepY) + ((long)column * StepX)) >> 8, (Y + ((long)row * StepX) - ((long)column * StepY)) >> 8);
        }
    }
}
