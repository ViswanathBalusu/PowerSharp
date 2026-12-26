// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paths;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Charts;

/// <summary>What the bars of a group share.</summary>
/// <param name="IsHorizontal">Whether the bars run from left to right.</param>
/// <param name="GapWidth">The space between two categories in percent of a bar.</param>
/// <param name="Overlap">How far the bars of a category overlap in percent of a bar.</param>
/// <param name="SeriesLines">The format of the series lines, or <see langword="null"/> for none.</param>
internal sealed record BarGroupOptions(bool IsHorizontal, int GapWidth, int Overlap, ChartElementStyle? SeriesLines)
{
    /// <summary>Gets the start and the end of each bar of the only series, or <see langword="null"/> when the bars start at the axis or on each other.</summary>
    internal (double Start, double End)[]? Ends { get; init; }

    /// <summary>Gets the lines from the end of each bar to the next one of a waterfall, or <see langword="null"/>.</summary>
    internal ChartElementStyle? Connectors { get; init; }

    /// <summary>Gets the bins that the bars of a histogram show, or <see langword="null"/> for other bars.</summary>
    internal HistogramBins? Bins { get; init; }
}

/// <summary>A bar.</summary>
/// <param name="Point">The point.</param>
/// <param name="Bounds">The rectangle.</param>
/// <param name="IsBelow">Whether the bar runs from the axis towards the smaller values.</param>
internal readonly record struct PlottedBar(int Point, ChartRect Bounds, bool IsBelow);

/// <summary>The bars of a series, and the lines between them.</summary>
internal sealed record PlottedBars(PlottedSeries Series, ImmutableArray<PlottedBar> Bars, Path? Lines)
{
    /// <summary>Gets a value indicating whether the bars run to the side.</summary>
    internal bool IsHorizontal { get; init; }

    /// <summary>Gets the length of one value unit in points, or 0.</summary>
    internal double UnitLength { get; init; }
}

/// <summary>Draws bar and column charts (S17.10, RR-CHR-020 to RR-CHR-024).</summary>
internal class BarFamilyRenderer : ChartFamilyRenderer
{
    // More bars than this go into several paths, between which the drawing can be cancelled.
    private const int MaxBarsPerPath = 4096;

    /// <inheritdoc/>
    public override bool IsAvailable => true;

    /// <inheritdoc/>
    public override object? TakeGroup(ChartGroup group)
    {
        return group is BarChartGroup bars
            ? new BarGroupOptions(
                bars.Direction == BarDirection.Bar,
                bars.GapWidth,
                bars.Overlap,
                bars is { SeriesLines: { } lines, Grouping: BarGrouping.Stacked or BarGrouping.PercentStacked } ? ChartDecorationFormat.Lines.With(ChartAutomaticFormat.Declared(lines.Format)) : null)
            : null;
    }

    /// <inheritdoc/>
    public override object? TakeSeries(ChartSeries series)
    {
        return BarSeriesOptions.Take(series);
    }

    /// <inheritdoc/>
    public override object? Layout(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        ImmutableArray<PlottedSeries> series = context.Group.Series;
        if (Arrange(context) is not var (axes, geometry, ends))
        {
            return null;
        }

        var options = (BarGroupOptions)context.Group.Options!;
        ImmutableArray<PlottedBars>.Builder result = ImmutableArray.CreateBuilder<PlottedBars>(series.Length);
        for (int i = 0; i < series.Length; i++)
        {
            double start = geometry.StartOf(i);
            ImmutableArray<PlottedBar>.Builder bars = ImmutableArray.CreateBuilder<PlottedBar>(ends[i].Length);
            for (int point = 0; point < ends[i].Length; point++)
            {
                (double from, double to) = ends[i][point];
                double near = axes.CategoryAt(point, start);
                double end = axes.ValueAt(to);
                if (from == to || double.IsNaN(near) || double.IsNaN(end))
                {
                    continue;
                }

                bars.Add(new PlottedBar(point, axes.ToRect(near, axes.CategoryAt(point, start + geometry.Width), axes.StartAt(from), end), to < from));
            }

            result.Add(new PlottedBars(series[i], bars.DrainToImmutable(), options.SeriesLines is null ? null : BarDecorations.GetSeriesLines(axes, ends[i], start, geometry.Width)) { IsHorizontal = axes.IsSwapped, UnitLength = axes.UnitLength });
        }

        return result.ToImmutable();
    }

