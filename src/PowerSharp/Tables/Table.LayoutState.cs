// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Tables;

public sealed partial class Table
{
    // The sizes and settings that the last known layout belongs to; null for a table that was never laid out. The value never leaves the process.
    private int? _cleanLayout;

    /// <summary>
    /// Gets whether something that row heights depend on changed since the table was read or laid out (FR-TBL-133): the grid, a merge, a margin, a text
    /// direction, the style, or a text. A change of the theme or of the text styles of the master is not noticed, as for autofit.
    /// </summary>
    internal bool IsLayoutDirty
    {
        get
        {
            if (_cleanLayout != GetLayoutKey())
            {
                return true;
            }

            foreach (TableRow row in Rows)
            {
                foreach (TableCell cell in row.CellList)
                {
                    if (cell.TextBody is { IsLayoutDirty: true })
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }

    /// <summary>Records that the sizes of the table are those of its layout: for the reader, and for the service that wrote them. It is no edit.</summary>
    internal void MarkLayoutClean()
    {
        foreach (TableRow row in Rows)
        {
            foreach (TableCell cell in row.CellList)
            {
                cell.TextBody?.MarkLayoutClean();
            }
        }

        _cleanLayout = GetLayoutKey();
    }

    private int GetLayoutKey()
    {
        var key = new HashCode();
        key.Add(Options);
        key.Add(Style);
        foreach (TableColumn column in Columns)
        {
            key.Add(column.Width);
        }

        foreach (TableRow row in Rows)
        {
            key.Add(row.Height);
            foreach (TableCell cell in row.CellList)
            {
                key.Add(cell.MergeState);
                if (cell.FormatOrNull is { } format)
                {
                    key.Add(format.MarginLeft);
                    key.Add(format.MarginRight);
                    key.Add(format.MarginTop);
                    key.Add(format.MarginBottom);
                    key.Add(format.Vertical);
                }
            }
        }

        return key.ToHashCode();
    }
}
