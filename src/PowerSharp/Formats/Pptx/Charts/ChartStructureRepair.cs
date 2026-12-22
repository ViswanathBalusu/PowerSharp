// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Reports a chart whose structure is incomplete (SR-CHM-025). It has an empty plot area and the type <see cref="ChartType.Unknown"/>, and the save copies its part as long as nobody edits it.</summary>
internal static class ChartStructureRepair
{
    /// <summary>Checks that <c>c:chart</c> has a plot area with a chart group.</summary>
    /// <param name="content">The context of the part, on <c>c:chart</c>.</param>
    /// <param name="chart">The chart.</param>
    public static void CheckPlotArea(ChartReadContext content, Chart chart)
    {
        if (chart.PlotArea.GroupList.Count == 0)
        {
            content.Report(ChartDiagnostics.InvalidChartValue, "/c:chartSpace/c:chart/c:plotArea");
        }
    }
}
