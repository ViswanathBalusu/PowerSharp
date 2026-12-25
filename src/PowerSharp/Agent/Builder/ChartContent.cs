// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Builder;

/// <summary>Makes the charts of outlines (FR-AIX-184).</summary>
/// <remarks>
/// The type, categories and series map to a new chart of the same kind. A combination draws the first series as columns and the others as lines. The X values of a scatter
/// chart are the categories when all of them are numbers, and count from 1 otherwise. Data that the type cannot show is left to a table.
/// </remarks>
internal static class ChartContent
{
    /// <summary>Tells whether the outline gives a chart that can be made.</summary>
    internal static bool Fits(OutlineChart chart)
    {
        if (chart.Series.Count == 0 || Points(chart) == 0)
        {
            return false;
        }

        try
        {
            _ = ChartFactory.Create(TypeOf(chart), DataOf(chart));
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Adds the chart at a position of the collection, with its title and a description of it as alternative text.</summary>
    internal static ChartFrame Place(ShapeCollection shapes, int index, Placeholder? placeholder, Rect2D bounds, OutlineChart source)
    {
        ChartFrame frame = shapes.InsertChart(index, TypeOf(source), bounds, DataOf(source));
        frame.Placeholder = placeholder;
        Chart chart = frame.Chart;
        if (source.Type == ChartType.Combination)
        {
            for (int i = 1; i < chart.Series.Count; i++)
            {
                chart.Series[i].SetType(ChartType.Line);
            }
        }

        if (!string.IsNullOrWhiteSpace(source.Title))
        {
            _ = chart.SetTitle(MarkdownSubset.Clean(source.Title).Trim());
        }

        frame.AltText = chart.CreateSummary().AltText;
        return frame;
    }

    private static ChartType TypeOf(OutlineChart chart)
    {
        return chart.Type == ChartType.Combination ? ChartType.ClusteredColumn : chart.Type;
    }

    private static int Points(OutlineChart chart)
    {
        return Math.Max(chart.Categories.Count, chart.Series.Max(static series => series.Values.Count));
    }

    private static NewChartData DataOf(OutlineChart chart)
    {
        int points = Points(chart);
        string[] categories = [.. Enumerable.Range(0, points).Select(i => i < chart.Categories.Count ? MarkdownSubset.Clean(chart.Categories[i]) : (i + 1).ToString(CultureInfo.InvariantCulture))];
        NewChartSeries[] series =
        [
            .. chart.Series.Select(item => new NewChartSeries(MarkdownSubset.Clean(item.Name), [.. Enumerable.Range(0, points).Select(i => i < item.Values.Count ? item.Values[i] : null)])),
        ];
        ChartType type = TypeOf(chart);
        if (type.ToString().Contains("Scatter", StringComparison.Ordinal) || type.ToString().Contains("Bubble", StringComparison.Ordinal))
        {
            var numbers = new List<double>(points);
            foreach (string category in categories)
            {
                if (double.TryParse(category, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number))
                {
                    numbers.Add(number);
                }
            }

            return new NewChartData(series) { XValues = numbers.Count == points ? numbers : [.. Enumerable.Range(1, points).Select(static i => (double)i)] };
        }

        return new NewChartData(categories, series);
    }
}
