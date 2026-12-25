// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Scene;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Vision;

/// <summary>A part of a chart on its slide.</summary>
/// <param name="Ref">Its ref.</param>
/// <param name="Bounds">Its box in points of the slide.</param>
/// <param name="Chart">The chart.</param>
internal readonly record struct ChartPart(ElementRef Ref, RectangleF Bounds, Chart Chart);

/// <summary>
/// Finds the parts of the charts of a slide that a mark map lists: those of <see cref="ChartLayout"/>, with the refs of the chart steps, in the order of spec 17 section 12.2
/// (T17.24.05, FR-CHR-173, FR-AIX-177).
/// </summary>
internal static class ChartMarkProvider
{
    /// <summary>Lists the parts of all charts of a slide.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="metrics">What is drawn: a chart that an animation hides has no parts.</param>
    /// <param name="session">The session that draws the slide, for its fonts and limits.</param>
    /// <param name="maxPoints">The most points of one chart.</param>
    /// <param name="ct">A token that cancels the layouts.</param>
    internal static IEnumerable<ChartPart> Find(Slide slide, SceneMetrics metrics, RenderSession session, int maxPoints, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(slide);
        ArgumentNullException.ThrowIfNull(metrics);
        foreach (ChartFrame frame in slide.Shapes.Descendants().OfType<ChartFrame>())
        {
            if (ElementRef.TryOf(frame, out ElementRef? shape) && metrics.Find(shape) is { } drawn && ElementRef.TryOf(frame.Chart, out ElementRef? chart) && LayOut(frame, session, ct) is { } layout)
            {
                foreach ((RefStep[] steps, ChartBox box) in GetParts(layout, maxPoints))
                {
                    yield return new ChartPart(steps.Aggregate(chart, static (reference, step) => reference.Append(step)), ToSlide(box, frame, drawn.VisualBounds), frame.Chart);
                }
            }
        }
    }

    /// <summary>Describes a chart in words and with its data, within a number of characters (FR-CHR-198).</summary>
    /// <returns>The text, which ends with an ellipsis when it is cut, or <see langword="null"/>.</returns>
    internal static string? Describe(Chart chart, int maxLength)
    {
        ArgumentNullException.ThrowIfNull(chart);
        if (maxLength <= 0)
        {
            return null;
        }

        ChartSummary summary = chart.CreateSummary();
        var text = new StringBuilder(summary.AltText);
        foreach (IReadOnlyList<string> row in summary.Table.Rows.Prepend(summary.Table.Header))
        {
            if (text.Length > maxLength)
            {
                break;
            }

            _ = text.Append('\n').AppendJoin(" | ", row);
        }

        if (text.Length <= maxLength)
        {
            return text.ToString();
        }

        // Half of a surrogate pair is no text.
        int end = maxLength - 1;
        text.Length = end > 0 && char.IsHighSurrogate(text[end - 1]) ? end - 1 : end;
        return text.Append('\u2026').ToString();
    }

    /// <summary>Lays out a chart as the session draws it.</summary>
    /// <returns>The layout, or <see langword="null"/> when the picture in the file is shown instead, about whose parts nothing is known.</returns>
    internal static ChartLayout? LayOut(ChartFrame frame, RenderSession session, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);
        ChartLayout layout = ChartLayoutCache.Get(frame, new ChartLayoutOptions { Fonts = session.Options.Fonts, Limits = session.Options.ChartLimits, Charts = session.Options.Charts }, session.FontProvider, ct);
        return layout.Run!.Input is { Groups.IsEmpty: true } or { IsDrawn: true } ? layout : null;
    }

    /// <summary>Gets the box of a part of a chart on its slide.</summary>
    /// <param name="box">The box in the space of the chart.</param>
    /// <param name="frame">The chart. PowerPoint turns and flips none.</param>
    /// <param name="place">Where the scene draws the chart, which an animation can have moved.</param>
    internal static RectangleF ToSlide(ChartBox box, ChartFrame frame, RectangleF place)
    {
        _ = SceneComponents.Default.Transforms.GetShapeTransform(frame, out SizeF size);
        float across = size.Width > 0 ? place.Width / size.Width : 1;
        float down = size.Height > 0 ? place.Height / size.Height : 1;
        return new RectangleF(place.X + ((float)box.X.ToPoints() * across), place.Y + ((float)box.Y.ToPoints() * down), (float)box.Width.ToPoints() * across, (float)box.Height.ToPoints() * down);
    }

    /// <summary>Gets the parts in the order of their marks: plot area, title, legend, axes, series, points.</summary>
    internal static IEnumerable<(RefStep[] Steps, ChartBox Box)> GetParts(ChartLayout layout, int maxPoints)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (layout.PlotAreaInner is { } plot && plot.Width > Primitives.Length.Zero && plot.Height > Primitives.Length.Zero)
        {
            yield return ([RefStep.Create(RefStepKind.PlotArea)], plot);
        }

        if (layout.Title is { } title)
        {
            yield return ([RefStep.Create(RefStepKind.Title)], title.Bounds);
        }

        if (layout.Legend is { } legend)
        {
            var step = RefStep.Create(RefStepKind.Legend);
            yield return ([step], legend.Bounds);
            foreach (LegendEntryLayout entry in legend.Entries)
            {
                yield return ([step, RefStep.WithIndex(RefStepKind.LegendEntry, entry.EntryIndex)], entry.Bounds);
            }
        }

        foreach (AxisLayout axis in layout.Axes.Where(static axis => !axis.Deleted).OrderBy(static axis => GetRank(axis.Role)))
        {
            var step = RefStep.WithKey(RefStepKind.Axis, ChartRefFormatter.NameOf(axis.Role));
            yield return ([step], axis.BandBounds);
            if (axis.Title is { } name)
            {
                yield return ([step, RefStep.Create(RefStepKind.Title)], name.Bounds);
            }
        }

        foreach (SeriesLayout series in layout.Series)
        {
            if (ChartHitTester.GetBounds(series) is { } bounds)
            {
                yield return ([RefStep.WithIndex(RefStepKind.Series, series.SeriesIndex)], bounds);
            }
        }

        foreach ((SeriesLayout series, DataPointLayout point) in layout.Series.SelectMany(static series => series.Points.Where(IsDrawn), static (series, point) => (series, point)).Take(maxPoints))
        {
            yield return ([RefStep.WithIndex(RefStepKind.Series, series.SeriesIndex), RefStep.WithIndex(RefStepKind.Point, point.PointIndex)], point.Bounds);
        }
    }

    /// <summary>Tells whether something of a point is in the plot area.</summary>
    internal static bool IsDrawn(DataPointLayout point)
    {
        // A bar that is cut at the end of the axis is seen, a symbol beyond it is not.
        return !point.NotPlotted && !(point.Clipped && point.Kind is PointGeometryKind.Marker or PointGeometryKind.Bubble or PointGeometryKind.AreaVertex);
    }

    private static int GetRank(AxisRole role)
    {
        return role switch
        {
            AxisRole.PrimaryCategory => 0,
            AxisRole.PrimaryValue => 1,
            AxisRole.SecondaryValue => 2,
            AxisRole.Series => 3,
            _ => 4,
        };
    }
}
