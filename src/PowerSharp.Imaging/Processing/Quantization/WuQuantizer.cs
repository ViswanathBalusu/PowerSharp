// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Imaging.Processing.Quantization;

/// <summary>
/// Wu's colour quantizer (X. Wu, "Efficient Statistical Computations for Optimal Color Quantization", Graphics Gems II, 1991; spec 14
/// section 6.11.3, FR-IMG-590): cumulative moments over a 33 × 33 × 33 RGB histogram of 5 bits per channel give the sums of any box of
/// colours in eight look-ups, boxes are split where the split reduces the variance the most until there are as many as asked for, and
/// the palette entries are the means of the boxes in the order in which the boxes were created.
/// </summary>
/// <remarks>
/// <para>
/// The box to split next is the one whose best cut reduces the variance the most, ties to the older box; within a box, ties between
/// cuts go to red before green before blue and to the lower cut. The older half keeps the index of the box that was split and the other
/// half is appended. Every pixel then maps to the nearest entry by squared RGB distance, ties to the lower index.
/// </para>
/// <para>
/// An image with no more distinct colours than entries keeps its colours exactly, listed by ascending <c>R, G, B, A</c>: the histogram
/// cannot separate colours that differ only in their low 3 bits.
/// </para>
/// <para>
/// With an alpha threshold, a pixel is opaque when its alpha reaches the threshold and transparent otherwise; the transparent pixels
/// share one entry (0, 0, 0, 0), which is the last. Without one, the fully transparent pixels share that entry and every other entry
/// keeps the mean alpha of the pixels of its box.
/// </para>
/// </remarks>
internal static class WuQuantizer
{
    private const int Side = 33;
    private const int Cells = Side * Side * Side;
    private const int CacheBits = 16;

