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

/// <summary>What a surface group says.</summary>
/// <param name="IsWireframe">Whether only lines are drawn.</param>
internal sealed record SurfaceGroupOptions(bool IsWireframe);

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
internal sealed class ContourFamilyRenderer : ChartFamilyRenderer
{
    /// <summary>The most cells of a grid (spec 17 section 8.2).</summary>
    internal const int MaxCells = 1_000_000;

    // A cell has two halves, and more parts than that where it is steep.
    private const int MaxPieces = 4 * MaxCells;

    /// <inheritdoc/>
    public override bool IsAvailable => true;

    /// <inheritdoc/>
    public override object? TakeGroup(ChartGroup group)
    {
        return new SurfaceGroupOptions(group is SurfaceChartGroup { Wireframe: true });
    }

    /// <inheritdoc/>
    public override object? Layout(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Group is { Options: SurfaceGroupOptions options, SurfaceBands: { Count: > 0 } bands } group && !context.Layout.PlotInner.IsEmpty
            ? Create(group, bands, options.IsWireframe, context.Layout.PlotInner, context.Parameters.Geometry)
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

        bool isWireframe = group.Options is SurfaceGroupOptions { IsWireframe: true };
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
                Paint(shapes, contour.Lines[band], group.BandStyles[band] with { Fill = null, Effects = null });
            }
        });
    }

    /// <summary>Gets the light on a part of a surface as a gray over its color.</summary>
    /// <param name="slopeX">How much the surface rises to the right, of which 1 is as steep as it is far.</param>
    /// <param name="slopeY">How much it rises to the top.</param>
    internal static SurfaceShade GetShade(double slopeX, double slopeY)
    {
        // The numbers were fitted to the pictures of PowerPoint.
        const double LightX = 0.8346;
        const double LightY = 0.8356;
        double length = Math.Sqrt((slopeX * slopeX) + (slopeY * slopeY) + 1);
        (double x, double y, double z) = double.IsFinite(length) ? (-slopeX / length, -slopeY / length, 1 / length) : (0, 0, 1);
        double light = Math.Sqrt((LightX * LightX) + (LightY * LightY) + 1);
        double diffuse = Math.Max(0, ((x * LightX) + (y * LightY) + z) / light);
        double factor = Math.Min(1, DeterministicMath.Pow(0.5542 + (0.4660 * diffuse), 1.763));

        // The highlight is half way between the light and the eye.
        double half = Math.Sqrt((LightX * LightX) + (LightY * LightY) + ((1 + light) * (1 + light)));
        double highlight = Math.Max(0, ((x * LightX) + (y * LightY) + (z * (1 + light))) / half);
        highlight = 0.18 * DeterministicMath.Pow(highlight, 24);

        // A color c becomes c · factor + highlight, which is a gray with this share over it.
        double alpha = Math.Clamp(Math.Max(1 - factor, highlight), 0, 1);
        return alpha < 0.5 / 255 ? default : new SurfaceShade((byte)Math.Round(255 * Math.Min(1, highlight / alpha)), (byte)Math.Round(255 * alpha));
    }

    private static void Paint(ChartScene scene, Path path, ChartElementStyle style)
    {
        if (!path.IsEmpty)
        {
            scene.Paint(path, style);
        }
    }

    private static PlottedContour? Create(PlottedGroup group, SurfaceBands bands, bool isWireframe, ChartRect plot, ChartGeometryParameters parameters)
    {
        int rows = group.Series.Length;
        int columns = group.Series.Select(static series => series.Values.Length).DefaultIfEmpty().Max();
        if (rows < 2 || columns < 2)
        {
            return null;
        }

        var cutter = new MarchingTriangles([.. Enumerable.Range(1, bands.Count - 1).Select(bands.GetBound)]);
        int step = 1;
        int[] rowsUsed;
        int[] columnsUsed;
        for (; ; step++)
        {
            rowsUsed = Take(rows, step);
            columnsUsed = Take(columns, step);
            if (((long)rowsUsed.Length - 1) * (columnsUsed.Length - 1) <= MaxCells && CountPieces() <= MaxPieces)
            {
                break;
            }
        }

        PathBuilder[] areas = NewPaths();
        PathBuilder[] lines = NewPaths();
        var shades = new Dictionary<SurfaceShade, int>();
        var shadePaths = new List<PathBuilder>();
        var pieces = new List<SurfacePiece>();
        double height = parameters.SurfaceHeightFraction * plot.Height / (bands.Maximum - bands.Minimum);
        for (int row = 0; row + 1 < rowsUsed.Length; row++)
        {
            for (int column = 0; column + 1 < columnsUsed.Length; column++)
            {
                (SurfacePoint[] first, SurfacePoint[] second) = GetCell(row, column);
                AddTriangle(first, 2);
                AddTriangle(second, 0);
            }
        }

        return new PlottedContour([.. areas.Select(static path => path.ToPath())], [.. lines.Select(static path => path.ToPath())], [.. shades.OrderBy(static shade => shade.Value).Select(shade => (shade.Key, shadePaths[shade.Value].ToPath()))], step > 1);

        PathBuilder[] NewPaths()
        {
            return [.. Enumerable.Range(0, bands.Count).Select(static _ => new PathBuilder())];
        }

        (SurfacePoint[] First, SurfacePoint[] Second) GetCell(int row, int column)
        {
            return MarchingTriangles.Split(GetPoint(row, column), GetPoint(row, column + 1), GetPoint(row + 1, column + 1), GetPoint(row + 1, column));
        }

        // Categories run to the right and series upwards; a blank is 0.
        SurfacePoint GetPoint(int row, int column)
        {
            ReadOnlySpan<double> values = group.Series[rowsUsed[row]].Values.Span;
            double value = columnsUsed[column] < values.Length ? values[columnsUsed[column]] : 0;
            return new SurfacePoint(plot.X + (plot.Width * columnsUsed[column] / (columns - 1)), plot.Bottom - (plot.Height * rowsUsed[row] / (rows - 1)), double.IsFinite(value) ? value : 0);
        }

        long CountPieces()
        {
            long count = 0;
            for (int row = 0; row + 1 < rowsUsed.Length; row++)
            {
                for (int column = 0; column + 1 < columnsUsed.Length; column++)
                {
                    (SurfacePoint[] first, SurfacePoint[] second) = GetCell(row, column);
                    count += cutter.CountPieces(first) + cutter.CountPieces(second);
                }
            }

            return count;
        }

        void AddTriangle(SurfacePoint[] triangle, int diagonal)
        {
            pieces.Clear();
            cutter.Cut(triangle, diagonal, pieces);
            foreach (SurfacePiece piece in pieces)
            {
                AddLines(lines, piece, isWireframe, bands);
                if (!isWireframe)
                {
                    AddPolygon(areas[piece.Band], piece.Points);
                }
            }

            if (!isWireframe && GetShade(triangle, height) is { Alpha: > 0 } shade)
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
    }

    // Every step-th index and the last one.
    private static int[] Take(int count, int step)
    {
        return [.. Enumerable.Range(0, (count + step - 2) / step).Select(index => index * step), count - 1];
    }

    private static SurfaceShade GetShade(SurfacePoint[] triangle, double height)
    {
        (SurfacePoint a, SurfacePoint b, SurfacePoint c) = (triangle[0], triangle[1], triangle[2]);
        double area = ((b.X - a.X) * (c.Y - a.Y)) - ((c.X - a.X) * (b.Y - a.Y));
        (double rise1, double rise2) = ((b.Value - a.Value) * height, (c.Value - a.Value) * height);
        return area == 0 ? default : GetShade(((rise1 * (c.Y - a.Y)) - (rise2 * (b.Y - a.Y))) / area, -((rise2 * (b.X - a.X)) - (rise1 * (c.X - a.X))) / area);
    }

    private static void AddPolygon(PathBuilder path, SurfacePoint[] points)
    {
        _ = path.MoveTo(ToVector(points[0]));
        for (int i = 1; i < points.Length; i++)
        {
            _ = path.LineTo(ToVector(points[i]));
        }

        _ = path.Close();
    }

    // The common side of the halves of a cell is no line. In a wireframe the line between two bands belongs to the lower one only.
    private static void AddLines(PathBuilder[] lines, SurfacePiece piece, bool isWireframe, SurfaceBands bands)
    {
        double low = piece.Band == 0 ? double.NaN : bands.GetBound(piece.Band);
        for (int i = 0; i < piece.Points.Length; i++)
        {
            SurfacePoint from = piece.Points[i];
            SurfacePoint to = piece.Points[(i + 1) % piece.Points.Length];
            if (i != piece.Diagonal && !(isWireframe && from.Value == low && to.Value == low && from.X != to.X && from.Y != to.Y))
            {
                _ = lines[piece.Band].MoveTo(ToVector(from)).LineTo(ToVector(to));
            }
        }
    }

    private static Vector2 ToVector(SurfacePoint point)
    {
        return new Vector2((float)point.X, (float)point.Y);
    }
}
