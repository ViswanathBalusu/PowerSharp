// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Charts;

/// <summary>The gray that is laid over the parts of a surface with one direction.</summary>
/// <param name="Gray">The gray, from 0 to 255.</param>
/// <param name="Alpha">How much it covers, from 0 to 255.</param>
internal readonly record struct SurfaceShade(byte Gray, byte Alpha);

/// <summary>A contour chart as it is drawn.</summary>
/// <param name="Areas">The area of each band.</param>
/// <param name="Lines">The lines of each band.</param>
/// <param name="Shades">The light and the shadow.</param>
/// <param name="IsReduced">Whether rows and columns were left out.</param>
internal sealed record PlottedContour(ImmutableArray<Path> Areas, ImmutableArray<Path> Lines, ImmutableArray<(SurfaceShade Shade, Path Path)> Shades, bool IsReduced);

/// <summary>Draws contour charts (T17.13.02, RR-CHR-120, RR-CHR-121), as measured in PowerPoint: a surface seen from above, with light from the upper right.</summary>
internal sealed class ContourFamilyRenderer : SpaceFamilyRenderer
{
    /// <summary>The most cells of a grid (spec 17 section 8.2).</summary>
    internal const int MaxCells = 1_000_000;

    // A cell has two halves, and more parts than that where it is steep.
    private const int MaxPieces = 4 * MaxCells;

    /// <inheritdoc/>
    public override object? TakeGroup(ChartGroup group)
    {
        return new ThreeDGroupOptions(IsWireframe: group is SurfaceChartGroup { Wireframe: true });
    }

    /// <inheritdoc/>
    public override object? Layout(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Group is { Options: ThreeDGroupOptions options, SurfaceBands: { Count: > 0 } bands } && SurfaceGrid.Create(context, bands) is { } grid && grid.Reduce(MaxCells, MaxPieces)
            ? Create(grid, bands.Count, options.IsWireframe, context.Parameters.Geometry)
            : null;
    }

    /// <inheritdoc/>
    public override void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(group);
        if (step != ChartDrawStep.Series || geometry is not PlottedContour contour)
        {
            return;
        }

        if (contour.IsReduced)
        {
            scene.ReportLimit();
        }

        bool isWireframe = group.Options is ThreeDGroupOptions { IsWireframe: true };
        scene.DrawShapes(shapes =>
        {
            for (int band = contour.Areas.Length - 1; band >= 0 && !isWireframe; band--)
            {
                Paint(shapes, contour.Areas[band], group.BandStyles[band] with { Line = null });
            }

            foreach ((SurfaceShade shade, Path path) in contour.Shades)
            {
                ColorSpec gray = ColorSpec.FromSrgb(shade.Gray, shade.Gray, shade.Gray).WithTransforms([ColorTransform.Alpha(Ratio.FromPercent(shade.Alpha / 2.55))]);
                Paint(shapes, path, new ChartElementStyle(Fill.Solid(gray)));
            }

            for (int band = contour.Lines.Length - 1; band >= 0; band--)
            {
                Paint(shapes, contour.Lines[band], SpaceLine.Get(group.BandStyles[band]) with { Fill = null, Effects = null });
            }
        });
    }

    private static void Paint(ChartScene scene, Path path, ChartElementStyle style)
    {
        if (!path.IsEmpty)
        {
            scene.Paint(path, style);
        }
    }

    private static PlottedContour Create(SurfaceGrid grid, int bands, bool isWireframe, ChartGeometryParameters parameters)
    {
        var shading = new FaceShading(grid.Space.Projection, SceneLightKind.Surface, parameters);
        MarchingTriangles cutter = grid.CreateCutter();
        PathBuilder[] areas = NewPaths();
        PathBuilder[] lines = NewPaths();
        var shades = new Dictionary<SurfaceShade, int>();
        var shadePaths = new List<PathBuilder>();
        var pieces = new List<SurfacePiece>();
        for (int row = 0; row + 1 < grid.Rows.Length; row++)
        {
            for (int column = 0; column + 1 < grid.Columns.Length; column++)
            {
                (SurfacePoint[] first, SurfacePoint[] second) = grid.GetCell(row, column);
                AddTriangle(first, 2);
                AddTriangle(second, 0);
            }
        }

        return new PlottedContour([.. areas.Select(static path => path.ToPath())], [.. lines.Select(static path => path.ToPath())], [.. shades.OrderBy(static shade => shade.Value).Select(shade => (shade.Key, shadePaths[shade.Value].ToPath()))], grid.IsReduced);

        PathBuilder[] NewPaths()
        {
            return [.. Enumerable.Range(0, bands).Select(static _ => new PathBuilder())];
        }

        void AddTriangle(SurfacePoint[] triangle, int diagonal)
        {
            pieces.Clear();
            cutter.Cut(triangle, diagonal, pieces);
            foreach (SurfacePiece piece in pieces)
            {
                ImmutableArray<bool> isLine = grid.GetLines(piece, isWireframe, piece.Band);
                for (int i = 0; i < piece.Points.Length; i++)
                {
                    if (isLine[i])
                    {
                        _ = lines[piece.Band].MoveTo(ToVector(piece.Points[i])).LineTo(ToVector(piece.Points[(i + 1) % piece.Points.Length]));
                    }
                }

                if (!isWireframe)
                {
                    AddPolygon(areas[piece.Band], piece.Points);
                }
            }

            if (!isWireframe && GetShade(triangle) is { } shade)
            {
                if (!shades.TryGetValue(shade, out int index))
                {
                    index = shadePaths.Count;
                    shades.Add(shade, index);
                    shadePaths.Add(new PathBuilder());
                }

                AddPolygon(shadePaths[index], triangle);
            }
        }

        SurfaceShade? GetShade(SurfacePoint[] triangle)
        {
            ScenePoint[] corners = [.. triangle.Select(grid.ToSpace)];
            return BarSolids.GetNormal(corners) is { } normal && shading.Get(corners[0], normal.Y < 0 ? normal * -1 : normal).GetOverlay() is var (gray, opacity) ? new SurfaceShade(gray, (byte)Math.Round(255 * opacity)) : null;
        }

        void AddPolygon(PathBuilder path, SurfacePoint[] points)
        {
            _ = path.MoveTo(ToVector(points[0]));
            for (int i = 1; i < points.Length; i++)
            {
                _ = path.LineTo(ToVector(points[i]));
            }

            _ = path.Close();
        }

        Vector2 ToVector(SurfacePoint point)
        {
            ChartPlace place = grid.Space.Projection.Project(grid.ToSpace(point));
            return new Vector2((float)place.X, (float)place.Y);
        }
    }
}
