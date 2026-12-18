// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text.Fonts.Variations;

/// <summary>
/// The parts of the tuple variation store (OpenType 1.9.1, "OpenType Font Variations Common Table Formats", "Tuple variation store";
/// chapter 12 FR-LYT-332) that <c>gvar</c> uses: packed point numbers, packed deltas, the scalar of a tuple and the inferred deltas of
/// points that a tuple does not list ("Inferred deltas for un-referenced point numbers" of the <c>gvar</c> chapter).
/// </summary>
/// <remarks>
/// <para>
/// <b>Packed point numbers.</b> A count of one byte (0 means every point, phantom points included; 1 to 127 the count itself) or of two
/// bytes (the high bit of the first set, the other 15 bits the count), then runs: a control byte whose high bit (<c>POINTS_ARE_WORDS</c>)
/// selects 16-bit over 8-bit values and whose low 7 bits are the run length minus one. Every value is the difference from the previous
/// point number (the first from 0), so the numbers never decrease; a number may repeat, and its deltas then add up.
/// </para>
/// <para>
/// <b>Packed deltas.</b> Runs whose control byte has <c>DELTAS_ARE_ZERO</c> (0x80, no data follows), else <c>DELTAS_ARE_WORDS</c> (0x40,
/// 16-bit values) or 8-bit values, and in its low 6 bits the run length minus one. OpenType 1.9.1 defines no other kind of run; 0xC0 is
/// read as zeros.
/// </para>
/// <para>
/// Readers never read past their data: a count that cannot fit in the remaining bytes, a run that is cut off or a run that goes past
/// the count fails the read, and the caller ignores that tuple.
/// </para>
/// </remarks>
internal static class TupleVariations
{
    /// <summary>The flag of <c>tupleVariationCount</c>: shared point numbers start the serialized data.</summary>
    public const int SharedPointNumbers = 0x8000;

    /// <summary>The mask of <c>tupleVariationCount</c> that gives the number of tuple variation tables.</summary>
    public const int CountMask = 0x0FFF;

    /// <summary>The flag of <c>tupleIndex</c>: a peak tuple follows the field.</summary>
    public const int EmbeddedPeakTuple = 0x8000;

    /// <summary>The flag of <c>tupleIndex</c>: start and end tuples follow the peak.</summary>
    public const int IntermediateRegion = 0x4000;

    /// <summary>The flag of <c>tupleIndex</c>: the serialized data of the tuple starts with its own point numbers.</summary>
    public const int PrivatePointNumbers = 0x2000;

    /// <summary>The mask of <c>tupleIndex</c> that gives the index of a shared tuple.</summary>
    public const int TupleIndexMask = 0x0FFF;

    /// <summary>Reads packed point numbers.</summary>
    /// <param name="reader">The reader, at the count; it is moved past the numbers.</param>
    /// <param name="points">The point numbers in the order they are stored, or <see langword="null"/> for every point.</param>
    /// <returns><see langword="true"/> when the numbers were read; <see langword="false"/> when they are cut off or malformed.</returns>
    public static bool TryReadPointNumbers(ref FontDataReader reader, out int[]? points)
    {
        points = null;
        if (!reader.CanRead(1))
        {
            return false;
        }

        int count = reader.ReadByte();
        if (count == 0)
        {
            return true;
        }

        if ((count & 0x80) != 0)
        {
            if (!reader.CanRead(1))
            {
                return false;
            }

            count = ((count & 0x7F) << 8) | reader.ReadByte();
        }

        // Every number takes at least one byte, so a count that the remaining bytes cannot hold is rejected before anything is allocated.
        if (!reader.CheckCount(count, 1))
        {
            return false;
        }

        int[] list = new int[count];
        int filled = 0;
        int last = 0;
        while (filled < count)
        {
            if (!reader.CanRead(1))
            {
                return false;
            }

            int control = reader.ReadByte();
            int run = (control & 0x7F) + 1;
            bool words = (control & 0x80) != 0;
            if (run > count - filled || !reader.CanRead((long)run * (words ? 2 : 1)))
            {
                return false;
            }

            for (int i = 0; i < run; i++)
            {
                last += words ? reader.ReadUInt16() : reader.ReadByte();
                list[filled++] = last;
            }
        }

        points = list;
        return true;
    }

    /// <summary>Reads packed deltas.</summary>
    /// <param name="reader">The reader, at the first control byte; it is moved past the deltas.</param>
    /// <param name="deltas">Where the deltas go; its length is the number of deltas to read.</param>
    /// <returns><see langword="true"/> when every delta was read; <see langword="false"/> when the data is cut off or a run goes past the count.</returns>
    public static bool TryReadDeltas(ref FontDataReader reader, Span<int> deltas)
    {
        int filled = 0;
        while (filled < deltas.Length)
        {
            if (!reader.CanRead(1))
            {
                return false;
            }

            int control = reader.ReadByte();
            int run = (control & 0x3F) + 1;
            if (run > deltas.Length - filled)
            {
                return false;
            }

            if ((control & 0x80) != 0)
            {
                deltas.Slice(filled, run).Clear();
            }
            else if ((control & 0x40) != 0)
            {
                if (!reader.CanRead(run * 2L))
                {
                    return false;
                }

                for (int i = 0; i < run; i++)
                {
                    deltas[filled + i] = reader.ReadInt16();
                }
            }
            else
            {
                if (!reader.CanRead(run))
                {
                    return false;
                }

                for (int i = 0; i < run; i++)
                {
                    deltas[filled + i] = reader.ReadSByte();
                }
            }

            filled += run;
        }

        return true;
    }

