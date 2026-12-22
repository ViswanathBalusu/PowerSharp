// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts.Extensions;

/// <summary>The series that a filter hides, which stand in extensions of their chart group, one in each (SR-CHM-037).</summary>
internal static class C15FilteredSeries
{
    private const string Item = "c15:ser";

    private static readonly ChartSchema s_series = new(Item);

    /// <summary>Gets the row of the chart groups.</summary>
    public static ChartExtension Groups { get; } = new(
        ChartExtensionUris.Filtering,
        "c15",
        ChartExNamespaces.C15,
        [
            "barChart", "bar3DChart", "lineChart", "line3DChart", "stockChart", "areaChart", "area3DChart", "pieChart", "pie3DChart", "doughnutChart", "ofPieChart", "radarChart", "scatterChart",
            "surfaceChart", "surface3DChart", "bubbleChart",
        ],
        new ChartSchema(
            "c15:filteredBarSeries|c15:filteredLineSeries|c15:filteredAreaSeries|c15:filteredPieSeries|c15:filteredRadarSeries|c15:filteredScatterSeries|c15:filteredBubbleSeries|c15:filteredSurfaceSeries"),
        Read,
        Write,
        IsRepeatable: true);

    /// <summary>Gets the element that holds a hidden series of a chart group.</summary>
    /// <param name="kind">The kind of the group.</param>
    /// <returns>The name with its prefix.</returns>
    public static string GetElementName(ChartGroupKind kind)
    {
        return kind switch
        {
            ChartGroupKind.Bar or ChartGroupKind.Bar3D => "c15:filteredBarSeries",
            ChartGroupKind.Line or ChartGroupKind.Line3D or ChartGroupKind.Stock => "c15:filteredLineSeries",
            ChartGroupKind.Area or ChartGroupKind.Area3D => "c15:filteredAreaSeries",
            ChartGroupKind.Radar => "c15:filteredRadarSeries",
            ChartGroupKind.Scatter => "c15:filteredScatterSeries",
            ChartGroupKind.Bubble => "c15:filteredBubbleSeries",
            ChartGroupKind.Surface or ChartGroupKind.Surface3D => "c15:filteredSurfaceSeries",
            _ => "c15:filteredPieSeries",
        };
    }

    private static bool Read(ChartReadContext content, ChartElement owner, KeptChartContent kept, string name)
    {
        if (owner is not ChartGroup group || name != GetElementName(group.Kind))
        {
            return false;
        }

        ChartSeries? series = null;
        content.ReadInto(kept, child =>
        {
            if (child != Item)
            {
                return false;
            }

            series = SeriesReader.Read(content, group.Kind);
            return true;
        });
        if (series is not null)
        {
            series.SetIsFiltered(true);
            group.SeriesList.AttachLastForRead(series);
        }

        return series is not null;
    }

    private static void Write(ChartChildren children, ChartExtensionTarget target)
    {
        if (target is { Owner: ChartGroup group, FilteredSeries: { } series })
        {
            children.Inline(GetElementName(group.Kind), s_series, own => SeriesWriter.Add(own, series, group.Kind, Item));
        }
    }
}
