// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Tables;
using static PowerSharp.AgentInterface.Operations.Tables.TableOperationErrors;

namespace PowerSharp.AgentInterface.Operations.Tables;

/// <summary>Splits a cell or merged area into cells of equal size (spec 13 section 12.3, FR-TBL-415).</summary>
public sealed record SplitCellOperation() : DeckOperation("splitCell")
{
    /// <summary>Gets the ref of the cell.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the number of cells side by side.</summary>
    public int? Columns { get; init; }

    /// <summary>Gets the number of cells one above the other.</summary>
    public int? Rows { get; init; }
}

internal static class SplitCellOperations
{
    public const int MaxCount = 100;

    public static void Validate(SplitCellOperation operation, ValidationContext context)
    {
        int columns = operation.Columns ?? 1;
        int rows = operation.Rows ?? 1;
        bool counted = columns is >= 1 and <= MaxCount && rows is >= 1 and <= MaxCount;
        if (!counted)
        {
            Counts(context, columns is >= 1 and <= MaxCount ? "/rows" : "/columns", operation, Say($"A split makes 1 to {MaxCount} columns and rows."));
        }

        if (!TryCell(context, operation.Target, "/target", out TableCell? cell) || !counted)
        {
            return;
        }

        Table table = cell.Row!.Table!;
        TableRange area = table.GetMergeArea(cell.RowIndex, cell.ColumnIndex) ?? new TableRange(cell.RowIndex, cell.ColumnIndex, 1, 1);
        long width = 0;
        for (int c = area.Column; c <= area.LastColumn; c++)
        {
            width += table.Columns[c].Width.Emu;
        }

        if (columns > 1 && width / columns <= Table.SplitTolerance * 2)
        {
            Counts(context, "/columns", operation, "The cell is too narrow for so many columns.");
            return;
        }

        // The most lines that the split can add; lines that are there already are used instead.
        _ = CheckSize(context, "/target", (long)table.Rows.Count + rows - 1, (long)table.Columns.Count + columns - 1);
    }

    public static void Apply(SplitCellOperation operation, ApplyContext context)
    {
        TableCell cell = context.ResolveTarget<TableCell>(operation.Target);
        Table table = cell.Row!.Table!;
        int columns = operation.Columns ?? 1;
        int rows = operation.Rows ?? 1;
        if (columns == 1 && rows == 1)
        {
            return;
        }

        IReadOnlyList<TableCell> cells = table.SplitCell(cell.RowIndex, cell.ColumnIndex, columns, rows);
        context.ReportChanged(ElementRef.Of(cells[0]));
        for (int i = 1; i < cells.Count; i++)
        {
            context.ReportCreated(ElementRef.Of(cells[i]));
        }
    }

    private static void Counts(ValidationContext context, string pointer, SplitCellOperation operation, string message)
    {
        context.Report(
            SplitCountsCode,
            pointer,
            message,
            found: Say($"{operation.Columns ?? 1} columns, {operation.Rows ?? 1} rows"),
            hint: Say($"Give columns and rows from 1 to {MaxCount} that leave each cell wider than {Table.SplitTolerance * 2} EMU."));
    }
}
