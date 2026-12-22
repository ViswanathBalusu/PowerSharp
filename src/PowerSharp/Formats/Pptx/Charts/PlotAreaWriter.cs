// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Writes <c>c:plotArea</c> with its chart groups, axes and data table (SR-CHM-025, SR-CHM-030). The counterpart of <see cref="PlotAreaReader"/>.</summary>
internal static class PlotAreaWriter
{
    private const string Groups =
        "barChart|bar3DChart|lineChart|line3DChart|stockChart|areaChart|area3DChart|pieChart|pie3DChart|doughnutChart|ofPieChart|radarChart|scatterChart|surfaceChart|surface3DChart|bubbleChart";

    private static readonly ChartSchema s_plotArea = new("layout", Groups, "valAx|catAx|dateAx|serAx", "dTable", "spPr");
    private static readonly ChartSchema s_dataTable = new("showHorzBorder", "showVertBorder", "showOutline", "showKeys", "spPr", "txPr");

    /// <summary>Adds the plot area.</summary>
    /// <param name="children">The children of <c>c:chart</c>.</param>
    /// <param name="plotArea">The plot area.</param>
    public static void Add(ChartChildren children, PlotArea plotArea)
    {
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(plotArea);
        if (plotArea.GroupList.Count == 0)
        {
            // The schema requires a group, and Office repairs a part without one.
            children.Writer.ThrowNotSupported("a plot area without a chart group", "SR-CHM-025");
        }

        children.Element("plotArea", plotArea, s_plotArea, own =>
        {
            ChartElementWriters.Layout(own, plotArea.Layout);
            foreach (ChartGroup group in plotArea.GroupList)
            {
                ChartGroupWriter.Add(own, group);
            }

            foreach (ChartAxis axis in plotArea.AxisList)
            {
                ChartElementWriters.Axis(own, axis);
            }

            if (plotArea.DataTable is { } table)
            {
                own.Element("dTable", table, s_dataTable, flags =>
                {
                    flags.Boolean("showHorzBorder", table.ShowHorizontalBorder);
                    flags.Boolean("showVertBorder", table.ShowVerticalBorder);
                    flags.Boolean("showOutline", table.ShowOutline);
                    flags.Boolean("showKeys", table.ShowLegendKeys);
                    flags.Format(table.Format);
                    ChartElementWriters.TextFormat(flags, table.TextFormat);
                });
            }

            own.Format(plotArea.Format);
        });
    }
}
