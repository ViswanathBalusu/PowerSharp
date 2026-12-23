// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Charts;

/// <summary>Finds the size of a 3D chart and fits it into its plot area (T17.14.05, RR-CHR-150, RR-CHR-156).</summary>
internal static class ThreeDSceneFitter
{
    /// <summary>Gets the size of the box, whose axis of categories has the length 1. The rules were measured in PowerPoint.</summary>
    /// <param name="group">The group.</param>
    /// <param name="space">The declared sizes.</param>
    /// <param name="categories">The number of slots on the axis of the categories.</param>
    /// <param name="isBetween">Whether the axis of the values crosses between two categories.</param>
    /// <param name="plot">The inner plot area.</param>
    internal static SceneBox GetBox(PlottedGroup group, ChartSpaceInput space, int categories, bool isBetween, ChartRect plot)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(space);
        ThreeDGroupOptions options = group.Options as ThreeDGroupOptions ?? new ThreeDGroupOptions();
        bool isSurface = group.Kind is ChartGroupKind.Surface or ChartGroupKind.Surface3D;
        double slots = Math.Max(1, categories);
        double used = isBetween || isSurface ? slots : Math.Max(1, slots - 1);
        double series = Math.Max(1, group.Series.Length);
        double depth;
        double height = 1;
        if (group.Kind == ChartGroupKind.Bar3D && !options.HasRows)
        {
            double bars = group.Stacking == AxisStacking.None ? series : 1;
            depth = (1 + (options.GapDepth / 100.0)) / (bars + (options.GapWidth / 100.0)) / slots;
        }
        else if (options.HasRows)
        {
            depth = series / slots;
            height = Math.Max(1, Math.Floor((used + series) / 2)) / slots;
        }
        else
        {
            depth = 1 / slots;
            height = used / slots;
        }

        double share = space.HeightPercent / 100 ?? (options.IsHorizontal ? plot.Width / plot.Height : plot.Height / plot.Width);
        height = Math.Clamp(height * share, 1e-6, 1e6);
        depth = Math.Clamp(depth * space.DepthPercent / 100, 1e-6, 1e6);
        return options.IsHorizontal ? new SceneBox(height, 1, depth) : new SceneBox(1, height, depth);
    }

    /// <summary>Fits the scene of a chart into its inner plot area.</summary>
    /// <param name="input">The chart.</param>
    /// <param name="axes">The axes with their scales.</param>
    /// <param name="plot">The inner plot area.</param>
    /// <returns>The scene without the lines of its axes, or <see langword="null"/> for a chart that is flat or has no place.</returns>
    internal static ChartSpace? Fit(ChartRenderInput input, AxisSet axes, ChartRect plot)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(axes);
        if (input.Space is not { } space || plot.IsEmpty || input.Groups.FirstOrDefault(static group => group.Renderer?.PlotShape == ChartPlotShape.Space && group.Series.Length > 0) is not { } group)
        {
            return null;
        }

        ResolvedAxis category = axes.PrimaryCategory;
        ChartAxisInput? values = input.FindAxis(AxisRole.PrimaryValue) ?? input.FindAxis(AxisRole.PrimaryCategory);
        int slots = category.Scale is { BaseTimeUnit: not null } dates ? DateAxisScaler.SlotCount(dates, new DateSerialCalendar(input.Date1904)) : category.Count;
        SceneBox box = GetBox(group, space, slots, (values?.CrossBetween ?? CrossBetween.Between) == CrossBetween.Between, plot);
        double unit = Math.Min(box.Width, box.Height) / 100;
        bool isLying = group.Options is ThreeDGroupOptions { IsHorizontal: true };
        (double Floor, double Side, double Back) thickness = (Of(isLying ? space.SideWall : space.Floor), Of(isLying ? space.Floor : space.SideWall), Of(space.BackWall));
        var draft = new ChartSpace(box, ChartProjection.Fit(space.View, [new ScenePoint(0, 0, 0)], plot), group.Options is ThreeDGroupOptions { HasRows: false } ? 1 : group.Series.Length)
        {
            HasRowsAtEnds = group.Kind is ChartGroupKind.Surface or ChartGroupKind.Surface3D,
            IsHorizontal = isLying,
            Thickness = thickness,
        };
        return draft with { Projection = ChartProjection.Fit(space.View, GetPoints(draft), plot) };

        // A wall that is not seen still needs its room.
        double Of(ChartWallInput wall)
        {
            return wall.Thickness * unit;
        }
    }

    /// <summary>Gets what has to be inside of the plot area: the box and its walls.</summary>
    internal static ScenePoint[] GetPoints(ChartSpace space)
    {
        ArgumentNullException.ThrowIfNull(space);
        var points = new List<ScenePoint>(new SceneCell(0, space.Box.Width, 0, space.Box.Height, 0, space.Box.Depth).GetCorners());
        foreach (SceneCell wall in WallsAndFloor.GetCells(space))
        {
            points.AddRange(wall.GetCorners());
        }

        return [.. points];
    }
}
