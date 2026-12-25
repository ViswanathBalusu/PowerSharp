// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Rendering.Animation;

/// <summary>The grids of cells into which pages break. The cells cover the page and are counted from its top left corner.</summary>
internal static class TileGrids
{
    // cos 30 degrees.
    private const float HalfRoot3 = 0.8660254f;

    /// <summary>Gets the centers of diamonds that touch each other.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="width">The width of a diamond, which is as high.</param>
    internal static IEnumerable<Vector2> Diamonds(TransitionFrame frame, float width)
    {
        return Staggered(frame, width, width / 2);
    }

    /// <summary>Gets the centers of hexagons that stand on a corner.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="width">The width of a hexagon.</param>
    /// <param name="radius">The distance of its corners from its center.</param>
    internal static IEnumerable<Vector2> Hexagons(TransitionFrame frame, float width, out float radius)
    {
        radius = width / (2 * HalfRoot3);
        return Staggered(frame, width, 1.5f * radius);
    }

    internal static void AddDiamond(PathBuilder path, Vector2 center, float radius)
    {
        TransitionFrame.AddPolygon(path, [center - new Vector2(radius, 0), center - new Vector2(0, radius), center + new Vector2(radius, 0), center + new Vector2(0, radius)]);
    }

    internal static void AddHexagon(PathBuilder path, Vector2 center, float radius)
    {
        float x = HalfRoot3 * radius;
        float y = radius / 2;
        TransitionFrame.AddPolygon(
            path,
            [center + new Vector2(0, -radius), center + new Vector2(x, -y), center + new Vector2(x, y), center + new Vector2(0, radius), center + new Vector2(-x, y), center + new Vector2(-x, -y)]);
    }

    internal static void AddRectangle(PathBuilder path, float left, float top, float right, float bottom)
    {
        TransitionFrame.AddPolygon(path, [new Vector2(left, top), new Vector2(right, top), new Vector2(right, bottom), new Vector2(left, bottom)]);
    }

    private static IEnumerable<Vector2> Staggered(TransitionFrame frame, float width, float rowHeight)
    {
        // Every kind takes a fixed part of the page for a cell, so the number of cells depends on the shape of the page only; a page that is a mere line gets no more rows than this.
        const int MaxRows = 400;
        int rows = rowHeight > 0 ? (int)Math.Min(MaxRows, MathF.Ceiling(frame.Height / rowHeight) + 1) : 0;
        int columns = width > 0 ? (int)Math.Min(MaxRows, MathF.Ceiling(frame.Width / width) + 1) : 0;
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                yield return new Vector2((column + (row % 2 == 0 ? 0 : 0.5f)) * width, row * rowHeight);
            }
        }
    }
}
