// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;

namespace PowerSharp.Tables.Effective;

// The regions of a cell and of its four neighbors, and the sides of the table that it touches.
internal readonly record struct PlainCellKey(int Own, int Left, int Top, int Right, int Bottom, int Sides);

/// <summary>
/// The effective formatting of one table at one presentation version (FR-TBL-088): <see cref="EffectiveCache"/> drops it when the table, a style
/// or the theme changes. Cells are resolved on demand and shared by all readers.
/// </summary>
internal sealed class TableFormatCache
{
    private static readonly EffectiveGroup<Table, TableFormatCache> s_formats = new("TableFormats", static table => new TableFormatCache(table));

    private readonly TableResolution _resolution;
    private readonly EffectiveCellFormat?[] _cells;

    // Cells that are neither merged nor formatted, and have such neighbors, differ only in their regions and in the sides of the table they touch: they
    // share one value.
    private readonly ConcurrentDictionary<PlainCellKey, EffectiveCellFormat> _plain = new();
    private readonly ConcurrentDictionary<TableRegion, EffectiveRegionFormat> _regions = new();
    private EffectiveTableFormat? _table;

    private TableFormatCache(Table table)
    {
        _resolution = new TableResolution(table);
        _cells = new EffectiveCellFormat?[table.Rows.Count * table.Columns.Count];
    }

    internal static TableFormatCache Of(Table table)
    {
        return s_formats.Get(table);
    }

    internal EffectiveCellFormat Cell(int row, int column)
    {
        int index = (row * _resolution.Table.Columns.Count) + column;
        if (Volatile.Read(ref _cells[index]) is { } known)
        {
            return known;
        }

        EffectiveCellFormat computed = KeyOfPlainCell(row, column) is { } key
            ? _plain.GetOrAdd(key, static (_, args) => args.Self.ComputeCell(args.Row, args.Column), (Self: this, Row: row, Column: column))
            : ComputeCell(row, column);
        return Interlocked.CompareExchange(ref _cells[index], computed, null) ?? computed;
    }

    internal EffectiveRegionFormat Region(TableRegion region)
    {
        return _regions.GetOrAdd(region, static (key, self) => self.ComputeRegion(key), this);
    }

    internal EffectiveTableFormat Table()
    {
        EffectiveTableFormat? existing = Volatile.Read(ref _table);
        if (existing is not null)
        {
            return existing;
        }

        var computed = new EffectiveTableFormat
        {
            Background = CellFillResolver.Background(_resolution),
            StyleBackground = CellFillResolver.StyleBackground(_resolution),
            Effects = CellFillResolver.Effects(_resolution),
        };
        return Interlocked.CompareExchange(ref _table, computed, null) ?? computed;
    }

    private PlainCellKey? KeyOfPlainCell(int row, int column)
    {
        Table table = _resolution.Table;
        int rows = table.Rows.Count;
        int columns = table.Columns.Count;
        TableOptions options = table.Options;
        bool plain = true;
        int MaskAt(int r, int c)
        {
            if (r < 0 || c < 0 || r >= rows || c >= columns)
            {
                return 0;
            }

            TableCell cell = table.Rows[r].CellList[c];
            plain &= cell.FormatOrNull is null or { IsEmpty: true } && !cell.MergeState.IsOrigin && !cell.MergeState.IsContinuation;
            return RegionClassifier.Mask(new TableRange(r, c, 1, 1), rows, columns, options);
        }

        var key = new PlainCellKey(
            MaskAt(row, column),
            MaskAt(row, column - 1),
            MaskAt(row - 1, column),
            MaskAt(row, column + 1),
            MaskAt(row + 1, column),
            (row == 0 ? 1 : 0) | (column == 0 ? 2 : 0) | (row == rows - 1 ? 4 : 0) | (column == columns - 1 ? 8 : 0));
        return plain ? key : null;
    }

    private EffectiveCellFormat ComputeCell(int row, int column)
    {
        // Fill, text and the box of a merge area are those of its origin (FR-TBL-086); borders are of the grid cell.
        TableRange area = _resolution.AreaOf(row, column);
        IReadOnlyList<TableRegion> regions = _resolution.RegionsOf(area);
        EffectiveCellBox box = CellBoxResolver.Resolve(_resolution.Table[area.Row, area.Column]);
        return new EffectiveCellFormat
        {
            Fill = CellFillResolver.Cell(_resolution, area),
            BorderLeft = BorderResolver.Edge(_resolution, row, column, CellEdge.Left),
            BorderRight = BorderResolver.Edge(_resolution, row, column, CellEdge.Right),
            BorderTop = BorderResolver.Edge(_resolution, row, column, CellEdge.Top),
            BorderBottom = BorderResolver.Edge(_resolution, row, column, CellEdge.Bottom),
            BorderDiagonalDown = BorderResolver.Diagonal(_resolution, row, column, down: true),
            BorderDiagonalUp = BorderResolver.Diagonal(_resolution, row, column, down: false),
            MarginLeft = box.MarginLeft,
            MarginRight = box.MarginRight,
            MarginTop = box.MarginTop,
            MarginBottom = box.MarginBottom,
            Anchor = box.Anchor,
            AnchorCenter = box.AnchorCenter,
            Vertical = box.Vertical,
            HorizontalOverflow = box.HorizontalOverflow,
            Cell3D = CellFillResolver.Cell3D(_resolution, area),
            Text = TableTextStyleProvider.Resolve(_resolution.Style, regions),
            Regions = Array.AsReadOnly<TableRegion>([.. regions]),
        };
    }

    // The definition of one region over that of the whole table; direct formatting of cells is not part of a region.
    private EffectiveRegionFormat ComputeRegion(TableRegion region)
    {
        TableRegion[] regions = region == TableRegion.WholeTable ? [region] : [TableRegion.WholeTable, region];
        TableStyle? style = _resolution.Style;
        StyledLine? Line(Func<TableBorderStyle, StyledLine?> read)
        {
            if (StylePartMerger.Find(style, regions, part => part.Cell?.Borders is { } borders ? read(borders) : null) is not { } found)
            {
                return null;
            }

            return TableStyleResolver.ResolveLine(found.Value, _resolution.Theme) is { } line ? new DirectStyledLine(line) : null;
        }

        return new EffectiveRegionFormat
        {
            Region = region,
            Fill = CellFillResolver.Region(_resolution, regions),
            Borders = new TableBorderStyle(
                Line(static b => b.Left),
                Line(static b => b.Right),
                Line(static b => b.Top),
                Line(static b => b.Bottom),
                Line(static b => b.InsideHorizontal),
                Line(static b => b.InsideVertical),
                Line(static b => b.DiagonalDown),
                Line(static b => b.DiagonalUp)),
            Text = TableTextStyleProvider.Resolve(style, regions),
        };
    }
}
