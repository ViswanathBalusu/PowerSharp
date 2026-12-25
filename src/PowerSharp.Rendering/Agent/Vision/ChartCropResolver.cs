// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Errors;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Vision;

/// <summary>Finds the box of a chart part that an image is to show, or says why there is none (T17.24.06, FR-CHR-174, PSA1701, PSA1702).</summary>
internal static class ChartCropResolver
{
    /// <summary>Gets the box of a part of a chart in points of the slide.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="crop">The ref.</param>
    /// <param name="metrics">Where the slide draws its elements.</param>
    /// <param name="session">The session that draws the slide.</param>
    /// <param name="ct">A token that cancels the layout.</param>
    /// <returns>The box, or <see langword="null"/> when the ref names no part of a chart of the slide.</returns>
    /// <exception cref="ChartElementException">The chart does not draw the part, or cannot have it.</exception>
    internal static RectangleF? Find(Slide slide, ElementRef crop, SceneMetrics metrics, RenderSession session, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(slide);
        ArgumentNullException.ThrowIfNull(crop);
        int at = 0;
        while (at < crop.Steps.Count && crop.Steps[at].Kind != RefStepKind.Chart)
        {
            at++;
        }

        if (at >= crop.Steps.Count - 1)
        {
            return null;
        }

        RefStep[] steps = [.. crop.Steps.Skip(at + 1)];
        ElementRef chart = crop;
        for (int i = 0; i < steps.Length; i++)
        {
            chart = chart.Parent!;
        }

        chart = chart.WithRange(null);
        if (slide.Shapes.Descendants().OfType<ChartFrame>().FirstOrDefault(frame => ElementRef.TryOf(frame.Chart, out ElementRef? own) && own.Equals(chart)) is not { } frame)
        {
            return null;
        }

        // An animation can hide the chart at the moment that is shown.
        if (!ElementRef.TryOf(frame, out ElementRef? shape) || metrics.Find(shape) is not { } drawn)
        {
            throw ChartAgentErrors.NotDrawn(crop, "the slide does not show this chart", []);
        }

        if (ChartMarkProvider.LayOut(frame, session, ct) is not { } layout)
        {
            throw ChartAgentErrors.NotDrawn(crop, "the file has a picture of this chart, which is shown instead", []);
        }

        string path = Format(steps);
        foreach ((RefStep[] own, ChartBox box) in GetParts(layout))
        {
            if (Format(own) == path)
            {
                return ChartMarkProvider.ToSlide(box, frame, drawn.VisualBounds);
            }
        }

        string[] expected = [.. ChartMarkProvider.GetParts(layout, 0).Select(static part => Format(part.Steps))];
        throw Explain(frame.Chart, layout, steps) is { } reason
            ? ChartAgentErrors.NotDrawn(crop, reason, expected)
            : ChartAgentErrors.NotApplicable(crop, path, expected);
    }