    /// <inheritdoc/>
    public override ChartPointLocator? Locate(ChartFamilyContext context)
    {
        if (Arrange(context) is not var (axes, geometry, ends))
        {
            return null;
        }

        bool isStacked = context.Group.Stacking != AxisStacking.None;
        return new AxisPointLocator(context.Group, axes, ends, (series, point) => axes.CategoryAt(point, geometry.StartOf(series) + (geometry.Width / 2)), (_, point) => axes.GetX(point), (series, point, place) =>
        {
            double start = ends[series][point].Start;
            bool isBelow = place.Value < start;
            return new BarLabelAnchor(place.Across - (geometry.Width / 2), geometry.Width, axes.StartAt(start), axes.ValueAt(place.Value), isBelow ? -axes.Rise : axes.Rise, isBelow, axes.IsSwapped, !isStacked, axes.IsBeyond(place.Value));
        });
    }

    /// <inheritdoc/>
    public override void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(group);
        if (step != ChartDrawStep.Series || geometry is not ImmutableArray<PlottedBars> series)
        {
            return;
        }

        scene.DrawShapes(shapes =>
        {
            foreach (PlottedBars item in series)
            {
                Draw(shapes, item);
                if (item.Lines is { } lines)
                {
                    shapes.Paint(lines, ((BarGroupOptions)group.Options!).SeriesLines!);
                }
            }
        });
    }

    // Bars, labels and error bars all start with the same numbers.
    private static (GroupAxes Axes, BarGeometry Geometry, (double Start, double End)[][] Ends)? Arrange(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        ImmutableArray<PlottedSeries> series = context.Group.Series;
        if (series.IsEmpty || context.Group.Options is not BarGroupOptions options || GroupAxes.Create(context, options.IsHorizontal) is not { } axes)
        {
            return null;
        }

        double start = context.Group.Stacking != AxisStacking.None ? 0 : axes.Base;
        return (axes, new BarGeometry(axes.SlotLength, series.Length, options.GapWidth, options.Overlap), options.Ends is { } known ? [known] : BarStacking.Stack([.. series.Select(static item => item.Values)], context.Group.Stacking, start));
    }

    internal static void Draw(ChartScene scene, PlottedBars item)
    {
        var path = new PathBuilder();
        ChartElementStyle? style = null;
        int count = 0;
        foreach (PlottedBar bar in item.Bars)
        {
            ChartElementStyle own = scene.Formats.Get(item.Series, bar.Point).Style;
            if (bar.IsBelow && item.Series.Options is BarSeriesOptions options && options.Inverts(bar.Point))
            {
                own = BarDecorations.Invert(own, item.Series, bar.Point);
            }

            if (own.Fill is PictureFill picture && (item.Series.Options as BarSeriesOptions)?.GetPictures(bar.Point) is { } pictures)
            {
                own = own with { Fill = ChartPictureFill.Get(scene, picture, pictures, bar.Bounds.Width, bar.Bounds.Height, item.IsHorizontal, pictures.StackUnit * item.UnitLength) };
            }

            // Bars with one plain format are one shape. A gradient, a picture and an effect belong to each bar.
            if (count == MaxBarsPerPath || !IsPlain(own) || !own.Equals(style))
            {
                Flush();
                style = own;
            }

            Add(path, bar.Bounds);
            count++;
        }

        Flush();

        void Flush()
        {
            if (count > 0)
            {
                scene.CancellationToken.ThrowIfCancellationRequested();
                scene.Paint(path.ToPath(), style!);
                _ = path.Clear();
                count = 0;
            }
        }
    }

    private static void Add(PathBuilder path, ChartRect bounds)
    {
        (float left, float top, float right, float bottom) = ((float)bounds.X, (float)bounds.Y, (float)bounds.Right, (float)bounds.Bottom);
        _ = path.MoveTo(new(left, top)).LineTo(new(right, top)).LineTo(new(right, bottom)).LineTo(new(left, bottom)).Close();
    }

    private static bool IsPlain(ChartElementStyle style)
    {
        return style is { Fill: null or NoFill or SolidFill, Line.Fill: null or NoFill or SolidFill, Effects: null or EffectList { IsEmpty: true } }
            or { Fill: null or NoFill or SolidFill, Line: null, Effects: null or EffectList { IsEmpty: true } };
    }
}
