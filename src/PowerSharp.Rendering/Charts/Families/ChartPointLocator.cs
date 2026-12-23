// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Rendering.Charts;

/// <summary>A point on the axes of its group.</summary>
/// <param name="Across">The place on the category or X axis in points of the chart.</param>
/// <param name="X">The number on that axis: the X value, the date or the number of the category from 1.</param>
/// <param name="Value">The value that the point is drawn at: the sum of a stack, the share of one of 100 percent.</param>
/// <param name="Own">The value of the point alone, in the unit of <paramref name="Value"/>.</param>
/// <param name="Unit">What a number of the file is multiplied with to get that unit.</param>
internal readonly record struct PlottedPlace(double Across, double X, double Value, double Own, double Unit);

/// <summary>What is drawn for a point.</summary>
/// <param name="Bounds">The box around it.</param>
/// <param name="Outline">The outline when it is no box.</param>
/// <param name="IsBeyondAxis">Whether the value is beyond an end of its axis.</param>
internal readonly record struct ChartPointShape(ChartRect Bounds, System.Numerics.Vector2[]? Outline = null, bool IsBeyondAxis = false)
{
    /// <summary>Gets the kind when it is not that of the group.</summary>
    internal PointGeometryKind? Kind { get; init; }

    /// <summary>Gets a number that is larger for points that are drawn later than others of all series.</summary>
    internal int DrawOrder { get; init; }

    /// <summary>Makes the shape of a symbol or a bubble.</summary>
    internal static ChartPointShape Around(ChartPlace place, double radius, bool isBeyondAxis)
    {
        return new ChartPointShape(new ChartRect(place.X - radius, place.Y - radius, 2 * radius, 2 * radius), null, isBeyondAxis);
    }

    /// <summary>Makes a shape from the points of its outline.</summary>
    internal static ChartPointShape Of(System.Numerics.Vector2[] outline)
    {
        ArgumentNullException.ThrowIfNull(outline);
        (double left, double top, double right, double bottom) = (double.PositiveInfinity, double.PositiveInfinity, double.NegativeInfinity, double.NegativeInfinity);
        foreach (System.Numerics.Vector2 point in outline)
        {
            (left, top, right, bottom) = (Math.Min(left, point.X), Math.Min(top, point.Y), Math.Max(right, point.X), Math.Max(bottom, point.Y));
        }

        return outline.Length == 0 ? default : new ChartPointShape(ChartRect.FromEdges(left, top, right, bottom), outline);
    }

    /// <summary>Makes the shape of a solid that is seen from anywhere: the smallest outline without dents around its corners.</summary>
    internal static ChartPointShape OfCorners(System.Numerics.Vector2[] corners)
    {
        ArgumentNullException.ThrowIfNull(corners);
        System.Numerics.Vector2[] sorted = [.. corners.Distinct().OrderBy(static corner => corner.X).ThenBy(static corner => corner.Y)];
        if (sorted.Length < 3)
        {
            return Of(sorted);
        }

        var hull = new List<System.Numerics.Vector2>();
        AddSide(sorted);
        int upper = hull.Count - 1;
        hull.RemoveAt(upper);
        Array.Reverse(sorted);
        AddSide(sorted);
        hull.RemoveAt(hull.Count - 1);
        return Of([.. hull]);

        void AddSide(System.Numerics.Vector2[] points)
        {
            int first = hull.Count;
            foreach (System.Numerics.Vector2 point in points)
            {
                while (hull.Count - first >= 2 && Cross(hull[^2], hull[^1], point) <= 0)
                {
                    hull.RemoveAt(hull.Count - 1);
                }

                hull.Add(point);
            }
        }

        static double Cross(System.Numerics.Vector2 a, System.Numerics.Vector2 b, System.Numerics.Vector2 c)
        {
            return (((double)b.X - a.X) * ((double)c.Y - a.Y)) - (((double)b.Y - a.Y) * ((double)c.X - a.X));
        }
    }
}

/// <summary>Tells labels, trendlines and error bars where the points of a group are. Every kind makes its own from the numbers that it draws with.</summary>
internal abstract class ChartPointLocator
{
    /// <summary>Gets the axes, or <see langword="null"/> for a kind without them.</summary>
    internal virtual GroupAxes? Axes => null;

    /// <summary>Gets what the label of a point belongs to, or <see langword="null"/> for a point that is not drawn.</summary>
    /// <param name="series">The index of the series in the group.</param>
    /// <param name="point">The index of the point.</param>
    internal abstract DataLabelAnchor? GetAnchor(int series, int point);

    /// <summary>Gets or sets what tells the box or the outline of a point when it is not that of its anchor.</summary>
    internal Func<int, int, ChartPointShape?>? Shapes { get; set; }

    /// <summary>Gets what is drawn for a point, or <see langword="null"/> for nothing.</summary>
    /// <param name="series">The index of the series in the group.</param>
    /// <param name="point">The index of the point.</param>
    internal ChartPointShape? GetShape(int series, int point)
    {
        return Shapes is { } shapes ? shapes(series, point) : GetAnchor(series, point)?.GetShape();
    }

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
    /// <param name="getSize">Gets the half size that is drawn at a point, or <see langword="null"/> for that of its symbol, which can have none.</param>
    /// <param name="getRadius">Gets the half size of what is drawn at a point, or <see langword="null"/> for that of its symbol; NaN for a point that is not drawn.</param>
    internal static AxisPointLocator OfPoints(PlottedGroup group, GroupAxes axes, IReadOnlyList<(double Start, double End)[]> ends, IReadOnlyList<ReadOnlyMemory<double>>? xValues = null, Func<int, int, double>? getRadius = null, Func<int, int, double>? getSize = null)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(axes);
        var locator = new AxisPointLocator(group, axes, ends, (series, point) => xValues is null ? axes.CategoryAt(point) : axes.XAt(GetX(series, point), point), GetX, (series, point, place) =>
        {
            System.Numerics.Vector2 position = axes.ToPoint(place.Across, axes.ValueAt(place.Value));
            double radius = getRadius?.Invoke(series, point) ?? (ChartFormatCache.Resolve(group.Series[series], point).Marker?.Size ?? DefaultMarkerSize) / 2;
            return double.IsNaN(radius) ? null : new PointLabelAnchor(new ChartPlace(position.X, position.Y), radius, axes.IsBeyond(place.Value) || (xValues is not null && axes.IsXBeyond(place.X)));
        });
        locator.Shapes = (series, point) => locator.GetAnchor(series, point) is PointLabelAnchor anchor
            ? ChartPointShape.Around(anchor.Point, getSize?.Invoke(series, point) ?? (ChartFormatCache.Resolve(group.Series[series], point).Marker?.Size ?? 0) / 2.0, anchor.IsBeyondAxis)
            : null;
        return locator;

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
        double total = BarStacking.GetTotal([.. group.Series.Select(static series => series.Values)], point);
        return total > 0 ? 1 / total : 0;
    }
}
