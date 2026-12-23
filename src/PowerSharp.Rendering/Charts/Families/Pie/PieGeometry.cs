// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using PowerSharp.Charts;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Charts;

/// <summary>A slice of a pie, or a part of a ring. Angles are in radians and grow clockwise from the right.</summary>
/// <param name="Point">The point.</param>
/// <param name="CenterX">The center of the circle.</param>
/// <param name="CenterY">The center of the circle.</param>
/// <param name="Hole">The inner radius; 0 for a slice.</param>
/// <param name="Radius">The outer radius.</param>
/// <param name="Start">The angle of its first side.</param>
/// <param name="Sweep">The angle between its sides.</param>
internal readonly record struct PieSlice(int Point, double CenterX, double CenterY, double Hole, double Radius, double Start, double Sweep)
{
    internal double Middle => Start + (Sweep / 2);

    internal double End => Start + Sweep;

    /// <summary>Gets a point of the outer edge.</summary>
    internal Vector2 PointAt(double angle)
    {
        return PointAt(angle, Radius);
    }

    /// <summary>Gets a point at a distance from the center.</summary>
    internal Vector2 PointAt(double angle, double radius)
    {
        (double sin, double cos) = DeterministicMath.SinCos(angle);
        return new Vector2((float)(CenterX + (radius * cos)), (float)(CenterY + (radius * sin)));
    }
}

/// <summary>What a pie series says about its explosion in percent of the radius.</summary>
/// <param name="Explosion">The value of the series.</param>
/// <param name="Points">The values of points, which replace that of the series.</param>
internal sealed record PieSeriesOptions(int Explosion, ImmutableSortedDictionary<int, int> Points)
{
    internal static PieSeriesOptions None { get; } = new(0, ImmutableSortedDictionary<int, int>.Empty);

    internal static PieSeriesOptions Take(ChartSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        return new PieSeriesOptions(series.Explosion, series.PointFormats.Where(static point => point.Explosion is not null).ToImmutableSortedDictionary(static point => point.Index, static point => point.Explosion!.Value));
    }

    internal static PieSeriesOptions Of(PlottedSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        return series.Options as PieSeriesOptions ?? None;
    }

    internal int For(int point)
    {
        return Points.TryGetValue(point, out int own) ? own : Explosion;
    }
}

/// <summary>The angles, radii and explosion of pies (T17.12.01, spec 17 section 6.9.4), as measured in PowerPoint.</summary>
internal static class PieGeometry
{
    /// <summary>Gets the size of every point: values count without their sign, and blanks are left out.</summary>
    internal static List<(int Point, double Weight)> GetWeights(ReadOnlyMemory<double> values)
    {
        var weights = new List<(int, double)>(values.Length);
        for (int i = 0; i < values.Length; i++)
        {
            double value = Math.Abs(values.Span[i]);
            if (!double.IsNaN(value))
            {
                weights.Add((i, Math.Min(value, DataRange.MaxMagnitude)));
            }
        }

        return weights;
    }

    /// <summary>Gets the sum of sizes.</summary>
    internal static double GetTotal(IEnumerable<(int Point, double Weight)> weights)
    {
        return weights.Aggregate(0.0, static (sum, item) => Math.Min(sum + item.Weight, DataRange.MaxMagnitude));
    }

    /// <summary>Gets the radius that leaves the series explosion its space: the slices that move outwards end where the pie would.</summary>
    internal static double Shrink(double radius, int explosion)
    {
        return radius / (1 + (Math.Max(0, explosion) / 100.0));
    }

    /// <summary>Divides a circle or a ring.</summary>
    /// <param name="weights">The size of every point.</param>
    /// <param name="total">The size of the full circle.</param>
    /// <param name="circle">The circle: its center, its radii and the angle at which the first slice starts.</param>
    internal static List<PieSlice> Divide(IReadOnlyCollection<(int Point, double Weight)> weights, double total, PieSlice circle)
    {
        ArgumentNullException.ThrowIfNull(weights);
        var slices = new List<PieSlice>(weights.Count);
        if (!(circle.Radius > 0))
        {
            return slices;
        }

        // Without any size, all slices are lines at the first angle.
        total = total > 0 ? total : 1;
        double sum = 0;
        foreach ((int point, double weight) in weights)
        {
            double start = Math.Min(sum / total, 1);
            sum += weight;
            double end = Math.Min(sum / total, 1);
            slices.Add(circle with { Point = point, Start = circle.Start + (start * Math.Tau), Sweep = (end - start) * Math.Tau });
        }

        return slices;
    }

