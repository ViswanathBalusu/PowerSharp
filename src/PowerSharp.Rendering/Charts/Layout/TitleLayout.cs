// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>Places the title (T17.03.02, FR-CHR-011 to FR-CHR-013, spec 17 section 6.2.1).</summary>
internal static class TitleLayout
{
    /// <summary>Places the title and takes its space from the content.</summary>
    /// <param name="title">The title, or <see langword="null"/> for none.</param>
    /// <param name="text">Measures the text.</param>
    /// <param name="chart">The chart area.</param>
    /// <param name="content">The content; reduced by the title. A title that was moved by hand keeps its automatic space, as in PowerPoint; one that overlaps the chart takes none.</param>
    /// <param name="parameters">The parameters.</param>
    /// <param name="notes">Gets what was wrong with the layout.</param>
    /// <param name="trace">Records the decisions, or <see langword="null"/>.</param>
    internal static ChartPlacedText? Place(ChartTitleInput? title, ChartTextMeasurer text, ChartRect chart, ref ChartRect content, ChartLayoutParameters parameters, List<string> notes, ChartLayoutTrace? trace = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(parameters);
        if (title is null)
        {
            return null;
        }

        ChartTextBlock block = text.Measure(title.Text, (parameters.TitleMaxWidthFraction * chart.Width) - parameters.TitleSidePadding);
        (double width, double height) = block.GetBox(parameters.TitleSidePadding, parameters.TitlePadding);
        double x = title.Alignment switch
        {
            ChartSideAlignment.Minimum => content.X,
            ChartSideAlignment.Maximum => content.Right - width,
            _ => chart.CenterX - (width / 2),
        };
        var automatic = new ChartRect(x, content.Y, width, height);
        if (!title.IsOverlay)
        {
            content = ChartRect.FromEdges(content.X, automatic.Bottom + parameters.ElementGap, content.Right, content.Bottom);
        }

        ManualLayoutResult place = ManualLayoutEvaluator.Evaluate(title.Layout, ChartLayoutElement.Title, automatic, chart);
        if (place.Reason is { } reason)
        {
            notes.Add(reason);
            trace?.AddFallback(title.Layout!, place, chart, RefStep.Create(RefStepKind.Title));
        }

        return new ChartPlacedText(block, place.Rect, title.Style);
    }
}
