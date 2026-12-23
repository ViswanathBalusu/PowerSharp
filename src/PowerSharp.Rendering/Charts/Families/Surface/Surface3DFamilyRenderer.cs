// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Charts;

/// <summary>A part of a surface in one band.</summary>
/// <param name="Band">The band.</param>
/// <param name="Points">The corners.</param>
/// <param name="Lines">The sides that are lines of the grid or between two bands.</param>
/// <param name="Normal">The normal of its triangle.</param>
internal readonly record struct PlottedSurfacePiece(int Band, ImmutableArray<ScenePoint> Points, ImmutableArray<bool> Lines, ScenePoint Normal);

/// <summary>A surface from the back to the front.</summary>
internal sealed record PlottedSurface(ChartSpace Space, ImmutableArray<PlottedSurfacePiece> Pieces, bool IsReduced);

/// <summary>Draws 3D surface charts (T17.15.04, RR-CHR-122).</summary>
internal sealed class Surface3DFamilyRenderer : SpaceFamilyRenderer
{
    /// <summary>The most cells that are drawn. Each is a shape of its own, and more of them than this are smaller than what can be seen.</summary>
    internal const int MaxCells = 40_000;

    // A cell has two halves, and more parts than that where it is steep.
    private const int MaxPieces = 4 * MaxCells;

    // The width of the edges that close the gaps between two pieces.
    private const double SeamWidth = 0.3;

    /// <inheritdoc/>
    public override object? TakeGroup(ChartGroup group)
    {
        return new ThreeDGroupOptions(IsWireframe: group is SurfaceChartGroup { Wireframe: true });
    }

    /// <inheritdoc/>
    public override object? Layout(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Group.SurfaceBands is not { Count: > 0 } bands || SurfaceGrid.Create(context, bands) is not { } grid || !grid.Reduce(Math.Min(MaxCells, context.Input.Limits.MaxSurfaceCells), MaxPieces))
        {
            return null;
        }

        ChartSpace space = grid.Space;
        bool isWireframe = context.Group.Options is ThreeDGroupOptions { IsWireframe: true };
        MarchingTriangles cutter = grid.CreateCutter();
        var cells = new List<SceneCell>();
        for (int row = 0; row + 1 < grid.Rows.Length; row++)
        {
            for (int column = 0; column + 1 < grid.Columns.Length; column++)
            {
                (SurfacePoint near, SurfacePoint far) = (grid.GetPoint(row, column), grid.GetPoint(row + 1, column + 1));
                cells.Add(new SceneCell(Math.Min(near.X, far.X), Math.Max(near.X, far.X), 0, space.Box.Height, Math.Min(near.Y, far.Y), Math.Max(near.Y, far.Y)));
            }
        }

        ImmutableArray<PlottedSurfacePiece>.Builder pieces = ImmutableArray.CreateBuilder<PlottedSurfacePiece>();
        var parts = new List<SurfacePiece>();
        int width = grid.Columns.Length - 1;
        foreach (int cell in FaceOrdering.GetOrder(cells, space.Projection))
        {
            (SurfacePoint[] first, SurfacePoint[] second) = grid.GetCell(cell / width, cell % width);
            bool isFirstNear = GetDepth(first) < GetDepth(second);
            Add(isFirstNear ? second : first, isFirstNear ? 0 : 2);
            Add(isFirstNear ? first : second, isFirstNear ? 2 : 0);
        }

        return new PlottedSurface(space, pieces.ToImmutable(), grid.IsReduced);

        double GetDepth(SurfacePoint[] triangle)
        {
            double sum = 0;
            foreach (SurfacePoint point in triangle)
            {
                sum += space.Projection.GetDepth(grid.ToSpace(point));
            }

            return sum;
        }

        ScenePoint[] ToSpace(SurfacePoint[] points)
        {
            var places = new ScenePoint[points.Length];
            for (int i = 0; i < places.Length; i++)
            {
                places[i] = grid.ToSpace(points[i]);
            }

            return places;
        }

