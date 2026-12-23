// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Writes <c>c:ser</c> (SR-CHM-034, SR-CHM-131, SR-CHM-134). The counterpart of <see cref="SeriesReader"/>.</summary>
internal static class SeriesWriter
{
    private static readonly ChartSchema s_bar =
        new("idx", "order", "tx", "spPr", "invertIfNegative", "pictureOptions", "dPt", "dLbls", "trendline", "errBars", "cat", "val", "shape");

    private static readonly ChartSchema s_line = new("idx", "order", "tx", "spPr", "marker", "dPt", "dLbls", "trendline", "errBars", "cat", "val", "smooth");
    private static readonly ChartSchema s_area = new("idx", "order", "tx", "spPr", "pictureOptions", "dPt", "dLbls", "trendline", "errBars", "cat", "val");
    private static readonly ChartSchema s_pie = new("idx", "order", "tx", "spPr", "explosion", "dPt", "dLbls", "cat", "val");
    private static readonly ChartSchema s_radar = new("idx", "order", "tx", "spPr", "marker", "dPt", "dLbls", "cat", "val");
    private static readonly ChartSchema s_scatter = new("idx", "order", "tx", "spPr", "marker", "dPt", "dLbls", "trendline", "errBars", "xVal", "yVal", "smooth");

    private static readonly ChartSchema s_bubble =
        new("idx", "order", "tx", "spPr", "invertIfNegative", "dPt", "dLbls", "trendline", "errBars", "xVal", "yVal", "bubbleSize", "bubble3D");

    private static readonly ChartSchema s_surface = new("idx", "order", "tx", "spPr", "cat", "val");

    /// <summary>Adds a series.</summary>
    /// <param name="children">The children of the chart group.</param>
    /// <param name="series">The series.</param>
    /// <param name="kind">The kind of the group, which gives the type of the element.</param>
    /// <param name="name">The name of the element, which has another prefix when a filter hides the series.</param>
    public static void Add(ChartChildren children, ChartSeries series, ChartGroupKind kind, string name = "ser")
    {
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(series);
        children.Element(name, series, GetSchema(kind), own => AddContent(own, series, kind));
    }

    /// <summary>Tells whether a series can have a child element.</summary>
    /// <param name="kind">The kind of the group.</param>
    /// <param name="name">The local name of the child.</param>
    /// <returns><see langword="true"/> when the type of the series has it.</returns>
    public static bool Allows(ChartGroupKind kind, string name)
    {
        return GetSchema(kind).GetRank(name) >= 0;
    }

    private static ChartSchema GetSchema(ChartGroupKind kind)
    {
        return kind switch
        {
            ChartGroupKind.Bar or ChartGroupKind.Bar3D => s_bar,
            ChartGroupKind.Line or ChartGroupKind.Line3D or ChartGroupKind.Stock => s_line,
            ChartGroupKind.Area or ChartGroupKind.Area3D => s_area,
            ChartGroupKind.Pie or ChartGroupKind.Pie3D or ChartGroupKind.Doughnut or ChartGroupKind.OfPie => s_pie,
            ChartGroupKind.Radar => s_radar,
            ChartGroupKind.Scatter => s_scatter,
            ChartGroupKind.Surface or ChartGroupKind.Surface3D => s_surface,
            _ => s_bubble,
        };
    }

    private static void AddContent(ChartChildren children, ChartSeries series, ChartGroupKind kind)
    {
        children.Integer("idx", series.Index);
        children.Integer("order", series.Order);
        ChartElementWriters.SeriesName(children, series);
        children.Format(series.Format);
        switch (kind)
        {
            case ChartGroupKind.Bar or ChartGroupKind.Bar3D:
                children.Boolean("invertIfNegative", series.InvertIfNegative);
                if (series.Shape is { } shape)
                {
                    children.Token("shape", shape, ChartSimpleTypes.BarShapes);
                }

                break;
            case ChartGroupKind.Line or ChartGroupKind.Stock or ChartGroupKind.Scatter:
                children.Boolean("smooth", series.Smooth);
                break;
            case ChartGroupKind.Line3D:
                children.DeclaredBoolean("smooth", series.Smooth, absent: false);
                break;
            case ChartGroupKind.Pie or ChartGroupKind.Pie3D or ChartGroupKind.Doughnut or ChartGroupKind.OfPie:
                children.DeclaredInteger("explosion", series.Explosion, 0);
                break;
            case ChartGroupKind.Bubble:
                children.Boolean("invertIfNegative", series.InvertIfNegative);
                children.Boolean("bubble3D", series.Bubble3D || (series.GroupOrNull is BubbleChartGroup { Bubble3D: true } group && !group.WasRead("bubble3D")));
                break;
            default:
                break;
        }

        ChartElementWriters.SeriesDetails(children, series, kind);
        ChartElementWriters.Categories(children, series);
        ChartElementWriters.Values(children, series);
        ChartElementWriters.BubbleSizes(children, series);
    }
}
