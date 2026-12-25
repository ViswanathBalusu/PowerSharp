// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;

namespace PowerSharp.Charts;

/// <content>The automatic color (spec 16 section 6.2).</content>
public sealed partial class ChartSeries
{
    /// <summary>Gets the color that the chart style gives the series: of its fill, or of its line when the kind draws lines (FR-CHM-048).</summary>
    /// <returns>A theme color with its variation. <see cref="EffectiveChart.Theme"/> resolves it.</returns>
    public ColorSpec GetAutomaticColor()
    {
        return AutomaticColorResolver.SeriesColor(ChartAppearance.Of(ChartOrNull), this);
    }
}
