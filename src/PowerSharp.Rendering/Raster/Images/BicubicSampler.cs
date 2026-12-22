// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Rendering.Raster.Images;

/// <summary>
/// Catmull–Rom (B = 0, C = 0.5) on the 4 × 4 texels around the sample point with 14-bit fixed-point weights from a table of 256 phases
/// (spec 25 section 4.8, FR-RAS-172, T25.04.03).
/// </summary>
/// <remarks>
/// A row sum is at most about 5.2 million and is rounded down to 7 fewer bits before it is accumulated vertically, so both passes fit
/// in <see cref="int"/>; the result is rounded half up and clamped, the colour to [0, α].
/// </remarks>
internal static class BicubicSampler
{
    /// <summary>The sum of the four weights of every phase.</summary>
    internal const int One = 1 << 14;

    private const int RowShift = 7;
    private const int ColumnShift = 14 + 14 - RowShift;

    private static readonly short[] s_weights = BuildWeights();

    /// <summary>Gets the four weights of a phase, for the texels at −1, 0, 1 and 2 from the one before the sample point.</summary>
    internal static ReadOnlySpan<short> Weights(int phase)
    {
        return s_weights.AsSpan(phase * 4, 4);
    }

    /// <summary>Samples one premultiplied pixel.</summary>
    internal static void Sample(in TexelGrid grid, double x, double y, Span<byte> pixel)
    {
        Samplers.Split(x, out int column, out int fx);
        Samplers.Split(y, out int row, out int fy);
        ReadOnlySpan<short> wx = Weights(fx);
        ReadOnlySpan<short> wy = Weights(fy);
        Span<int> sum = stackalloc int[4];
        sum.Clear();
        Span<int> across = stackalloc int[4];
        for (int j = 0; j < 4; j++)
        {
            across.Clear();
            for (int i = 0; i < 4; i++)
            {
                ReadOnlySpan<byte> texel = grid.Texel(column + i - 1, row + j - 1);
                int weight = wx[i];
                for (int channel = 0; channel < 4; channel++)
                {
                    across[channel] += texel[channel] * weight;
                }
            }

            for (int channel = 0; channel < 4; channel++)
            {
                sum[channel] += ((across[channel] + (1 << (RowShift - 1))) >> RowShift) * wy[j];
            }
        }

        int alpha = Math.Clamp((sum[3] + (1 << (ColumnShift - 1))) >> ColumnShift, 0, 255);
        for (int channel = 0; channel < 3; channel++)
        {
            pixel[channel] = (byte)Math.Clamp((sum[channel] + (1 << (ColumnShift - 1))) >> ColumnShift, 0, alpha);
        }

        pixel[3] = (byte)alpha;
    }

    private static short[] BuildWeights()
    {
        short[] table = new short[256 * 4];
        Span<int> weights = stackalloc int[4];
        for (int p = 0; p < 256; p++)
        {
            long t = p;
            long t2 = t * t;
            long t3 = t2 * t;

            // Each numerator is the weight times 2 × 256³, exactly; × 2^14 ÷ (2 × 256³) is ÷ 2,048.
            weights[0] = Round(-t3 + (2 * 256 * t2) - (65536 * t));
            weights[1] = Round((3 * t3) - (5 * 256 * t2) + (2L * 16777216));
            weights[2] = Round((-3 * t3) + (4 * 256 * t2) + (65536 * t));
            weights[3] = Round(t3 - (256 * t2));
            int largest = 0;
            int total = 0;
            for (int i = 0; i < 4; i++)
            {
                total += weights[i];
                largest = weights[i] > weights[largest] ? i : largest;
            }

            weights[largest] += One - total;
            for (int i = 0; i < 4; i++)
            {
                table[(p * 4) + i] = (short)weights[i];
            }
        }

        return table;
    }

    private static int Round(long numerator)
    {
        return (int)((numerator + 1024) >> 11);
    }
}
