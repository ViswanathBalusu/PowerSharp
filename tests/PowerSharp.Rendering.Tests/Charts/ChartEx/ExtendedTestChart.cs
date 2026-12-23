// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.ChartEx;

/// <summary>
/// Extended charts of 500 × 300 points at (100, 50) of the slide, without title, legend and axes. The plot area is at (50, 30) of the chart and 400 × 240 points large.
/// </summary>
internal static class ExtendedTestChart
{
    public static Chart Add(ChartTestDeck deck, ChartType type, double?[] values, params string?[][] levels)
    {
        return Add(deck, type, [new NewChartSeries("Values", values)], levels);
    }

    public static Chart Add(ChartTestDeck deck, ChartType type, NewChartSeries[] series, params string?[][] levels)
    {
        Chart chart = AddWhole(deck, type, series, levels);
        chart.RemoveTitle();
        chart.HideLegend();
        foreach (ChartAxis axis in chart.PlotArea.Axes)
        {
            axis.IsDeleted = true;
            axis.SetGridlines(major: false, minor: false);
        }

        foreach (ChartSeries item in chart.Series)
        {
            item.RemoveDataLabels();
        }

        chart.PlotArea.Layout = new ManualLayout(LayoutTarget.Inner, LayoutMode.Edge, LayoutMode.Edge, LayoutMode.Factor, LayoutMode.Factor, 0.1, 0.1, 0.8, 0.8);
        return chart;
    }

    /// <summary>Adds a chart as a new one is.</summary>
    public static Chart AddWhole(ChartTestDeck deck, ChartType type, NewChartSeries[] series, params string?[][] levels)
    {
        return deck.Slide.Shapes.Shapes.AddChart(type, FitTestDeck.Bounds(100, 50, 500, 300), new NewChartData(series) { Levels = levels.Length == 0 ? null : levels }).Chart;
    }

    /// <summary>Gets a level of categories, in which an empty entry of the text is no label.</summary>
    public static string?[] Level(string texts)
    {
        return [.. texts.Split(',').Select(static text => text.Length == 0 ? null : text)];
    }

    public static ChartFamilyContext NewContext(ChartTestDeck deck, Chart chart, int group = 0)
    {
        ChartRenderInput input = ChartRenderInputBuilder.Build(chart);
        ChartRenderParameters parameters = ChartRenderParameters.Default.For(input);
        return new ChartFamilyContext(input, input.Groups[group], deck.LayOut(chart, input, parameters), parameters, deck.NewMeasurer(chart));
    }

    public static T LayOut<T>(ChartTestDeck deck, Chart chart, int group = 0)
    {
        ChartFamilyContext context = NewContext(deck, chart, group);
        return (T)context.Group.Renderer!.Layout(context)!;
    }

    public static string Text(ChartRect rect)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Round(rect.X)} {Round(rect.Y)} {Round(rect.Width)} {Round(rect.Height)}");
    }

    private static double Round(double value)
    {
        return Math.Round(value, 2) + 0.0;
    }
}
