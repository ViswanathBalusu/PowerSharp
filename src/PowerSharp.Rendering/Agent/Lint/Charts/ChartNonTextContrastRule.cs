// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Lint.Charts;

/// <summary>PSL1708: bars, areas and slices without an outline that are hard to see on their background (T17.25.04, WCAG 1.4.11).</summary>
internal sealed class ChartNonTextContrastRule(ILayoutMeasurement measurement) : ChartLayoutRule(
    "PSL1708", measurement, new LintThreshold(Minimum, 3, 1, 21, "The contrast ratio that a fill needs."))
{
    private const string Minimum = "minRatio";
    private const int MaxPoints = 50;
    private const string Outline = "0.75pt";

    protected override void Check(ChartLintContext chart)
    {
        double minimum = chart.Lint.GetThreshold(Minimum);
        ColorF? background = null;
        foreach ((PlottedGroup group, PlottedSeries series) in chart.Input.Groups.SelectMany(static group => group.Series.Select(series => (group, series))).OrderBy(static item => item.series.Position))
        {
            DataPointLayout[] points =
            [
                .. chart.Layout.Series[series.Position].Points.Where(static point => !point.NotPlotted && point.Kind is PointGeometryKind.Bar or PointGeometryKind.Slice or PointGeometryKind.RingSegment
                    or PointGeometryKind.AreaVertex or PointGeometryKind.Box or PointGeometryKind.Tile or PointGeometryKind.Funnel).Take(MaxPoints),
            ];
            if (points.Length == 0 || ChartColors.HasLines(group))
            {
                continue;
            }

            background ??= GetBackground(chart);
            if (background is not { } behind)
            {
                return;
            }

            // An area has one fill; the points of the other kinds can have their own.
            IEnumerable<(int Point, ChartElementStyle Style)> styles = points[0].Kind == PointGeometryKind.AreaVertex
                ? [(points[0].PointIndex, series.Style)]
                : points.Select(point => (point.PointIndex, ChartFormatCache.Resolve(series, point.PointIndex).Style));
            (int Point, double Ratio)[] weak =
            [
                .. styles.Where(static item => item.Style.Line?.Fill is null or NoFill)
                    .Select(item => (item.Point, Ratio: ChartColors.GetSolid(item.Style.Fill) is { } fill ? ContrastFixSuggester.Ratio(chart.Theme.Resolve(fill), behind) : double.MaxValue))
                    .Where(item => item.Ratio < minimum),
            ];
            if (weak.Length == 0)
            {
                continue;
            }

            ElementRef target = chart.AtSeries(series.Position);
            string slot = new[] { ("dark1", SchemeColor.Dark1), ("light1", SchemeColor.Light1) }.MaxBy(item => ContrastFixSuggester.Ratio(chart.Theme.Resolve(ColorSpec.FromScheme(item.Item2)), behind)).Item1;
            chart.Report(
                target,
                "The contrast is {ratio}:1 for {count} fills.",
                [new LintValue("ratio", Math.Round(weak.Min(static item => item.Ratio), 2, MidpointRounding.ToZero)), new LintValue("count", weak.Length)],
                new SetSeriesFormatOperation { Target = target.ToString(), Line = new LineSpecJson(ChartLintContext.Json("{\"color\":\"" + slot + "\",\"width\":\"" + Outline + "\"}")) });
        }
    }

    // The fill of the plot area, else that of the chart, else what is behind the corners of the chart.
    private static ColorF? GetBackground(ChartLintContext chart)
    {
        foreach (ChartElementStyle style in new[] { chart.Input.PlotArea, chart.Input.ChartArea })
        {
            if (ChartColors.GetSolid(style.Fill) is { } color && chart.Theme.Resolve(color) is { A: >= 1 } solid)
            {
                return solid;
            }
        }

        var size = Length.FromPoints(4);
        (Length right, Length bottom) = (chart.Layout.ChartArea.Right - size, chart.Layout.ChartArea.Bottom - size);
        ColorF[] corners = [.. chart.GetBackgrounds([new(default, default, size, size), new(right, default, size, size), new(default, bottom, size, size), new(right, bottom, size, size)]).SelectMany(static colors => colors)];
        return corners.Length == 0 ? null : corners.GroupBy(static color => color).MaxBy(static color => color.Count())!.Key;
    }
}
