// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// Draws scatter charts (T17.11.05, RR-CHR-100): the points in the order of the data. The style of the group (<c>c:scatterStyle</c>) changes nothing in
/// PowerPoint; the formats of the series decide what is drawn.
/// </summary>
internal sealed class ScatterFamilyRenderer : ChartFamilyRenderer
{
    /// <inheritdoc/>
    public override bool IsAvailable => true;

    /// <inheritdoc/>
    public override bool ClipsItself => true;

    /// <inheritdoc/>
    public override object? TakeSeries(ChartSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        return series.Smooth;
    }

    /// <inheritdoc/>
    public override object? Layout(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (GroupAxes.Create(context) is not { } axes)
        {
            return null;
        }

        ImmutableArray<PlottedLine> lines = [.. context.Group.Series.Select(series => Create(series, axes))];
        return new PlottedLines(lines, axes, new LineDecorations(null, null, null, null), new LineGroupOptions(null));
    }

    /// <inheritdoc/>
    public override ChartPointLocator? Locate(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return GroupAxes.Create(context) is { } axes
            ? AxisPointLocator.OfPoints(context.Group, axes, BarStacking.Stack([.. context.Group.Series.Select(static series => series.Values)], AxisStacking.None, 0), [.. context.Group.Series.Select(GetX)])
            : null;
    }

    /// <inheritdoc/>
    public override void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
        if (step == ChartDrawStep.Series && geometry is PlottedLines lines)
        {
            lines.Draw(scene);
        }
    }

    /// <summary>Gets the X values that a series is drawn at.</summary>
    internal static ReadOnlyMemory<double> GetX(PlottedSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        return AxisSetBuilder.EffectiveX(new AxisSeriesInput(series.Values, series.X, series.HasTextX));
    }

    private static PlottedLine Create(PlottedSeries series, GroupAxes axes)
    {
        ReadOnlyMemory<double> x = GetX(series);
        return LineSeriesLayout.Create(
            series,
            series.Values.Length,
            order: null,
            hasNoBlanks: false,
            series.Options is true,
            point => axes.ToPoint(axes.XAt(point < x.Length ? x.Span[point] : double.NaN, point), axes.ValueAt(series.Values.Span[point])));
    }
}
