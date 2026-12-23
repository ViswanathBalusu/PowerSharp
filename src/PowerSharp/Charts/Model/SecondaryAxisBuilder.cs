// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Formats.Pptx.Charts;

namespace PowerSharp.Charts;

/// <summary>Creates the secondary axes (FR-CHM-111, spec 16 section 6.5).</summary>
internal static class SecondaryAxisBuilder
{
    /// <summary>Adds a value axis at the side opposite to the primary one, which it crosses at the largest category, and a category axis that is not shown.</summary>
    /// <param name="plotArea">The plot area.</param>
    /// <param name="group">The group that gets the axes.</param>
    /// <returns>The IDs of the category and the value axis.</returns>
    public static ImmutableArray<uint> Create(PlotArea plotArea, ChartGroup group)
    {
        bool isXy = group.Kind == ChartGroupKind.Scatter;
        bool isHorizontal = group is BarChartGroup { Direction: BarDirection.Bar };
        AxisKind categoryKind = isXy ? AxisKind.Value : plotArea.AxisList.Any(static axis => axis.Kind == AxisKind.Date) ? AxisKind.Date : AxisKind.Category;
        uint id = ChartIdAllocator.GetAxisId(plotArea);
        var category = new ChartAxis(id, categoryKind) { CrossAxisId = id + 1, IsDeleted = true, Position = isHorizontal ? AxisPosition.Left : AxisPosition.Bottom };
        if (isXy)
        {
            category.CrossBetween = CrossBetween.MidpointOfCategory;
        }

        var value = new ChartAxis(id + 1, AxisKind.Value)
        {
            CrossAxisId = id,
            Position = isHorizontal ? AxisPosition.Top : AxisPosition.Right,
            Crosses = AxisCrosses.Maximum,
            CrossBetween = ChartPresets.GetCrossBetween(group.Kind),
            NumberFormat = new AxisNumberFormat("General", SourceLinked: true),
        };
        plotArea.AxisList.AttachLast(category);
        plotArea.AxisList.AttachLast(value);
        return [id, id + 1];
    }
}
