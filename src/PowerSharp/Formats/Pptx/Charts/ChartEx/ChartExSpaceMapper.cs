// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Themes;

namespace PowerSharp.Formats.Pptx.Charts.ChartEx;

/// <summary>Reads and writes <c>cx:chartSpace</c>, <c>cx:chart</c> and <c>cx:plotArea</c> (tables 5.11.1 and 5.11.2, SR-CHM-100).</summary>
internal static class ChartExSpaceMapper
{
    private static readonly ChartSchema s_space = new("chartData", "chart|dashboard", "spPr", "txPr", "clrMapOvr", "fmtOvrs", "printSettings");
    private static readonly ChartSchema s_chart = new("title", "plotArea", "legend");
    private static readonly ChartSchema s_plotArea = new("plotAreaRegion", "axis", "spPr");

    /// <summary>Reads the root element, which the reader is on.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="chart">The chart.</param>
    /// <returns><see langword="false"/> when the chart space has no chart.</returns>
    public static bool Read(ChartReadContext content, Chart chart)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(chart);
        content.Chart = chart;
        bool hasChart = false;
        var series = new ChartExSeriesMapper(content, chart);
        content.ReadElement(chart, name =>
        {
            switch (name)
            {
                case "chartData":
                    ChartExDataMapper.Read(content, chart);
                    return true;
                case "chart":
                    hasChart = true;
                    ReadChart(content, chart, series);
                    return true;
                case "spPr":
                    return content.ReadFormat(chart.Format);
                case "txPr":
                    return ChartTextMapper.ReadFormat(content, chart.TextFormat);
                case "clrMapOvr":
                    ChartSpaceReader.ReadColorMap(content, chart);
                    return true;
                default:
                    return false;
            }
        });
        series.Complete();
        return hasChart;
    }

    /// <summary>Writes the root element.</summary>
    /// <param name="writer">The writer of the part.</param>
    /// <param name="chart">The chart.</param>
    /// <param name="workbookRelationship">The relationship to the workbook, or <see langword="null"/>.</param>
    public static void Write(ChartXmlWriter writer, Chart chart, string? workbookRelationship)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(chart);
        ChartExDataPlan plan = ChartExDataMapper.Plan(chart);
        writer.WriteRoot(chart, s_space, space =>
        {
            ChartExDataMapper.Add(space, chart, plan, workbookRelationship);
            space.Inline("chart", s_chart, own =>
            {
                ChartExTextElementsMapper.AddTitle(own, "title", chart.Title);
                own.Element("plotArea", chart.PlotArea, s_plotArea, area =>
                {
                    ChartExSeriesMapper.Add(area, chart, plan);
                    foreach (ChartAxis axis in chart.PlotArea.AxisList)
                    {
                        ChartExAxisMapper.Add(area, axis);
                    }

                    area.Format(chart.PlotArea.Format);
                });
                ChartExTextElementsMapper.AddLegend(own, chart.Legend);
            });
            space.Format(chart.Format);
            ChartExTextElementsMapper.AddFormat(space, chart.TextFormat);
            if (chart.ColorMapOverride is { } map)
            {
                space.Inline("clrMapOvr", ChartSchema.Empty, null, xml => ColorMapMapper.WriteAttributes(xml, map));
            }
        });
    }

    private static void ReadChart(ChartReadContext content, Chart chart, ChartExSeriesMapper series)
    {
        content.ReadInto(
            chart,
            name =>
            {
                switch (name)
                {
                    case "title":
                        chart.LoadTitle(ChartExTextElementsMapper.ReadTitle(content));
                        return true;
                    case "plotArea":
                        content.ReadElement(chart.PlotArea, child => child switch
                        {
                            "plotAreaRegion" => series.ReadRegion(),
                            "axis" => ChartExAxisMapper.Read(content, chart.PlotArea),
                            "spPr" => content.ReadFormat(chart.PlotArea.Format),
                            _ => false,
                        });
                        return true;
                    case "legend":
                        chart.LoadLegend(ChartExTextElementsMapper.ReadLegend(content));
                        return true;
                    default:
                        return false;
                }
            },
            isAlwaysKept: true);
    }
}
