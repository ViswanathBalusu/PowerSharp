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
            if (cell.FormatOrNull is { } format)
            {
                // Both sides of a shared edge go, so that no border stays behind on the neighbor.
                foreach (Effective.CellEdge edge in (ReadOnlySpan<Effective.CellEdge>)[Effective.CellEdge.Left, Effective.CellEdge.Top, Effective.CellEdge.Right, Effective.CellEdge.Bottom])
                {
                    if (format.GetDeclaredBorder(edge) is not null)
                    {
                        format.SetSharedBorder(edge, null);
                    }
                }
                format.ClearDeclared();
            }
        }
    }
}
