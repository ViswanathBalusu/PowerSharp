// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tables;
using PowerSharp.Tables;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Draws the background of a table and the fills of its cells, each merged area once (RR-TBL-003). The background lies under all cells and shows through
/// those without a fill and with a translucent one, as in PowerPoint. The light on cells with a 3D format comes after all fills (RR-TBL-002).
/// </summary>
internal static class CellFillPainter
{
    // How far an opaque fill reaches under a neighbor that is painted after it: more than one pixel from 72 dpi on.
    private const long UnderlapEmu = 12700;

    internal static void Paint(TableScene scene)
    {
        EffectiveTableFormat format = scene.Table.GetEffectiveTableFormat();
        SizeF size = TableScene.ToSize(scene.Content.Layout.Size.Width, scene.Content.Layout.Size.Height);
        Fill(scene, format.StyleBackground.Value, size, scene.ToPage);
        Fill(scene, format.Background.Value, size, scene.ToPage);
        PaintCells(scene);
    }

    // Cells of one solid color are one path, so that the anti-aliasing of their common edges does not let the ground show as a line. Between two colors the
    // first one reaches under the second, where both are opaque. PowerPoint 16.0 shows neither line. Other fills depend on the box of their cell.
    private static void PaintCells(TableScene scene)
    {
        IReadOnlyList<CellLayout> cells = scene.Content.Layout.Cells;
        var groups = new List<SolidGroup>();
        var byFill = new Dictionary<SolidFill, SolidGroup>();
        var groupOf = new SolidGroup?[cells.Count];
        int[,] owners = new int[scene.Table.Rows.Count, scene.Table.Columns.Count];
        var others = new List<(CellLayout Cell, Fill Fill)>();
        var lights = new List<CellLightPainter>();
        for (int i = 0; i < cells.Count; i++)
        {
            scene.Element.Page.CancellationToken.ThrowIfCancellationRequested();
            CellLayout cell = cells[i];
            for (int r = cell.Row; r < cell.Row + cell.RowSpan; r++)
            {
                for (int c = cell.Column; c < cell.Column + cell.ColumnSpan; c++)
                {
                    owners[r, c] = i;
                }
            }

            EffectiveCellFormat format = scene.Table.GetEffectiveCellFormat(cell.Row, cell.Column);
            Fill fill = format.Fill.Value;
            if (CellLightPainter.Of(scene, cell, format) is { } light)
            {
                lights.Add(light);
                if (!light.IsOpaque)
                {
                    continue;
                }
            }

            if (fill is SolidFill solid)
            {
                if (!byFill.TryGetValue(solid, out SolidGroup? group))
                {
                    group = new SolidGroup(solid, IsOpaque(solid));
                    byFill.Add(solid, group);
                    groups.Add(group);
                }

                groupOf[i] = group;
            }
            else if (fill is not NoFill)
            {
                others.Add((cell, fill));
            }
        }

        // The opaque colors come first, so that nothing reaches under a translucent one.
        groups.Sort(static (x, y) => x.IsOpaque == y.IsOpaque ? 0 : x.IsOpaque ? -1 : 1);
        for (int i = 0; i < groups.Count; i++)
        {
            groups[i].Order = i;
        }

        for (int i = 0; i < cells.Count; i++)
        {
            if (groupOf[i] is not { } group)
            {
                continue;
            }

            CellLayout cell = cells[i];
            long left = cell.Bounds.X.Emu;
            long top = cell.Bounds.Y.Emu;
            long right = left + cell.Bounds.Width.Emu;
            long bottom = top + cell.Bounds.Height.Emu;
            group.Add(left, top, right, bottom);
            if (!group.IsOpaque)
            {
                continue;
            }

            foreach (int next in Neighbors(cell, owners))
            {
                if (groupOf[next] is not { IsOpaque: true } other || other.Order <= group.Order)
                {
                    continue;
                }

                Rect2D bounds = cells[next].Bounds;
                long x = bounds.X.Emu;
                long y = bounds.Y.Emu;
                long x2 = x + bounds.Width.Emu;
                long y2 = y + bounds.Height.Emu;
                long across = Math.Min(UnderlapEmu, bounds.Width.Emu / 2);
                long down = Math.Min(UnderlapEmu, bounds.Height.Emu / 2);
                if (x == right || x2 == left)
                {
                    group.Add(x == right ? right : left - across, Math.Max(top, y), x == right ? right + across : left, Math.Min(bottom, y2));
                }
                else
                {
                    group.Add(Math.Max(left, x), y == bottom ? bottom : top - down, Math.Min(right, x2), y == bottom ? bottom + down : top);
                }
            }
        }

        SizeF size = TableScene.ToSize(scene.Content.Layout.Size.Width, scene.Content.Layout.Size.Height);
        foreach (SolidGroup group in groups)
        {
            Fill(scene, group.Fill, group.Path.ToPath(), size, scene.ToPage);
        }

        foreach ((CellLayout cell, Fill fill) in others)
        {
            Fill(scene, fill, TableScene.ToSize(cell.Bounds.Width, cell.Bounds.Height), scene.GetCellTransform(cell));
        }

        foreach (CellLightPainter light in lights)
        {
            light.Paint();
        }
    }

