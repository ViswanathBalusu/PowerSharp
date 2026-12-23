// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives.Limits;
using PowerSharp.RichText;

namespace PowerSharp.Tables;

/// <summary>The limits of the size of a table (spec 13 section 8, FR-TBL-300): the defaults of <see cref="ResourceLimits"/>.</summary>
internal static class TableLimits
{
    private static readonly ResourceLimits s_defaults = new();

    internal static long MaxRows => s_defaults.MaxTableRows;

    internal static long MaxColumns => s_defaults.MaxTableColumns;

    internal static long MaxCells => s_defaults.MaxTableCells;

    /// <summary>Gets the name of the first limit that a grid of this size exceeds, with its value, or <see langword="null"/>; no rows or columns count as one.</summary>
    internal static (LimitId Id, long Limit)? Exceeded(long rows, long columns)
    {
        if (rows > MaxRows)
        {
            return (LimitIds.MaxTableRows, MaxRows);
        }

        if (columns > MaxColumns)
        {
            return (LimitIds.MaxTableColumns, MaxColumns);
        }

        return (Int128)Math.Max(rows, 1) * Math.Max(columns, 1) > MaxCells ? (LimitIds.MaxTableCells, MaxCells) : null;
    }
}

public sealed partial class Table
{
    // The limits for the edits, as the reader applies them to a file.
    internal void CheckTableSize(long rows, long columns)
    {
        using var budget = new ResourceBudget(s_editLimits, TextLimits.ReporterOf(this), CancellationToken.None);
        _ = budget.Check(LimitIds.MaxTableRows, rows);
        _ = budget.Check(LimitIds.MaxTableColumns, columns);
        _ = budget.Check(LimitIds.MaxTableCells, (long)Int128.Min((Int128)Math.Max(rows, 1) * Math.Max(columns, 1), long.MaxValue));
    }

    private static readonly ResourceLimits s_editLimits = new();
}
