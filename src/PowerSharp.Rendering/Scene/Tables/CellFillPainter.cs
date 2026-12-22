// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tables;
using PowerSharp.Tables;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Draws the background of a table and the fills of its cells, each merged area once (RR-TBL-003). The background lies under all cells and shows through
/// those without a fill and with a translucent one, as in PowerPoint.
/// </summary>
internal static class CellFillPainter
{
    internal static void Paint(TableScene scene)
    {
        EffectiveTableFormat format = scene.Table.GetEffectiveTableFormat();
        SizeF size = TableScene.ToSize(scene.Content.Layout.Size.Width, scene.Content.Layout.Size.Height);
        Fill(scene, format.StyleBackground.Value, size, scene.ToPage);
        Fill(scene, format.Background.Value, size, scene.ToPage);
        foreach (CellLayout cell in scene.Content.Layout.Cells)
        {
            scene.Element.Page.CancellationToken.ThrowIfCancellationRequested();
            Fill(
                scene,
                scene.Table.GetEffectiveCellFormat(cell.Row, cell.Column).Fill.Value,
                TableScene.ToSize(cell.Bounds.Width, cell.Bounds.Height),
                scene.GetCellTransform(cell));
        }
    }

    private static void Fill(TableScene scene, Fill fill, SizeF size, Matrix3x2 transform)
    {
        if (fill is NoFill || size.Width <= 0 || size.Height <= 0)
        {
            return;
        }

        PageBuildState page = scene.Element.Page;
        using BuilderScope scope = page.Builder.Transform(transform);
        _ = page.Components.TryFill(
            page,
            new FillArea(fill, TableScene.GetRectangle(size), size, page.Colors.Theme, scene.Element.Ref) { ToPage = transform, Shape = scene.Table });
    }
}