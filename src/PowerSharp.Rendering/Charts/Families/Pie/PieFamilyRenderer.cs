// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering.Charts;

/// <summary>Draws pie charts.</summary>
internal sealed class PieFamilyRenderer : ChartFamilyRenderer
{
    /// <inheritdoc/>
    public override ChartPlotShape PlotShape => ChartPlotShape.Square;
}
