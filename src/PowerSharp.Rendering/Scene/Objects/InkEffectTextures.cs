// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Objects;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>What the tile of an ink effect looks like on a page; equal keys share one tile. A color mode changes all colors alike, so two of them stand for the rest.</summary>
internal readonly record struct InkTileKey(InkEffect Effect, ColorF First, ColorF Second);

/// <summary>
/// The textures of the eight ink effects (T15.15.06, RR-MED-012), made by the PowerSharp team: no picture of a product was used. The metals are brushed, the galaxy has clouds and
/// stars, the lava cracks of light in a dark crust, the ocean waves and the glitter grains of many colors.
/// </summary>
/// <remarks>
/// A tile of 32 by 32 cells of 0.6 points repeats without a seam. Each cell has one color of <see cref="InkEffectBaseColors"/>, chosen by integer hashes and noise between them that uses
/// only sums and products, so that every platform draws the same.
/// </remarks>
internal static class InkEffectTextures
{
    private const int Cells = 32;
    private const float CellSize = 0.6f;
    private const float TileSize = Cells * CellSize;

    /// <summary>Gets the opaque paint of an effect.</summary>
    /// <param name="page">The page, which keeps the tiles.</param>
    /// <param name="effect">The effect.</param>
    /// <param name="transform">The matrix from the space of the texture to that of the drawing commands.</param>
    internal static Paint Get(PageBuildState page, InkEffect effect, in Matrix3x2 transform)
    {
        // The tile is kept for the page, so its colors are changed here and not when it is recorded.
        ReadOnlySpan<ColorF> declared = InkEffectBaseColors.Of(effect);
        var colors = new ColorF[declared.Length];
        for (int i = 0; i < colors.Length; i++)
        {
            colors[i] = page.Builder.ColorFilter?.Map(declared[i], PaintRole.Fill) ?? declared[i];
        }

        var key = new InkTileKey(effect, colors[0], colors[1]);
        if (!page.InkTiles.TryGetValue(key, out SubListId tile))
        {
            tile = AddTile(page.Builder, effect, colors);
            page.InkTiles.Add(key, tile);
        }

        return PatternPaint.FromSubList(tile, new RectangleF(0, 0, TileSize, TileSize), transform);
    }

    /// <summary>Gets which color a cell of the tile has: 0 for the base color.</summary>
    internal static int GetColor(InkEffect effect, int column, int row)
    {
        uint seed = (uint)effect * 0x9E3779B1;
        return effect switch
        {
            InkEffect.Bronze or InkEffect.Gold or InkEffect.RoseGold or InkEffect.Silver => Metal(column, row, seed),
            InkEffect.Galaxy => Galaxy(column, row, seed),
            InkEffect.Lava => Lava(column, row, seed),
            InkEffect.Ocean => Ocean(column, row, seed),
            InkEffect.RainbowGlitter => Glitter(column, row, seed),
            _ => 0,
        };
    }

    // Long thin marks of a brush that run down to the left, and a few glints.
    private static int Metal(int column, int row, uint seed)
    {
        float brushed = Noise(row, column + row, 3, 16, seed);
        return Hash(column, row, seed) > 0.975f ? 3 : brushed > 0.64f ? 1 : brushed < 0.34f ? 2 : 0;
    }

    private static int Galaxy(int column, int row, uint seed)
    {
        float star = Hash(column, row, seed);
        float cloud = (Noise(column, row, 4, 4, seed) * 0.65f) + (Noise(column, row, 8, 8, seed + 1) * 0.35f);
        return star > 0.975f ? 3 : star > 0.955f ? 4 : cloud > 0.6f ? 1 : cloud < 0.4f ? 2 : 0;
    }

    // The cracks are where the noise passes through its middle.
    private static int Lava(int column, int row, uint seed)
    {
        float depth = Math.Abs((Noise(column, row, 4, 4, seed) * 0.65f) + (Noise(column, row, 8, 8, seed + 1) * 0.35f) - 0.5f);
        return depth < 0.03f ? 1 : depth < 0.09f ? 0 : depth < 0.15f ? 3 : 2;
    }

