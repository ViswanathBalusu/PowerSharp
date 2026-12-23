// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Charts;

/// <summary>A bar in space.</summary>
internal readonly record struct PlottedSolidBar(int Series, int Point, BarBody Body, BarShape Shape, bool IsBelow);

/// <summary>The bars of a group from the back to the front.</summary>
internal sealed record PlottedSolidBars(ChartSpace Space, ImmutableArray<PlottedSolidBar> Bars, double UnitLength);

/// <summary>Draws 3D bar and column charts (T17.15.01, RR-CHR-151, RR-CHR-154).</summary>
internal sealed class Bar3DFamilyRenderer : SpaceFamilyRenderer
{
    /// <inheritdoc/>
    public override object? TakeGroup(ChartGroup group)
    {
        return group is BarChartGroup bars
            ? new ThreeDGroupOptions(bars.Direction == BarDirection.Bar, Math.Clamp(bars.GapWidth, 0, 500), bars.Is3D ? Math.Clamp(bars.GapDepth, 0, 500) : 150, bars.Grouping == BarGrouping.Standard, bars.Is3D ? bars.Shape : BarShape.Box)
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
        return Arrange(context) is not var (space, bars, unit) ? null
            : new PlottedSolidBars(space, [.. FaceOrdering.GetOrder([.. bars.Select(static bar => bar.Body.Cell)], space.Projection).Select(i => bars[i])], unit);
    }

    /// <inheritdoc/>
    public override ChartPointLocator? Locate(ChartFamilyContext context)
    {
        if (Arrange(context) is not var (space, bars, _))
        {
            return null;
        }

        var places = bars.ToDictionary(static bar => (bar.Series, bar.Point));
        ChartPointLocator locator = Locate(context.Group, (series, point) =>
        {
            if (!places.TryGetValue((series, point), out PlottedSolidBar bar))
            {
                return null;
            }

            // Measured: the label is over the middle of the end, as far to the side as its front.
            SceneCell cell = bar.Body.Cell;
            double end = bar.Body.End;
            ScenePoint middle = cell.Middle;
            ChartPlace front = space.Projection.Project(bar.Body.IsHorizontal ? new ScenePoint(end, middle.Y, cell.Z1) : new ScenePoint(middle.X, end, cell.Z1));
            ChartPlace top = space.Projection.Project(bar.Body.IsHorizontal ? new ScenePoint(end, middle.Y, middle.Z) : new ScenePoint(middle.X, end, middle.Z));
            return new SpaceBarLabelAnchor(bar.Body.IsHorizontal ? top : top with { X = front.X }, bar.Body.IsHorizontal, bar.IsBelow);
        });
        Dictionary<(int, int), int>? order = null;
        locator.Shapes = (series, point) =>
        {
            if (!places.TryGetValue((series, point), out PlottedSolidBar bar))
            {
                return null;
            }

            order ??= FaceOrdering.GetOrder([.. bars.Select(static item => item.Body.Cell)], space.Projection).Select((index, rank) => (bars[index].Series, bars[index].Point, rank)).ToDictionary(static item => (item.Series, item.Point), static item => item.rank);
            SceneSolid solid = BarSolids.Create(bar.Shape, bar.Body, context.Parameters.Geometry.CylinderSegments);
            return ChartPointShape.OfCorners([.. solid.Faces.SelectMany(static face => face.Points).Select(corner => space.Projection.Project(corner).ToVector())]) with { DrawOrder = order[(series, point)] };
        };
        return locator;
    }

    /// <inheritdoc/>
    public override void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(group);
        if (step != ChartDrawStep.Series || geometry is not PlottedSolidBars bars)
        {
            return;
        }

