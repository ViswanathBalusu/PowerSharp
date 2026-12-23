// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Rendering.Charts;

/// <summary>A point on the axes of its group.</summary>
/// <param name="Across">The place on the category or X axis in points of the chart.</param>
/// <param name="X">The number on that axis: the X value, the date or the number of the category from 1.</param>
/// <param name="Value">The value that the point is drawn at: the sum of a stack, the share of one of 100 percent.</param>
/// <param name="Own">The value of the point alone, in the unit of <paramref name="Value"/>.</param>
/// <param name="Unit">What a number of the file is multiplied with to get that unit.</param>
internal readonly record struct PlottedPlace(double Across, double X, double Value, double Own, double Unit);

/// <summary>Tells labels, trendlines and error bars where the points of a group are. Every kind makes its own from the numbers that it draws with.</summary>
internal abstract class ChartPointLocator
{
    /// <summary>Gets the axes, or <see langword="null"/> for a kind without them.</summary>
    internal virtual GroupAxes? Axes => null;

    /// <summary>Gets what the label of a point belongs to, or <see langword="null"/> for a point that is not drawn.</summary>
    /// <param name="series">The index of the series in the group.</param>
    /// <param name="point">The index of the point.</param>
    internal abstract DataLabelAnchor? GetAnchor(int series, int point);

    /// <summary>Gets the place of a point on the axes, or <see langword="null"/> for a point that is not drawn or a kind without axes.</summary>
    /// <param name="series">The index of the series in the group.</param>
    /// <param name="point">The index of the point.</param>
    internal virtual PlottedPlace? GetPlace(int series, int point)
    {
        return null;
    }

    /// <summary>Gets the number of a point on the category or X axis, also for one without a value; NaN when it has none.</summary>
    /// <param name="series">The index of the series in the group.</param>
    /// <param name="point">The index of the point.</param>
    internal virtual double GetX(int series, int point)
    {
        return double.NaN;
    }
}

/// <summary>The points of a kind with axes whose values may be stacked.</summary>
/// <param name="group">The group.</param>
/// <param name="axes">Its axes.</param>
/// <param name="ends">The start and the end of each point on the value axis.</param>
/// <param name="getAcross">Gets the place of a point on the category or X axis.</param>
/// <param name="getX">Gets the number of a point on that axis.</param>
/// <param name="createAnchor">Makes what the label of a point belongs to.</param>
internal sealed class AxisPointLocator(
    PlottedGroup group,
    GroupAxes axes,
    IReadOnlyList<(double Start, double End)[]> ends,
    Func<int, int, double> getAcross,
    Func<int, int, double> getX,
    Func<int, int, PlottedPlace, DataLabelAnchor?> createAnchor) : ChartPointLocator
{
    // The label of a point without a symbol is as far away as if it had the usual one.
    private const double DefaultMarkerSize = 5;

    /// <inheritdoc/>
    internal override GroupAxes Axes => axes;

    /// <summary>Makes the locator of points with symbols.</summary>
    /// <param name="group">The group.</param>
    /// <param name="axes">Its axes.</param>
    /// <param name="ends">The start and the end of each point on the value axis.</param>
    /// <param name="xValues">The X values of each series, or <see langword="null"/> for categories.</param>
    /// <param name="getRadius">Gets the half size of what is drawn at a point, or <see langword="null"/> for that of its symbol; NaN for a point that is not drawn.</param>
    internal static AxisPointLocator OfPoints(PlottedGroup group, GroupAxes axes, IReadOnlyList<(double Start, double End)[]> ends, IReadOnlyList<ReadOnlyMemory<double>>? xValues = null, Func<int, int, double>? getRadius = null)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(axes);
        return new AxisPointLocator(group, axes, ends, (series, point) => xValues is null ? axes.CategoryAt(point) : axes.XAt(GetX(series, point), point), GetX, (series, point, place) =>
        {
            System.Numerics.Vector2 position = axes.ToPoint(place.Across, axes.ValueAt(place.Value));
            double radius = getRadius?.Invoke(series, point) ?? (ChartFormatCache.Resolve(group.Series[series], point).Marker?.Size ?? DefaultMarkerSize) / 2;
            return double.IsNaN(radius) ? null : new PointLabelAnchor(new ChartPlace(position.X, position.Y), radius, axes.IsBeyond(place.Value) || (xValues is not null && axes.IsXBeyond(place.X)));
        });

        double GetX(int series, int point)
        {
            return xValues is null ? axes.GetX(point) : point < xValues[series].Length ? xValues[series].Span[point] : double.NaN;
        }
    }

    /// <inheritdoc/>
    internal override DataLabelAnchor? GetAnchor(int series, int point)
    {
        return GetPlace(series, point) is { } place ? createAnchor(series, point, place) : null;
    }

    /// <inheritdoc/>
    internal override PlottedPlace? GetPlace(int series, int point)
    {
        ReadOnlySpan<double> values = group.Series[series].Values.Span;
        if (point < 0 || point >= values.Length || point >= ends[series].Length || double.IsNaN(values[point]))
        {
            return null;
        }

        double value = ends[series][point].End;
        double across = getAcross(series, point);
        if (double.IsNaN(across) || double.IsNaN(axes.ValueAt(value)))
        {
            return null;
        }

        double unit = group.Stacking == Charts.Axes.AxisStacking.Percent ? GetUnit(point) : 1;
        return new PlottedPlace(across, getX(series, point), value, values[point] * unit, unit);
    }

    /// <inheritdoc/>
    internal override double GetX(int series, int point)
    {
        return getX(series, point);
    }

    // The values of a category are divided by the sum of their sizes.
    private double GetUnit(int point)
    {
        double total = BarStacking.GetTotal([.. System.Linq.Enumerable.Select(group.Series, static series => series.Values)], point);
        return total > 0 ? 1 / total : 0;
    }
}
