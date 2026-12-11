// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// A table part of a worksheet (spec 16 sections 5.13 and 6.11, <c>x:table</c>): its names, the range it covers and its column names. The writer
/// resizes a table when a data edit grows or shrinks the data range under it (FR-CHM-283).
/// </summary>
public sealed class SpreadsheetTable
{
    private readonly ReadOnlyCollection<string> _columns;

    internal SpreadsheetTable(string name, string displayName, CellRange range, int headerRowCount, int totalsRowCount, IReadOnlyList<string> columns)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(displayName);
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentOutOfRangeException.ThrowIfNegative(headerRowCount);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(headerRowCount, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(totalsRowCount);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(totalsRowCount, 1);

        string[] copy = new string[columns.Count];
        for (int i = 0; i < copy.Length; i++)
        {
            copy[i] = columns[i] ?? throw new ArgumentException("A column name must not be null.", nameof(columns));
        }

        Name = name;
        DisplayName = displayName;
        Range = range;
        HeaderRowCount = headerRowCount;
        TotalsRowCount = totalsRowCount;
        _columns = Array.AsReadOnly(copy);
    }

    /// <summary>Gets the name of the table (<c>x:table@name</c>).</summary>
    public string Name { get; }

    /// <summary>Gets the display name of the table (<c>x:table@displayName</c>), which formulas use.</summary>
    public string DisplayName { get; }

    /// <summary>Gets the range that the table covers: the header, data and totals rows.</summary>
    public CellRange Range { get; }

    /// <summary>Gets the number of header rows: 0 or 1.</summary>
    public int HeaderRowCount { get; }

    /// <summary>Gets the number of totals rows: 0 or 1.</summary>
    public int TotalsRowCount { get; }

    /// <summary>Gets the names of the columns (<c>x:tableColumn@name</c>) in order.</summary>
    public IReadOnlyList<string> Columns => _columns;
}
