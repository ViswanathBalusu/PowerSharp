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
        if (table.GetMergeArea(row, column) is { } area)
        {
            (row, column) = (area.Row, area.Column);
        }

        return Classify(row, column, table.Rows.Count, table.Columns.Count, table.Options);
    }

    /// <summary>Gets the regions of the position of a grid, without looking at merged areas.</summary>
    /// <returns>The regions from the lowest to the highest precedence of section 6.3.</returns>
    internal static IReadOnlyList<TableRegion> Classify(int row, int column, int rows, int columns, TableOptions options)
    {
        bool firstRow = options.FirstRow && row == 0;
        bool lastRow = options.LastRow && row == rows - 1;
        bool firstColumn = options.FirstColumn && column == 0;
        bool lastColumn = options.LastColumn && column == columns - 1;
        var regions = new List<TableRegion>(8) { TableRegion.WholeTable };
        if (options.BandedColumns && Band(column, options.FirstColumn, lastColumn) is { } columnBand)
        {
            regions.Add(columnBand == 0 ? TableRegion.Band1Vertical : TableRegion.Band2Vertical);
        }

        if (options.BandedRows && Band(row, options.FirstRow, lastRow) is { } rowBand)
        {
            regions.Add(rowBand == 0 ? TableRegion.Band1Horizontal : TableRegion.Band2Horizontal);
        }

        Add(regions, firstColumn, TableRegion.FirstColumn);
        Add(regions, lastColumn, TableRegion.LastColumn);
        Add(regions, firstRow, TableRegion.FirstRow);
        Add(regions, lastRow, TableRegion.LastRow);
        Add(regions, firstRow && firstColumn, TableRegion.NorthWestCell);
        Add(regions, firstRow && lastColumn, TableRegion.NorthEastCell);
        Add(regions, lastRow && firstColumn, TableRegion.SouthWestCell);
        Add(regions, lastRow && lastColumn, TableRegion.SouthEastCell);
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