    // The parts with marks, and those that only a crop can ask for.
    private static IEnumerable<(RefStep[] Steps, ChartBox Box)> GetParts(ChartLayout layout)
    {
        foreach ((RefStep[], ChartBox) part in ChartMarkProvider.GetParts(layout, int.MaxValue))
        {
            yield return part;
        }

        if (layout.DataTable is { } table)
        {
            yield return ([RefStep.Create(RefStepKind.DataTable)], table);
        }

        // Walls and floor fill the plot area of a 3D chart, and the bars between two lines have no box of their own.
        IEnumerable<RefStepKind> inPlot = layout.Run!.Input.Space is not null ? [RefStepKind.Floor, RefStepKind.BackWall, RefStepKind.SideWall] : [];
        if (layout.Run.Input.Groups.Any(static group => group.Options is LineGroupOptions { UpBars: not null } or LineGroupOptions { DownBars: not null }))
        {
            inPlot = inPlot.Append(RefStepKind.UpBars).Append(RefStepKind.DownBars);
        }

        foreach (RefStepKind kind in inPlot)
        {
            yield return ([RefStep.Create(kind)], layout.PlotAreaInner);
        }

        foreach (SeriesLayout series in layout.Series)
        {
            var step = RefStep.WithIndex(RefStepKind.Series, series.SeriesIndex);
            ChartBox? labels = null;
            foreach (DataPointLayout point in series.Points)
            {
                if (point.Label is { } label)
                {
                    labels = ChartHitTester.Join(labels, label.Text.Bounds);
                    yield return ([step, RefStep.WithIndex(RefStepKind.Point, point.PointIndex), RefStep.Create(RefStepKind.DataLabels)], label.Text.Bounds);
                }
            }

            if (labels is { } all)
            {
                yield return ([step, RefStep.Create(RefStepKind.DataLabels)], all);
            }

            foreach (TrendlineLayout line in series.Trendlines)
            {
                if ((line.Bounds ?? line.Label?.Bounds) is { } bounds)
                {
                    yield return ([step, RefStep.WithIndex(RefStepKind.Trendline, line.TrendlineIndex)], line.Label is { } text ? ChartHitTester.Join(bounds, text.Bounds) : bounds);
                }
            }

            if (series.XErrorBars?.Bounds is { } x)
            {
                yield return ([step, RefStep.WithKey(RefStepKind.ErrorBars, "x")], x);
            }

            if (series.YErrorBars?.Bounds is { } y)
            {
                yield return ([step, RefStep.WithKey(RefStepKind.ErrorBars, "y")], y);
            }
        }
    }

    /// <summary>Says why a part that the chart can have is not drawn.</summary>
    /// <returns>The reason, or <see langword="null"/> when the chart cannot have the part.</returns>
    private static string? Explain(Chart chart, ChartLayout layout, RefStep[] steps)
    {
        RefStep first = steps[0];
        RefStep? second = steps.Length > 1 ? steps[1] : null;
        switch (first.Kind)
        {
            case RefStepKind.PlotArea when second is null:
                return "the chart has no room for its plot area";
            case RefStepKind.Title when second is null:
                return "the chart has no title";
            case RefStepKind.DataTable when second is null && layout.Axes.Count > 0:
                return "the chart has no data table";
            case RefStepKind.Legend:
                if (layout.Legend is not { } legend)
                {
                    return "the legend is hidden";
                }

                return second is { Kind: RefStepKind.LegendEntry, Index: { } entry } && steps.Length == 2 && entry < legend.Entries.Count + legend.TruncatedEntryCount + legend.DeletedEntryCount
                    ? legend.TruncatedEntryCount > 0 && !IsDeleted(chart, entry) ? "the legend has no room for this entry" : "the legend entry is deleted"
                    : null;
            case RefStepKind.Axis:
                if (!chart.PlotArea.Axes.Any(axis => ChartRefFormatter.NameOf(axis.Role) == first.Key))
                {
                    return null;
                }

                return !layout.Axes.Any(axis => !axis.Deleted && ChartRefFormatter.NameOf(axis.Role) == first.Key) ? "the axis is deleted"
                    : second is { Kind: RefStepKind.Title } ? "the axis has no title" : null;
            case RefStepKind.Series when first.Index is { } index && index < chart.Series.Count:
                return second switch
                {
                    null => "no point of the series is in the plot area",
                    { Kind: RefStepKind.Point, Index: { } point } when point >= (layout.Series.FirstOrDefault(series => series.SeriesIndex == index)?.Points.Count ?? 0) => null,
                    { Kind: RefStepKind.Point } => steps.Length > 2 ? "the point has no label" : "the point is blank or beyond the ends of the axis",
                    { Kind: RefStepKind.DataLabels } => "the series has no labels",
                    { Kind: RefStepKind.Trendline, Index: { } line } when line < chart.Series[index].Trendlines.Count => "the trendline cannot be computed or has no visible part",
                    { Kind: RefStepKind.ErrorBars } when layout.Axes.Count > 0 => "the series has no such error bars",
                    _ => null,
                };
            default:
                return null;
        }
    }

    private static bool IsDeleted(Chart chart, int entry)
    {
        return chart.Legend?.Overrides.Any(item => item.Index == entry && item.IsDeleted) ?? false;
    }

    private static string Format(IEnumerable<RefStep> steps)
    {
        return string.Join('/', steps);
    }
}
