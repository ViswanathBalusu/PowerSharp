// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Objects;

using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering.Scene;

// The procedural textures of the ink effects (RR-MED-012): a tile of the base color with flecks of the two accents, placed by a fixed sequence, so every
// run draws the same.
internal static class InkEffectTextures
{
    private const float TileSize = 12f;
    private const int Flecks = 36;

    internal static PaintId Add(DisplayListBuilder builder, InkEffect effect, float alpha)
    {
        (ColorF baseColor, ColorF light, ColorF dark) = InkEffectBaseColors.Of(effect);
        DisplayListBuilder tile = builder.BeginSubList();
        Square(tile, 0, 0, TileSize, baseColor with { A = alpha });
        uint state = (uint)effect * 2654435761u;
        for (int i = 0; i < Flecks; i++)
        {
            float x = Next(ref state) * (TileSize - 1.5f);
            float y = Next(ref state) * (TileSize - 1.5f);
            float side = 0.4f + (Next(ref state) * 1.1f);
            Square(tile, x, y, side, ((i & 1) == 0 ? light : dark) with { A = alpha });
        }

        SubListId list = tile.EndSubList();
        return builder.AddPaint(PatternPaint.FromSubList(list, new RectangleF(0, 0, TileSize, TileSize)));
    }

    private static float Next(ref uint state)
    {
        state = (state * 1664525u) + 1013904223u;
        return (state >> 8) / 16777216f;
    }

    private static void Square(DisplayListBuilder builder, float x, float y, float side, ColorF color)
    {
        var path = new PathBuilder()
            .MoveTo(new Vector2(x, y))
            .LineTo(new Vector2(x + side, y))
            .LineTo(new Vector2(x + side, y + side))
            .LineTo(new Vector2(x, y + side))
            .Close()
            .ToPath();
        builder.FillPath(builder.AddPath(path), builder.AddPaint(new SolidPaint(color)));
    }
}
