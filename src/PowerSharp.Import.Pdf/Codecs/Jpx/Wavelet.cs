// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace PowerSharp.Import.Pdf.Codecs.Jpx;

/// <summary>
/// The inverse discrete wavelet transformations of JPEG 2000 (ITU-T T.800 annex F). The coefficients lie in one array with the width of the result: the lowest
/// level at the top left, and the sub-bands HL, LH and HH of each level to the right of, below and across from the level below it. The samples replace them.
/// </summary>
internal static class Wavelet
{
    // The number of rows or columns that are filtered together; a multiple of the length of every vector.
    private const int Lanes = 16;

    /// <summary>One lifting filter over the lines of <see cref="Lanes"/> samples.</summary>
    /// <typeparam name="T">The type of the samples.</typeparam>
    private interface IFilter<T>
        where T : struct
    {
        /// <summary>Filters interleaved lines.</summary>
        /// <param name="lines">The lines, each of <paramref name="size"/> vectors.</param>
        /// <param name="count">The number of lines, at least 2.</param>
        /// <param name="even">The index of the first line of low-pass coefficients: 0, or 1 when the area begins at an odd coordinate.</param>
        /// <param name="size">The number of vectors in a line.</param>
        static abstract void Run(Span<Vector<T>> lines, int count, int even, int size);

        /// <summary>Halves a sample, which is what a single high-pass coefficient stands for.</summary>
        /// <param name="value">The coefficient.</param>
        /// <returns>The sample.</returns>
        static abstract T Halve(T value);
    }

    /// <summary>Applies the reversible 5-3 transformation.</summary>
    /// <param name="samples">The coefficients.</param>
    /// <param name="levels">The areas of the resolution levels from the lowest to the one that is wanted.</param>
    public static void ReconstructReversible(int[] samples, ReadOnlySpan<JpxRectangle> levels)
    {
        Reconstruct<int, Filter53>(samples, levels);
    }

    /// <summary>Applies the irreversible 9-7 transformation.</summary>
    /// <param name="samples">The coefficients.</param>
    /// <param name="levels">The areas of the resolution levels from the lowest to the one that is wanted.</param>
    public static void ReconstructIrreversible(float[] samples, ReadOnlySpan<JpxRectangle> levels)
    {
        Reconstruct<float, Filter97>(samples, levels);
    }

    private static void Reconstruct<T, TFilter>(T[] samples, ReadOnlySpan<JpxRectangle> levels)
        where T : struct
        where TFilter : struct, IFilter<T>
    {
        if (levels[^1].IsEmpty)
        {
            return;
        }

        int stride = (int)levels[^1].Width;
        var buffer = new T[Lanes * (int)Math.Max(levels[^1].Width, levels[^1].Height)];
        for (int i = 1; i < levels.Length; i++)
        {
            // Section F.3.2: the rows first, and then the columns, which matters for the rounding of the 5-3 filter.
            int width = (int)levels[i].Width;
            int height = (int)levels[i].Height;
            int evenColumn = (int)(levels[i].X0 & 1);
            int evenRow = (int)(levels[i].Y0 & 1);
            for (int first = 0; first < height; first += Lanes)
            {
                Filter<T, TFilter>(samples, first * stride, 1, stride, buffer, width, (int)levels[i - 1].Width, evenColumn, Math.Min(Lanes, height - first));
            }

            for (int first = 0; first < width; first += Lanes)
            {
                Filter<T, TFilter>(samples, first, stride, 1, buffer, height, (int)levels[i - 1].Height, evenRow, Math.Min(Lanes, width - first));
            }
        }
    }

    // Filters some parallel lines: interleaves the low and the high coefficients into the buffer, filters them there and stores them.
    private static void Filter<T, TFilter>(T[] samples, int start, int step, int laneStep, T[] buffer, int count, int low, int even, int lanes)
        where T : struct
        where TFilter : struct, IFilter<T>
    {
        if (count == 1)
        {
            // Section F.3.6.
            for (int lane = 0; lane < lanes && even == 1; lane++)
            {
                ref T sample = ref samples[start + (lane * laneStep)];
                sample = TFilter.Halve(sample);
            }

            return;
        }

        for (int i = 0; i < count; i++)
        {
            int target = i < low ? (2 * i) + even : (2 * (i - low)) + 1 - even;
            int source = start + (i * step);
            for (int lane = 0; lane < lanes; lane++)
            {
                buffer[(target * Lanes) + lane] = samples[source + (lane * laneStep)];
            }
        }

        TFilter.Run(MemoryMarshal.Cast<T, Vector<T>>(buffer.AsSpan(0, count * Lanes)), count, even, Lanes / Vector<T>.Count);
        for (int i = 0; i < count; i++)
        {
            int target = start + (i * step);
            for (int lane = 0; lane < lanes; lane++)
            {
                samples[target + (lane * laneStep)] = buffer[(i * Lanes) + lane];
            }
        }
    }

    // The neighbours of a line. The signal is continued by reflection at its ends (section F.3.7), which every lifting step keeps, so the line on the other
    // side stands for one that is missing.
    private static (int Before, int After) Neighbours(int index, int count)
    {
        return (index > 0 ? index - 1 : 1, index < count - 1 ? index + 1 : count - 2);
    }

    private readonly struct Filter53 : IFilter<int>
    {
        public static void Run(Span<Vector<int>> lines, int count, int even, int size)
        {
            // Equations F-5 and F-6.
            var two = new Vector<int>(2);
            for (int i = even; i < count; i += 2)
            {
                (int before, int after) = Neighbours(i, count);
                for (int k = 0; k < size; k++)
                {
                    lines[(i * size) + k] -= (lines[(before * size) + k] + lines[(after * size) + k] + two) >> 2;
                }
            }

            for (int i = 1 - even; i < count; i += 2)
            {
                (int before, int after) = Neighbours(i, count);
                for (int k = 0; k < size; k++)
                {
                    lines[(i * size) + k] += (lines[(before * size) + k] + lines[(after * size) + k]) >> 1;
                }
            }
        }

        public static int Halve(int value)
        {
            return value >> 1;
        }
    }

    private readonly struct Filter97 : IFilter<float>
    {
        // Table F.4.
        private const float Alpha = -1.586134342059924f;
        private const float Beta = -0.052980118572961f;
        private const float Gamma = 0.882911075530934f;
        private const float Delta = 0.443506852043971f;
        private const float K = 1.230174104914001f;

        public static void Run(Span<Vector<float>> lines, int count, int even, int size)
        {
            // Equation F-7.
            for (int i = 0; i < count; i++)
            {
                float factor = (i & 1) == even ? K : 1 / K;
                foreach (ref Vector<float> value in lines.Slice(i * size, size))
                {
                    value *= factor;
                }
            }

            Lift(lines, count, even, size, Delta);
            Lift(lines, count, 1 - even, size, Gamma);
            Lift(lines, count, even, size, Beta);
            Lift(lines, count, 1 - even, size, Alpha);
        }

        public static float Halve(float value)
        {
            return value / 2;
        }

        private static void Lift(Span<Vector<float>> lines, int count, int first, int size, float factor)
        {
            for (int i = first; i < count; i += 2)
            {
                (int before, int after) = Neighbours(i, count);
                for (int k = 0; k < size; k++)
                {
                    lines[(i * size) + k] -= factor * (lines[(before * size) + k] + lines[(after * size) + k]);
                }
            }
        }
    }
}