        void Add(SurfacePoint[] triangle, int diagonal)
        {
            if (BarSolids.GetNormal(ToSpace(triangle)) is not { } normal)
            {
                return;
            }

            parts.Clear();
            cutter.Cut(triangle, diagonal, parts);
            foreach (SurfacePiece part in parts)
            {
                pieces.Add(new PlottedSurfacePiece(part.Band, ImmutableCollectionsMarshal.AsImmutableArray(ToSpace(part.Points)), grid.GetLines(part, isWireframe, part.Band), normal));
            }
        }
    }

    /// <inheritdoc/>
    public override ChartPointLocator? Locate(ChartFamilyContext context)
    {
        return null;
    }

    /// <inheritdoc/>
    public override void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(group);
        if (step != ChartDrawStep.Series || geometry is not PlottedSurface surface)
        {
            return;
        }

        bool isWireframe = group.Options is ThreeDGroupOptions { IsWireframe: true };
        var shading = new FaceShading(surface.Space.Projection, SceneLightKind.Surface, scene.Parameters.Geometry);
        scene.DrawShapes(shapes =>
        {
            var painter = new SolidPainter(shapes, surface.Space.Projection, shading);
            var path = new PathBuilder();
            var lines = new PathBuilder();
            var fills = new Dictionary<(int Band, FaceLight Light), ChartElementStyle>();
            var edges = new ChartElementStyle?[group.BandStyles.Length];
            (int Band, FaceLight Light)? last = null;
            ChartElementStyle? style = null;
            foreach (PlottedSurfacePiece piece in surface.Pieces)
            {
                ChartElementStyle band = group.BandStyles[piece.Band];
                if (!isWireframe)
                {
                    // Neighbors with one color are one shape.
                    FaceLight light = painter.GetLight(piece.Points[0], piece.Normal);
                    if (last != (piece.Band, light))
                    {
                        Flush();
                        last = (piece.Band, light);
                        if (!fills.TryGetValue((piece.Band, light), out style))
                        {
                            Fill? fill = FaceShading.Shade(band.Fill, light, shapes.Resolve);
                            style = new ChartElementStyle(fill, fill is SolidFill solid && shapes.Resolve(solid.Color).A >= 1 ? new LineProperties(Length.FromPoints(SeamWidth)) { Fill = fill } : null);
                            fills.Add((piece.Band, light), style);
                        }
                    }

                    Add(path, painter, piece.Points);
                }

                if (band.Line is { Fill: not (null or NoFill) } && piece.Lines.Contains(true))
                {
                    Flush();
                    last = null;
                    for (int i = 0; i < piece.Points.Length; i++)
                    {
                        if (piece.Lines[i])
                        {
                            _ = lines.MoveTo(painter.ToVector(piece.Points[i])).LineTo(painter.ToVector(piece.Points[(i + 1) % piece.Points.Length]));
                        }
                    }

                    shapes.Paint(lines.ToPath(), edges[piece.Band] ??= SpaceLine.Get(band) with { Fill = null, Effects = null });
                    _ = lines.Clear();
                }
            }

            Flush();

            void Flush()
            {
                shapes.CancellationToken.ThrowIfCancellationRequested();
                if (last is not null)
                {
                    shapes.Paint(path.ToPath(), style!);
                    _ = path.Clear();
                }
            }
        });
    }

    private static void Add(PathBuilder path, SolidPainter painter, ImmutableArray<ScenePoint> points)
    {
        for (int i = 0; i < points.Length; i++)
        {
            Vector2 place = painter.ToVector(points[i]);
            _ = i == 0 ? path.MoveTo(place) : path.LineTo(place);
        }

        _ = path.Close();
    }
}

/// <summary>
/// The points of a surface or a contour chart: X along the categories, Y along the series, and the value as its share of the axis, so that logarithmic and
/// reversed axes are as any other.
/// </summary>
internal sealed class SurfaceGrid
{
    private readonly PlottedGroup _group;
    private readonly SurfaceBands _bands;
    private readonly double[] _bounds;
    private readonly double[] _x;
    private readonly GroupAxes _axes;
    private readonly bool _isReversed;
    private readonly bool _areRowsReversed;

    private SurfaceGrid(ChartFamilyContext context, SurfaceBands bands, GroupAxes axes, int columns)
    {
        _group = context.Group;
        _bands = bands;
        _axes = axes;
        Space = context.Layout.Space!;
        _isReversed = axes.ValueAt(bands.Maximum) > axes.ValueAt(bands.Minimum);
        _areRowsReversed = SpaceFamilyRenderer.AreRowsReversed(context);
        _x = [.. Enumerable.Range(0, columns).Select(column => axes.CategoryAt(column))];
        _bounds = [.. Enumerable.Range(0, bands.Count + 1).Select(i => GetShare(bands.GetBound(i)))];
        Rows = [.. Enumerable.Range(0, context.Group.Series.Length)];
        Columns = [.. Enumerable.Range(0, columns)];
    }

    internal ChartSpace Space { get; }

    /// <summary>Gets the series that are used.</summary>
    internal int[] Rows { get; private set; }

    /// <summary>Gets the categories that are used.</summary>
    internal int[] Columns { get; private set; }

