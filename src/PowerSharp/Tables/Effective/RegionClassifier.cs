// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;

namespace PowerSharp.Tables.Effective;

/// <summary>
/// The style regions of a cell (spec 13 sections 6.2 and 6.3, FR-TBL-080, FR-TBL-089). Rows and columns are the logical ones, so a right-to-left table is classified
/// like any other: its column 0 is the first column, although it is drawn on the right.
/// </summary>
internal static class RegionClassifier
{
    // From the lowest precedence to the highest.
    private static readonly TableRegion[] s_order =
    [
        TableRegion.WholeTable, TableRegion.Band1Vertical, TableRegion.Band2Vertical, TableRegion.Band1Horizontal, TableRegion.Band2Horizontal,
        TableRegion.LastColumn, TableRegion.FirstColumn, TableRegion.LastRow, TableRegion.FirstRow,
        TableRegion.SouthEastCell, TableRegion.SouthWestCell, TableRegion.NorthEastCell, TableRegion.NorthWestCell,
    ];

    /// <summary>Gets the regions of a cell; a cell of a merged area has the regions of the origin of the area (FR-TBL-086).</summary>
    /// <returns>The regions from the lowest to the highest precedence of section 6.3.</returns>
    internal static IReadOnlyList<TableRegion> Classify(Table table, int row, int column)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, table.Rows.Count);
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, table.Columns.Count);
        TableRange area = table.GetMergeArea(row, column) ?? new TableRange(row, column, 1, 1);
        return Classify(area, table.Rows.Count, table.Columns.Count, table.Options);
    }

    internal static IReadOnlyList<TableRegion> Classify(int row, int column, int rows, int columns, TableOptions options)
    {
        return Classify(new TableRange(row, column, 1, 1), rows, columns, options);
    }

    /// <summary>
    /// The regions of a cell or merge area, from the lowest to the highest precedence, as PowerPoint 16.0 applies them: the bands of the
    /// origin, and every first or last row and column, with their corners, that the area reaches.
    /// </summary>
    internal static IReadOnlyList<TableRegion> Classify(TableRange area, int rows, int columns, TableOptions options)
    {
        int mask = Mask(area, rows, columns, options);
        var regions = new List<TableRegion>(BitOperations.PopCount((uint)mask));
        foreach (TableRegion region in s_order)
        {
            if ((mask & (1 << (int)region)) != 0)
            {
                regions.Add(region);
            }
        }

        return regions;
    }

    /// <summary>Gets the regions of <see cref="Classify(TableRange, int, int, TableOptions)"/> as bits, one for each value of <see cref="TableRegion"/>.</summary>
    internal static int Mask(TableRange area, int rows, int columns, TableOptions options)
    {
        bool firstRow = options.FirstRow && area.Row == 0;
        bool lastRow = options.LastRow && area.LastRow == rows - 1;
        bool firstColumn = options.FirstColumn && area.Column == 0;
        bool lastColumn = options.LastColumn && area.LastColumn == columns - 1;
        int mask = 1 << (int)TableRegion.WholeTable;
        if (options.BandedColumns && Band(area.Column, options.FirstColumn, options.LastColumn && area.Column == columns - 1) is { } columnBand)
        {
            mask |= 1 << (int)(columnBand == 0 ? TableRegion.Band1Vertical : TableRegion.Band2Vertical);
        }

        if (options.BandedRows && Band(area.Row, options.FirstRow, options.LastRow && area.Row == rows - 1) is { } rowBand)
        {
            mask |= 1 << (int)(rowBand == 0 ? TableRegion.Band1Horizontal : TableRegion.Band2Horizontal);
        }

        mask |= Bit(lastColumn, TableRegion.LastColumn) | Bit(firstColumn, TableRegion.FirstColumn) | Bit(lastRow, TableRegion.LastRow) | Bit(firstRow, TableRegion.FirstRow);
        mask |= Bit(lastRow && lastColumn, TableRegion.SouthEastCell) | Bit(lastRow && firstColumn, TableRegion.SouthWestCell);
        return mask | Bit(firstRow && lastColumn, TableRegion.NorthEastCell) | Bit(firstRow && firstColumn, TableRegion.NorthWestCell);
    }

    private static int Bit(bool applies, TableRegion region)
    {
        return applies ? 1 << (int)region : 0;
    }

    private static int? Band(int index, bool hasFirst, bool isLast)
    {
        int k = index - (hasFirst ? 1 : 0);
        return k < 0 || isLast ? null : k % 2;
    }
}
