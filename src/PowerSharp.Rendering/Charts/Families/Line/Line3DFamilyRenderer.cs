// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>Draws 3D line charts: ribbons as deep as their rows (T17.15.02, RR-CHR-154).</summary>
internal sealed class Line3DFamilyRenderer : SpaceFamilyRenderer
{
    /// <inheritdoc/>
    public override object? TakeGroup(ChartGroup group)
    {
        return group is LineChartGroup lines ? new ThreeDGroupOptions(GapDepth: lines.Is3D ? lines.GapDepth : 150, HasRows: lines.Grouping == LineGrouping.Standard) : null;
    }

    /// <inheritdoc/>
    public override object? Layout(ChartFamilyContext context)
    {
        return PlottedSheets.Create(context, isArea: false);
    }

    /// <inheritdoc/>
    public override ChartPointLocator? Locate(ChartFamilyContext context)
    {
        return PlottedSheets.Create(context, isArea: false) is not { } lines ? null : Locate(context.Group, (series, point) =>
        {
            (double front, double back) = lines.Rows[series];
            (double x, double y) = (lines.Axes.CategoryAt(point), lines.Axes.ValueAt(lines.Ends[series][point].End));
            return double.IsNaN(x) || double.IsNaN(y) ? null : new PointLabelAnchor(lines.Space.Projection.Project(lines.Space.Raise(x, y, (front + back) / 2)), 0, lines.Axes.IsBeyond(lines.Ends[series][point].End));
        });
    }

    /// <inheritdoc/>
    public override void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(group);
        if (step != ChartDrawStep.Series || geometry is not PlottedSheets lines)
        {
            return;
        }

        ChartSpace space = lines.Space;
        var pieces = new List<(int Series, int Point, SheetPoint From, SheetPoint To, SceneCell Cell)>();
        for (int i = 0; i < group.Series.Length; i++)
        {
            (double front, double back) = lines.Rows[i];
            foreach (List<SheetPoint> part in lines.GetParts(i))
            {
                for (int k = 0; k + 1 < part.Count; k++)
                {
                    foreach ((SheetPoint from, SheetPoint to) in PlottedSheets.Cut(part[k], part[k + 1], space.Box.Height))
                    {
                        // A piece of a line has the format of the point where it ends.
                        pieces.Add((i, part[k + 1].Point, from, to, new SceneCell(Math.Min(from.X, to.X), Math.Max(from.X, to.X), 0, space.Box.Height, front, back)));
                    }
                }
            }
        }

        var shading = new FaceShading(space.Projection, SceneLightKind.Solids, scene.Parameters.Geometry);
        scene.DrawShapes(shapes =>
        {
            var painter = new SolidPainter(shapes, space.Projection, shading);
            foreach (int index in FaceOrdering.GetOrder([.. pieces.Select(static piece => piece.Cell)], space.Projection))
            {
                shapes.CancellationToken.ThrowIfCancellationRequested();
                (int series, int point, SheetPoint from, SheetPoint to, SceneCell cell) = pieces[index];
                ChartElementStyle style = shapes.Formats.Get(group.Series[series], point).Style;
                painter.DrawSheet([new(from.X, from.Top, cell.Z1), new(to.X, to.Top, cell.Z1), new(to.X, to.Top, cell.Z2), new(from.X, from.Top, cell.Z2)], style);
            }
        });
    }
}