    /// <summary>Moves a slice away from the center. It stays in the chart: PowerPoint lessens the explosion by whole percents until it does.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="explosion">The distance in percent of the radius.</param>
    /// <param name="area">The chart.</param>
    internal static PieSlice Explode(PieSlice slice, int explosion, ChartRect area)
    {
        if (explosion <= 0)
        {
            return slice;
        }

        (double sin, double cos) = DeterministicMath.SinCos(slice.Middle);
        ChartRect bounds = GetBounds(slice);
        double most = Math.Min(
            GetReach(cos, area.X - bounds.X, area.Right - bounds.Right),
            GetReach(sin, area.Y - bounds.Y, area.Bottom - bounds.Bottom));
        double percent = most * 100 / slice.Radius >= explosion ? explosion : Math.Max(0, Math.Floor(most * 100 / slice.Radius));
        double distance = slice.Radius * percent / 100;
        return slice with { CenterX = slice.CenterX + (distance * cos), CenterY = slice.CenterY + (distance * sin) };
    }

    /// <summary>Makes the outline of a slice.</summary>
    internal static Path ToPath(PieSlice slice)
    {
        var center = new Vector2((float)slice.CenterX, (float)slice.CenterY);
        var outer = new Vector2((float)slice.Radius);
        var path = new PathBuilder();
        if (slice.Hole > 0)
        {
            return path
                .MoveTo(slice.PointAt(slice.Start))
                .ArcTo(center, outer, 0, (float)slice.Start, (float)slice.Sweep)
                .LineTo(slice.PointAt(slice.End, slice.Hole))
                .ArcTo(center, new Vector2((float)slice.Hole), 0, (float)slice.End, (float)-slice.Sweep)
                .Close().ToPath();
        }

        return path
            .MoveTo(center)
            .LineTo(slice.PointAt(slice.Start))
            .ArcTo(center, outer, 0, (float)slice.Start, (float)slice.Sweep)
            .Close().ToPath();
    }

    /// <summary>Draws slices, each with the format of its point.</summary>
    internal static void Draw(ChartScene scene, PlottedSeries series, IEnumerable<PieSlice> slices)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(slices);
        foreach (PieSlice slice in slices)
        {
            scene.CancellationToken.ThrowIfCancellationRequested();
            scene.Paint(ToPath(slice), scene.Formats.Get(series, slice.Point).Style);
        }
    }

    /// <summary>Gets a value indicating whether a direction is inside a slice.</summary>
    internal static bool Contains(PieSlice slice, double angle)
    {
        double turns = (angle - slice.Start) / Math.Tau;
        return (turns - Math.Floor(turns)) * Math.Tau <= slice.Sweep;
    }

    /// <summary>Gets the box around a slice.</summary>
    internal static ChartRect GetBounds(PieSlice slice)
    {
        Vector2 first = slice.PointAt(slice.Start);
        Vector2 last = slice.PointAt(slice.End);
        double left = Math.Min(first.X, last.X);
        double top = Math.Min(first.Y, last.Y);
        double right = Math.Max(first.X, last.X);
        double bottom = Math.Max(first.Y, last.Y);
        if (slice.Hole > 0)
        {
            Vector2 a = slice.PointAt(slice.Start, slice.Hole);
            Vector2 b = slice.PointAt(slice.End, slice.Hole);
            (left, top) = (Math.Min(left, Math.Min(a.X, b.X)), Math.Min(top, Math.Min(a.Y, b.Y)));
            (right, bottom) = (Math.Max(right, Math.Max(a.X, b.X)), Math.Max(bottom, Math.Max(a.Y, b.Y)));
        }
        else
        {
            (left, top) = (Math.Min(left, slice.CenterX), Math.Min(top, slice.CenterY));
            (right, bottom) = (Math.Max(right, slice.CenterX), Math.Max(bottom, slice.CenterY));
        }

        right = Contains(slice, 0) ? slice.CenterX + slice.Radius : right;
        bottom = Contains(slice, Math.PI / 2) ? slice.CenterY + slice.Radius : bottom;
        left = Contains(slice, Math.PI) ? slice.CenterX - slice.Radius : left;
        top = Contains(slice, Math.PI * 1.5) ? slice.CenterY - slice.Radius : top;
        return ChartRect.FromEdges(left, top, right, bottom);
    }

    // How far something can move until it has moved by the space at that side.
    private static double GetReach(double direction, double before, double after)
    {
        const double Still = 1e-9;
        return direction > Still ? after / direction : direction < -Still ? before / direction : double.PositiveInfinity;
    }
}
