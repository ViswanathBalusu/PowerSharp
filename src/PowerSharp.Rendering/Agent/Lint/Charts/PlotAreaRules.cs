// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Charts;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Lint.Charts;

/// <summary>PSL1709: a plot area that has too small a part of the chart (T17.25.05).</summary>
internal sealed class SmallPlotAreaRule(ILayoutMeasurement measurement) : ChartLayoutRule(
    "PSL1709",
    measurement,
    new LintThreshold(MinShare, 0.3, 0, 1, "The part of the chart that the plot area needs."),
    new LintThreshold(MinSide, 72, 0, 10_000, "The width and the height, in points, that the plot area needs."))
{
    private const string MinShare = "minShare";
    private const string MinSide = "minSide";

    protected override void Check(ChartLintContext chart)
    {
        (ChartBox plot, ChartBox all) = (chart.Layout.PlotAreaInner, chart.Layout.ChartArea);
        (double width, double height) = (plot.Width.ToPoints(), plot.Height.ToPoints());
        double area = all.Width.ToPoints() * all.Height.ToPoints();
        if (area <= 0 || !chart.Input.IsDrawn)
        {
            return;
        }

        double share = width * height / area;
        double side = chart.Lint.GetThreshold(MinSide);
        if (share >= chart.Lint.GetThreshold(MinShare) && width >= side && height >= side)
        {
            return;
        }

        chart.Report(
            chart.At(RefStep.Create(RefStepKind.PlotArea)),
            "It is {width} by {height} points, {percent} percent of the chart.",
            [new LintValue("width", Round(width)), new LintValue("height", Round(height)), new LintValue("percent", Round(share * 100))],
            Suggest(chart));
    }

    private static DeckOperation?[] Suggest(ChartLintContext chart)
    {
        if (chart.Input.PlotLayout is not null)
        {
            return [new SetChartLayoutOperation { Target = chart.At(RefStep.Create(RefStepKind.PlotArea)).ToString(), Layout = ChartLintContext.Json(ChartLintContext.Auto) }];
        }

        if (chart.Layout.Legend is { Flow: LegendFlow.Vertical })
        {
            return [new SetLegendOperation { Target = chart.At(RefStep.Create(RefStepKind.Legend)).ToString(), Position = LegendPosition.Bottom }];
        }

        return
        [
            .. chart.Layout.Axes.Where(static axis => axis.Title is not null)
                .Select(axis => new SetAxisOperation { Target = chart.At(axis.Role).ToString(), Title = ChartLintContext.Json("null") }),
        ];
    }
}

/// <summary>PSL1710: values that fixed bounds of an axis cut off (T17.25.05).</summary>
internal sealed class ClippedValuesRule(ILayoutMeasurement measurement) : ChartLayoutRule("PSL1710", measurement)
{
    protected override void Check(ChartLintContext chart)
    {
        foreach (AxisLayout axis in chart.Layout.Axes)
        {
            if (axis.Scale is { MinimumIsAuto: true, MaximumIsAuto: true })
            {
                continue;
            }

            bool isSecondary = axis.Role is AxisRole.SecondaryValue or AxisRole.SecondaryCategory;
            int count = axis.Role switch
            {
                AxisRole.PrimaryValue or AxisRole.SecondaryValue => Count(chart, isSecondary, onX: false),
                AxisRole.PrimaryCategory or AxisRole.SecondaryCategory => Count(chart, isSecondary, onX: true),
                _ => 0,
            };
            if (count == 0)
            {
                continue;
            }

            chart.Report(
                chart.At(axis.Role),
                "Values beyond {minimum} to {maximum}: {count}.",
                [new LintValue("minimum", axis.Scale.Minimum), new LintValue("maximum", axis.Scale.Maximum), new LintValue("count", count)],
                new SetAxisOperation
                {
                    Target = chart.At(axis.Role).ToString(),
                    Min = axis.Scale.MinimumIsAuto ? default : ChartLintContext.Json(ChartLintContext.Auto),
                    Max = axis.Scale.MaximumIsAuto ? default : ChartLintContext.Json(ChartLintContext.Auto),
                });
        }

        // The points of a scatter chart can be beyond either axis, or both.
        static int Count(ChartLintContext chart, bool isSecondary, bool onX)
        {
            AxisScale? scale = chart.Layout.Axes.FirstOrDefault(axis => axis.Role == (isSecondary ? AxisRole.SecondaryCategory : AxisRole.PrimaryCategory))?.Scale;
            return chart.Input.Groups.Where(group => group.IsSecondary == isSecondary).SelectMany(static group => group.Series).Sum(series => chart.Layout.Series[series.Position].Points.Count(point =>
            {
                if (!point.Clipped)
                {
                    return false;
                }

                bool isBeyondX = scale is not null && point.PointIndex < series.X.Length && series.X.Span[point.PointIndex] is var x && (x < scale.Minimum || x > scale.Maximum);
                return isBeyondX == onX;
            }));
        }
    }
}

/// <summary>PSL1711: values that a logarithmic axis cannot show (T17.25.05).</summary>
internal sealed class LogarithmicValuesRule(ILayoutMeasurement measurement) : ChartLayoutRule("PSL1711", measurement)
{
    protected override void Check(ChartLintContext chart)
    {
        if (chart.Run.Layout.Axes is not { } axes)
        {
            return;
        }

        foreach (Rendering.Charts.Axes.ResolvedAxis? axis in new[] { axes.PrimaryCategory, axes.PrimaryValue, axes.SecondaryCategory, axes.SecondaryValue })
        {
            if (axis is { DroppedValues: > 0 })
            {
                chart.Report(
                    chart.At(axis.Role),
                    "Values that are not positive: {count}.",
                    [new LintValue("count", axis.DroppedValues)],
                    new SetAxisOperation { Target = chart.At(axis.Role).ToString(), LogBase = ChartLintContext.Json("null") });
            }
        }
    }
}
