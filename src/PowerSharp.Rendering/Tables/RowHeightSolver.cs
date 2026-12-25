// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Rendering.Tables;

/// <summary>What a cell needs along one axis of the grid, in EMU.</summary>
/// <param name="First">The first row or column of the cell.</param>
/// <param name="Span">The number of rows or columns.</param>
/// <param name="Required">The size that the cell needs.</param>
internal readonly record struct TrackNeed(int First, int Span, long Required)
{
    internal int Last => First + Span - 1;
}

/// <summary>Computes the heights of rows and the smallest widths of columns, as measured in PowerPoint 16.0 build 20625 (spec 13 section 6.9).</summary>
internal static class RowHeightSolver
{
    /// <summary>Growth below this many EMU, 0.01 pt, is rounding.</summary>
    internal const long Tolerance = 127;

    /// <summary>Grows rows: what a cell over several rows lacks goes to its last row.</summary>
    /// <param name="declared">The declared heights.</param>
    /// <param name="needs">What the cells need.</param>
    internal static long[] SolveRows(ReadOnlySpan<long> declared, IReadOnlyList<TrackNeed> needs)
    {
        long[] heights = declared.ToArray();
        List<TrackNeed>[] byLast = GroupByLast(heights.Length, needs);
        long[] offsets = new long[heights.Length + 1];
        for (int row = 0; row < heights.Length; row++)
        {
            foreach (TrackNeed need in byLast[row])
            {
                Grow(ref heights[row], need.Required - (offsets[row] - offsets[need.First]));
            }

            offsets[row + 1] = offsets[row] + heights[row];
        }

        return heights;
    }

    /// <summary>Widens columns: what a cell over several columns lacks is shared by them, with the remainder in the last one.</summary>
    /// <param name="declared">The widths of the grid.</param>
    /// <param name="needs">What the cells need.</param>
    internal static long[] SolveColumns(ReadOnlySpan<long> declared, IReadOnlyList<TrackNeed> needs)
    {
        long[] widths = declared.ToArray();
        foreach (TrackNeed need in needs)
        {
            if (need.Span == 1)
            {
                Grow(ref widths[need.First], need.Required);
            }
        }

        foreach (TrackNeed need in needs)
        {
            long lacking = need.Required;
            for (int i = need.First; i <= need.Last; i++)
            {
                lacking -= widths[i];
            }

            if (need.Span > 1 && lacking > Tolerance)
            {
                long share = lacking / need.Span;
                for (int i = need.First; i <= need.Last; i++)
                {
                    widths[i] += share;
                }

                widths[need.Last] += lacking - (share * need.Span);
            }
        }

        return widths;
    }

    private static List<TrackNeed>[] GroupByLast(int count, IReadOnlyList<TrackNeed> needs)
    {
        var groups = new List<TrackNeed>[count];
        for (int i = 0; i < count; i++)
        {
            groups[i] = [];
        }

        foreach (TrackNeed need in needs)
        {
            groups[need.Last].Add(need);
        }

        return groups;
    }

    private static void Grow(ref long size, long required)
    {
        if (required > size + Tolerance)
        {
            size = required;
        }
    }
}
