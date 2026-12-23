// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws the frame of a chart on every kind of page (T17.01.04, FR-CHR-001, FR-CHR-007).</summary>
/// <param name="settings">What charts are drawn with, or <see langword="null"/> for the defaults.</param>
internal sealed class ChartFrameSceneBuilder(ChartRenderSettings? settings = null) : IElementPart
{
    public void Emit(ElementContext element)
    {
        if (element.Shape is ChartFrame frame)
        {
            ChartRenderer.Render(element, frame.Chart, settings ?? ChartRenderSettings.Default with { Limits = element.Page.Snapshot.Options.ChartLimits, Options = element.Page.Snapshot.Options.Charts }, () => FrameFallbackChain.TryDraw(element));
            return;
        }

        // The data of the chart could not be read.
        ContributorIsolation.Report(element, "chart", exception: null);
        _ = FrameFallbackChain.TryDraw(element);
    }
}
