// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Text;
using PowerSharp.Tables;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Tables;

/// <summary>What the content of cells or columns needs, in EMU with the margins.</summary>
/// <param name="Minimum">The width in which no word is broken.</param>
/// <param name="Maximum">The width in which no paragraph wraps.</param>
internal readonly record struct ContentWidth(long Minimum, long Maximum);

/// <summary>The widths that the content of a table needs.</summary>
/// <param name="Cells">The cells and merged areas that are shown, with their widths.</param>
/// <param name="Columns">The widths of the columns; what a merged cell needs more is spread over its columns.</param>
internal sealed record TableContentWidths(IReadOnlyList<(TableRange Area, ContentWidth Width)> Cells, IReadOnlyList<ContentWidth> Columns);

/// <summary>Measures the smallest and the largest width that the content of cells needs (FR-TBL-150, spec 13 section 6.10).</summary>
internal static class ContentWidthMeasurer
{
    private const long MinTextWidth = 2 * 12700;

    // Less than any character, so that every segment is measured by how far it reaches beyond it.
    private const float NarrowWidth = 1f / 64;

    /// <summary>Measures a table with the current font sizes.</summary>
    internal static TableContentWidths Measure(Table table, IFontProvider fonts, CancellationToken cancellationToken)
    {
        var minimum = CellTextMeasurer.Create(fonts, TextLayoutOptions.Default with { BreakWords = false }, cancellationToken);
        var maximum = CellTextMeasurer.Create(fonts, cancellationToken: cancellationToken);
        List<PlacedCell> cells = TableLayoutEngine.FindCells(table, cancellationToken);
        TableLayout? layout = null;
        var widths = new List<(TableRange Area, ContentWidth Width)>(cells.Count);
        foreach (PlacedCell cell in cells)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ContentWidth text;
            if (cell.Box.VerticalType == LayoutVerticalType.Horizontal)
            {
                float margins = (float)new Length(cell.MarginWidth).ToPoints();
                float narrow = NarrowWidth + minimum.Measure(cell.Cell, cell.Box, new SizeF(margins + NarrowWidth, 0)).Layout.Overflow.ExcessWidthPt;
                float wide = maximum.Measure(
                    cell.Cell,
                    cell.Box,
                    new SizeF(margins + NarrowWidth, 0),
                    static box => box with { Wrap = false, Autofit = new LayoutAutofit(LayoutAutofitKind.Shape) }).Layout.Autofit?.RequiredWidthPt - margins ?? narrow;
                text = new ContentWidth(ToEmu(narrow), ToEmu(Math.Max(narrow, wide)));
            }
            else
            {
                // Vertical text wraps to the height of its cell, so that its lines take one width.
                layout ??= TableLayoutEngine.Build(table, maximum, cancellationToken).Layout;
                float height = (float)layout.GetCell(cell.Area.Row, cell.Area.Column).Bounds.Height.ToPoints();
                long lines = ToEmu(maximum.Measure(cell.Cell, cell.Box, new SizeF(0, height)).BlockHeight);
                text = new ContentWidth(lines, lines);
            }

            long least = cell.Area.ColumnSpan * MinTextWidth;
            widths.Add((cell.Area, new ContentWidth(cell.MarginWidth + Math.Max(least, text.Minimum), cell.MarginWidth + Math.Max(least, text.Maximum))));
        }

        return new TableContentWidths(widths, CombineColumns(table.Columns.Count, widths));
    }

    /// <summary>
    /// Gets the widths of columns: the largest of their own cells. What a cell over several columns needs more is spread in proportion to their maximum
    /// widths, cells over fewer columns first.
    /// </summary>
    internal static ContentWidth[] CombineColumns(int count, IReadOnlyList<(TableRange Area, ContentWidth Width)> cells)
    {
        long[] minimum = new long[count];
        long[] maximum = new long[count];
        foreach ((TableRange area, ContentWidth width) in cells.Where(static cell => cell.Area.ColumnSpan == 1))
        {
            minimum[area.Column] = Math.Max(minimum[area.Column], width.Minimum);
            maximum[area.Column] = Math.Max(maximum[area.Column], width.Maximum);
        }

        foreach ((TableRange area, ContentWidth width) in cells.Where(static cell => cell.Area.ColumnSpan > 1).OrderBy(static cell => cell.Area.ColumnSpan))
        {
            long[] weights = maximum[area.Column..(area.LastColumn + 1)];
            Spread(maximum.AsSpan(area.Column, area.ColumnSpan), width.Maximum, weights);
            Spread(minimum.AsSpan(area.Column, area.ColumnSpan), width.Minimum, weights);
        }

        var columns = new ContentWidth[count];
        for (int i = 0; i < count; i++)
        {
            columns[i] = new ContentWidth(minimum[i], Math.Max(minimum[i], maximum[i]));
        }

        return columns;
    }

    private static void Spread(Span<long> columns, long required, long[] weights)
    {
        long excess = required;
        foreach (long width in columns)
        {
            excess -= width;
        }

        if (excess <= 0)
        {
            return;
        }

        Int128 total = 0;
        foreach (long weight in weights)
        {
            total += weight;
        }

        long rest = excess;
        for (int i = 0; i < columns.Length; i++)
        {
            long share = i == columns.Length - 1 ? rest : (long)(total == 0 ? excess / columns.Length : (Int128)excess * weights[i] / total);
            columns[i] += share;
            rest -= share;
        }
    }

    // Rounded up to more than the layout measured, so that the text does not wrap in the width by rounding.
    private static long ToEmu(float points)
    {
        return Length.FromPoints(Math.Min(Math.Ceiling((points * 100) + 0.5) / 100, Length.MaxCoordinate.ToPoints())).Emu;
    }
}
