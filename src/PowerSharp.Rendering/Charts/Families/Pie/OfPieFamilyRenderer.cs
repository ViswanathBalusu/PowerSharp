// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>Draws pie of pie and bar of pie charts (T17.12.03, RR-CHR-074).</summary>
internal sealed class OfPieFamilyRenderer : ChartFamilyRenderer
{
    /// <inheritdoc/>
    public override bool IsAvailable => true;

    /// <inheritdoc/>
    public override bool ClipsItself => true;

    /// <inheritdoc/>
    public override object? TakeGroup(ChartGroup group)
    {
        return group is OfPieChartGroup pie
            ? new OfPieGroupOptions(
                pie.OfPieType == OfPieType.Bar,
                pie.SplitType,
                pie.SplitPosition,
                [.. pie.CustomSplitPoints],
                pie.SecondPieSize,
                pie.GapWidth,
                pie.SeriesLines is { } lines ? ChartDecorationFormat.Lines.With(ChartAutomaticFormat.Declared(lines.Format)) : null)
            : null;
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
        return context.Group is { Series: [var series, ..], Options: OfPieGroupOptions options }
            ? OfPieGeometry.Create(series.Values, options, PieSeriesOptions.Of(series), context.Layout.PlotInner, context.Layout.Area)
            : null;
    }

    /// <inheritdoc/>
    public override ChartPointLocator? Locate(ChartFamilyContext context)
    {
        return Layout(context) is OfPieGeometry pie ? new SliceLocator([pie.First.Concat(pie.Second)], pie.Bars) : null;
    }

    /// <inheritdoc/>
    public override void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(group);
        if (step != ChartDrawStep.Series || geometry is not OfPieGeometry pie)
        {
            return;
        }

        PlottedSeries series = group.Series[0];
        scene.DrawShapes(shapes =>
        {
            // The lines are behind the slices.
            if (pie.Lines is { } lines)
            {
                shapes.Paint(lines, ((OfPieGroupOptions)group.Options!).SeriesLines!);
            }

            PieGeometry.Draw(shapes, series, pie.First.Concat(pie.Second));
            foreach ((int point, ChartRect bounds) in pie.Bars)
            {
                shapes.Paint(ChartAreaLayout.GetOutline(bounds), shapes.Formats.Get(series, point).Style);
            }
        });
    }
}
