// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>Places the legend and takes its space from the content (T17.03.03, FR-CHR-014, FR-CHR-015, spec 17 section 6.4.2), as measured in PowerPoint.</summary>
internal static class LegendBandLayout
{
    /// <summary>Gets the automatic place of a legend.</summary>
    /// <param name="position">The side.</param>
    /// <param name="isOverlay">Whether the legend lies over the chart and takes no space.</param>
    /// <param name="width">Its width.</param>
    /// <param name="height">Its height.</param>
    /// <param name="chart">The chart area.</param>
    /// <param name="content">The content below the title; reduced by the legend.</param>
    /// <param name="parameters">The parameters.</param>
    /// <param name="alignment">The place along the edge.</param>
    internal static ChartRect Place(
        LegendPosition position, bool isOverlay, double width, double height, ChartRect chart, ref ChartRect content, ChartLayoutParameters parameters, ChartSideAlignment alignment = ChartSideAlignment.Center)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        double gap = parameters.LegendGap;

        // At the sides the legend is in the middle between the title and the lower edge of the chart, not of the content.
        double top = content.Y > parameters.ChartAreaPadding ? content.Y - parameters.ElementGap : chart.Y;
        double middle = alignment switch
        {
            ChartSideAlignment.Minimum => content.Y + parameters.LegendEndPadding,
            ChartSideAlignment.Maximum => Math.Max(content.Y, content.Bottom - height - parameters.LegendEndPadding),
            _ => Math.Max(content.Y, ((top + chart.Bottom) / 2) - (height / 2)),
        };
        double center = alignment switch
        {
            ChartSideAlignment.Minimum => content.X + parameters.LegendEndPadding,
            ChartSideAlignment.Maximum => content.Right - width - parameters.LegendEndPadding,
            _ => chart.CenterX - (width / 2),
        };
        ChartRect bounds = position switch
        {
            LegendPosition.Left => new ChartRect(content.X, middle, width, height),
            LegendPosition.Top => new ChartRect(center, content.Y, width, height),
            LegendPosition.Bottom => new ChartRect(center, content.Bottom - height, width, height),
            LegendPosition.TopRight => new ChartRect(content.Right - width, content.Y, width, height),
            _ => new ChartRect(content.Right - width, middle, width, height),
        };
        if (isOverlay)
        {
            return bounds;
        }

        content = position switch
        {
            LegendPosition.Left => ChartRect.FromEdges(bounds.Right + gap, content.Y, content.Right, content.Bottom),
            LegendPosition.Top => ChartRect.FromEdges(content.X, bounds.Bottom + gap, content.Right, content.Bottom),
            LegendPosition.Bottom => ChartRect.FromEdges(content.X, content.Y, content.Right, bounds.Y - gap),

            // In the corner it takes its width and also its height.
            LegendPosition.TopRight => ChartRect.FromEdges(content.X, bounds.Bottom, bounds.X - gap, content.Bottom - gap),
            _ => ChartRect.FromEdges(content.X, content.Y, bounds.X - gap, content.Bottom),
        };
        return bounds;
    }

    /// <summary>Measures and places a legend. One that was moved by hand keeps its automatic space, as in PowerPoint.</summary>
    internal static ChartPlacedLegend? Place(ChartLegendInput? legend, ChartTextMeasurer text, ChartRect chart, ref ChartRect content, ChartLayoutParameters parameters, List<string> notes, ChartLayoutTrace? trace = null)
    {
        if (legend is not { Entries.IsEmpty: false })
        {
            return null;
        }

        var layouter = new LegendLayouter(legend, text, chart, content, parameters);
        ChartRect automatic = Place(legend.Position, legend.IsOverlay, layouter.Width, layouter.Height, chart, ref content, parameters, legend.Alignment);
        ManualLayoutResult place = ManualLayoutEvaluator.Evaluate(legend.Layout, ChartLayoutElement.Legend, automatic, chart);
        if (place.Reason is { } reason)
        {
            notes.Add(reason);
            trace?.AddFallback(legend.Layout!, place, chart, RefStep.Create(RefStepKind.Legend));
        }

        ChartPlacedLegend placed = place.IsApplied && (legend.Layout!.Width ?? legend.Layout.Height) is not null ? layouter.PlaceIn(place.Rect) : layouter.Place(place.Rect);
        if (placed.TruncatedEntryCount > 0)
        {
            trace?.Add(
                ChartDecisionKind.LegendTruncated,
                [RefStep.Create(RefStepKind.Legend)],
                "The legend is not high enough for all entries.",
                ("needed", layouter.NeededHeight),
                ("available", placed.Bounds.Height),
                ("shown", placed.Entries.Length),
                ("cut", placed.TruncatedEntryCount));
        }

        return placed;
    }
}
