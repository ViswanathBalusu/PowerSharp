// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Shapes;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Charts.Model;

/// <summary>Builds charts from the internal model, the way the reader does.</summary>
internal static class ChartFixtures
{
    internal static Chart NewChart(ChartKind kind = ChartKind.Classic)
    {
        var frame = new ChartFrame("http://schemas.openxmlformats.org/drawingml/2006/chart", new Chart(kind));
        return frame.Chart;
    }

    /// <summary>A chart in a slide of a presentation, whose model counts as read.</summary>
    internal static Chart NewChartInDeck(out Presentation presentation)
    {
        Chart chart = NewChart();
        presentation = new Presentation();
        AddSlide(presentation).Shapes.Shapes.Add(chart.Frame);
        chart.MarkLoaded();
        return chart;
    }

    internal static T AddGroup<T>(this Chart chart, T group, params uint[] axisIds)
        where T : ChartGroup
    {
        chart.PlotArea.GroupList.AttachLast(group);
        group.AxisIds = [.. axisIds];
        return group;
    }

    internal static ChartAxis AddAxis(this Chart chart, uint id, AxisKind kind, uint crossAxis, AxisPosition position = AxisPosition.Bottom)
    {
        var axis = new ChartAxis(id, kind) { CrossAxisId = crossAxis, Position = position };
        chart.PlotArea.AxisList.AttachLast(axis);
        return axis;
    }

    internal static ChartSeries AddSeries(this ChartGroup group, int index, int? order = null, string? name = null, int points = 0)
    {
        var series = new ChartSeries(index, order ?? index, group.Kind is ChartGroupKind.Scatter or ChartGroupKind.Bubble);
        if (name is not null)
        {
            series.Name.SetLiteral(name);
        }

        if (points > 0)
        {
            var numbers = new NumericValueStore();
            string?[] labels = new string?[points];
            for (int point = 0; point < points; point++)
            {
                _ = numbers.TryAdd(point, point + 1);
                labels[point] = "C" + (point + 1);
            }

            series.Values.SetContent(ChartValueContent.OfNumbers("Sheet1!$B$2:$B$9", "General", points, numbers));
            series.Categories.SetContent(ChartValueContent.OfTexts("Sheet1!$A$2:$A$9", points, labels));
        }

        group.SeriesList.AttachLast(series);
        return series;
    }
}
