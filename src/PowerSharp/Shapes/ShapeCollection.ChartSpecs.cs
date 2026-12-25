// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes;

// Charts from a specification (spec 16 section 3.20, FR-CHM-400).
public sealed partial class ShapeCollection
{
    /// <summary>Adds the chart that a specification describes, in front of every other shape of this collection.</summary>
    /// <param name="spec">The specification; it needs data.</param>
    /// <param name="bounds">The frame, in the coordinates of this collection.</param>
    /// <returns>The frame of the chart.</returns>
    /// <exception cref="ArgumentException">The data does not fit the type, or a member cannot be applied.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bounds"/> has a negative size or is outside the coordinate range of a slide.</exception>
    /// <exception cref="ChartCombinationException">The types cannot be combined.</exception>
    /// <exception cref="Primitives.Diagnostics.ResourceLimitExceededException">The data exceeds the limits of series or points, or every shape ID of the tree is used.</exception>
    public ChartFrame AddChart(ChartSpec spec, Rect2D bounds)
    {
        ChartFrame frame = AddChartFrame(ChartSpecFactory.Create(spec), bounds);
        DescribeAgain(frame, spec.AltText);
        return frame;
    }

    // The summary reads the number formats as the chart shows them once it is part of a slide.
    internal static void DescribeAgain(ChartFrame frame, string? altText)
    {
        if (altText == ChartSpec.SummaryAltText)
        {
            frame.AltText = frame.Chart.CreateSummary().AltText;
        }
    }

    internal ChartFrame AddChartFrame(ChartFrame frame, Rect2D bounds)
    {
        DeclaredTransform transform = CreateFrame(bounds, null, null, nameof(bounds));
        frame.DeclaredTransform = transform;
        return InsertNew(Count, frame, "Chart");
    }
}
