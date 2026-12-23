// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Charts;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Lint.Charts;

/// <summary>PSL1701: data labels that cover each other or a title, a tick label or the legend (T17.25.01).</summary>
internal sealed class DataLabelOverlapRule(ILayoutMeasurement measurement) : ChartLayoutRule(
    "PSL1701", measurement, new LintThreshold(MaxOverlap, 0.15, 0, 1, "The part of the smaller label that may be covered."))
{
    private const string MaxOverlap = "maxOverlap";
    private const int MaxPairs = 1000;

    protected override void Check(ChartLintContext chart)
    {
        Label[] labels = [.. chart.Layout.Series.SelectMany(static series => series.Points.Where(static point => point.Label is not null)
            .Select(point => new Label(series.SeriesIndex, point.PointIndex, point.Label!, Box.Of(point.Label!.Text.Bounds)))).OrderBy(static label => label.Box.Y)];
        if (labels.Length == 0)
        {
            return;
        }

        double allowed = chart.Lint.GetThreshold(MaxOverlap);
        List<(Label Label, Label? Other)> found = [.. FindPairs(labels, allowed, chart)];
        Box[] others = [.. GetOthers(chart.Layout)];
        foreach (Label label in labels)
        {
            if (found.Count < MaxPairs && others.Any(other => label.Box.GetShared(other) > allowed * label.Box.Area))
            {
                found.Add((label, null));
            }
        }

        if (found.Count == 0)
        {
            return;
        }

        Label[] covered = [.. found.SelectMany(static pair => pair.Other is { } other ? new[] { pair.Label, other } : [pair.Label])];
        int[] series = [.. covered.Select(static label => label.Series).Distinct().Order()];
        ElementRef target = series is not [int only] ? chart.Ref
            : covered.Select(static label => label.Point).Distinct().Count() == 1 ? chart.AtSeries(only).Append(RefStep.WithIndex(RefStepKind.Point, covered[0].Point))
            : chart.AtSeries(only);
        chart.Report(
            target,
            "Overlaps: {overlaps}, {pairs} of them between two labels.",
            [new LintValue("overlaps", found.Count), new LintValue("pairs", found.Count(static pair => pair.Other is not null))],
            Suggest(chart, series, found));
    }

    private static IEnumerable<(Label Label, Label? Other)> FindPairs(Label[] labels, double allowed, ChartLintContext chart)
    {
        int found = 0;
        for (int i = 0; i < labels.Length && found < MaxPairs; i++)
        {
            chart.Lint.CancellationToken.ThrowIfCancellationRequested();
            for (int j = i + 1; j < labels.Length && labels[j].Box.Y < labels[i].Box.Bottom; j++)
            {
                if (labels[i].Box.GetShared(labels[j].Box) > allowed * Math.Min(labels[i].Box.Area, labels[j].Box.Area))
                {
                    yield return (labels[i], labels[j]);
                    if (++found == MaxPairs)
                    {
                        break;
                    }
                }
            }
        }
    }

    private static IEnumerable<Box> GetOthers(ChartLayout layout)
    {
        ChartTextLayout?[] titles = [layout.Title, .. layout.Axes.SelectMany(static axis => new[] { axis.Title, axis.DisplayUnitsLabel })];
        return titles.OfType<ChartTextLayout>().Select(static title => title.Bounds)
            .Concat(layout.Axes.SelectMany(static axis => axis.TickLabels).Select(static tick => tick.Bounds))
            .Concat(layout.Legend is { } legend ? [legend.Bounds] : [])
            .Select(Box.Of);
    }

    // The first of these that changes something: the position that avoids overlaps, fewer fields, smaller text, and the other side of a line.
    private static DeckOperation?[] Suggest(ChartLintContext chart, int[] series, List<(Label Label, Label? Other)> found)
    {
        (ChartSeries Series, ElementRef Ref)[] targets = [.. series.Select(index => (chart.Chart.Series[index], chart.AtSeries(index)))];
        DeckOperation?[] moved = [.. targets.Select(static target => MoveAside(target.Series, target.Ref))];
        if (Array.Exists(moved, static operation => operation is not null))
        {
            return moved;
        }

        DeckOperation?[] shortened = [.. targets.Select(static target => Shorten(target.Series, target.Ref))];
        if (Array.Exists(shortened, static operation => operation is not null))
        {
            return shortened;
        }

        DeckOperation?[] smaller = [.. targets.Select(target => ChartLintContext.Shrink(target.Ref, GetSize(chart, target.Series.Chart.Series.ToList().IndexOf(target.Series))))];
        if (Array.Exists(smaller, static operation => operation is not null))
        {
            return smaller;
        }

        Label? later = found.Select(static pair => pair.Other is { } other && other.Series != pair.Label.Series ? (other.Series > pair.Label.Series ? other : pair.Label) : null).FirstOrDefault(static label => label is not null);
        return later is { Layout.EffectivePosition: not DataLabelPosition.Bottom } && Allows(chart.Chart.Series[later.Series], DataLabelPosition.Bottom)
            ? [new SetDataLabelsOperation { Target = chart.AtSeries(later.Series).ToString(), Position = DataLabelPosition.Bottom }]
            : [];
    }

    private static double GetSize(ChartLintContext chart, int series)
    {
        return chart.Input.Groups.SelectMany(static group => group.Series).First(item => item.Position == series).Labels is { Labels: [var label, ..] } ? label.Text.Style.Size : 0;
    }

    private static bool Allows(ChartSeries series, DataLabelPosition position)
    {
        return series.Group is { } group && ChartKindCapabilities.GetLabelPositions(group.Kind, ChartKindCapabilities.IsStacked(group)).Contains(position);
    }

    private static SetDataLabelsOperation? MoveAside(ChartSeries series, ElementRef target)
    {
        DataLabelPosition? declared = series.DataLabels?.Position ?? series.Group?.DataLabels?.Position;
        return Allows(series, DataLabelPosition.BestFit) && declared is not (null or DataLabelPosition.BestFit)
            ? new SetDataLabelsOperation { Target = target.ToString(), Position = DataLabelPosition.BestFit }
            : null;
    }

    private static SetDataLabelsOperation? Shorten(ChartSeries series, ElementRef target)
    {
        if ((series.DataLabels ?? series.Group?.DataLabels) is not { } labels)
        {
            return null;
        }

        bool[] shown = [labels.ShowPercentage == true, labels.ShowValue == true, labels.ShowCategoryName == true, labels.ShowSeriesName == true, labels.ShowBubbleSize == true];
        int kept = Array.IndexOf(shown, true);
        if (shown.Count(static item => item) < 2)
        {
            return null;
        }

        // The field that stays is named too: labels of a series do not take over those of its group.
        bool? Flag(int field)
        {
            return shown[field] ? field == kept : null;
        }

        return new SetDataLabelsOperation
        {
            Target = target.ToString(),
            Show = new ChartLabelShowJson { Percentage = Flag(0), Value = Flag(1), CategoryName = Flag(2), SeriesName = Flag(3), BubbleSize = Flag(4) },
        };
    }

    private sealed record Label(int Series, int Point, DataLabelLayout Layout, Box Box);

    // Points as numbers.
    private readonly record struct Box(double X, double Y, double Right, double Bottom)
    {
        internal double Area => (Right - X) * (Bottom - Y);

        internal static Box Of(ChartBox box)
        {
            return new Box(box.X.ToPoints(), box.Y.ToPoints(), box.Right.ToPoints(), box.Bottom.ToPoints());
        }

        internal double GetShared(Box other)
        {
            return Math.Max(0, Math.Min(Right, other.Right) - Math.Max(X, other.X)) * Math.Max(0, Math.Min(Bottom, other.Bottom) - Math.Max(Y, other.Y));
        }
    }
}
