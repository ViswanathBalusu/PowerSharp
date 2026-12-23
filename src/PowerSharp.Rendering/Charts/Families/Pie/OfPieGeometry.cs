// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using PowerSharp.Charts;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Charts;

/// <summary>What a pie with a second plot declares.</summary>
/// <param name="IsBar">Whether the second plot is a bar.</param>
/// <param name="Split">What decides which points go to it.</param>
/// <param name="Position">The limit of the split, or <see langword="null"/>.</param>
/// <param name="Points">The points of a custom split.</param>
/// <param name="Size">The size of the second plot in percent of the first.</param>
/// <param name="GapWidth">The space between the plots in percent of the radius of the first.</param>
/// <param name="SeriesLines">The format of the lines between them, or <see langword="null"/> for none.</param>
internal sealed record OfPieGroupOptions(bool IsBar, OfPieSplitType Split, double? Position, ImmutableArray<int> Points, int Size, int GapWidth, ChartElementStyle? SeriesLines);

/// <summary>A pie and its second plot (T17.12.03, spec 17 section 6.9.6), as measured in PowerPoint.</summary>
/// <param name="First">The slices of the pie; the one of the other plot is last and has the number of points as its point.</param>
/// <param name="Second">The slices of the second pie.</param>
/// <param name="Bars">The parts of the second bar.</param>
/// <param name="Lines">The two lines between the plots, or <see langword="null"/>.</param>
internal sealed record OfPieGeometry(ImmutableArray<PieSlice> First, ImmutableArray<PieSlice> Second, ImmutableArray<(int Point, ChartRect Bounds)> Bars, Path? Lines)
{
    /// <summary>Finds the points of the second plot.</summary>
    /// <param name="values">The values of all points; NaN is a blank.</param>
    /// <param name="options">What the group declares.</param>
    internal static bool[] Split(ReadOnlyMemory<double> values, OfPieGroupOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        int count = values.Length;
        bool[] isSecond = new bool[count];
        switch (options.Split)
        {
            case OfPieSplitType.Custom:
                foreach (int point in options.Points)
                {
                    if (point >= 0 && point < count)
                    {
                        isSecond[point] = true;
                    }
                }

                if (options.Points.IsEmpty)
                {
                    Array.Fill(isSecond, true, 0, Math.Min((count / 3) + 1, count));
                }

                break;
            case OfPieSplitType.Percent:
                double total = PieGeometry.GetTotal(PieGeometry.GetWeights(values));
                SplitBelow(total * (options.Position ?? 10) / 100);
                break;
            case OfPieSplitType.Value:
                SplitBelow(options.Position ?? 0);
                break;
            case OfPieSplitType.Position:
                int last = (int)Math.Clamp(options.Position ?? 3, 0, count);
                Array.Fill(isSecond, true, count - last, last);
                break;
            default:
                int third = (count + 2) / 3;
                Array.Fill(isSecond, true, count - third, third);
                break;
        }

        return isSecond;

        void SplitBelow(double limit)
        {
            for (int i = 0; i < count; i++)
            {
                isSecond[i] = Math.Abs(values.Span[i]) < limit;
            }
        }
    }

    /// <summary>Lays out both plots.</summary>
    /// <param name="values">The values of all points.</param>
    /// <param name="options">What the group declares.</param>
    /// <param name="explosion">What the series says about its explosion.</param>
    /// <param name="plot">The plot area.</param>
    /// <param name="area">The chart.</param>
    internal static OfPieGeometry? Create(ReadOnlyMemory<double> values, OfPieGroupOptions options, PieSeriesOptions explosion, ChartRect plot, ChartRect area)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(explosion);
        bool[] isSecond = Split(values, options);
        List<(int Point, double Weight)> all = PieGeometry.GetWeights(values);
        List<(int Point, double Weight)> second = [.. all.Where(item => isSecond[item.Point])];
        double total = PieGeometry.GetTotal(all);
        double secondTotal = PieGeometry.GetTotal(second);
        if (!(total > 0) || plot.IsEmpty)
        {
            return null;
        }

        // The slice of the second plot points to it.
        double half = Math.PI * secondTotal / total;
        (double radius, double secondRadius, double gap) = GetSizes(options, plot);
        double left = plot.CenterX - (((2 * radius) + gap + (options.IsBar ? secondRadius : 2 * secondRadius)) / 2);
        var firstCircle = new PieSlice(0, left + radius, plot.CenterY, 0, PieGeometry.Shrink(radius, explosion.Explosion), half, Math.Tau);
        List<PieSlice> first = PieGeometry.Divide([.. all.Where(item => !isSecond[item.Point])], total, firstCircle);
        if (!(secondTotal > 0))
        {
            return new OfPieGeometry([.. first.Select(Explode)], [], [], null);
        }

