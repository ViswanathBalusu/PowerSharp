// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Reads <c>c:plotArea</c>: the groups and the axes in file order, the data table and the format (SR-CHM-030).</summary>
internal static class PlotAreaReader
{
    /// <summary>The path of the element, for diagnostics.</summary>
    internal const string Path = "/c:chartSpace/c:chart/c:plotArea";

    /// <summary>Reads the element that the reader is on.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="plotArea">The plot area of the chart.</param>
    public static void Read(ChartReadContext content, PlotArea plotArea)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(plotArea);
        content.ReadElement(plotArea, name =>
        {
            if (ChartGroupReader.Create(name) is { } group)
            {
                ChartGroupReader.Read(content, group);
                plotArea.GroupList.AttachLastForRead(group);
                return true;
            }

            switch (name)
            {
                case "layout":
                    plotArea.Layout = ManualLayoutMapper.Read(content, plotArea, isPlotArea: true);
                    return true;
                case "valAx":
                    plotArea.AxisList.AttachLastForRead(AxisReader.Read(content, AxisKind.Value));
                    return true;
                case "catAx":
                    plotArea.AxisList.AttachLastForRead(AxisReader.Read(content, AxisKind.Category));
                    return true;
                case "dateAx":
                    plotArea.AxisList.AttachLastForRead(AxisReader.Read(content, AxisKind.Date));
                    return true;
                case "serAx":
                    plotArea.AxisList.AttachLastForRead(AxisReader.Read(content, AxisKind.Series));
                    return true;
                case "dTable":
                    plotArea.LoadDataTable(ReadDataTable(content));
                    return true;
                case "spPr":
                    return content.ReadFormat(plotArea.Format);
                default:
                    return false;
            }
        });
        SeriesIndexRepair.Repair(content, plotArea);
        LabelPositionRules.Check(content, plotArea);
        AxisReferenceResolver.Resolve(content, plotArea);
    }

    // SR-CHM-036, SR-CHM-130: an absent flag is what an element without a value is.
    private static ChartDataTable ReadDataTable(ChartReadContext content)
    {
        bool absent = content.AbsentBoolean;
        var table = new ChartDataTable { ShowHorizontalBorder = absent, ShowVerticalBorder = absent, ShowOutline = absent, ShowLegendKeys = absent };
        content.ReadElement(table, name =>
        {
            switch (name)
            {
                case "showHorzBorder":
                    table.ShowHorizontalBorder = content.ReadBoolean(table);
                    return true;
                case "showVertBorder":
                    table.ShowVerticalBorder = content.ReadBoolean(table);
                    return true;
                case "showOutline":
                    table.ShowOutline = content.ReadBoolean(table);
                    return true;
                case "showKeys":
                    table.ShowLegendKeys = content.ReadBoolean(table);
                    return true;
                case "spPr":
                    return content.ReadFormat(table.Format);
                case "txPr":
                    return ChartTextMapper.ReadFormat(content, table.TextFormat);
                default:
                    return false;
            }
        });
        return table;
    }
}
