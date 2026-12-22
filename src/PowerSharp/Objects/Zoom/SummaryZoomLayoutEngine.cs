// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Objects;

/// <summary>
/// The grid layout of a summary zoom (spec 15 section 6.10, FR-MED-168), measured with PowerPoint 16.0 build 20625, which lays a grid out anew when it opens the file. The items have the shape of a slide.
/// With <c>c</c> columns and <c>ceil(n / c)</c> rows an item is as large as fits in 90 percent of the width divided by the columns and of the height divided by the rows; the smallest number of columns that
/// gives the largest item is taken. The gap between items is a fifteenth of their height, the block of items is centered in the frame, and the last row starts at the left.
/// </summary>
internal static class SummaryZoomLayoutEngine
{
    private const double Filled = 0.9;
    private const double GapsPerHeight = 15;

    /// <summary>Gives the places of the items inside the frame.</summary>
    /// <param name="frame">The size of the frame.</param>
    /// <param name="slide">The size of the slides.</param>
    /// <param name="count">The number of items.</param>
    /// <returns>The places, relative to the frame, in the order of the items; empty when a size is empty.</returns>
    internal static Rect2D[] Arrange(Size2D frame, Size2D slide, int count)
    {
        if (count <= 0 || frame.Width.Emu <= 0 || frame.Height.Emu <= 0 || slide.Width.Emu <= 0 || slide.Height.Emu <= 0)
        {
            return [];
        }

        double aspect = (double)slide.Width.Emu / slide.Height.Emu;
        int columns = 1;
        double width = 0;
        for (int candidate = 1; candidate <= count; candidate++)
        {
            double fitted = Math.Min(Filled * frame.Width.Emu / candidate, Filled * frame.Height.Emu / Rows(count, candidate) * aspect);

            // Equal sizes differ in the last bits only; the fewer columns stay.
            if (fitted > width * (1 + 1e-9))
            {
                (columns, width) = (candidate, fitted);
            }
        }

        int rows = Rows(count, columns);
        double height = width / aspect;
        double gap = height / GapsPerHeight;
        double left = (frame.Width.Emu - (columns * width) - ((columns - 1) * gap)) / 2;
        double top = (frame.Height.Emu - (rows * height) - ((rows - 1) * gap)) / 2;
        var places = new Rect2D[count];
        for (int i = 0; i < count; i++)
        {
            places[i] = new Rect2D(
                new Point2D(Round(left + ((i % columns) * (width + gap))), Round(top + ((i / columns) * (height + gap)))),
                new Size2D(Round(width), Round(height)));
        }

        return places;
    }

    private static int Rows(int count, int columns)
    {
        return (count + columns - 1) / columns;
    }

    private static Length Round(double emu)
    {
        return new Length((long)Math.Round(emu, MidpointRounding.AwayFromZero));
    }
}