    /// <summary>
    /// Computes the scalar of a tuple variation for an instance (OpenType 1.9.1, "Algorithm for interpolation of instance values"): the
    /// product of the axis scalars of <see cref="ItemVariationStore.AxisScalar"/>. A tuple without an intermediate region spans from 0 to
    /// its peak on each axis.
    /// </summary>
    /// <param name="peak">The peak tuple: one <c>F2DOT14</c> value per axis.</param>
    /// <param name="start">The start tuple of an intermediate region, or empty.</param>
    /// <param name="end">The end tuple of an intermediate region, or empty.</param>
    /// <param name="coordinates">The normalized coordinates of the instance; a missing one is 0.</param>
    /// <returns>The scalar from 0 to 1.</returns>
    public static double Scalar(ReadOnlySpan<byte> peak, ReadOnlySpan<byte> start, ReadOnlySpan<byte> end, ReadOnlySpan<int> coordinates)
    {
        bool intermediate = !start.IsEmpty;
        int axisCount = peak.Length / 2;
        double scalar = 1;
        for (int axis = 0; axis < axisCount && scalar != 0; axis++)
        {
            int p = ReadF2Dot14(peak, axis);
            int s = intermediate ? ReadF2Dot14(start, axis) : Math.Min(p, 0);
            int e = intermediate ? ReadF2Dot14(end, axis) : Math.Max(p, 0);
            int coordinate = axis < coordinates.Length ? coordinates[axis] : 0;
            scalar *= ItemVariationStore.AxisScalar(s, p, e, coordinate);
        }

        return scalar;
    }

    /// <summary>
    /// Infers the deltas of the points that a tuple does not list, contour by contour, for one direction (the <c>gvar</c> chapter,
    /// "Inferred deltas for un-referenced point numbers"). A contour without a listed point is left alone. Otherwise every other point
    /// takes its delta from the nearest listed points before and after it in the contour (wrapping around): when their coordinates are
    /// equal, their common delta or 0 when the deltas differ; when the coordinate of the point lies outside theirs, the delta of the
    /// nearer one; otherwise the linear interpolation of their deltas.
    /// </summary>
    /// <param name="coordinates">The default coordinates of the points in this direction.</param>
    /// <param name="deltas">The deltas of the tuple: those of the listed points are read, the others are written.</param>
    /// <param name="touched">Which points the tuple lists.</param>
    /// <param name="contourEnds">The index of the last point of each contour, increasing; contours past the points are ignored.</param>
    public static void InferDeltas(ReadOnlySpan<float> coordinates, Span<double> deltas, ReadOnlySpan<bool> touched, ReadOnlySpan<int> contourEnds)
    {
        int start = 0;
        foreach (int end in contourEnds)
        {
            if (end >= coordinates.Length || end >= deltas.Length || end >= touched.Length || end < start)
            {
                return;
            }

            int first = -1;
            for (int i = start; i <= end; i++)
            {
                if (touched[i])
                {
                    first = i;
                    break;
                }
            }

            if (first >= 0)
            {
                int previous = first;
                for (int i = first + 1; i <= end; i++)
                {
                    if (touched[i])
                    {
                        InferRange(coordinates, deltas, previous + 1, i - 1, previous, i);
                        previous = i;
                    }
                }

                // The points after the last listed one and before the first one lie between those two, across the end of the contour.
                InferRange(coordinates, deltas, previous + 1, end, previous, first);
                InferRange(coordinates, deltas, start, first - 1, previous, first);
            }

            start = end + 1;
        }
    }

    private static void InferRange(ReadOnlySpan<float> coordinates, Span<double> deltas, int from, int to, int before, int after)
    {
        double c1 = coordinates[before];
        double c2 = coordinates[after];
        double d1 = deltas[before];
        double d2 = deltas[after];
        for (int i = from; i <= to; i++)
        {
            double target = coordinates[i];
            double delta;
            if (c1 == c2)
            {
                delta = d1 == d2 ? d1 : 0;
            }
            else if (target <= Math.Min(c1, c2))
            {
                delta = c1 < c2 ? d1 : d2;
            }
            else if (target >= Math.Max(c1, c2))
            {
                delta = c1 > c2 ? d1 : d2;
            }
            else
            {
                double proportion = (target - c1) / (c2 - c1);
                delta = ((1 - proportion) * d1) + (proportion * d2);
            }

            deltas[i] = delta;
        }
    }

    private static int ReadF2Dot14(ReadOnlySpan<byte> tuple, int axis)
    {
        return unchecked((short)((tuple[2 * axis] << 8) | tuple[(2 * axis) + 1]));
    }
}
