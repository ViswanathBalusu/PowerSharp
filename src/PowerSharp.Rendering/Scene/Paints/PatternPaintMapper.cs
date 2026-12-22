// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Scene;

/// <summary>What a pattern tile looks like; equal keys share one tile on a page.</summary>
internal readonly record struct PatternTileKey(PresetPatternMask Mask, ColorF Foreground, ColorF Background);

/// <summary>Turns pattern fills into paints (FR-SCN-096, RR-FMT-010).</summary>
/// <remarks>The cells are 0.75 pt wide and lie on the page from its corner: a pattern does not move, turn or grow with its shape.</remarks>
internal static class PatternPaintMapper
{
    private const float CellSize = 0.75f;
    private const float TileSize = PresetPatternMask.Cells * CellSize;

    private static readonly ColorF s_black = new(0, 0, 0, 1);
    private static readonly ColorF s_white = new(1, 1, 1, 1);

    /// <summary>Gets the paint. An unknown or absent preset gives its background color (FR-FMT-044).</summary>
    /// <param name="fill">The declared fill; without colors it is black on white.</param>
    /// <param name="page">The page, which keeps the tiles.</param>
    /// <param name="colors">The theme that resolves the colors.</param>
    /// <param name="commandToPage">The matrix from the space of the drawing commands to the page.</param>
    /// <param name="mode">The mode of the path that is filled.</param>
    /// <param name="role">What the paint is used for.</param>
    internal static Paint Map(PatternFill fill, PageBuildState page, EffectiveTheme colors, in Matrix3x2 commandToPage, PathFillMode mode = PathFillMode.Normal, PaintRole role = PaintRole.Fill)
    {
        // The tile is kept for the page, so its colors are changed here and not when it is recorded.
        DisplayListColorFilter? filter = page.Builder.ColorFilter;
        ColorF background = PathFillModeColors.Apply(fill.Background is { } back ? colors.Resolve(back) : s_white, mode);
        background = filter?.Map(background, role) ?? background;
        if (PresetPatternMask.Of(fill.Pattern) is not { } mask)
        {
            return new SolidPaint(background);
        }

        ColorF foreground = PathFillModeColors.Apply(fill.Foreground is { } front ? colors.Resolve(front) : s_black, mode);
        foreground = filter?.Map(foreground, role) ?? foreground;
        var key = new PatternTileKey(mask, foreground, background);
        if (!page.PatternTiles.TryGetValue(key, out SubListId tile))
        {
            tile = AddTile(page.Builder, key);
            page.PatternTiles.Add(key, tile);
        }

        // The matrix of a shape only turns, mirrors and moves, so the inverse exists.
        Matrix3x2 pageToCommand = Matrix3x2.Invert(commandToPage, out Matrix3x2 inverse) ? inverse : Matrix3x2.Identity;
        return PatternPaint.FromSubList(tile, new RectangleF(0, 0, TileSize, TileSize), pageToCommand);
    }

    private static SubListId AddTile(DisplayListBuilder builder, in PatternTileKey key)
    {
        bool isSmooth = key.Mask.Edge != 0;
        ColorF line = isSmooth ? Mix(key, PresetPatternMask.SmoothLine) : key.Foreground;
        ulong drawn = key.Mask.Foreground | key.Mask.Edge;
        DisplayListBuilder tile = builder.BeginSubList();
        tile.ColorFilter = null;

        // An opaque pattern lies on a whole background, so that no seam can open between cells. Where a color is transparent, a cell has only
        // its own color, not one above the other.
        bool isOpaque = key.Foreground.A >= 1 && key.Background.A >= 1;
        FillCells(tile, isOpaque ? ulong.MaxValue : ~drawn, key.Background);
        FillCells(tile, key.Mask.Edge, isSmooth ? Mix(key, PresetPatternMask.SmoothEdge) : key.Background);
        FillCells(tile, key.Mask.Foreground, line);
        return tile.EndSubList();
    }

    private static void FillCells(DisplayListBuilder builder, ulong cells, ColorF color)
    {
        if (cells == 0 || color.A <= 0)
        {
            return;
        }

        var path = new PathBuilder();
        if (cells == ulong.MaxValue)
        {
            AddRectangle(path, 0, PresetPatternMask.Cells, 0, PresetPatternMask.Cells);
        }
        else
        {
            for (int row = 0; row < PresetPatternMask.Cells; row++)
            {
                AddRow(path, row, (byte)(cells >> (8 * (PresetPatternMask.Cells - 1 - row))));
            }
        }

        builder.FillPath(builder.AddPath(path.ToPath()), builder.AddPaint(new SolidPaint(color)));
    }

    private static void AddRow(PathBuilder path, int row, byte cells)
    {
        int start = -1;
        for (int column = 0; column <= PresetPatternMask.Cells; column++)
        {
            bool isSet = column < PresetPatternMask.Cells && (cells & (0x80 >> column)) != 0;
            if (isSet && start < 0)
            {
                start = column;
            }
            else if (!isSet && start >= 0)
            {
                AddRectangle(path, start, column, row, row + 1);
                start = -1;
            }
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

    /// <summary>Mixes the colors as they are seen: a transparent one counts less.</summary>
    private static ColorF Mix(in PatternTileKey key, float share)
    {
        ColorF front = key.Foreground;
        ColorF back = key.Background;
        float alpha = (front.A * share) + (back.A * (1 - share));
        return alpha <= 0
            ? default
            : new ColorF(Channel(front.R, back.R), Channel(front.G, back.G), Channel(front.B, back.B), alpha);

        float Channel(float a, float b)
        {
            return ((a * front.A * share) + (b * back.A * (1 - share))) / alpha;
        }
    }
}
