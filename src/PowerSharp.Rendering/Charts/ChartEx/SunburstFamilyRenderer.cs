// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering.Charts;

/// <summary>Draws sunburst charts.</summary>
internal sealed class SunburstFamilyRenderer : ChartFamilyRenderer
{
    /// <inheritdoc/>
    public override ChartPlotShape PlotShape => ChartPlotShape.Square;
}
