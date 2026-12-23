// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws path gradients whose tile rectangle does not cover the fill (FR-SCN-094).</summary>
/// <remarks>
/// Measured in PowerPoint: the tile repeats as its mirror image along both axes, whatever the declared flip says. The tile of circles is the square around the
/// outer circle, and nothing is drawn between the circles.
/// </remarks>
internal static class PathGradientTiles
{
    /// <summary>The largest number of tiles; a fill with more shows one tile and the last color around it.</summary>
    internal const int MaxTiles = 1024;

    /// <summary>How far in points a tile of an opaque gradient reaches under its neighbors, so that no seam shows between them.</summary>
    private const float Overlap = 0.5f;

    /// <summary>Draws the tiles, or returns <see langword="false"/> and draws nothing when one paint is enough.</summary>
    internal static bool TryDraw(DisplayListBuilder builder, FillArea area, GradientFill fill, GradientStops stops, in FillRotation rotation)
    {
        if (fill.TileRect is null || fill.Shading is not PathShading { Kind: PathShadeKind.Circle or PathShadeKind.Rectangle } shading)
        {
            return false;
        }

        PaintFrame frame = rotation.GetFrame(fill.RotateWithShape ?? true);
        RectangleF box = GradientBox.Tile(frame.Box, fill.TileRect);
        bool isCircle = shading.Kind == PathShadeKind.Circle;
        RectangleF cell = isCircle ? GetSquare(box) : box;
        if ((isCircle ? IsInCircle(frame.Box, box) : box.Contains(frame.Box)) || !(cell.Width > 0 && cell.Height > 0))
        {
            return false;
        }

        double left = Math.Floor(((double)frame.Box.X - cell.X) / cell.Width);
        double top = Math.Floor(((double)frame.Box.Y - cell.Y) / cell.Height);
        double columns = Math.Ceiling(((double)frame.Box.X + frame.Box.Width - cell.X) / cell.Width) - left;
        double rows = Math.Ceiling(((double)frame.Box.Y + frame.Box.Height - cell.Y) / cell.Height) - top;
        if (!(columns * rows <= MaxTiles))
        {
            return false;
        }

        PaintId paint = builder.AddPaint(
            isCircle
                ? PathGradientMapper.Circle(box, frame, shading, stops, Matrix3x2.Identity)
                : PathGradientMapper.Rectangle(box, frame, shading, stops, Matrix3x2.Identity));
        PathId tile = builder.AddPath(GetTile(cell, isCircle, IsOpaque(stops)));
        using BuilderScope clip = builder.Clip(builder.AddPath(area.Outline), area.FillRule);
        using BuilderScope space = builder.Transform(frame.Transform);
        for (int row = 0; row < (int)rows; row++)
        {
            for (int column = 0; column < (int)columns; column++)
            {
                (float scaleX, float moveX) = Place(left + column, cell.X, cell.Width);
                (float scaleY, float moveY) = Place(top + row, cell.Y, cell.Height);
                using BuilderScope place = builder.Transform(new Matrix3x2(scaleX, 0, 0, scaleY, moveX, moveY));
                builder.FillPath(tile, paint, FillRule.NonZero);
            }
        }

        return true;
    }

    // Every other tile is a mirror image.
    private static (float Scale, float Move) Place(double index, float start, float length)
    {
        return index % 2 == 0 ? (1, (float)(index * length)) : (-1, (float)((2.0 * start) + ((index + 1) * length)));
    }

    private static Path GetTile(RectangleF cell, bool isCircle, bool isOpaque)
    {
        if (!isCircle)
        {
            float overlap = isOpaque ? Overlap : 0;
            RectangleF tile = cell.Inflate(overlap, overlap);
            return new PathBuilder()
                .MoveTo(new Vector2(tile.X, tile.Y))
                .LineTo(new Vector2(tile.X + tile.Width, tile.Y))
                .LineTo(new Vector2(tile.X + tile.Width, tile.Y + tile.Height))
                .LineTo(new Vector2(tile.X, tile.Y + tile.Height))
                .Close()
                .ToPath();
        }

        float radius = cell.Width / 2;
        var center = new Vector2(cell.X + radius, cell.Y + radius);
        var side = new Vector2(radius, 0);
        return new PathBuilder()
            .MoveTo(center - side)
            .ArcTo(new Vector2(radius, radius), 0, false, true, center + side)
            .ArcTo(new Vector2(radius, radius), 0, false, true, center - side)
            .Close()
            .ToPath();
    }

    private static RectangleF GetSquare(RectangleF box)
    {
        (PointF center, float radius) = PathGradientMapper.GetCircle(box);
        return new RectangleF(center.X - radius, center.Y - radius, 2 * radius, 2 * radius);
    }

    private static bool IsInCircle(RectangleF area, RectangleF box)
    {
        const double Tolerance = 1e-4;
        (PointF center, float radius) = PathGradientMapper.GetCircle(box);
        double x = Math.Max(Math.Abs((double)area.X - center.X), Math.Abs((double)area.X + area.Width - center.X));
        double y = Math.Max(Math.Abs((double)area.Y - center.Y), Math.Abs((double)area.Y + area.Height - center.Y));
        return Math.Sqrt((x * x) + (y * y)) <= radius * (1 + Tolerance);
    }

    private static bool IsOpaque(GradientStops stops)
    {
        for (int i = 0; i < stops.Count; i++)
        {
            if (stops[i].Color.A < 1)
            {
                return false;
            }
        }

        return true;
    }
}