        var shading = new FaceShading(bars.Space.Projection, SceneLightKind.Solids, scene.Parameters.Geometry);
        scene.DrawShapes(shapes =>
        {
            var painter = new SolidPainter(shapes, bars.Space.Projection, shading);
            foreach (PlottedSolidBar bar in bars.Bars)
            {
                shapes.CancellationToken.ThrowIfCancellationRequested();
                PlottedSeries series = group.Series[bar.Series];
                ChartElementStyle style = shapes.Formats.Get(series, bar.Point).Style;
                var options = series.Options as BarSeriesOptions;
                if (bar.IsBelow && options?.Inverts(bar.Point) == true)
                {
                    style = BarDecorations.Invert(style, series, bar.Point);
                }

                PictureOptions? pictures = options?.GetPictures(bar.Point);
                painter.Draw(BarSolids.Create(bar.Shape, bar.Body, shapes.Parameters.Geometry.CylinderSegments), style, pictures, (pictures?.StackUnit ?? 1) * bars.UnitLength);
            }
        });
    }

    private static (ChartSpace Space, List<PlottedSolidBar> Bars, double UnitLength)? Arrange(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        ImmutableArray<PlottedSeries> series = context.Group.Series;
        if (series.IsEmpty || context.Layout.Space is not { } space || context.Group.Options is not ThreeDGroupOptions options || GroupAxes.Create(space.Flatten(context), options.IsHorizontal) is not { } axes)
        {
            return null;
        }

        bool isStacked = context.Group.Stacking != AxisStacking.None;
        bool isSideBySide = !isStacked && !options.HasRows;
        var geometry = new BarGeometry(axes.SlotLength, isSideBySide ? series.Length : 1, options.GapWidth, 0);
        (double Start, double End)[][] ends = BarStacking.Stack([.. series.Select(static item => item.Values)], context.Group.Stacking, isStacked ? 0 : axes.Base);
        bool isSwapped = axes.IsSwapped;
        double length = isSwapped ? space.Box.Width : space.Box.Height;
        var bars = new List<PlottedSolidBar>();
        for (int i = 0; i < series.Length; i++)
        {
            (double front, double back) = GetRow(context, space, options, i);
            BarShape shape = (series[i].Options as BarSeriesOptions)?.Shape ?? options.Shape;
            double start = geometry.StartOf(isSideBySide ? i : 0);
            for (int point = 0; point < ends[i].Length; point++)
            {
                (double from, double to) = ends[i][point];
                double near = axes.CategoryAt(point, start);
                double far = axes.CategoryAt(point, start + geometry.Width);
                if (from == to || double.IsNaN(near) || double.IsNaN(axes.ValueAt(to)))
                {
                    continue;
                }

                (double foot, double end) = (ToLength(axes.StartAt(from)), ToLength(axes.ValueAt(to)));
                (double visibleStart, double visibleEnd) = (Math.Clamp(foot, 0, length), Math.Clamp(end, 0, length));
                if (visibleStart == visibleEnd)
                {
                    continue;
                }

                // A pointed stack is one cone, and the pointed shapes "to the maximum" end where the largest value is.
                double origin = isStacked ? ToLength(axes.StartAt(0)) : foot;
                double tip = shape is BarShape.ConeToMax or BarShape.PyramidToMax ? GetExtreme(i, to < from) : isStacked ? GetTotal(point, to < from) : to;
                double apex = double.IsNaN(axes.ValueAt(tip)) ? end : ToLength(axes.ValueAt(tip));
                (double across1, double across2) = isSwapped ? (space.Box.Height - Math.Max(near, far), space.Box.Height - Math.Min(near, far)) : (Math.Min(near, far), Math.Max(near, far));
                (double low, double high) = (Math.Min(visibleStart, visibleEnd), Math.Max(visibleStart, visibleEnd));
                SceneCell cell = isSwapped ? new SceneCell(low, high, across1, across2, front, back) : new SceneCell(across1, across2, low, high, front, back);
                bars.Add(new PlottedSolidBar(i, point, new BarBody(cell, isSwapped, visibleStart, visibleEnd, origin, apex), shape, to < from));
            }
        }

        return (space, bars, axes.UnitLength);

        double ToLength(double place)
        {
            return isSwapped ? place : space.Box.Height - place;
        }

        double GetTotal(int point, bool isBelow)
        {
            double total = 0;
            foreach ((double Start, double End)[] item in ends)
            {
                if (point < item.Length && !double.IsNaN(item[point].End))
                {
                    total = isBelow ? Math.Min(total, item[point].End) : Math.Max(total, item[point].End);
                }
            }

            return total;
        }

        double GetExtreme(int one, bool isBelow)
        {
            double most = double.NaN;
            for (int i = 0; i < ends.Length; i++)
            {
                if (!isStacked && i != one)
                {
                    continue;
                }

                foreach ((double from, double to) in ends[i])
                {
                    if (to < from == isBelow && !double.IsNaN(to))
                    {
                        most = double.IsNaN(most) ? to : isBelow ? Math.Min(most, to) : Math.Max(most, to);
                    }
                }
            }

            return most;
        }
    }
}

/// <summary>The end of a bar in space. Its label has one place.</summary>
/// <param name="End">The middle of the end.</param>
/// <param name="IsHorizontal">Whether the bar runs to the side.</param>
/// <param name="IsBelow">Whether it runs towards the smaller values.</param>
internal sealed record SpaceBarLabelAnchor(ChartPlace End, bool IsHorizontal, bool IsBelow) : DataLabelAnchor(false)
{
    /// <inheritdoc/>
    internal override ChartPlace GetMiddle(DataLabelPosition? position, double width, double height, double gap)
    {
        double away = IsBelow ? -1 : 1;
        return IsHorizontal ? End with { X = End.X + (away * (gap + (width / 2))) } : End with { Y = End.Y - (away * height / 2) };
    }

    /// <inheritdoc/>
    internal override ChartPlace GetLeaderStart(ChartRect box)
    {
        return End;
    }
}
