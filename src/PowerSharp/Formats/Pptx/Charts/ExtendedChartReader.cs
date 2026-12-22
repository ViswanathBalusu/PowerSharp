// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text;
using System.Xml;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>
/// Reads what is known of an extended chart before its elements are mapped (S16.14): the layouts of the series, so that the chart has a type and a number of series, and the text of the title. The part is kept as it is.
/// </summary>
internal static class ExtendedChartReader
{
    /// <summary>Reads the part, whose root the reader is on, to its end.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="chart">The chart.</param>
    public static void Read(PptxPartReader reader, Chart chart)
    {
        List<ExtendedChartLayout> series = [];
        StringBuilder? title = null;
        bool isTitle = false;
        int titleDepth = 0;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && isTitle && reader.Depth == titleDepth)
            {
                isTitle = false;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            bool isChartEx = reader.NamespaceURI == ChartExNamespaces.Cx;
            if (isChartEx && title is null && reader.LocalName == "title" && reader.Depth == 2)
            {
                title = new StringBuilder();
                isTitle = !reader.IsEmptyElement;
                titleDepth = reader.Depth;
            }
            else if (isTitle && !reader.IsEmptyElement && ((isChartEx && reader.LocalName == "v") || (reader.LocalName == "t" && reader.NamespaceURI == PptxNames.DrawingMl)))
            {
                if (reader.Read() && reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace)
                {
                    _ = title!.Append(reader.Value);
                }
            }
            else if (isChartEx && reader.LocalName == "series" && ParseLayout(reader.GetAttribute("layoutId")) is { } layout)
            {
                series.Add(layout);
            }
        }

        AddGroup(chart, series);
        if (title is not null)
        {
            var read = new ChartTitle();
            if (title.Length > 0)
            {
                read.SetText(title.ToString());
            }

            chart.LoadTitle(read);
        }
    }

    // The line of a Pareto chart is a series of its own in the file. It belongs to the columns in front of it and is none in the model.
    private static void AddGroup(Chart chart, List<ExtendedChartLayout> series)
    {
        if (series.Count == 0)
        {
            return;
        }

        bool isPareto = series.Contains(ExtendedChartLayout.Pareto);
        var group = new ExtendedChartGroup(isPareto ? ExtendedChartLayout.Pareto : series[0]);
        chart.PlotArea.GroupList.AttachLastForRead(group);
        int count = isPareto ? series.FindAll(static layout => layout != ExtendedChartLayout.Pareto).Count : series.Count;
        for (int i = 0; i < int.Max(count, 1); i++)
        {
            group.SeriesList.AttachLastForRead(new ChartSeries(i, i, hasXyValues: false));
        }
    }

    private static ExtendedChartLayout? ParseLayout(string? layoutId)
    {
        return layoutId switch
        {
            "treemap" => ExtendedChartLayout.Treemap,
            "sunburst" => ExtendedChartLayout.Sunburst,
            "clusteredColumn" => ExtendedChartLayout.Histogram,
            "paretoLine" => ExtendedChartLayout.Pareto,
            "boxWhisker" => ExtendedChartLayout.BoxWhisker,
            "waterfall" => ExtendedChartLayout.Waterfall,
            "funnel" => ExtendedChartLayout.Funnel,
            "regionMap" => ExtendedChartLayout.RegionMap,
            _ => null,
        };
    }
}
