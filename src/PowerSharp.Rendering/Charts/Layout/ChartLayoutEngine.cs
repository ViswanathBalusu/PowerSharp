// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Charts;

/// <summary>The result of the search for the inner plot area.</summary>
internal readonly record struct InnerAreaResult(ChartRect Area, bool Converged, int Passes);

/// <summary>Divides the area of a chart (T17.04.03, spec 17 section 6.2). It reads only the input, and gives equal results for equal inputs (FR-CHR-004).</summary>
internal static class ChartLayoutEngine
{
    /// <summary>Lays out the frame of a chart.</summary>
    /// <param name="input">The chart.</param>
    /// <param name="width">The width in points.</param>
    /// <param name="height">The height in points.</param>
    /// <param name="text">Measures the texts.</param>
    /// <param name="parameters">The parameters.</param>
    /// <param name="ct">Cancels the layout between two passes.</param>
    internal static ChartFrameLayout Layout(ChartRenderInput input, double width, double height, ChartTextMeasurer text, ChartRenderParameters parameters, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(parameters);
        ChartLayoutParameters layout = parameters.Layout;
        var notes = new List<string>();
        var area = ChartAreaLayout.Create(width, height, input.HasRoundedCorners, layout);
        ChartRect content = area.Content;
        ChartPlacedText? title = TitleLayout.Place(input.Title, text, area.Area, ref content, layout, notes);
        ChartPlacedLegend? legend = LegendBandLayout.Place(input.Legend, text, area.Area, ref content, layout, notes);
        ct.ThrowIfCancellationRequested();
        PlotAreaTarget target = PlotAreaLayout.GetTarget(input.PlotLayout, content, area.Area, layout, notes);
        var frame = new ChartFrameLayout
        {
            Area = area.Area,
            Outline = area.Outline,
            Title = title,
            Legend = legend,
            PlotOuter = target.Bounds,
            PlotInner = target.Bounds,
            Normalizations = notes,
        };

        ChartPlotShape shape = input.Groups.Select(static group => group.Renderer?.PlotShape).FirstOrDefault(static shape => shape is not null) ?? ChartPlotShape.Rectangle;
        var axes = new AxisBandMeasurer(input, text, area.Area, target.Bounds, parameters);
        if (shape != ChartPlotShape.Rectangle)
        {
            ChartTextInput[] labels = shape == ChartPlotShape.Web && input.FindAxis(AxisRole.PrimaryCategory) is { IsDeleted: false } category
                ? [.. input.Categories.Select(label => new ChartTextInput(label, category.Text))]
                : [];
            ChartRect inner = PlotAreaLayout.GetShape(shape, target.Bounds, labels, text, layout);
            return frame with { PlotInner = inner, Axes = axes.HasAxes ? axes.Scale(inner) : null, Passes = 1 };
        }

        return LayOutAxes(input, frame, target, axes, text, parameters, ct);
    }

    /// <summary>Looks for the inner plot area: its axes need bands whose size depends on it.</summary>
    /// <param name="outer">The outer plot area, which the search starts with.</param>
    /// <param name="next">Gets the inner area that the bands of a given one leave.</param>
    /// <param name="parameters">The number of passes and the tolerance.</param>
    /// <param name="ct">Cancels the search.</param>
    internal static InnerAreaResult FindInnerArea(ChartRect outer, Func<ChartRect, ChartRect> next, ChartLayoutParameters parameters, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(next);
        ArgumentNullException.ThrowIfNull(parameters);
        ChartRect inner = outer;
        for (int pass = 1; pass <= parameters.MaxLayoutIterations; pass++)
        {
            ct.ThrowIfCancellationRequested();
            ChartRect found = next(inner);
            bool isSame = IsNear(found.X, inner.X) && IsNear(found.Y, inner.Y) && IsNear(found.Right, inner.Right) && IsNear(found.Bottom, inner.Bottom);
            inner = found;
            if (isSame)
            {
                return new InnerAreaResult(inner, true, pass);
            }
        }

        return new InnerAreaResult(inner, false, parameters.MaxLayoutIterations);

        bool IsNear(double a, double b)
        {
            return Math.Abs(a - b) <= parameters.ConvergenceTolerance;
        }
    }

