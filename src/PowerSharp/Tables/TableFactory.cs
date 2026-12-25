// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;

namespace PowerSharp.Tables;

/// <summary>Makes the tables of <c>ShapeCollection.AddTable</c>, of the operation <c>addTable</c> and of outlines (spec 13 section 6.11, FR-TBL-100).</summary>
internal static class TableFactory
{
    /// <summary>The height of a new row: one line of 18 points with the default margins.</summary>
    internal const long DefaultRowHeightEmu = 370_840;

    // The slide of a new presentation, for a group that is in none.
    private static readonly Size2D s_defaultSlide = new(new Length(12_192_000), new Length(6_858_000));

    /// <summary>
    /// The frame of a new table. A missing or zero width is two thirds of the width of the slide, which PowerPoint 16 gives on every slide size; without bounds the table is in the middle of the slide. A
    /// zero height is the default height of the rows.
    /// </summary>
    internal static Rect2D GetBounds(Rect2D? bounds, int rows, Presentation? presentation)
    {
        Size2D slide = presentation?.SlideSize is { } size ? new Size2D(size.Width, size.Height) : s_defaultSlide;
        Length width = bounds is { } b && b.Width > Length.Zero ? b.Width : new Length(slide.Width.Emu * 2 / 3);
        Length height = bounds is { } h && h.Height > Length.Zero ? h.Height : new Length(Math.Min(rows * DefaultRowHeightEmu, Length.MaxCoordinate.Emu));
        Point2D place = bounds?.Location ?? new Point2D(new Length((slide.Width.Emu - width.Emu) / 2), new Length(Math.Max(0, (slide.Height.Emu - height.Emu) / 2)));
        return new Rect2D(place, new Size2D(width, height));
    }

    /// <summary>Shares a length over equal parts; the last one takes the remainder.</summary>
    internal static Length[] Share(Length total, int count)
    {
        var parts = new Length[count];
        Array.Fill(parts, new Length(total.Emu / count));
        parts[^1] = new Length(total.Emu - (total.Emu / count * (count - 1)));
        return parts;
    }

    /// <summary>Makes a detached table whose cells have an empty text in the default language and whose columns and rows have identifiers. The frame has the size of the grid.</summary>
    internal static Table Create(IReadOnlyList<Length> columnWidths, IReadOnlyList<Length> rowHeights, Point2D location, Presentation? presentation)
    {
        var table = new Table(columnWidths, rowHeights);
        string language = (presentation?.TextOptions ?? TextOptions.Default).DefaultLanguage;
        Guid seed = presentation?.Ids.Seed ?? Guid.Empty;
        var columnIds = new TableIdAllocator(seed, "colId", []);
        var rowIds = new TableIdAllocator(seed, "rowId", []);
        long width = 0;
        long height = 0;
        foreach (TableColumn column in table.Columns)
        {
            column.ColumnId = columnIds.Next();
            width += column.Width.Emu;
        }

        foreach (TableRow row in table.Rows)
        {
            row.RowId = rowIds.Next();
            height += row.Height.Emu;
            foreach (TableCell cell in row.Cells)
            {
                cell.EnsureTextBody().Paragraphs[0].EndProperties.Language = language;
            }
        }

        var extent = new Size2D(new Length(Math.Min(width, Length.MaxCoordinate.Emu)), new Length(Math.Min(height, Length.MaxCoordinate.Emu)));
        table.Transform = new Shapes.DeclaredTransform(location, extent, null, null, null);
        return table;
    }

    /// <summary>Fits a table of a slide to its content; returns the cells whose words are wider than the cell, and whether the table has the height.</summary>
    internal static (IReadOnlyList<TableRange> Overflowing, bool FitsHeight) Fit(Table table, TableFitMode mode, ITableAutoFitter fitter, Length? height, Length slideHeight, CancellationToken cancellationToken)
    {
        IReadOnlyList<TableRange> overflowing = mode is TableFitMode.Columns or TableFitMode.Both ? fitter.FitColumns(table, null, cancellationToken) : [];
        bool fits = true;
        if (mode is TableFitMode.ShrinkText or TableFitMode.Both)
        {
            Length top = table.Transform?.Offset is { } offset ? offset.Y : Length.Zero;
            var target = new Length(Math.Clamp(height?.Emu ?? (slideHeight.Emu - top.Emu), 1, Length.MaxCoordinate.Emu));
            fits = fitter.ShrinkText(table, target, Length.FromPoints(10), cancellationToken);
        }

        return (overflowing, fits);
    }
}
