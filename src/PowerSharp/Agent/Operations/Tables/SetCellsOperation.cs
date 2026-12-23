// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using PowerSharp.RichText;
using PowerSharp.Tables;
using static PowerSharp.AgentInterface.Operations.Tables.TableOperationErrors;

namespace PowerSharp.AgentInterface.Operations.Tables;

/// <summary>A cell of a table by its place, counted from 0.</summary>
public sealed record CellPositionJson
{
    /// <summary>Gets the row.</summary>
    public required int Row { get; init; }

    /// <summary>Gets the column.</summary>
    public required int Column { get; init; }
}

/// <summary>Writes a block of cell values into a table (spec 13 section 12.3, FR-TBL-411).</summary>
public sealed record SetCellsOperation() : DeckOperation("setCells")
{
    /// <summary>Gets the ref of the table, or of the cell where the block starts.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the cell of the table where the block starts; the first one by default.</summary>
    public CellPositionJson? Start { get; init; }

    /// <summary>Gets the values, row by row; <see langword="null"/> leaves a cell as it is.</summary>
    public required IReadOnlyList<IReadOnlyList<CellValueJson?>> Values { get; init; }

    /// <summary>Gets a value indicating whether rows and columns are added at the end when the block needs them.</summary>
    public bool Extend { get; init; }

    /// <summary>Gets the text that the start cell is expected to hold, or its beginning; another text rejects the operation.</summary>
    public string? ExpectText { get; init; }
}

internal static class SetCellsOperations
{
    public static void Validate(SetCellsOperation operation, ValidationContext context)
    {
        if (!TryStart(operation, context, out Table? table, out int row, out int column))
        {
            return;
        }

        IReadOnlyList<IReadOnlyList<CellValueJson?>> values = operation.Values;
        if (values.Any(static line => line is null) || values.Count == 0 || values.All(static line => line.Count == 0))
        {
            context.Report(PsaCodes.SchemaViolation, "/values", "values has no cell, or a row that is null.", expected: ["a list of rows"], found: "no cells", hint: "Give rows of cell values; null leaves a cell as it is.");
            return;
        }

        int columns = values.Max(static line => line.Count);
        long lastRow = (long)row + values.Count;
        long lastColumn = (long)column + columns;
        if (lastRow > table.Rows.Count || lastColumn > table.Columns.Count)
        {
            if (operation.Extend)
            {
                if (!CheckSize(context, "/values", Math.Max(lastRow, table.Rows.Count), Math.Max(lastColumn, table.Columns.Count)))
                {
                    return;
                }
            }
            else if (row >= table.Rows.Count || column >= table.Columns.Count)
            {
                Address(context, "/start", table, "The start cell is not in the table.");
                return;
            }
            else
            {
                context.Report(
                    BlockTooLargeCode,
                    "/values",
                    PsaCodes.Format(BlockTooLargeCode, Say($"{values.Count} rows and {columns} columns from r{row}c{column} do not fit into {table.Rows.Count} rows and {table.Columns.Count} columns.")),
                    operation.Target,
                    [Say($"at most {table.Rows.Count - row} rows and {table.Columns.Count - column} columns")],
                    Say($"{values.Count} rows and {columns} columns"),
                    "Set extend to true to add the missing rows and columns, or give fewer values.");
                return;
            }
        }

        if (operation.ExpectText is not null)
        {
            string text = row < table.Rows.Count && column < table.Columns.Count && table[row, column].TextBody is { } body ? AgentText.GetText(body) : string.Empty;
            _ = context.CheckExpectText(operation.ExpectText, text, "/expectText", operation.Target);
        }

        for (int r = 0; r < values.Count; r++)
        {
            for (int c = 0; c < values[r].Count; c++)
            {
                if (values[r][c] is not { } value)
                {
                    continue;
                }

                string pointer = Say($"/values/{r}/{c}");
                CellValueJson.Validate(value, context, pointer);
                if (row + r < table.Rows.Count && column + c < table.Columns.Count && table[row + r, column + c] is { } cell && (cell.IsHorizontalContinuation || cell.IsVerticalContinuation))
                {
                    TableCell origin = cell.MergeOrigin;
                    context.Report(
                        CellAddressCode,
                        pointer,
                        Say($"The cell r{row + r}c{column + c} is covered by the merged cell r{origin.RowIndex}c{origin.ColumnIndex}, so its text would not show."),
                        operation.Target,
                        ["null"],
                        "a value",
                        Say($"Give null here and the text to r{origin.RowIndex}c{origin.ColumnIndex}, or split the merged cell first with splitCell."));
                }
            }
        }
    }

    public static void Apply(SetCellsOperation operation, ApplyContext context)
    {
        object node = context.ResolveTarget<object>(operation.Target);
        Table table = node as Table ?? ((TableCell)node).Row!.Table!;
        (int row, int column) = node is TableCell first ? (first.RowIndex, first.ColumnIndex) : (operation.Start?.Row ?? 0, operation.Start?.Column ?? 0);
        int rows = row + operation.Values.Count - table.Rows.Count;
        int columns = column + operation.Values.Max(static line => line.Count) - table.Columns.Count;
        if (rows > 0)
        {
            _ = table.InsertRows(table.Rows.Count, rows);
        }

        if (columns > 0)
        {
            _ = table.InsertColumns(table.Columns.Count, columns);
        }

        for (int r = 0; r < operation.Values.Count; r++)
        {
            for (int c = 0; c < operation.Values[r].Count; c++)
            {
                CellValueJson.Apply(operation.Values[r][c], table[row + r, column + c], context);
            }
        }

        context.ReportChanged(ElementRef.Of(table));
    }

    private static bool TryStart(SetCellsOperation operation, ValidationContext context, [NotNullWhen(true)] out Table? table, out int row, out int column)
    {
        table = null;
        row = operation.Start?.Row ?? 0;
        column = operation.Start?.Column ?? 0;
        if (!context.TryResolveTarget(operation.Target, "/target", out object? node))
        {
            return false;
        }

        if (node is TableCell cell)
        {
            if (operation.Start is not null)
            {
                context.Report(PsaCodes.SchemaViolation, "/start", "The target is a cell, which is the start already.", expected: ["no start"], found: "start", hint: "Leave start out, or give the ref of the table as target.");
                return false;
            }

            table = cell.Row!.Table!;
            row = cell.RowIndex;
            column = cell.ColumnIndex;
            return true;
        }

        if (!TryTable(context, operation.Target, out table))
        {
            return false;
        }

        if (row < 0 || column < 0)
        {
            Address(context, "/start", table, "The start cell is not in the table.");
            return false;
        }

        return true;
    }
}
