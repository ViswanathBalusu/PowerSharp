// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering.Charts;

/// <summary>Draws pie of pie and bar of pie charts.</summary>
internal sealed class OfPieFamilyRenderer : ChartFamilyRenderer
{
    /// <inheritdoc/>
    public override ChartPlotShape PlotShape => ChartPlotShape.Whole;
}
