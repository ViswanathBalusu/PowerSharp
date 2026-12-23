// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes;

// The factories of charts (spec 16 section 6.8, FR-CHM-230). Each is one change, as the other factories.
public sealed partial class ShapeCollection
{
    /// <summary>Adds a chart in front of every other shape of this collection, with its data in an embedded workbook.</summary>
    /// <remarks>
    /// The chart has the title that its data gives, a legend at the bottom when it has several series or slices, and gridlines at the values. Treemaps and sunbursts also show the names of their nodes, waterfalls and
    /// funnels the values.
    /// </remarks>
    /// <param name="type">The type. Every one but <see cref="ChartType.Combination"/>, which <see cref="ChartSeries.SetType"/> makes, and <see cref="ChartType.Unknown"/>.</param>
    /// <param name="bounds">The frame, in the coordinates of this collection.</param>
    /// <param name="data">The data, or <see langword="null"/> for a sample that shows what the type looks like.</param>
    /// <returns>The frame of the chart.</returns>
    /// <exception cref="ArgumentException">The type is one that no new chart can have, or the data does not fit it.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The type is not a member of the enumeration, or <paramref name="bounds"/> has a negative size or is outside the coordinate range of a slide.</exception>
    /// <exception cref="Primitives.Diagnostics.ResourceLimitExceededException">The data exceeds the limits of series or points, or every shape ID of the tree is used.</exception>
    public ChartFrame AddChart(ChartType type, Rect2D bounds, NewChartData? data = null)
    {
        return InsertChart(Count, type, bounds, data);
    }

    /// <summary>Inserts a chart at <paramref name="index"/>; otherwise it is <see cref="AddChart(ChartType, Rect2D, NewChartData?)"/>.</summary>
    /// <param name="index">The z position, from 0 (backmost) to <see cref="ModelCollection{T}.Count"/> (frontmost) inclusive.</param>
    /// <param name="type">The type.</param>
    /// <param name="bounds">The frame, in the coordinates of this collection.</param>
    /// <param name="data">The data, or <see langword="null"/> for a sample.</param>
    /// <returns>The frame of the chart.</returns>
    /// <exception cref="ArgumentException">The type is one that no new chart can have, or the data does not fit it.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside its range, the type is not a member of the enumeration, or <paramref name="bounds"/> has a negative size or is outside the coordinate range of a slide.</exception>
    /// <exception cref="Primitives.Diagnostics.ResourceLimitExceededException">The data exceeds the limits of series or points, or every shape ID of the tree is used.</exception>
    public ChartFrame InsertChart(int index, ChartType type, Rect2D bounds, NewChartData? data = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, Count);
        DeclaredTransform transform = CreateFrame(bounds, null, null, nameof(bounds));
        ChartFrame frame = ChartFactory.Create(type, data);
        frame.DeclaredTransform = transform;
        return InsertNew(index, frame, "Chart");
    }
}
