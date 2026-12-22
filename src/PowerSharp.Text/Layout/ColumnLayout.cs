// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>A column of a <see cref="TextLayout"/>. A body without columns has one.</summary>
/// <param name="FirstLine">The index of its first line in <see cref="TextLayout.Lines"/>.</param>
/// <param name="LineCount">The number of its lines.</param>
/// <param name="Bounds">The place and width of the column, and the top and height of the text area.</param>
public sealed record LayoutColumn(int FirstLine, int LineCount, RectangleF Bounds);

/// <summary>The widths of the columns of an area (chapter 12 section 6.12.3, FR-LYT-245).</summary>
/// <param name="Count">The number of columns, at least 1.</param>
/// <param name="WidthPt">The width of each, not negative.</param>
/// <param name="SpacingPt">The space between two.</param>
internal readonly record struct ColumnGrid(int Count, double WidthPt, double SpacingPt)
{
    /// <summary>Divides a width. Spacing that leaves nothing gives columns without width that are spread over the area, like in PowerPoint.</summary>
    internal static ColumnGrid Create(TextBoxSettings box, double width)
    {
        ArgumentNullException.ThrowIfNull(box);
        int count = Math.Max(1, box.ColumnCount);
        if (count == 1)
        {
            return new ColumnGrid(1, width, 0);
        }

        double spacing = Math.Max(0, box.ColumnSpacingPt);
        double column = (width - ((count - 1) * spacing)) / count;
        return column >= 0 ? new ColumnGrid(count, column, spacing) : new ColumnGrid(count, 0, width / (count - 1));
    }

    /// <summary>Gets the left edge of a column.</summary>
    /// <param name="index">The index in reading order.</param>
    /// <param name="rightToLeft">Whether the first column is at the right.</param>
    internal double GetLeft(int index, bool rightToLeft)
    {
        return (rightToLeft ? Count - 1 - index : index) * (WidthPt + SpacingPt);
    }
}

/// <summary>What fits when lines fill columns.</summary>
/// <param name="LineCount">How many lines have a place.</param>
/// <param name="HeightPt">The height of the tallest column.</param>
/// <param name="IsWithin">Whether all lines have a place inside the height that was given.</param>
internal readonly record struct ColumnFill(int LineCount, double HeightPt, bool IsWithin);

/// <summary>Distributes lines to columns.</summary>
internal static class ColumnLayout
{
    /// <summary>How much a line can be too low, in points.</summary>
    internal const double Tolerance = 0.01;

    /// <summary>
    /// Fills one column after the other and gives every line its column and its top. A column starts without the space before its first line; the
    /// space after its last line does not count for its height, except in a body without columns and at the end of the text.
    /// </summary>
    /// <param name="lines">The lines.</param>
    /// <param name="columns">The number of columns.</param>
    /// <param name="height">The height of a column. Lines that do not fit in the last one have no place, only the first line always has one.</param>
    internal static ColumnFill Fill(IReadOnlyList<FlowLine> lines, int columns, double height)
    {
        ArgumentNullException.ThrowIfNull(lines);
        double limit = height + Tolerance;
        double tallest = 0;
        double bottom = 0;
        double next = 0;
        int column = 0;
        bool within = true;
        for (int i = 0; i < lines.Count; i++)
        {
            FlowLine line = lines[i];
            double gap = line.BeforePt;
            if (next + gap + line.Metrics.BottomPt > limit)
            {
                if (i == 0)
                {
                    within = false;
                }
                else if (column + 1 == columns || line.Metrics.BottomPt > limit)
                {
                    return new ColumnFill(i, Math.Max(tallest, bottom), false);
                }
                else
                {
                    tallest = Math.Max(tallest, bottom);
                    column++;
                    next = 0;
                    gap = 0;
                }
            }

            line.Column = column;
            line.GapPt = gap;
            line.TopPt = next + gap;
            bottom = line.BottomPt + (columns == 1 || i == lines.Count - 1 ? line.AfterPt : 0);
            next = line.TopPt + line.Metrics.HeightPt + line.AfterPt;
        }

        return new ColumnFill(lines.Count, Math.Max(tallest, bottom), within);
    }

    /// <summary>
    /// Fills the columns with all lines. When they do not fit, the columns get as high as they have to, so that the lines are balanced
    /// between them; PowerPoint does the same.
    /// </summary>
    internal static ColumnFill FillAll(IReadOnlyList<FlowLine> lines, int columns, double height)
    {
        if (columns == 1)
        {
            return Fill(lines, 1, double.PositiveInfinity);
        }

        ColumnFill result = Fill(lines, columns, height);
        if (result.IsWithin)
        {
            return result;
        }

        double low = height;
        double high = Math.Max(height, Fill(lines, 1, double.PositiveInfinity).HeightPt);
        while (high - low > Tolerance / 4)
        {
            double middle = (low + high) / 2;
            if (middle <= low || middle >= high)
            {
                break;
            }

            if (Fill(lines, columns, middle).IsWithin)
            {
                high = middle;
            }
            else
            {
                low = middle;
            }
        }

        return Fill(lines, columns, high);
    }
}
#pragma warning restore PSR003
