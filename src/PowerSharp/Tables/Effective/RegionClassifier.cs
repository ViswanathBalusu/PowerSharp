// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Tables.Effective;

/// <summary>
/// The style regions of a cell (spec 13 sections 6.2 and 6.3, FR-TBL-080, FR-TBL-089). Rows and columns are the logical ones, so a right-to-left table is classified
/// like any other: its column 0 is the first column, although it is drawn on the right.
/// </summary>
internal static class RegionClassifier
{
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
        bool firstRow = options.FirstRow && area.Row == 0;
        bool lastRow = options.LastRow && area.LastRow == rows - 1;
        bool firstColumn = options.FirstColumn && area.Column == 0;
        bool lastColumn = options.LastColumn && area.LastColumn == columns - 1;
        var regions = new List<TableRegion>(8) { TableRegion.WholeTable };
        if (options.BandedColumns && Band(area.Column, options.FirstColumn, options.LastColumn && area.Column == columns - 1) is { } columnBand)
        {
            regions.Add(columnBand == 0 ? TableRegion.Band1Vertical : TableRegion.Band2Vertical);
        }

        if (options.BandedRows && Band(area.Row, options.FirstRow, options.LastRow && area.Row == rows - 1) is { } rowBand)
        {
            regions.Add(rowBand == 0 ? TableRegion.Band1Horizontal : TableRegion.Band2Horizontal);
        }

        Add(regions, lastColumn, TableRegion.LastColumn);
        Add(regions, firstColumn, TableRegion.FirstColumn);
        Add(regions, lastRow, TableRegion.LastRow);
        Add(regions, firstRow, TableRegion.FirstRow);
        Add(regions, lastRow && lastColumn, TableRegion.SouthEastCell);
        Add(regions, lastRow && firstColumn, TableRegion.SouthWestCell);
        Add(regions, firstRow && lastColumn, TableRegion.NorthEastCell);
        Add(regions, firstRow && firstColumn, TableRegion.NorthWestCell);
        return regions;
    }

    // 0 for the first band, 1 for the second, null for the header or first column and for the total row or last column.
    private static int? Band(int index, bool hasFirst, bool isLast)
    {
        int k = index - (hasFirst ? 1 : 0);
        return k < 0 || isLast ? null : k % 2;
    }

    private static void Add(List<TableRegion> regions, bool applies, TableRegion region)
    {
        if (applies)
        {
            regions.Add(region);
        }
    }
}
