// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Tables;

public sealed partial class Table
{
    /// <summary>
    /// Removes the direct formatting (<c>a:tcPr</c>) of the cells of a range, so that they show the table style (FR-TBL-111). Changing
    /// <see cref="Style"/> alone keeps it. Text formatting stays.
    /// </summary>
    /// <param name="range">The cells.</param>
    /// <exception cref="ArgumentOutOfRangeException">The range is not inside the grid.</exception>
    public void ClearDirectFormatting(TableRange range)
    {
        CheckInside(range);
        using var batch = ChangeBatch.Begin(this);
        foreach (TableCell cell in CellsOf(range))
        {
            cell.FormatOrNull?.ClearDeclared();
        }
    }
}
