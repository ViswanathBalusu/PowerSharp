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
        var axes = new AxisBandMeasurer(input, text, target, parameters);
        if (shape != ChartPlotShape.Rectangle)
        {
            ChartTextInput[] labels = shape == ChartPlotShape.Web && input.FindAxis(AxisRole.PrimaryCategory) is { IsDeleted: false } category
                ? [.. input.Categories.Select(label => new ChartTextInput(label, category.Text))]
                : [];
            ChartRect inner = PlotAreaLayout.GetShape(shape, target.Bounds, labels, text, layout, layout.RadarLabelWidthFraction * width);
            AxisSet? scaled = axes.HasAxes ? axes.Scale(inner) : null;
            return frame with { PlotInner = inner, Axes = scaled, Passes = 1, AxisLabels = shape == ChartPlotShape.Web && scaled is not null && !inner.IsEmpty ? PlaceRadarLabels(input, inner, axes, scaled, text, layout, width) : [] };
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
        List<AxisTitleBlocks> titles = axes.HasAxes ? [.. input.Axes.Where(static axis => (axis.Title ?? axis.UnitLabel) is not null).Select(axis => AxisTitleLayout.Measure(axis, frame.Area, text, parameters.Layout))] : [];
        AxisSet? scales = null;
        ChartInsets bands = default;
        InnerAreaResult result = FindInnerArea(target.Bounds, Next, parameters.Layout, ct);
        ChartRect inner = result.Area;

        // The last pass scaled and measured for the area before; the drawing needs what belongs to the final one.
        _ = Next(inner);
        ImmutableArray<(AxisRole, ChartPlacedText)> placed = [.. titles.SelectMany(PlaceTitles)];
        return frame with
        {
            PlotOuter = target.IsInner ? ChartRect.FromEdges(inner.X - bands.Left, inner.Y - bands.Top, inner.Right + bands.Right, inner.Bottom + bands.Bottom) : target.Bounds,
            PlotInner = inner,
            Axes = scales,
            AxisTitles = placed,
            PlacedAxes = scales is null || inner.IsEmpty ? [] : axes.Place(inner, scales, table is not null),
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
            foreach (AxisTitleBlocks blocks in titles)
            {
                ChartAxisInput axis = blocks.Axis;
                double size = AxisTitleLayout.GetDepth(blocks, parameters.Layout);
                title = axes.GetTitleSide(axis, scales!, current) switch
                {
                    AxisPosition.Left => title with { Left = title.Left + size },
                    AxisPosition.Right => title with { Right = title.Right + size },
                    AxisPosition.Top => title with { Top = title.Top + size },
                    _ => title with { Bottom = title.Bottom + size },
                };
            }

            ChartRect fitted = target.IsInner ? target.Bounds : target.Bounds.Deflate(new ChartInsets(Reach(bands.Left, title.Left), Reach(bands.Top, title.Top), Reach(bands.Right, title.Right), Reach(bands.Bottom, title.Bottom)));
            axes.FitSize = (fitted.Width, fitted.Height);
            var reach = new ChartInsets(Math.Max(Reach(bands.Left, title.Left), ends.Left), Math.Max(Reach(bands.Top, title.Top), ends.Top), Math.Max(Reach(bands.Right, title.Right), ends.Right), Math.Max(Reach(bands.Bottom, title.Bottom), ends.Bottom));
            double textStart = table is null && title.Bottom == 0 ? axes.BottomLabelStart : 0;
            return target.IsInner ? PlotAreaLayout.FitInner(target.Bounds, reach, frame.Area, parameters.Layout, textStart) : target.Bounds.Deflate(reach);
        }

        double Reach(double band, double title)
        {
            return title > 0 ? band + title : Math.Max(0, band - target.Overhang);
        }

        IEnumerable<(AxisRole Role, ChartPlacedText Text)> PlaceTitles(AxisTitleBlocks blocks)
        {
            AxisPosition side = axes.GetTitleSide(blocks.Axis, scales!, inner);
            double band = side switch
            {
                AxisPosition.Left => bands.Left,
                AxisPosition.Right => bands.Right,
                AxisPosition.Top => bands.Top,
                _ => bands.Bottom,
            };
            if (blocks.Unit is { } unit)
            {
                yield return (blocks.Axis.Role, PlaceText(unit, blocks.Axis.UnitLabel!, AxisTitleLayout.PlaceUnit(blocks, side, inner, band, parameters.Layout)));
            }

            if (blocks.Title is { } title)
            {
                yield return (blocks.Axis.Role, PlaceText(title, blocks.Axis.Title!, AxisTitleLayout.PlaceTitle(blocks, side, inner, band, parameters.Layout)));
            }
        }

        ChartPlacedText PlaceText(ChartTextBlock block, ChartTitleInput title, ChartRect automatic)
        {
            ManualLayoutResult place = ManualLayoutEvaluator.Evaluate(title.Layout, ChartLayoutElement.AxisTitle, automatic, frame.Area);
            if (place.Reason is { } reason && frame.Normalizations is List<string> notes)
            {
                notes.Add(reason);
            }

            return new ChartPlacedText(block, place.Rect, title.Style);
        }
    }

    private static ImmutableArray<ChartPlacedText> PlaceRadarLabels(ChartRenderInput input, ChartRect web, AxisBandMeasurer axes, AxisSet scales, ChartTextMeasurer text, ChartLayoutParameters parameters, double chartWidth)
    {
        ImmutableArray<ChartPlacedText> labels = [];
        if (input.FindAxis(AxisRole.PrimaryCategory) is { IsDeleted: false } category && category.Labels != TickLabelPosition.None)
        {
            labels = RadarAxisLayout.PlaceCategories(input.Categories, category.Text, web, text, parameters, parameters.RadarLabelWidthFraction * chartWidth);
        }

        return input.FindAxis(AxisRole.PrimaryValue) is { IsDeleted: false } values
            ? [.. labels, .. RadarAxisLayout.PlaceValues(axes.GetSpokeLabels(values, scales), values.Text, web, text, parameters)]
            : labels;
    }
}