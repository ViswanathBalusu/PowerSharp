// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// Draws stock charts (T17.11.06, RR-CHR-110): lines, most often without a line format, with high-low lines and with bars from the first to the last series.
/// The volume of a stock chart is a group of columns of its own.
/// </summary>
internal sealed class StockFamilyRenderer : ChartFamilyRenderer
{
    /// <inheritdoc/>
    public override bool IsAvailable => true;

    /// <inheritdoc/>
    public override bool ClipsItself => true;

    /// <inheritdoc/>
    public override object? TakeGroup(ChartGroup group)
    {
        return group is StockChartGroup stock ? LineGroupOptions.Take(stock.DropLines, stock.HighLowLines, stock.UpDownBars) : null;
    }

    /// <inheritdoc/>
    public override object? TakeSeries(ChartSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        return series.Smooth;
    }

    /// <inheritdoc/>
    public override object? Layout(ChartFamilyContext context)
    {
        return PlottedLines.Create(context);
    }

    /// <inheritdoc/>
    public override ChartPointLocator? Locate(ChartFamilyContext context)
    {
        return PlottedLines.Locate(context);
    }

    /// <inheritdoc/>
    public override void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
        if (step == ChartDrawStep.Series && geometry is PlottedLines lines)
        {
            lines.Draw(scene);
        }
    }
}