    /// <summary>Reduces an image to a palette.</summary>
    /// <param name="source">The image; any format that converts to <see cref="PixelFormat.Rgba32"/> without a palette.</param>
    /// <param name="maxColors">The most entries of the palette, from 2 to 256.</param>
    /// <param name="alphaThreshold">The alpha from which a pixel is opaque (GIF), or <see langword="null"/> to keep alpha per entry (PNG).</param>
    /// <param name="budget">The budget that the indices are charged to, or <see langword="null"/> for an image with a budget of its own.</param>
    /// <param name="cancellationToken">The token that stops the work, checked once per row.</param>
    /// <returns>The indexed image; the caller disposes it.</returns>
    internal static IndexedImage Quantize(
        RasterImage source,
        int maxColors = 256,
        byte? alphaThreshold = null,
        ResourceBudget? budget = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxColors, 2);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxColors, 256);
        ObjectDisposedException.ThrowIf(source.IsDisposed, source);

        int width = source.Width;
        byte[] row = ArrayPool<byte>.Shared.Rent(checked(width * 4));
        try
        {
            byte[] palette = ExactPalette(source, row, maxColors, alphaThreshold, cancellationToken)
                ?? BoxPalette(source, row, maxColors, alphaThreshold, cancellationToken);
            RasterImage indices = budget is null
                ? RasterImage.Create(width, source.Height, PixelFormat.Indexed8)
                : RasterImage.Create(width, source.Height, PixelFormat.Indexed8, budget);
            try
            {
                indices.SetDpi(source.DpiX, source.DpiY);
                Map(source, row, palette, alphaThreshold, indices, cancellationToken);
                return new IndexedImage(indices, palette);
            }
            catch
            {
                indices.Dispose();
                throw;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(row);
        }
    }

    // The pixels of one row as they are quantized: straight RGBA8, with alpha binarized or transparent pixels made (0, 0, 0, 0).
    private static Span<byte> Load(RasterImage source, int y, byte[] row, byte? alphaThreshold)
    {
        Span<byte> rgba = row.AsSpan(0, source.Width * 4);
        PixelConverter.ConvertRow(source.GetRowSpan(y), source.PixelFormat, rgba, PixelFormat.Rgba32, source.Width);
        for (int i = 0; i < rgba.Length; i += 4)
        {
            byte alpha = rgba[i + 3];
            if (alphaThreshold is byte threshold ? alpha < threshold : alpha == 0)
            {
                rgba.Slice(i, 4).Clear();
            }
            else if (alphaThreshold is not null)
            {
                rgba[i + 3] = 255;
            }
        }

        return rgba;
    }

    // The colours of the image when there are no more than maxColors of them, else null.
    private static byte[]? ExactPalette(RasterImage source, byte[] row, int maxColors, byte? alphaThreshold, CancellationToken cancellationToken)
    {
        var colours = new HashSet<uint>();
        uint previous = 0;
        bool any = false;
        for (int y = 0; y < source.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReadOnlySpan<byte> rgba = Load(source, y, row, alphaThreshold);
            for (int i = 0; i < rgba.Length; i += 4)
            {
                uint colour = BinaryPrimitives.ReadUInt32BigEndian(rgba[i..]);
                if (any && colour == previous)
                {
                    continue;
                }

                (previous, any) = (colour, true);
                if (colours.Add(colour) && colours.Count > maxColors)
                {
                    return null;
                }
            }
        }

        // Ascending, with the transparent entry last.
        uint[] sorted = [.. colours];
        Array.Sort(sorted, static (a, b) => a == 0 || b == 0 ? (a == 0).CompareTo(b == 0) : a.CompareTo(b));
        byte[] palette = new byte[sorted.Length * 4];
        for (int i = 0; i < sorted.Length; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(palette.AsSpan(i * 4), sorted[i]);
        }

        return palette;
    }

    private static byte[] BoxPalette(RasterImage source, byte[] row, int maxColors, byte? alphaThreshold, CancellationToken cancellationToken)
    {
        var moments = new Moments[Cells];
        bool transparent = false;
        for (int y = 0; y < source.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReadOnlySpan<byte> rgba = Load(source, y, row, alphaThreshold);
            for (int i = 0; i < rgba.Length; i += 4)
            {
                if (rgba[i + 3] == 0)
                {
                    transparent = true;
                    continue;
                }

                ref Moments cell = ref moments[Index((rgba[i] >> 3) + 1, (rgba[i + 1] >> 3) + 1, (rgba[i + 2] >> 3) + 1)];
                cell.Count++;
                cell.Red += rgba[i];
                cell.Green += rgba[i + 1];
                cell.Blue += rgba[i + 2];
                cell.Alpha += rgba[i + 3];
            }
        }

        Accumulate(moments);
        int colours = transparent ? maxColors - 1 : maxColors;
        List<Box> boxes = Split(moments, colours);

        byte[] palette = new byte[(boxes.Count + (transparent ? 1 : 0)) * 4];
        for (int i = 0; i < boxes.Count; i++)
        {
            Moments sum = Sum(moments, boxes[i]);
            palette[i * 4] = Mean(sum.Red, sum.Count);
            palette[(i * 4) + 1] = Mean(sum.Green, sum.Count);
            palette[(i * 4) + 2] = Mean(sum.Blue, sum.Count);
            palette[(i * 4) + 3] = Mean(sum.Alpha, sum.Count);
        }

        return palette;
    }

    private static byte Mean(long sum, long count)
    {
        return (byte)((sum + (count / 2)) / count);
    }

    private static int Index(int r, int g, int b)
    {
        return (((r * Side) + g) * Side) + b;
    }

    // Turns the histogram into cumulative moments: each cell then holds the sums of all cells at or below it on every axis.
    private static void Accumulate(Moments[] moments)
    {
        foreach (int stride in (ReadOnlySpan<int>)[1, Side, Side * Side])
        {
            for (int r = 1; r < Side; r++)
            {
                for (int g = 1; g < Side; g++)
                {
                    for (int b = 1; b < Side; b++)
                    {
                        int index = Index(r, g, b);
                        moments[index].Add(moments[index - stride], 1);
                    }
                }
            }
        }
    }

    // The sums of the cells of a box, by inclusion and exclusion over its eight corners.
    private static Moments Sum(Moments[] m, in Box box)
    {
        Moments sum = m[Index(box.R1, box.G1, box.B1)];
        sum.Add(m[Index(box.R1, box.G1, box.B0)], -1);
        sum.Add(m[Index(box.R1, box.G0, box.B1)], -1);
        sum.Add(m[Index(box.R0, box.G1, box.B1)], -1);
        sum.Add(m[Index(box.R1, box.G0, box.B0)], 1);
        sum.Add(m[Index(box.R0, box.G1, box.B0)], 1);
        sum.Add(m[Index(box.R0, box.G0, box.B1)], 1);
        sum.Add(m[Index(box.R0, box.G0, box.B0)], -1);
        return sum;
    }

    private static List<Box> Split(Moments[] moments, int count)
    {
        var boxes = new List<Box>(count);
        var cuts = new List<Cut>(count);
        var whole = new Box(0, Side - 1, 0, Side - 1, 0, Side - 1);
        if (Sum(moments, whole).Count == 0)
        {
            return boxes;
        }

        boxes.Add(whole);
        cuts.Add(BestCut(moments, whole));
        while (boxes.Count < count)
        {
            int best = -1;
            for (int i = 0; i < cuts.Count; i++)
            {
                if (cuts[i].Gain >= 0 && (best < 0 || cuts[i].Gain > cuts[best].Gain))
                {
                    best = i;
                }
            }

            if (best < 0)
            {
                // Every box holds one cell of the histogram.
                break;
            }

            Cut cut = cuts[best];
            boxes[best] = cut.Low;
            cuts[best] = BestCut(moments, cut.Low);
            boxes.Add(cut.High);
            cuts.Add(BestCut(moments, cut.High));
        }

        return boxes;
    }

    // The cut that reduces the sum of squared errors the most: by |s1|^2/n1 + |s2|^2/n2 - |s|^2/n. A gain of -1 means that no cut
    // leaves pixels on both sides.
    private static Cut BestCut(Moments[] moments, in Box box)
    {
        Moments whole = Sum(moments, box);
        double before = Score(whole);
        var best = new Cut(-1, box, box);
        for (int axis = 0; axis < 3; axis++)
        {
            (int low, int high) = axis switch
            {
                0 => (box.R0, box.R1),
                1 => (box.G0, box.G1),
                _ => (box.B0, box.B1),
            };
            for (int at = low + 1; at < high; at++)
            {
                Box first = axis switch
                {
                    0 => box with { R1 = at },
                    1 => box with { G1 = at },
                    _ => box with { B1 = at },
                };
                Moments below = Sum(moments, first);
                if (below.Count == 0 || below.Count == whole.Count)
                {
                    continue;
                }

                Moments above = whole;
                above.Add(below, -1);

                // Rounding must not turn the gain of a cut between two halves of equal mean into "no cut".
                double gain = Math.Max(0, Score(below) + Score(above) - before);
                if (gain > best.Gain)
                {
                    Box second = axis switch
                    {
                        0 => box with { R0 = at },
                        1 => box with { G0 = at },
                        _ => box with { B0 = at },
                    };
                    best = new Cut(gain, first, second);
                }
            }
        }

        return best;
    }

    private static double Score(in Moments m)
    {
        double r = m.Red;
        double g = m.Green;
        double b = m.Blue;
        return ((r * r) + (g * g) + (b * b)) / m.Count;
    }

    private static void Map(RasterImage source, byte[] row, byte[] palette, byte? alphaThreshold, RasterImage indices, CancellationToken cancellationToken)
    {
        // A direct-mapped cache from colour to index; an empty slot has index -1.
        uint[] keys = new uint[1 << CacheBits];
        short[] values = new short[1 << CacheBits];
        Array.Fill(values, (short)-1);
        for (int y = 0; y < source.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReadOnlySpan<byte> rgba = Load(source, y, row, alphaThreshold);
            Span<byte> output = indices.GetRowSpan(y);
            for (int x = 0; x < output.Length; x++)
            {
                uint colour = BinaryPrimitives.ReadUInt32BigEndian(rgba[(x * 4)..]);
                int slot = (int)((colour * 2654435761u) >> (32 - CacheBits));
                if (values[slot] < 0 || keys[slot] != colour)
                {
                    keys[slot] = colour;
                    values[slot] = (short)Nearest(palette, colour);
                }

                output[x] = (byte)values[slot];
            }
        }
    }

    // Squared RGB distance, ties to the lower index. The transparent entry is for transparent pixels and for them only.
    private static int Nearest(byte[] palette, uint colour)
    {
        int r = (int)(colour >> 24);
        int g = (int)((colour >> 16) & 255);
        int b = (int)((colour >> 8) & 255);
        int a = (int)(colour & 255);
        int best = 0;
        long bestDistance = long.MaxValue;
        for (int i = 0; i * 4 < palette.Length; i++)
        {
            int entry = i * 4;
            if ((palette[entry + 3] == 0) != (a == 0))
            {
                continue;
            }

            int dr = r - palette[entry];
            int dg = g - palette[entry + 1];
            int db = b - palette[entry + 2];
            int da = a - palette[entry + 3];

            // Alpha only separates entries of the same RGB distance, which are the entries of an exact palette.
            long distance = (((long)(dr * dr) + (dg * dg) + (db * db)) << 17) + (da * da);
            if (distance < bestDistance)
            {
                (best, bestDistance) = (i, distance);
            }
        }

        return best;
    }

    // Count and the sums of the channels, of one cell or cumulative.
    private struct Moments
    {
        internal long Count;
        internal long Red;
        internal long Green;
        internal long Blue;
        internal long Alpha;

        internal void Add(in Moments other, int sign)
        {
            Count += sign * other.Count;
            Red += sign * other.Red;
            Green += sign * other.Green;
            Blue += sign * other.Blue;
            Alpha += sign * other.Alpha;
        }
    }

    // The cells above R0 up to and including R1, and the same for green and blue.
    private readonly record struct Box(int R0, int R1, int G0, int G1, int B0, int B1);

    private readonly record struct Cut(double Gain, Box Low, Box High);
}