    // Three waves over the height, which bend twice over the width.
    private static int Ocean(int column, int row, uint seed)
    {
        float bend = Math.Abs((column % 16) - 8) * 0.3f;
        float wave = ((row + bend + (Noise(column, row, 4, 4, seed) * 5)) * 3 / Cells) % 1;
        return wave < 0.14f ? 1 : wave < 0.32f ? 3 : wave < 0.68f ? 0 : 2;
    }

    // Grains of two by two cells.
    private static int Glitter(int column, int row, uint seed)
    {
        float grain = Hash(column / 2, row / 2, seed);
        return grain < 0.3f ? 0 : 1 + Math.Min((int)((grain - 0.3f) / 0.7f * 6), 5);
    }

    private static SubListId AddTile(DisplayListBuilder builder, InkEffect effect, ColorF[] colors)
    {
        DisplayListBuilder tile = builder.BeginSubList();
        tile.ColorFilter = null;
        for (int color = 0; color < colors.Length; color++)
        {
            // The base color lies under the others, so that no seam opens between cells.
            var path = new PathBuilder();
            if (color == 0)
            {
                AddRectangle(path, 0, Cells, 0, Cells);
            }
            else
            {
                AddCells(path, effect, color);
            }

            tile.FillPath(tile.AddPath(path.ToPath()), tile.AddPaint(new SolidPaint(colors[color])));
        }

        return tile.EndSubList();
    }

    /// <summary>Adds the cells of a color: a rectangle for each run in a row, made higher while the next row has the same run.</summary>
    private static void AddCells(PathBuilder path, InkEffect effect, int color)
    {
        var open = new List<(int Start, int End, int Top)>();
        for (int row = 0; row <= Cells; row++)
        {
            var next = new List<(int Start, int End, int Top)>();
            int start = -1;
            for (int column = 0; row < Cells && column <= Cells; column++)
            {
                bool isSet = column < Cells && GetColor(effect, column, row) == color;
                if (isSet && start < 0)
                {
                    start = column;
                }
                else if (!isSet && start >= 0)
                {
                    int above = open.FindIndex(run => run.Start == start && run.End == column);
                    next.Add((start, column, above < 0 ? row : open[above].Top));
                    if (above >= 0)
                    {
                        open.RemoveAt(above);
                    }

                    start = -1;
                }
            }

            foreach ((int left, int right, int top) in open)
            {
                AddRectangle(path, left, right, top, row);
            }

            open = next;
        }
    }

    private static void AddRectangle(PathBuilder path, int left, int right, int top, int bottom)
    {
        _ = path
            .MoveTo(new Vector2(left * CellSize, top * CellSize))
            .LineTo(new Vector2(right * CellSize, top * CellSize))
            .LineTo(new Vector2(right * CellSize, bottom * CellSize))
            .LineTo(new Vector2(left * CellSize, bottom * CellSize))
            .Close();
    }

    /// <summary>Gets smooth noise from 0 to 1 that repeats after a tile in both directions.</summary>
    /// <param name="column">The column; it may be beyond the tile.</param>
    /// <param name="row">The row; it may be beyond the tile.</param>
    /// <param name="across">How many values lie across the tile.</param>
    /// <param name="down">How many values lie down the tile.</param>
    /// <param name="seed">The seed.</param>
    private static float Noise(int column, int row, int across, int down, uint seed)
    {
        float x = column % Cells * across / (float)Cells;
        float y = row % Cells * down / (float)Cells;
        int left = (int)x;
        int top = (int)y;
        float right = Smooth(x - left);
        float below = Smooth(y - top);
        float upper = Mix(Hash(left, top, seed), Hash((left + 1) % across, top, seed), right);
        float lower = Mix(Hash(left, (top + 1) % down, seed), Hash((left + 1) % across, (top + 1) % down, seed), right);
        return Mix(upper, lower, below);
    }

    private static float Smooth(float value)
    {
        return value * value * (3 - (2 * value));
    }

    private static float Mix(float from, float to, float share)
    {
        return from + ((to - from) * share);
    }

    /// <summary>Gets a number from 0 to below 1 for a place.</summary>
    private static float Hash(int x, int y, uint seed)
    {
        uint value = seed + ((uint)x * 0x8DA6B343) + ((uint)y * 0xD8163841);
        value = (value ^ (value >> 15)) * 0x2C1B3C6D;
        value = (value ^ (value >> 12)) * 0x297A2D39;
        value ^= value >> 15;
        return (value >> 8) / 16777216f;
    }
}
