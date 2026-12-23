// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>Draws 3D line charts: ribbons as deep as their rows (T17.15.02, RR-CHR-154).</summary>
internal sealed class Line3DFamilyRenderer : SpaceFamilyRenderer
{
    // How many times longer than its half thickness the corner of a ribbon can be.
    private const double MaxMiter = 4;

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
        double half = space.Box.Width * scene.Parameters.Geometry.RibbonThicknessFraction / 2;
        var pieces = new List<(int Series, int Point, SheetPoint From, SheetPoint To, SceneSolid Solid, SceneCell Cell)>();
        for (int i = 0; i < group.Series.Length; i++)
        {
            (double front, double back) = lines.Rows[i];
            foreach (List<SheetPoint> part in lines.GetParts(i))
            {
                for (int k = 0; k + 1 < part.Count; k++)
                {
                    (double X, double Y) across = GetAcross(part[k], part[k + 1]);
                    (double X, double Y) atStart = k == 0 ? across : Join(GetAcross(part[k - 1], part[k]), across);
                    (double X, double Y) atEnd = k + 2 == part.Count ? across : Join(across, GetAcross(part[k + 1], part[k + 2]));
                    foreach ((SheetPoint from, SheetPoint to) in PlottedSheets.Cut(part[k], part[k + 1], space.Box.Height))
                    {
                        // A piece of a line has the format of the point where it ends.
                        bool isCutAtStart = from != part[k];
                        bool isCutAtEnd = to != part[k + 1];
                        SceneSolid solid = CreateRibbon(from, to, isCutAtStart ? across : atStart, isCutAtEnd ? across : atEnd, half, front, back, isCutAtStart || k == 0, isCutAtEnd || k + 2 == part.Count);
                        pieces.Add((i, part[k + 1].Point, from, to, solid, new SceneCell(Math.Min(from.X, to.X), Math.Max(from.X, to.X), 0, space.Box.Height, front, back)));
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
                (int series, int point, _, _, SceneSolid solid, _) = pieces[index];
                ChartElementStyle style = shapes.Formats.Get(group.Series[series], point).Style;
                painter.Draw(solid, style);
            }
        });
    }

    // The direction across a piece, upwards, with the length 1.
    private static (double X, double Y) GetAcross(SheetPoint from, SheetPoint to)
    {
        (double x, double y) = (to.X - from.X, to.Top - from.Top);
        double length = Math.Sqrt((x * x) + (y * y));
        double sign = x < 0 ? -1 : 1;
        return length > 0 ? (-y / length * sign, x / length * sign) : (0, 1);
    }

    // Two pieces meet in the middle of their corner. A sharp corner is cut short.
    private static (double X, double Y) Join((double X, double Y) first, (double X, double Y) second)
    {
        (double x, double y) = (first.X + second.X, first.Y + second.Y);
        double scale = 2 / Math.Max((x * x) + (y * y), 2 / MaxMiter);
        return (x * scale, y * scale);
    }

    private static SceneSolid CreateRibbon(SheetPoint from, SheetPoint to, (double X, double Y) atStart, (double X, double Y) atEnd, double half, double front, double back, bool hasStart, bool hasEnd)
    {
        (double X, double Y) top1 = (from.X + (atStart.X * half), from.Top + (atStart.Y * half));
        (double X, double Y) top2 = (to.X + (atEnd.X * half), to.Top + (atEnd.Y * half));
        (double X, double Y) low1 = (from.X - (atStart.X * half), from.Top - (atStart.Y * half));
        (double X, double Y) low2 = (to.X - (atEnd.X * half), to.Top - (atEnd.Y * half));
        (double upX, double upY) = GetAcross(from, to);
        var along = new ScenePoint(to.X - from.X, to.Top - from.Top, 0);
        ImmutableArray<SolidFace>.Builder faces = ImmutableArray.CreateBuilder<SolidFace>(6);
        Add([At(low1, back), At(low2, back), At(top2, back), At(top1, back)], new ScenePoint(0, 0, 1), SolidSide.Front);
        Add([At(low1, front), At(low2, front), At(low2, back), At(low1, back)], new ScenePoint(-upX, -upY, 0), SolidSide.Side);
        if (hasStart)
        {
            Add([At(low1, front), At(low1, back), At(top1, back), At(top1, front)], along * -1, SolidSide.End);
        }

        if (hasEnd)
        {
            Add([At(low2, front), At(low2, back), At(top2, back), At(top2, front)], along, SolidSide.End);
        }

        Add([At(top1, front), At(top2, front), At(top2, back), At(top1, back)], new ScenePoint(upX, upY, 0), SolidSide.Side);
        Add([At(low1, front), At(low2, front), At(top2, front), At(top1, front)], new ScenePoint(0, 0, -1), SolidSide.Front);
        return new SceneSolid(faces.ToImmutable(), IsRound: false);

        static ScenePoint At((double X, double Y) place, double z)
        {
            return new ScenePoint(place.X, place.Y, z);
        }

        void Add(ImmutableArray<ScenePoint> points, ScenePoint outwards, SolidSide side)
        {
            if (BarSolids.GetNormal(points) is { } normal)
            {
                double towards = (normal.X * outwards.X) + (normal.Y * outwards.Y) + (normal.Z * outwards.Z);
                faces.Add(new SolidFace(points, towards < 0 ? normal * -1 : normal, side));
            }
        }
    }
}
