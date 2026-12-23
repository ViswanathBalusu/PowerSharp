// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Charts;

/// <summary>The outer plot area, or the inner one when the file declares it.</summary>
/// <param name="Bounds">The rectangle.</param>
/// <param name="IsInner">Whether the rectangle is the area between the axes, around which their labels are.</param>
/// <param name="Overhang">How far labels may reach beyond the rectangle.</param>
internal readonly record struct PlotAreaTarget(ChartRect Bounds, bool IsInner, double Overhang);

/// <summary>Places the plot area (T17.03.05, T17.04.02, FR-CHR-016, FR-CHR-021, FR-CHR-024, FR-CHR-025), as measured in PowerPoint.</summary>
internal static class PlotAreaLayout
{
    /// <summary>Gets the area that the title, the legend and the declared layout leave to the plot.</summary>
    /// <param name="layout">The declared layout, or <see langword="null"/>.</param>
    /// <param name="content">The content without the title and the legend.</param>
    /// <param name="chart">The chart area.</param>
    /// <param name="parameters">The parameters.</param>
    /// <param name="notes">Gets what was wrong with the layout.</param>
    /// <param name="leavesRoomForLabels">Whether an automatic area is smaller for the labels around a pie, however large they are.</param>
    /// <param name="trace">Records the decisions, or <see langword="null"/>.</param>
    internal static PlotAreaTarget GetTarget(ManualLayout? layout, ChartRect content, ChartRect chart, ChartLayoutParameters parameters, List<string> notes, bool leavesRoomForLabels = false, ChartLayoutTrace? trace = null)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(notes);
        if (leavesRoomForLabels)
        {
            // The share is that of the space with its margins.
            double margins = 2 * parameters.ChartAreaPadding;
            (double side, double end) = ((content.Width + margins) * parameters.PieLabelRoomFraction, (content.Height + margins) * parameters.PieLabelRoomFraction);
            content = content.Deflate(new ChartInsets(side, end, side, end));
        }

        ManualLayoutResult place = ManualLayoutEvaluator.Evaluate(layout, ChartLayoutElement.PlotArea, content.Deflate(parameters.PlotAreaPadding), chart);
        if (place.Reason is { } reason)
        {
            notes.Add(reason);
            trace?.AddFallback(layout!, place, chart, RefStep.Create(RefStepKind.PlotArea));
        }

        return place.IsApplied
            ? new PlotAreaTarget(place.Rect, layout!.Target == LayoutTarget.Inner, 0)
            : new PlotAreaTarget(place.Rect, false, parameters.AxisBandOverhang);
    }

    /// <summary>Gets the inner plot area in an outer one.</summary>
    /// <param name="outer">The outer area.</param>
    /// <param name="bands">The bands of the axes.</param>
    /// <param name="overhang">How far the bands may reach beyond the outer area.</param>
    internal static ChartRect GetInner(ChartRect outer, ChartInsets bands, double overhang)
    {
        return outer.Deflate(new ChartInsets(
            Math.Max(0, bands.Left - overhang),
            Math.Max(0, bands.Top - overhang),
            Math.Max(0, bands.Right - overhang),
            Math.Max(0, bands.Bottom - overhang)));
    }

    /// <summary>Moves a declared inner plot area so that the bands around it are inside the chart, and makes it smaller only when they do not fit otherwise.</summary>
    /// <param name="inner">The declared area.</param>
    /// <param name="bands">The bands of the axes with their titles.</param>
    /// <param name="chart">The chart area.</param>
    /// <param name="parameters">The parameters.</param>
    /// <param name="textStart">How far below the area the text of the labels starts, or 0 when something else is the last in the band.</param>
    internal static ChartRect FitInner(ChartRect inner, ChartInsets bands, ChartRect chart, ChartLayoutParameters parameters, double textStart = 0)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        (double x, double width) = Fit(inner.X, inner.Width, bands.Left, bands.Right, chart.Width, 0);
        (double y, double height) = Fit(inner.Y, inner.Height, bands.Top, bands.Bottom, chart.Height, textStart);
        return new ChartRect(x, y, width, height);

        // Measured: labels below may reach out of the chart by any length as long as their text starts inside; at the right only a little of the band may be outside.
        (double Start, double Size) Fit(double start, double size, double lead, double trail, double length, double from)
        {
            // What fits is decided for the declared size, and the area stays as large as that when it is not moved.
            if (from > 0 && Math.Max(start, lead) + size + from <= length)
            {
                return (Math.Max(start, lead), size);
            }

            size = Math.Min(size, Math.Max(0, length - lead - trail));
            if (from > 0 || start + size + trail > length + parameters.AxisBandOverhang)
            {
                start = length - trail - size;
            }

            return (Math.Max(start, lead), size);
        }
    }

    /// <summary>Gets the inner plot area of the chart kinds without bands.</summary>
    /// <param name="shape">The form of the area.</param>
    /// <param name="outer">The outer area.</param>
    /// <param name="labels">The category labels around a web.</param>
    /// <param name="text">Measures the labels.</param>
    /// <param name="parameters">The parameters.</param>
    /// <param name="maxLabelWidth">The length at which the lines of the labels break.</param>
    internal static ChartRect GetShape(ChartPlotShape shape, ChartRect outer, IReadOnlyList<ChartTextInput> labels, ChartTextMeasurer text, ChartLayoutParameters parameters, double maxLabelWidth = double.PositiveInfinity)
    {
        ArgumentNullException.ThrowIfNull(labels);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(parameters);
        switch (shape)
        {
            case ChartPlotShape.Square:
                return outer.CenterSquare();
            case ChartPlotShape.Web when labels.Count > 0:
                double size = labels[0].Style.Size;

                // Above and below there is space for one line only.
                double line = labels.Max(label => text.Measure(label, rotationDegrees: 0).TextHeight);

                // The first label is above the web, and one is below when their number is even: they need no space at the sides.
                double width = labels.Where((_, i) => i * 2 % labels.Count != 0).Select(label => RadarAxisLayout.MeasureCategory(label, text, maxLabelWidth).TextWidth).DefaultIfEmpty(0).Max();
                double vertical = Math.Max(0, line + (parameters.RadarVerticalGapEm * size) - parameters.RadarVerticalOverhang);
                double side = Math.Max(0, width + (parameters.RadarSideGapEm * size) - parameters.RadarSideOverhang);
                return outer.Deflate(new ChartInsets(side, vertical, side, vertical)).CenterSquare();
            case ChartPlotShape.Web:
                return outer.CenterSquare();
            default:
                return outer;
        }
    }
}
