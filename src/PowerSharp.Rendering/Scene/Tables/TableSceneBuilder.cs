// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.AgentInterface;
using PowerSharp.Diagnostics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tables;
using PowerSharp.Tables;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>What the parts of a table are drawn with.</summary>
/// <param name="Element">The table as an element of the page.</param>
/// <param name="Table">The table.</param>
/// <param name="Content">Its layout with the texts.</param>
/// <param name="ToPage">The matrix from the space of the table, whose origin is its corner, to the page.</param>
internal sealed record TableScene(ElementContext Element, Table Table, TableContentLayout Content, Matrix3x2 ToPage)
{
    /// <summary>Gets the matrix from the space of a cell to the page.</summary>
    internal Matrix3x2 GetCellTransform(CellLayout cell)
    {
        return Matrix3x2.CreateTranslation((float)cell.Bounds.X.ToPoints(), (float)cell.Bounds.Y.ToPoints()) * ToPage;
    }

    internal static SizeF ToSize(Length width, Length height)
    {
        return new SizeF((float)width.ToPoints(), (float)height.ToPoints());
    }

    internal static Path GetRectangle(SizeF size)
    {
        return new PathBuilder()
            .MoveTo(default)
            .LineTo(new Vector2(size.Width, 0))
            .LineTo(new Vector2(size.Width, size.Height))
            .LineTo(new Vector2(0, size.Height))
            .Close()
            .ToPath();
    }
}

/// <summary>
/// Draws a table (RR-TBL-001, RR-TBL-002, RR-TBL-004): the background of its style and its fill, the fills of the cells, the borders and the diagonals,
/// which are the content of the one layer with the effects of the table, then the texts.
/// </summary>
internal sealed class TableSceneBuilder : IElementPart
{
    public void Emit(ElementContext element)
    {
        if (element.Shape is not Table { Rows.Count: > 0, Columns.Count: > 0 } table)
        {
            return;
        }

        PageBuildState page = element.Page;
        if (TableLayoutEngine.HasOtherFrameWidth(table))
        {
            page.ReportOnce(DiagnosticDescriptors.FrameWidthDiffersFromSum, element.Ref, element.Ref);
        }

        TableScene scene = element.Table;
        List<BorderLine> borders = BorderPainter.GetLines(scene);
        using (EmissionScope.Open(element.Builder))
        {
            if (element.Structure != ElementStructure.None)
            {
                element.Builder.BeginArtifact(ArtifactKind.Layout);
            }

            OpenEffects(scene, borders);
            CellFillPainter.Paint(scene);
            BorderPainter.Paint(scene, borders);
        }

        CellTextPlacer.Paint(scene);
        foreach (CellLayout cell in scene.Content.Layout.Cells)
        {
            if (ElementRef.TryOf(table[cell.Row, cell.Column], out ElementRef? reference))
            {
                var corner = Vector2.Transform(default, scene.GetCellTransform(cell));
                SizeF size = TableScene.ToSize(cell.Bounds.Width, cell.Bounds.Height);
                page.SubElements.Add(new SubElementMetrics(reference, new RectangleF(corner.X, corner.Y, size.Width, size.Height)));
            }
        }
    }

    /// <summary>Lays out a table.</summary>
    internal static TableScene CreateScene(ElementContext element, Table table)
    {
        PageBuildState page = element.Page;
        TextLayoutOptions options = SessionFonts.LayoutOptions(page.Options);
        var measurer = new CellTextMeasurer(
            page.TextInputs,
            input => page.Request.Caches.TextLayouts.GetOrLayout(input, page.Snapshot.Fonts, options, page.CancellationToken),
            input => page.Request.Caches.TextLayouts.GetLines(input, page.Snapshot.Fonts, options),
            page.CancellationToken);
        TableContentLayout content = TableLayoutEngine.Build(table, measurer, page.CancellationToken);
        return new TableScene(element, table, content, Matrix3x2.CreateTranslation(GetCorner(element)));
    }

    /// <summary>Gets how far the borders reach beyond the cells.</summary>
    internal static float GetOutset(List<BorderLine> borders)
    {
        float outset = 0;
        foreach (BorderLine border in borders)
        {
            outset = Math.Max(outset, border.Line.Alignment == PenAlignment.Inset ? border.Style.Width : border.Style.Width / 2);
        }

        return outset;
    }

    // PowerPoint turns and flips no table: it is drawn upright at the offset of its frame. Turning keeps the center, so the corner follows from it.
    private static Vector2 GetCorner(ElementContext element)
    {
        var half = new Vector2(element.Size.Width / 2, element.Size.Height / 2);
        return Vector2.Transform(half, element.Transform) - half;
    }

    private static void OpenEffects(TableScene scene, List<BorderLine> borders)
    {
        EffectProperties effects = scene.Table.GetEffectiveTableFormat().Effects.Value;
        SizeF size = TableScene.ToSize(scene.Content.Layout.Size.Width, scene.Content.Layout.Size.Height);
        bool hasHeads = borders.Exists(static border => border.Line.Head is not null || border.Line.Tail is not null);
        var scope = new EffectScope(scene.Element.Page, new EffectPlacement(scene.ToPage, size, GetOutset(borders)), () => TableScene.GetRectangle(size), scene.Element.Ref);
        _ = scope.Open(effects, hasBounds: !hasHeads);
    }
}
