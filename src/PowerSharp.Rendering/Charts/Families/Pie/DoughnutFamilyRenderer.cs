// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>What the rings of a group share.</summary>
/// <param name="FirstSliceAngle">The angle of the first slice in degrees from the top.</param>
/// <param name="HoleSize">The diameter of the hole in percent of that of the outer ring.</param>
internal sealed record DoughnutGroupOptions(int FirstSliceAngle, int HoleSize);

/// <summary>
/// Draws doughnut charts (T17.12.02, RR-CHR-073): rings of one width from the first series inside to the last one outside. As in PowerPoint, only the
/// outer ring explodes.
/// </summary>
internal sealed class DoughnutFamilyRenderer : ChartFamilyRenderer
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
        return group is DoughnutChartGroup doughnut ? new DoughnutGroupOptions(doughnut.FirstSliceAngle, doughnut.HoleSize) : null;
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
        ImmutableArray<PlottedSeries> series = context.Group.Series;
        ChartRect plot = context.Layout.PlotInner.CenterSquare();
        if (series.IsEmpty || plot.IsEmpty || context.Group.Options is not DoughnutGroupOptions options)
        {
            return null;
        }

        var outer = PieSeriesOptions.Of(series[^1]);
        double radius = PieGeometry.Shrink(plot.Width / 2, outer.Explosion);
        double hole = radius * Math.Clamp(options.HoleSize, 0, 100) / 100;
        double width = (radius - hole) / series.Length;
        ImmutableArray<PlottedSlices>.Builder rings = ImmutableArray.CreateBuilder<PlottedSlices>(series.Length);
        for (int i = 0; i < series.Length; i++)
        {
            var ring = new PieSlice(0, plot.CenterX, plot.CenterY, hole + (i * width), hole + ((i + 1) * width), PieFamilyRenderer.GetStart(options.FirstSliceAngle), Math.Tau);
            List<(int, double)> weights = PieGeometry.GetWeights(series[i].Values);
            IEnumerable<PieSlice> slices = PieGeometry.Divide(weights, PieGeometry.GetTotal(weights), ring);
            if (i == series.Length - 1)
            {
                slices = slices.Select(slice => PieGeometry.Explode(slice, outer.For(slice.Point), context.Layout.Area));
            }

            rings.Add(new PlottedSlices(series[i], [.. slices]));
        }

        return rings.ToImmutable();
    }

    /// <inheritdoc/>
    public override ChartPointLocator? Locate(ChartFamilyContext context)
    {
        return Layout(context) is ImmutableArray<PlottedSlices> rings ? new SliceLocator([.. rings.Select(static ring => ring.Slices)]) : null;
    }

    /// <inheritdoc/>
    public override void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (step == ChartDrawStep.Series && geometry is ImmutableArray<PlottedSlices> rings)
        {
            scene.DrawShapes(shapes =>
            {
                foreach (PlottedSlices ring in rings)
                {
                    PieGeometry.Draw(shapes, ring.Series, ring.Slices);
                }
            });
        }
    }
}
