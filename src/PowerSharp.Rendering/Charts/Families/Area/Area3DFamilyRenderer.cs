// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Charts;

/// <summary>Draws 3D area charts: areas as deep as their rows (T17.15.02, RR-CHR-154).</summary>
internal sealed class Area3DFamilyRenderer : SpaceFamilyRenderer
{
    /// <inheritdoc/>
    public override object? TakeGroup(ChartGroup group)
    {
        return group is AreaChartGroup areas ? new ThreeDGroupOptions(GapDepth: areas.Is3D ? areas.GapDepth : 150, HasRows: areas.Grouping == LineGrouping.Standard) : null;
    }

    /// <inheritdoc/>
    public override object? Layout(ChartFamilyContext context)
    {
        return PlottedSheets.Create(context, isArea: true);
    }

    /// <inheritdoc/>
    public override ChartPointLocator? Locate(ChartFamilyContext context)
    {
        if (PlottedSheets.Create(context, isArea: true) is not { } areas)
        {
            return null;
        }

        ChartPointLocator locator = Locate(context.Group, (series, point) =>
        {
            (double front, double back) = areas.Rows[series];
            (double start, double end) = areas.Ends[series][point];
            (double x, double top, double bottom) = (areas.Axes.CategoryAt(point), areas.Axes.ValueAt(end), areas.Axes.StartAt(start));
            if (double.IsNaN(x) || double.IsNaN(top))
            {
                return null;
            }

            ChartProjection projection = areas.Space.Projection;
            return new FixedLabelAnchor(projection.Project(areas.Space.Raise(x, (top + bottom) / 2, (front + back) / 2)), projection.Project(areas.Space.Raise(x, top, front)), areas.Axes.IsBeyond(end));
        });
        locator.Shapes = (series, point) =>
        {
            if (locator.GetAnchor(series, point) is not FixedLabelAnchor { IsBeyondAxis: var isBeyond, Start: var top })
            {
                return null;
            }

            ChartPlace foot = areas.Space.Projection.Project(areas.Space.Raise(areas.Axes.CategoryAt(point), areas.Axes.StartAt(areas.Ends[series][point].Start), areas.Rows[series].Front));
            return new ChartPointShape(ChartRect.FromEdges(Math.Min(top.X, foot.X), Math.Min(top.Y, foot.Y), Math.Max(top.X, foot.X), Math.Max(top.Y, foot.Y)), null, isBeyond);
        };
        return locator;
    }

    /// <inheritdoc/>
    public override void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(group);
        if (step != ChartDrawStep.Series || geometry is not PlottedSheets areas)
        {
            return;
        }

        ChartSpace space = areas.Space;
        double height = space.Box.Height;
        var shading = new FaceShading(space.Projection, SceneLightKind.Solids, scene.Parameters.Geometry);
        int[] rows = FaceOrdering.GetOrder([.. areas.Rows.Select(row => new SceneCell(0, space.Box.Width, 0, height, row.Front, row.Back))], space.Projection);
        scene.DrawShapes(shapes =>
        {
            var painter = new SolidPainter(shapes, space.Projection, shading);
            for (int first = 0; first < rows.Length;)
            {
                // The areas of a stack share a row.
                (double front, double back) = areas.Rows[rows[first]];
                int count = group.Stacking == AxisStacking.None ? 1 : rows.Length - first;
                DrawRow(shapes, painter, [.. rows.Skip(first).Take(count)], front, back);
                first += count;
            }
        });

