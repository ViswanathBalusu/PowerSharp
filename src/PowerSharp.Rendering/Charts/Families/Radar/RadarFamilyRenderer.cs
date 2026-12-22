// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering.Charts;

/// <summary>Draws radar charts.</summary>
internal sealed class RadarFamilyRenderer : ChartFamilyRenderer
{
    /// <inheritdoc/>
    public override ChartPlotShape PlotShape => ChartPlotShape.Web;
}
