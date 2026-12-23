// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Charts;

/// <summary>What the 3D families with axes share (S17.15, RR-CHR-154): they compute their places as flat charts do, on the front of the box.</summary>
internal abstract class SpaceFamilyRenderer : ChartFamilyRenderer
{
    /// <inheritdoc/>
    public override bool IsAvailable => true;

    /// <inheritdoc/>
    public override bool ClipsItself => true;

    /// <inheritdoc/>
    public override ChartPlotShape PlotShape => ChartPlotShape.Space;

    /// <summary>Gets whether the rows of a chart are in reverse order.</summary>
    internal static bool AreRowsReversed(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Input.FindAxis(AxisRole.Series)?.Options.IsReversed ?? false;
    }

    /// <summary>Gets the ends of the row of a series along the depth.</summary>
    internal static (double Front, double Back) GetRow(ChartFamilyContext context, ChartSpace space, ThreeDGroupOptions options, int series)
    {
        ArgumentNullException.ThrowIfNull(space);
        ArgumentNullException.ThrowIfNull(options);
        double half = SpaceRows.GetDepth(space) / (1 + (Math.Clamp(options.GapDepth, 0, 500) / 100.0)) / 2;
        double middle = space.Rows > 1 ? SpaceRows.GetMiddle(space, series, AreRowsReversed(context)) : space.Box.Depth / 2;
        return (middle - half, middle + half);
    }

    /// <summary>Gets a locator whose labels have places that nothing changes, for groups without trendlines and error bars.</summary>
    internal static ChartPointLocator Locate(PlottedGroup group, Func<int, int, DataLabelAnchor?> getAnchor)
    {
        return new SpaceLocator(group, getAnchor);
    }

    // Trendlines and error bars belong to flat charts only.
    private sealed class SpaceLocator(PlottedGroup group, Func<int, int, DataLabelAnchor?> getAnchor) : ChartPointLocator
    {
        internal override DataLabelAnchor? GetAnchor(int series, int point)
        {
            ReadOnlySpan<double> values = group.Series[series].Values.Span;
            return point >= 0 && point < values.Length && !double.IsNaN(values[point]) ? getAnchor(series, point) : null;
        }
    }
}

/// <summary>Lines and areas of a 3D group in the space of the chart.</summary>
internal sealed record PlottedSheets(ChartSpace Space, IReadOnlyList<(double Start, double End)[]> Ends, GroupAxes Axes, ImmutableArray<(double Front, double Back)> Rows)
{
    /// <summary>Lays out the points of a group.</summary>
    internal static PlottedSheets? Create(ChartFamilyContext context, bool isArea)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Layout.Space is not { } space || context.Group.Options is not ThreeDGroupOptions options || GroupAxes.Create(space.Flatten(context)) is not { } axes)
        {
            return null;
        }

        ImmutableArray<PlottedSeries> series = context.Group.Series;
        bool isStacked = context.Group.Stacking != AxisStacking.None;
        (double Start, double End)[][] ends = BarStacking.Stack([.. series.Select(static item => item.Values)], context.Group.Stacking, axes.Base, bySign: false, blanksAreZero: true);
        if (isArea && isStacked && ends.Length > 0)
        {
            ends[0] = [.. ends[0].Select(item => (axes.Base, item.End))];
        }

        return new PlottedSheets(space, ends, axes, [.. series.Select((_, i) => SpaceFamilyRenderer.GetRow(context, space, options, i))]);
    }

    /// <summary>Gets the points of a series on the front of the box, in parts between its blanks.</summary>
    internal IEnumerable<List<SheetPoint>> GetParts(int series)
    {
        (double Start, double End)[] ends = Ends[series];
        int[]? order = Axes.GetOrder(ends.Length);
        var part = new List<SheetPoint>();
        for (int i = 0; i < ends.Length; i++)
        {
            int point = order is null ? i : order[i];
            double x = Axes.CategoryAt(point);
            double top = Axes.ValueAt(ends[point].End);
            if (double.IsNaN(x) || double.IsNaN(top))
            {
                if (part.Count > 1)
                {
                    yield return part;
                }

                part = [];
                continue;
            }

            part.Add(new SheetPoint(point, x, Space.Box.Height - top, Space.Box.Height - Axes.StartAt(ends[point].Start)));
        }

        if (part.Count > 1)
        {
            yield return part;
        }
    }

    /// <summary>Gets the pieces of a line that are inside of the box, which PowerPoint cuts.</summary>
    internal static IEnumerable<(SheetPoint From, SheetPoint To)> Cut(SheetPoint from, SheetPoint to, double height)
    {
        double start = 0;
        double end = 1;
        double rise = to.Top - from.Top;
        if (rise == 0)
        {
            if (from.Top < 0 || from.Top > height)
            {
                yield break;
            }
        }
        else
        {
            (double a, double b) = (-from.Top / rise, (height - from.Top) / rise);
            (start, end) = (Math.Max(0, Math.Min(a, b)), Math.Min(1, Math.Max(a, b)));
        }

        if (start < end)
        {
            yield return (At(start), At(end));
        }

        SheetPoint At(double share)
        {
            return share <= 0 ? from : share >= 1 ? to : new SheetPoint(from.Point, from.X + ((to.X - from.X) * share), Math.Clamp(from.Top + (rise * share), 0, height), from.Bottom + ((to.Bottom - from.Bottom) * share));
        }
    }
}

/// <summary>A point of a line or an area: its category, its value and the value where the area below it starts, on the front of the box.</summary>
internal readonly record struct SheetPoint(int Point, double X, double Top, double Bottom);