    /// <summary>Gets a value indicating whether points were left out.</summary>
    internal bool IsReduced { get; private set; }

    /// <summary>Creates the grid, which needs two series and two categories.</summary>
    internal static SurfaceGrid? Create(ChartFamilyContext context, SurfaceBands bands)
    {
        ArgumentNullException.ThrowIfNull(context);
        int columns = context.Group.Series.Select(static series => series.Values.Length).DefaultIfEmpty().Max();
        return context.Group.Series.Length < 2 || columns < 2 || context.Layout.Space is not { } space || GroupAxes.Create(space.Flatten(context)) is not { } axes || !double.IsFinite(axes.ValueAt(bands.Minimum))
            ? null
            : new SurfaceGrid(context, bands, axes, columns);
    }

    /// <summary>Takes every second, third or later row and column until there are not more cells and pieces than allowed.</summary>
    internal bool Reduce(int maxCells, int maxPieces)
    {
        MarchingTriangles cutter = CreateCutter();
        (int rows, int columns) = (Rows.Length, Columns.Length);
        for (int step = 1; ; step++)
        {
            (Rows, Columns, IsReduced) = (Take(rows, step), Take(columns, step), step > 1);
            if (((long)Rows.Length - 1) * (Columns.Length - 1) <= maxCells && CountPieces() <= maxPieces)
            {
                return true;
            }

            if (step >= Math.Max(rows, columns))
            {
                return false;
            }
        }

        long CountPieces()
        {
            long count = 0;
            for (int row = 0; row + 1 < Rows.Length; row++)
            {
                for (int column = 0; column + 1 < Columns.Length; column++)
                {
                    (SurfacePoint[] first, SurfacePoint[] second) = GetCell(row, column);
                    count += cutter.CountPieces(first) + cutter.CountPieces(second);
                }
            }

            return count;
        }
    }

    /// <summary>Gets what cuts triangles at the bounds of the bands.</summary>
    internal MarchingTriangles CreateCutter()
    {
        return new MarchingTriangles(_bounds[1..^1]);
    }

    internal (SurfacePoint[] First, SurfacePoint[] Second) GetCell(int row, int column)
    {
        return MarchingTriangles.Split(GetPoint(row, column), GetPoint(row, column + 1), GetPoint(row + 1, column + 1), GetPoint(row + 1, column));
    }

    /// <summary>Gets a point of the grid. A blank is 0.</summary>
    internal SurfacePoint GetPoint(int row, int column)
    {
        ReadOnlySpan<double> values = _group.Series[Rows[row]].Values.Span;
        double value = Columns[column] < values.Length ? values[Columns[column]] : 0;
        double x = _x[Columns[column]];
        return new SurfacePoint(double.IsFinite(x) ? x : 0, SpaceRows.GetMiddle(Space, Rows[row], _areRowsReversed), GetShare(double.IsFinite(value) ? value : 0));
    }

    internal ScenePoint ToSpace(SurfacePoint point)
    {
        return new ScenePoint(point.X, (_isReversed ? 1 - point.Value : point.Value) * Space.Box.Height, point.Y);
    }

    /// <summary>
    /// Tells which sides of a piece are lines. The common side of the halves of a cell is none. In a wireframe the line between two bands belongs to the lower
    /// one only.
    /// </summary>
    internal ImmutableArray<bool> GetLines(SurfacePiece piece, bool isWireframe, int band)
    {
        double low = band <= 0 ? double.NaN : _bounds[Math.Min(band, _bounds.Length - 1)];
        ImmutableArray<bool>.Builder lines = ImmutableArray.CreateBuilder<bool>(piece.Points.Length);
        for (int i = 0; i < piece.Points.Length; i++)
        {
            SurfacePoint from = piece.Points[i];
            SurfacePoint to = piece.Points[(i + 1) % piece.Points.Length];
            lines.Add(i != piece.Diagonal && !(isWireframe && from.Value == low && to.Value == low && from.X != to.X && from.Y != to.Y));
        }

        return lines.MoveToImmutable();
    }

    private double GetShare(double value)
    {
        // Nothing below 0 has a place on a logarithmic axis.
        double place = _axes.ValueAt(value);
        if (double.IsNaN(place))
        {
            return 0;
        }

        // A point beyond the end of the axis is drawn at its end.
        double share = 1 - (place / Space.Box.Height);
        return Math.Clamp(_isReversed ? 1 - share : share, 0, 1);
    }

    // Every step-th index and the last one.
    private static int[] Take(int count, int step)
    {
        return [.. Enumerable.Range(0, (count + step - 2) / step).Select(index => index * step), count - 1];
    }
}