    private static ChartFrameLayout LayOutAxes(ChartRenderInput input, ChartFrameLayout frame, PlotAreaTarget target, AxisBandMeasurer axes, ChartTextMeasurer text, ChartRenderParameters parameters, CancellationToken ct)
    {
        DataTableLayout? table = input.DataTable is { } declared ? new DataTableLayout(declared, text, frame.Area, parameters.Layout) : null;
        List<(ChartAxisInput Axis, ChartTextBlock Text)> titles = axes.HasAxes ? [.. input.Axes.Where(static axis => ChartTagging.IsDrawn(axis) && axis.Title is not null).Select(axis => (axis, MeasureTitle(axis, frame.Area, text, parameters.Layout)))] : [];
        AxisSet? scales = null;
        ChartInsets bands = default;
        InnerAreaResult result = FindInnerArea(target.Bounds, Next, parameters.Layout, ct);
        ChartRect inner = result.Area;

        // The last pass scaled and measured for the area before; the drawing needs what belongs to the final one.
        _ = Next(inner);
        ImmutableArray<(AxisRole, ChartPlacedText)> placed = [.. titles.Select(item => (item.Axis.Role, PlaceTitle(item.Axis, item.Text)))];
        return frame with
        {
            PlotOuter = target.IsInner ? ChartRect.FromEdges(inner.X - bands.Left, inner.Y - bands.Top, inner.Right + bands.Right, inner.Bottom + bands.Bottom) : target.Bounds,
            PlotInner = inner,
            Axes = scales,
            AxisTitles = placed,
            DataTable = table?.Place(inner),
            Converged = result.Converged,
            Passes = result.Passes,
        };

        ChartRect Next(ChartRect current)
        {
            scales = axes.HasAxes ? axes.Scale(current) : null;
            (bands, ChartInsets ends) = scales is null ? default : axes.Measure(current, scales);
            if (table is not null)
            {
                // The header of the table stands for the labels of the categories.
                ChartInsets space = table.Measure(current.Width);
                bands = bands with { Left = Math.Max(bands.Left, space.Left), Bottom = space.Bottom };
            }

            // A title is at the edge of the outer area, and nothing reaches over it.
            ChartInsets title = default;
            foreach ((ChartAxisInput axis, ChartTextBlock block) in titles)
            {
                if (axis.Title!.IsOverlay)
                {
                    continue;
                }

                (double width, double height) = block.GetBox(parameters.Layout.TitleSidePadding, parameters.Layout.TitlePadding);
                double size = axis.IsHorizontal ? height : width;
                title = axes.GetSide(axis, scales!, current).Side switch
                {
                    AxisPosition.Left => title with { Left = title.Left + size },
                    AxisPosition.Right => title with { Right = title.Right + size },
                    AxisPosition.Top => title with { Top = title.Top + size },
                    _ => title with { Bottom = title.Bottom + size },
                };
            }

            var reach = new ChartInsets(Math.Max(Reach(bands.Left, title.Left), ends.Left), Reach(bands.Top, title.Top), Math.Max(Reach(bands.Right, title.Right), ends.Right), Reach(bands.Bottom, title.Bottom));
            return target.IsInner ? PlotAreaLayout.FitInner(target.Bounds, reach, frame.Area, parameters.Layout) : target.Bounds.Deflate(reach);
        }

        double Reach(double band, double title)
        {
            return title > 0 ? band + title : Math.Max(0, band - target.Overhang);
        }

        ChartPlacedText PlaceTitle(ChartAxisInput axis, ChartTextBlock block)
        {
            (double width, double height) = block.GetBox(parameters.Layout.TitleSidePadding, parameters.Layout.TitlePadding);
            ChartRect automatic = axes.GetSide(axis, scales!, inner).Side switch
            {
                AxisPosition.Left => new ChartRect(inner.X - bands.Left - width, inner.CenterY - (height / 2), width, height),
                AxisPosition.Right => new ChartRect(inner.Right + bands.Right, inner.CenterY - (height / 2), width, height),
                AxisPosition.Top => new ChartRect(inner.CenterX - (width / 2), inner.Y - bands.Top - height, width, height),
                _ => new ChartRect(inner.CenterX - (width / 2), inner.Bottom + bands.Bottom, width, height),
            };
            ManualLayoutResult place = ManualLayoutEvaluator.Evaluate(axis.Title!.Layout, ChartLayoutElement.AxisTitle, automatic, frame.Area);
            if (place.Reason is { } reason && frame.Normalizations is List<string> notes)
            {
                notes.Add(reason);
            }

            return new ChartPlacedText(block, place.Rect, axis.Title.Style);
        }
    }

    // The title of a vertical axis reads from below unless the file says otherwise.
    private static ChartTextBlock MeasureTitle(ChartAxisInput axis, ChartRect chart, ChartTextMeasurer text, ChartLayoutParameters parameters)
    {
        ChartTextInput title = axis.Title!.Text;
        double rotation = title.RotationDegrees == 0 && !title.HasRotation && !axis.IsHorizontal ? -90 : title.RotationDegrees;
        double length = Math.Abs(rotation % 180) == 90 ? chart.Height : chart.Width;
        return text.Measure(title, parameters.TitleMaxWidthFraction * length, rotation);
    }
}
