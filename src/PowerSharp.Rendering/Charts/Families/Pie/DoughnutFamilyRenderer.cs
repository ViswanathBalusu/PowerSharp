// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering.Charts;

/// <summary>Draws doughnut charts.</summary>
internal sealed class DoughnutFamilyRenderer : ChartFamilyRenderer
{
    /// <inheritdoc/>
    public override ChartPlotShape PlotShape => ChartPlotShape.Square;
}
