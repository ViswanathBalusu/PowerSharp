// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>The slices of a series.</summary>
internal sealed record PlottedSlices(PlottedSeries Series, ImmutableArray<PieSlice> Slices);

/// <summary>Draws pie charts (S17.12, RR-CHR-070 to RR-CHR-072, RR-CHR-075). As in PowerPoint, only the first series is seen.</summary>
internal sealed class PieFamilyRenderer : ChartFamilyRenderer
{
    /// <inheritdoc/>
    public override bool IsAvailable => true;

    /// <inheritdoc/>
    public override bool ClipsItself => true;

    /// <inheritdoc/>
    public override ChartPlotShape PlotShape => ChartPlotShape.Square;

    /// <inheritdoc/>
    public override object? TakeGroup(ChartGroup group)
    {
        return (group as PieChartGroup)?.FirstSliceAngle;
    }

    /// <inheritdoc/>
    public override object? TakeSeries(ChartSeries series)
    {
        return PieSeriesOptions.Take(series);
    }

    /// <inheritdoc/>
    public override object? Layout(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        ChartRect plot = context.Layout.PlotInner.CenterSquare();
        if (context.Group.Series.IsEmpty || plot.IsEmpty)
        {
            return null;
        }

        PlottedSeries series = context.Group.Series[0];
        var options = PieSeriesOptions.Of(series);
        double start = GetStart(context.Group.Options as int? ?? 0);
        var circle = new PieSlice(0, plot.CenterX, plot.CenterY, 0, PieGeometry.Shrink(plot.Width / 2, options.Explosion), start, Math.Tau);
        List<(int, double)> weights = PieGeometry.GetWeights(series.Values);
        return new PlottedSlices(
            series,
            [.. PieGeometry.Divide(weights, PieGeometry.GetTotal(weights), circle).Select(slice => PieGeometry.Explode(slice, options.For(slice.Point), context.Layout.Area))]);
    }

    /// <inheritdoc/>
    public override ChartPointLocator? Locate(ChartFamilyContext context)
    {
        return Layout(context) is PlottedSlices pie ? new SliceLocator([pie.Slices]) : null;
    }

    /// <inheritdoc/>
    public override void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (step == ChartDrawStep.Series && geometry is PlottedSlices pie)
        {
            scene.DrawShapes(shapes => PieGeometry.Draw(shapes, pie.Series, pie.Slices));
        }
    }

    /// <summary>Gets the angle from the right of one in degrees from the top.</summary>
    internal static double GetStart(int degrees)
    {
        return (degrees - 90) * Math.PI / 180;
    }
}
