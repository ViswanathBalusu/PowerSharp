// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Tells which charts a save has to write (SR-CHM-136). A chart that nobody has accessed has no model, and is never read for the answer.</summary>
/// <remarks>Every change of a node in a chart, a refreshed cache included, sets <see cref="Chart.IsChanged"/>; undoing it takes that back.</remarks>
internal static class ChartDirtyTracker
{
    /// <summary>Tells whether the part of a chart no longer has the content of the model.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns><see langword="true"/> when the part must be written.</returns>
    public static bool IsChanged(ChartFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return frame.ChartIfRead is { IsChanged: true };
    }

    /// <summary>Tells whether a page shows a chart that changed, so that the page is written too: it can need another relationship or fallback.</summary>
    /// <param name="page">The page.</param>
    /// <returns><see langword="true"/> when one of its charts changed.</returns>
    public static bool HasChangedChart(SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page.Shapes.Descendants().OfType<ChartFrame>().Any(IsChanged);
    }
}
