// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;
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
    /// <param name="trace">Records the decisions, or <see langword="null"/>.</param>
    internal static ChartFrameLayout Layout(ChartRenderInput input, double width, double height, ChartTextMeasurer text, ChartRenderParameters parameters, ChartLayoutTrace? trace = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(parameters);
        ChartLayoutParameters layout = parameters.Layout;
        trace?.Start(input);
        var notes = new List<string>();
        var area = ChartAreaLayout.Create(width, height, input.HasRoundedCorners, layout);
        ChartRect content = area.Content;
        ChartPlacedText? title = TitleLayout.Place(input.Title, text, area.Area, ref content, layout, notes, trace);
        ChartPlacedLegend? legend = LegendBandLayout.Place(input.Legend, text, area.Area, ref content, layout, notes, trace);
        ct.ThrowIfCancellationRequested();
        if (layout.SecondaryAxisInset > 0 && input.FindAxis(AxisRole.SecondaryValue) is { IsDeleted: false })
        {
            content = content.Deflate(new ChartInsets(layout.SecondaryAxisInset, 0, layout.SecondaryAxisInset, 0));
        }

        PlotAreaTarget target = PlotAreaLayout.GetTarget(input.PlotLayout, content, area.Area, layout, notes, input.LeavesRoomForLabels, trace);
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
        var axes = new AxisBandMeasurer(input, text, target, parameters, trace);
        if (shape is not (ChartPlotShape.Rectangle or ChartPlotShape.Space))
        {
            ChartTextInput[] labels = shape == ChartPlotShape.Web && input.FindAxis(AxisRole.PrimaryCategory) is { IsDeleted: false } category
                ? [.. input.Categories.Select(label => new ChartTextInput(label, category.Text))]
                : [];
            ChartRect inner = PlotAreaLayout.GetShape(shape, target.Bounds, labels, text, layout, layout.RadarLabelWidthFraction * width);
            AxisSet? scaled = axes.HasAxes ? axes.Scale(inner) : null;
            return frame with { PlotInner = inner, Axes = scaled, Passes = 1, AxisLabels = shape == ChartPlotShape.Web && scaled is not null && !inner.IsEmpty ? PlaceRadarLabels(input, inner, axes, scaled, text, layout, width) : [] };
        }

        return LayOutAxes(input, frame, target, axes, text, parameters, trace, ct);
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

    private static ChartFrameLayout LayOutAxes(ChartRenderInput input, ChartFrameLayout frame, PlotAreaTarget target, AxisBandMeasurer axes, ChartTextMeasurer text, ChartRenderParameters parameters, ChartLayoutTrace? trace, CancellationToken ct)
    {
        DataTableLayout? table = input.DataTable is { } declared ? new DataTableLayout(declared, text, frame.Area, parameters.Layout) : null;
        List<AxisTitleBlocks> titles = axes.HasAxes ? [.. input.Axes.Where(static axis => (axis.Title ?? axis.UnitLabel) is not null).Select(axis => AxisTitleLayout.Measure(axis, frame.Area, text, parameters.Layout))] : [];
        AxisSet? scales = null;
        PlacedSpaceAxes? space = null;
        ChartInsets bands = default;
        ChartInsets title = default;
        InnerAreaResult result = FindInnerArea(target.Bounds, Next, parameters.Layout, ct);
        ChartRect inner = result.Area;

        // The last pass scaled and measured for the area before; the drawing needs what belongs to the final one.
        _ = Next(inner);
        trace?.Add(
            ChartDecisionKind.IterationSummary,
            [RefStep.Create(RefStepKind.PlotArea)],
            result.Converged ? "The size of the plot area was found." : "The size of the plot area still changed in the last pass.",
            ("passes", result.Passes),
            ("converged", result.Converged ? 1 : 0));
        ImmutableArray<(AxisRole, ChartPlacedText)> placed = [.. titles.SelectMany(PlaceTitles)];
        return frame with
        {
            PlotOuter = target.IsInner ? ChartRect.FromEdges(inner.X - bands.Left, inner.Y - bands.Top, inner.Right + bands.Right, inner.Bottom + bands.Bottom) : target.Bounds,
            PlotInner = inner,
            Axes = scales,
            AxisTitles = placed,
            Space = space?.Space,
            AxisLabels = space?.Labels ?? [],
            PlacedAxes = scales is null || inner.IsEmpty || space is not null ? [] : axes.Place(inner, scales, table is not null),
            DataTable = table?.Place(inner),
            Converged = result.Converged,
            Passes = result.Passes,
        };

        ChartRect Next(ChartRect current)
        {
            ChartInsets taken = bands;
            scales = axes.HasAxes ? axes.Scale(current) : null;
            (bands, ChartInsets ends) = scales is null ? default : axes.Measure(current, scales);
            if (scales is not null && ThreeDSceneFitter.Fit(input, scales, current) is { } scene)
            {
                // The axes are edges of the scene, whose length decides about the units. As in a flat chart, it is the one before the labels take their room.
                axes.FitSize = (current.Width, current.Height);
                ChartRect room = target.IsInner ? current : target.Bounds.Deflate(title);
                axes.ValueLength = SpaceAxisLayout.GetValueLength(input, ThreeDSceneFitter.Fit(input, scales, room) ?? scene, axes.GetLineHeight, parameters.AxisScaling.ReservedLabelHeights, scales.PrimaryCategory.Count);
                scales = axes.Scale(current);
                space = SpaceAxisLayout.Place(input, axes, scales, scene, current, taken, text, parameters.Layout);
                bands = space.Bands;
            }

            if (table is not null)
            {
                // The header of the table stands for the labels of the categories.
                ChartInsets room = table.Measure(current.Width);
                bands = bands with { Left = Math.Max(bands.Left, room.Left), Bottom = room.Bottom };
            }

            // A title is at the edge of the outer area, and nothing reaches over it.
            title = default;
            foreach (AxisTitleBlocks blocks in titles)
            {
                ChartAxisInput axis = blocks.Axis;
                double size = AxisTitleLayout.GetDepth(blocks, parameters.Layout);
                title = GetTitleSide(axis, current) switch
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
            double margin = parameters.Layout.PlotEdgeMargin;
            reach = new ChartInsets(Math.Max(reach.Left, margin), Math.Max(reach.Top, margin), Math.Max(reach.Right, margin), Math.Max(reach.Bottom, margin));
            double textStart = table is null && title.Bottom == 0 ? axes.BottomLabelStart : 0;
            return target.IsInner ? PlotAreaLayout.FitInner(target.Bounds, reach, frame.Area, parameters.Layout, textStart) : target.Bounds.Deflate(reach);
        }

        double Reach(double band, double title)
        {
            return title > 0 ? band + title : Math.Max(0, band - target.Overhang);
        }

        IEnumerable<(AxisRole Role, ChartPlacedText Text)> PlaceTitles(AxisTitleBlocks blocks)
        {
            AxisPosition side = GetTitleSide(blocks.Axis, inner);
            ChartRect edge = GetEdge(blocks.Axis.Role);
            double band = side switch
            {
                AxisPosition.Left => bands.Left,
                AxisPosition.Right => bands.Right,
                AxisPosition.Top => bands.Top,
                _ => bands.Bottom,
            };
            if (blocks.Unit is { } unit)
            {
                yield return (blocks.Axis.Role, PlaceText(blocks.Axis.Role, unit, blocks.Axis.UnitLabel!, AxisTitleLayout.PlaceUnit(blocks, side, edge, band, parameters.Layout)));
            }

            if (blocks.Title is { } title)
            {
                yield return (blocks.Axis.Role, PlaceText(blocks.Axis.Role, title, blocks.Axis.Title!, AxisTitleLayout.PlaceTitle(blocks, side, edge, band, parameters.Layout)));
            }
        }

        AxisPosition GetTitleSide(ChartAxisInput axis, ChartRect current)
        {
            return space is not null && space.Sides.TryGetValue(axis.Role, out (AxisPosition Side, ChartPlace) edge) ? edge.Side : axes.GetTitleSide(axis, scales!, current);
        }

        // The title of a 3D chart is beside the middle of its edge, and beyond the outer end of it.
        ChartRect GetEdge(AxisRole role)
        {
            return space is not null && space.Sides.TryGetValue(role, out (AxisPosition Side, ChartPlace Middle) edge)
                ? edge.Side is AxisPosition.Top or AxisPosition.Bottom
                    ? new ChartRect(edge.Middle.X - (inner.Width / 2), edge.Middle.Y, inner.Width, 0)
                    : new ChartRect(edge.Middle.X, edge.Middle.Y - (inner.Height / 2), 0, inner.Height)
                : inner;
        }

        ChartPlacedText PlaceText(AxisRole role, ChartTextBlock block, ChartTitleInput title, ChartRect automatic)
        {
            ManualLayoutResult place = ManualLayoutEvaluator.Evaluate(title.Layout, ChartLayoutElement.AxisTitle, automatic, frame.Area);
            if (place.Reason is { } reason && frame.Normalizations is List<string> notes)
            {
                notes.Add(reason);
                trace?.AddFallback(title.Layout!, place, frame.Area, ChartLayoutTrace.ToStep(role), RefStep.Create(RefStepKind.Title));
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