        PieSlice other = Explode(firstCircle with { Point = values.Length, Start = -half, Sweep = 2 * half });
        first = [.. first.Select(Explode), other];
        if (options.IsBar)
        {
            var bar = new ChartRect(left + (2 * radius) + gap, plot.CenterY - secondRadius, secondRadius, 2 * secondRadius);
            return new OfPieGeometry([.. first], [], GetBars(second, secondTotal, bar), options.SeriesLines is null ? null : GetBarLines(other, bar));
        }

        // Both pies start at the same angle, but a second pie that has every point starts at the right.
        double start = first.Count == 1 ? 0 : half;
        var secondCircle = new PieSlice(0, left + (2 * radius) + gap + secondRadius, plot.CenterY, 0, PieGeometry.Shrink(secondRadius, explosion.Explosion), start, Math.Tau);
        ImmutableArray<PieSlice> slices = [.. PieGeometry.Divide(second, secondTotal, secondCircle).Select(Explode)];
        return new OfPieGeometry([.. first], slices, [], options.SeriesLines is null ? null : GetPieLines(firstCircle, other, secondCircle, slices));

        PieSlice Explode(PieSlice slice)
        {
            return PieGeometry.Explode(slice, explosion.For(slice.Point), area);
        }
    }

    // The radius of the pie, that of the second pie or the width and half height of the bar, and the space between them.
    private static (double First, double Second, double Gap) GetSizes(OfPieGroupOptions options, ChartRect plot)
    {
        double size = Math.Clamp(options.Size, 5, 200) / 100.0;
        double gap = Math.Clamp(options.GapWidth, 0, 500) / 100.0;
        if (!options.IsBar)
        {
            double pie = Math.Min(Math.Min(plot.Height / 2, plot.Height / 2 / size), plot.Width / (2 + (2 * size) + gap));
            return (pie, size * pie, gap * pie);
        }

        double radius = Math.Min(plot.Height / 2, plot.Width / (2 + size + (gap / 2)));
        if (2 * size * radius > plot.Height)
        {
            // PowerPoint does not make such a bar smaller: it takes the full height, and the pie half of it.
            radius = plot.Height / 4;
            size = 2;
        }

        return (radius, size * radius, gap * radius / 2);
    }

    private static ImmutableArray<(int Point, ChartRect Bounds)> GetBars(List<(int Point, double Weight)> weights, double total, ChartRect bar)
    {
        ImmutableArray<(int, ChartRect)>.Builder bars = ImmutableArray.CreateBuilder<(int, ChartRect)>(weights.Count);
        double sum = 0;
        foreach ((int point, double weight) in weights)
        {
            double top = Math.Min(sum / total, 1);
            sum += weight;
            bars.Add((point, ChartRect.FromEdges(bar.X, bar.Y + (top * bar.Height), bar.Right, bar.Y + (Math.Min(sum / total, 1) * bar.Height))));
        }

        return bars.ToImmutable();
    }

    // The lines touch the pie, or start at the corners of its slice when that ends before.
    private static Path GetBarLines(PieSlice other, ChartRect bar)
    {
        double x = bar.X - other.CenterX;
        double y = other.CenterY - bar.Y;
        double angle = DeterministicMath.Atan2(y, x) + Acos(other.Radius / Math.Sqrt((x * x) + (y * y)));
        angle = Math.Min(other.Sweep / 2, angle);
        return new PathBuilder()
            .MoveTo(other.PointAt(-angle)).LineTo(new((float)bar.X, (float)bar.Y))
            .MoveTo(other.PointAt(angle)).LineTo(new((float)bar.X, (float)bar.Bottom))
            .ToPath();
    }

    private static Path GetPieLines(PieSlice first, PieSlice other, PieSlice second, ImmutableArray<PieSlice> slices)
    {
        double angle = Math.Min(other.Sweep / 2, Acos((first.Radius - second.Radius) / (second.CenterX - first.CenterX)));
        var path = new PathBuilder();
        foreach (int side in (ReadOnlySpan<int>)[-1, 1])
        {
            Vector2 from = other.PointAt(side * angle);
            _ = path.MoveTo(from).LineTo(GetTouch(from, side));
        }

        return path.ToPath();

        Vector2 GetTouch(Vector2 from, int side)
        {
            // Every exploded slice belongs to a circle of its own.
            foreach (PieSlice slice in slices)
            {
                double x = from.X - slice.CenterX;
                double y = from.Y - slice.CenterY;
                double touch = DeterministicMath.Atan2(y, x) - (side * Acos(slice.Radius / Math.Sqrt((x * x) + (y * y))));
                if (slice.Sweep > 0 && PieGeometry.Contains(slice, touch))
                {
                    return slice.PointAt(touch);
                }
            }

            PieSlice start = slices.First(static slice => slice.Sweep > 0);
            return start.PointAt(start.Start);
        }
    }

    private static double Acos(double value)
    {
        value = double.IsNaN(value) ? 1 : Math.Clamp(value, -1, 1);
        return DeterministicMath.Atan2(Math.Sqrt(1 - (value * value)), value);
    }
}