    // The cells next to a cell, each once.
    private static IEnumerable<int> Neighbors(CellLayout cell, int[,] owners)
    {
        int lastRow = cell.Row + cell.RowSpan;
        int lastColumn = cell.Column + cell.ColumnSpan;
        foreach (int column in new[] { cell.Column - 1, lastColumn })
        {
            for (int r = cell.Row, previous = -1; column >= 0 && column < owners.GetLength(1) && r < lastRow; r++)
            {
                if (owners[r, column] != previous)
                {
                    previous = owners[r, column];
                    yield return previous;
                }
            }
        }

        foreach (int row in new[] { cell.Row - 1, lastRow })
        {
            for (int c = cell.Column, previous = -1; row >= 0 && row < owners.GetLength(0) && c < lastColumn; c++)
            {
                if (owners[row, c] != previous)
                {
                    previous = owners[row, c];
                    yield return previous;
                }
            }
        }
    }

    private static bool IsOpaque(SolidFill fill)
    {
        return !fill.Color.Transforms.Any(static transform =>
            transform.Kind is ColorTransformKind.Alpha or ColorTransformKind.AlphaModulation or ColorTransformKind.AlphaOffset);
    }

    private static void Fill(TableScene scene, Fill fill, SizeF size, Matrix3x2 transform)
    {
        if (fill is NoFill || size.Width <= 0 || size.Height <= 0)
        {
            return;
        }

        Fill(scene, fill, TableScene.GetRectangle(size), size, transform);
    }

    internal static void Fill(TableScene scene, Fill fill, Path path, SizeF size, Matrix3x2 transform)
    {
        PageBuildState page = scene.Element.Page;
        using BuilderScope scope = page.Builder.Transform(transform);
        _ = page.Components.TryFill(
            page,
            new FillArea(fill, path, size, page.Colors.Theme, scene.Element.Ref) { ToPage = transform, Shape = scene.Table });
    }

    // The rectangles of one solid color, all wound the same way, in the space of the table.
    private sealed class SolidGroup(SolidFill fill, bool isOpaque)
    {
        internal SolidFill Fill { get; } = fill;

        internal bool IsOpaque { get; } = isOpaque;

        internal int Order { get; set; }

        internal PathBuilder Path { get; } = new();

        internal void Add(long left, long top, long right, long bottom)
        {
            if (right <= left || bottom <= top)
            {
                return;
            }

            float x = (float)new Length(left).ToPoints();
            float y = (float)new Length(top).ToPoints();
            float x2 = (float)new Length(right).ToPoints();
            float y2 = (float)new Length(bottom).ToPoints();
            _ = Path.MoveTo(new Vector2(x, y)).LineTo(new Vector2(x2, y)).LineTo(new Vector2(x2, y2)).LineTo(new Vector2(x, y2)).Close();
        }
    }
}
