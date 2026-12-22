// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>What a manual layout places.</summary>
internal enum ChartLayoutElement
{
    PlotArea = 0,
    Legend = 1,
    Title = 2,
    AxisTitle = 3,
    DisplayUnitsLabel = 4,
    DataLabel = 5,
    TrendlineLabel = 6,
}

/// <summary>The result of a manual layout.</summary>
/// <param name="Rect">The rectangle, which is the automatic one when the layout is not usable.</param>
/// <param name="IsApplied">Whether the layout is used.</param>
/// <param name="Reason">Why the layout was changed or ignored (PS1704), or <see langword="null"/>.</param>
internal readonly record struct ManualLayoutResult(ChartRect Rect, bool IsApplied, string? Reason = null);

/// <summary>Turns <c>c:manualLayout</c> into a rectangle (T17.04.01, T17.04.04, FR-CHR-020 to FR-CHR-023, spec 17 section 6.2.2), as measured in PowerPoint.</summary>
internal static class ManualLayoutEvaluator
{
    /// <summary>Evaluates a layout.</summary>
    /// <param name="layout">The layout; <see langword="null"/> and an empty one are automatic.</param>
    /// <param name="element">What is placed.</param>
    /// <param name="automatic">The automatic rectangle, whose size an element without a size of its own keeps.</param>
    /// <param name="chart">The chart area.</param>
    internal static ManualLayoutResult Evaluate(ManualLayout? layout, ChartLayoutElement element, ChartRect automatic, ChartRect chart)
    {
        if (layout is null or { X: null, Y: null, Width: null, Height: null })
        {
            return new ManualLayoutResult(automatic, false);
        }

        bool isLabel = element is ChartLayoutElement.DataLabel or ChartLayoutElement.TrendlineLabel;
        bool hasSize = element is ChartLayoutElement.PlotArea or ChartLayoutElement.Legend || isLabel;
        (double Start, double Size)? x = Place(layout.X, layout.XMode, hasSize ? layout.Width : null, layout.WidthMode, automatic.X, automatic.Width, chart.Width, element);
        (double Start, double Size)? y = Place(layout.Y, layout.YMode, hasSize ? layout.Height : null, layout.HeightMode, automatic.Y, automatic.Height, chart.Height, element);
        if (x is not { } horizontal || y is not { } vertical)
        {
            return new ManualLayoutResult(automatic, false, "the manual layout of the " + GetName(element) + " has no position inside the chart and no positive size, and was ignored");
        }

        var rect = new ChartRect(Shift(horizontal, chart.Width), Shift(vertical, chart.Height), horizontal.Size, vertical.Size);
        bool isMoved = rect.X != horizontal.Start || rect.Y != vertical.Start;
        return new ManualLayoutResult(rect, true, isMoved ? "the manual layout of the " + GetName(element) + " reached out of the chart, and was moved inside" : null);
    }

    /// <summary>Places one direction; <see langword="null"/> when the values cannot be used, which makes PowerPoint ignore the whole layout.</summary>
    private static (double Start, double Size)? Place(double? position, LayoutMode mode, double? size, LayoutMode sizeMode, double automaticStart, double automaticSize, double length, ChartLayoutElement element)
    {
        if (position is { } p && !double.IsFinite(p))
        {
            return null;
        }

        bool isLabel = element is ChartLayoutElement.DataLabel or ChartLayoutElement.TrendlineLabel;
        bool isEdge = mode == LayoutMode.Edge && !isLabel;
        if (element == ChartLayoutElement.PlotArea)
        {
            // Without a size the plot area takes the whole chart, and its position does not count. Offsets count from the middle of the chart.
            if (size is null)
            {
                return (0, length);
            }

            automaticStart = sizeMode == LayoutMode.Factor ? (length - (size.Value * length)) / 2 : automaticStart;
        }

        double offset = (position ?? 0) * length;
        double start = isEdge && position is not null ? offset : automaticStart + offset;
        if (isEdge && start < 0)
        {
            return null;
        }

        if (size is not { } declared)
        {
            return (start, automaticSize);
        }

        double extent = (declared * length) - (sizeMode == LayoutMode.Edge ? start : 0);

        // Rounded fractions of a full size are a little more than the chart.
        return extent > 0 && extent <= length * (1 + 1e-6) ? (start, Math.Min(extent, length)) : null;
    }

    // What reaches out of the chart keeps its size and moves back.
    private static double Shift((double Start, double Size) place, double length)
    {
        return Math.Max(0, Math.Min(place.Start, length - place.Size));
    }

    private static string GetName(ChartLayoutElement element)
    {
        return element switch
        {
            ChartLayoutElement.PlotArea => "plot area",
            ChartLayoutElement.Legend => "legend",
            ChartLayoutElement.Title => "title",
            ChartLayoutElement.AxisTitle => "axis title",
            ChartLayoutElement.DisplayUnitsLabel => "display-units label",
            ChartLayoutElement.DataLabel => "data label",
            _ => "trendline label",
        };
    }
}
