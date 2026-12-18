// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Spreadsheet;

public sealed partial class Worksheet
{
    /// <summary>Sets the name without checking it. The workbook checks it first (FR-CHM-277).</summary>
    /// <param name="name">The new name.</param>
    internal void SetNameCore(string name)
    {
        _name = name;
    }

    /// <summary>
    /// Removes every cell of the worksheet, which is every value, formula and number format, and the styles of its rows and columns that gave
    /// cells a format. Hidden rows and columns and the tables stay (FR-CHM-277). A worksheet that was not parsed yet is parsed first, so that what
    /// stays is known.
    /// </summary>
    internal void ClearCells()
    {
        EnsureLoaded();
        _store.Clear();
        _rowStyles.Clear();
        _columnStyles.Clear();
    }
}
