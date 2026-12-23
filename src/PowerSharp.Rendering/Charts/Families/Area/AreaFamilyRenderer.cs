// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using PowerSharp.Charts;
using PowerSharp.Graphics.Paths;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Charts;

/// <summary>The areas of a group with their drop lines.</summary>
internal sealed record PlottedAreas(ImmutableArray<(PlottedSeries Series, Path Outline)> Areas, LineDecorations DropLines);

/// <summary>Draws area charts (T17.11.04, RR-CHR-060, RR-CHR-061): a closed shape for each series, whose outline runs along its base too.</summary>
internal sealed class AreaFamilyRenderer : ChartFamilyRenderer
{
    /// <inheritdoc/>
    public override bool IsAvailable => true;

    /// <inheritdoc/>
    public override object? TakeGroup(ChartGroup group)
    {
        return group is AreaChartGroup areas ? LineGroupOptions.Take(areas.DropLines) : null;
    }

    /// <inheritdoc/>
    public override object? Layout(ChartFamilyContext context)
    {
        if (Arrange(context) is not var (axes, options, ends))
        {
            return null;
        }

        ImmutableArray<PlottedSeries> series = context.Group.Series;
        return new PlottedAreas([.. series.Select((item, i) => (item, GetOutline(axes, ends[i])))], LineDecorations.Create(options, axes, ends));
    }

    /// <inheritdoc/>
    public override ChartPointLocator? Locate(ChartFamilyContext context)
    {
        return Arrange(context) is not var (axes, _, ends) ? null
            : new AxisPointLocator(context.Group, axes, ends, (_, point) => axes.CategoryAt(point), (_, point) => axes.GetX(point), (series, point, place) =>
            {
                double top = axes.ValueAt(place.Value);
                return new FixedLabelAnchor(new ChartPlace(place.Across, (top + axes.StartAt(ends[series][point].Start)) / 2), new ChartPlace(place.Across, top), axes.IsBeyond(place.Value));
            })
            {
                Shapes = (series, point) => point < ends[series].Length && !double.IsNaN(context.Group.Series[series].Values.Span[point]) ? GetShape(axes, point, ends[series][point]) : null,
            };
    }

    /// <inheritdoc/>
    public override void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(group);
        if (step != ChartDrawStep.Series || geometry is not PlottedAreas areas)
        {
            return;
        }

        scene.DrawShapes(shapes =>
        {
            foreach ((PlottedSeries series, Path outline) in areas.Areas)
            {
                shapes.CancellationToken.ThrowIfCancellationRequested();
                shapes.Paint(outline, series.Style);
            }
        });
        areas.DropLines.Draw(scene, (LineGroupOptions)group.Options!);
    }

    // The line from the area below, or from the axis, up to the point.
    private static ChartPointShape? GetShape(GroupAxes axes, int point, (double Start, double End) values)
    {
        (double x, double top, double foot) = (axes.CategoryAt(point), axes.ValueAt(values.End), axes.StartAt(values.Start));
        return double.IsNaN(x) || double.IsNaN(top) ? null : new ChartPointShape(new ChartRect(x, Math.Min(top, foot), 0, Math.Abs(top - foot)), null, axes.IsBeyond(values.End));
    }

    private static (GroupAxes Axes, LineGroupOptions Options, (double Start, double End)[][] Ends)? Arrange(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Group.Options is not LineGroupOptions options || GroupAxes.Create(context) is not { } axes)
        {
            return null;
        }

        ImmutableArray<PlottedSeries> series = context.Group.Series;
        (double Start, double End)[][] ends = BarStacking.Stack([.. series.Select(static item => item.Values)], context.Group.Stacking, axes.Base, bySign: false, blanksAreZero: true);
        if (context.Group.Stacking != AxisStacking.None && ends.Length > 0)
        {
            // Also the lowest area of a stack stands on the axis, not on 0; bars do not.
            ends[0] = [.. ends[0].Select(item => (axes.Base, item.End))];
        }

        return (axes, options, ends);
    }

    // Blanks divide the area into parts; a part of one point has no width and is left out.
    private static Path GetOutline(GroupAxes axes, (double Start, double End)[] ends)
    {
        var path = new PathBuilder();
        var tops = new List<Vector2>();
        var bases = new List<Vector2>();
        int[]? order = axes.GetOrder(ends.Length);
        for (int i = 0; i < ends.Length; i++)
        {
            int point = order is null ? i : order[i];
            Vector2 top = axes.ToPoint(axes.CategoryAt(point), axes.ValueAt(ends[point].End));
            if (float.IsNaN(top.X) || float.IsNaN(top.Y))
            {
                Close();
                continue;
            }

            tops.Add(top);
            bases.Add(axes.ToPoint(axes.CategoryAt(point), axes.StartAt(ends[point].Start)));
        }

        Close();
        return path.ToPath();

        void Close()
        {
            if (tops.Count > 1)
            {
                _ = path.MoveTo(tops[0]);
                foreach (Vector2 top in tops.Skip(1))
                {
                    _ = path.LineTo(top);
                }

                for (int i = bases.Count - 1; i >= 0; i--)
                {
                    _ = path.LineTo(bases[i]);
                }

                _ = path.Close();
            }

            tops.Clear();
            bases.Clear();
        }
    }
}
