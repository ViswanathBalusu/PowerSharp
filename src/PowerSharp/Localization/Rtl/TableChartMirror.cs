// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Tables;

namespace PowerSharp.Localization;

/// <summary>Mirrors what is inside tables and charts (spec 40 FR-ENH-143, T40.21.03).</summary>
internal static class TableChartMirror
{
    /// <summary>Mirrors a table: its columns get the opposite order, or only the order in which they are drawn changes.</summary>
    /// <param name="table">The table. One that runs from right to left already stays as it is.</param>
    /// <param name="useFlag">Whether the right-to-left setting of the table is used, which keeps the order of the columns in the file; PowerPoint draws the first column at the right then.</param>
    public static void Apply(Table table, bool useFlag)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (table.Options.RightToLeft)
        {
            return;
        }

        if (useFlag)
        {
            table.Options = table.Options with { RightToLeft = true };
        }
        else
        {
            table.MirrorColumns();
        }
    }

    /// <summary>
    /// Mirrors the axes of a chart that has categories: the axis that runs from left to right gets the opposite direction, and with it the axis at its start goes to the other side.
    /// </summary>
    /// <param name="chart">The chart.</param>
    /// <returns><see langword="false"/> when the chart has nothing to mirror: pie, doughnut and radar charts, charts with two number axes, whose numbers go on running from left to right, and extended charts.</returns>
    /// <remarks>
    /// In column, line, area and stock charts that axis has the categories. In a chart with horizontal bars it has the values, so the bars grow to the left and the categories stand at the right in their old order;
    /// to reverse the categories would turn that chart upside down.
    /// </remarks>
    public static bool Apply(Chart chart)
    {
        ArgumentNullException.ThrowIfNull(chart);
        if (!chart.IsReadable)
        {
            return false;
        }

        List<ChartAxis> axes = [.. chart.PlotArea.Groups.Where(HasCategories).SelectMany(static group => group.Axes).Distinct()];
        foreach (ChartAxis axis in axes)
        {
            switch (axis.Position)
            {
                case AxisPosition.Bottom or AxisPosition.Top:
                    // The depth axis of a chart in three dimensions stands at the bottom too, and runs to the back.
                    if (axis.Kind != AxisKind.Series)
                    {
                        axis.Scaling = axis.Scaling with { Orientation = axis.Scaling.Orientation == AxisOrientation.MinMax ? AxisOrientation.MaxMin : AxisOrientation.MinMax };
                    }

                    break;
                case AxisPosition.Left:
                    axis.Position = AxisPosition.Right;
                    break;
                case AxisPosition.Right:
                    axis.Position = AxisPosition.Left;
                    break;
            }
        }

        return axes.Count > 0;
    }

    private static bool HasCategories(ChartGroup group)
    {
        return group.Kind is ChartGroupKind.Bar or ChartGroupKind.Bar3D or ChartGroupKind.Line or ChartGroupKind.Line3D or ChartGroupKind.Area or ChartGroupKind.Area3D or ChartGroupKind.Stock
            or ChartGroupKind.Surface or ChartGroupKind.Surface3D;
    }
}