        void DrawRow(ChartScene shapes, SolidPainter painter, int[] row, double front, double back)
        {
            var sheets = new List<(int Series, ScenePoint[] Points, ScenePoint Normal, SceneCell Cell)>();
            var ends = new List<(int Series, ScenePoint[] Points)>();
            bool isFrontSeen = space.Projection.IsFacing(new ScenePoint(0, 0, front), new ScenePoint(0, 0, -1));
            bool isBackSeen = space.Projection.IsFacing(new ScenePoint(0, 0, back), new ScenePoint(0, 0, 1));
            foreach (int series in row)
            {
                foreach (List<SheetPoint> part in areas.GetParts(series))
                {
                    var outline = new List<(double X, double Y)>();
                    List<(double X, double Y)> bottoms = [];
                    AddEnd(part[0], isStart: true);
                    for (int k = 0; k < part.Count; k++)
                    {
                        Extend(outline, part, k, static point => point.Top, isTop: true);
                        Extend(bottoms, part, k, static point => point.Bottom, isTop: false);
                    }

                    AddEnd(part[^1], isStart: false);
                    ScenePoint[] flat = [.. outline.Select(static point => new ScenePoint(point.X, point.Y, 0)), .. bottoms.AsEnumerable().Reverse().Select(static point => new ScenePoint(point.X, point.Y, 0))];
                    ends.Add((series, flat));

                    void Extend(List<(double X, double Y)> line, List<SheetPoint> points, int k, Func<SheetPoint, double> get, bool isTop)
                    {
                        SheetPoint to = points[k];
                        if (k == 0)
                        {
                            line.Add((to.X, Math.Clamp(get(to), 0, height)));
                            return;
                        }

                        SheetPoint from = points[k - 1];
                        (double y1, double y2) = (get(from), get(to));
                        (double x1, double x2) = (from.X, to.X);
                        (double X, double Y) last = line[^1];
                        foreach (double level in new[] { 0, height }.Where(level => (y1 - level) * (y2 - level) < 0).OrderBy(level => (level - y1) / (y2 - y1)))
                        {
                            AddSheet((x1 + ((x2 - x1) * ((level - y1) / (y2 - y1))), level));
                        }

                        AddSheet((x2, Math.Clamp(y2, 0, height)));

                        void AddSheet((double X, double Y) next)
                        {
                            line.Add(next);
                            ScenePoint[] corners = [new(last.X, last.Y, front), new(next.X, next.Y, front), new(next.X, next.Y, back), new(last.X, last.Y, back)];
                            bool isOver = (from.Top + to.Top >= from.Bottom + to.Bottom) == isTop;
                            if (BarSolids.GetNormal(corners) is { } normal)
                            {
                                sheets.Add((series, corners, normal.Y >= 0 == isOver ? normal : normal * -1, new SceneCell(Math.Min(last.X, next.X), Math.Max(last.X, next.X), 0, height, front, back)));
                            }

                            last = next;
                        }
                    }

                    void AddEnd(SheetPoint point, bool isStart)
                    {
                        (double low, double high) = (Math.Clamp(Math.Min(point.Top, point.Bottom), 0, height), Math.Clamp(Math.Max(point.Top, point.Bottom), 0, height));
                        if (low < high)
                        {
                            bool isLeft = isStart == part[0].X <= part[^1].X;
                            sheets.Add((series, [new(point.X, low, front), new(point.X, low, back), new(point.X, high, back), new(point.X, high, front)], new ScenePoint(isLeft ? -1 : 1, 0, 0), new SceneCell(point.X, point.X, 0, height, front, back)));
                        }
                    }
                }
            }

            foreach (int index in FaceOrdering.GetOrder([.. sheets.Select(static sheet => sheet.Cell)], space.Projection))
            {
                shapes.CancellationToken.ThrowIfCancellationRequested();
                (int series, ScenePoint[] points, ScenePoint normal, _) = sheets[index];
                if (space.Projection.IsFacing(points[0], normal))
                {
                    painter.DrawSheet(points, group.Series[series].Style, normal);
                }
            }

            foreach ((int series, ScenePoint[] points) in ends)
            {
                if (isFrontSeen || isBackSeen)
                {
                    double z = isFrontSeen ? front : back;
                    painter.DrawSheet([.. points.Select(point => point with { Z = z })], group.Series[series].Style, new ScenePoint(0, 0, isFrontSeen ? -1 : 1));
                }
            }
        }
    }
}
