// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Tables;
using static PowerSharp.AgentInterface.Operations.Tables.TableOperationErrors;

namespace PowerSharp.AgentInterface.Operations.Tables;

/// <summary>A rectangle of cells, counted from 0.</summary>
public sealed record CellRangeJson
{
    /// <summary>Gets the first row.</summary>
    public required int Row { get; init; }

    /// <summary>Gets the first column.</summary>
    public required int Column { get; init; }

    /// <summary>Gets the number of rows.</summary>
    public int? RowSpan { get; init; }

    /// <summary>Gets the number of columns.</summary>
    public int? ColumnSpan { get; init; }
}

/// <summary>Merges cells of a table (spec 13 section 12.3, FR-TBL-414).</summary>
public sealed record MergeCellsOperation() : DeckOperation("mergeCells")
{
    /// <summary>Gets the ref of the table.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the cells; give this or <see cref="From"/> and <see cref="To"/>.</summary>
    public CellRangeJson? Range { get; init; }

    /// <summary>Gets the ref of one corner cell.</summary>
    public string? From { get; init; }

    /// <summary>Gets the ref of the opposite corner cell.</summary>
    public string? To { get; init; }

    /// <summary>Gets a value indicating whether merged areas that reach out of the range are unmerged first.</summary>
    public bool AllowSplitting { get; init; }

    /// <summary>Gets what happens to the text of the covered cells.</summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(MergeTextModeConverter))]
    public MergeTextMode Text { get; init; }
}

internal static class MergeCellsOperations
{
    public static void Validate(MergeCellsOperation operation, ValidationContext context)
    {
        if (!TryTable(context, operation.Target, out Table? table))
        {
            return;
        }

        TableRange range;
        if (operation.Range is { } given && operation.From is null && operation.To is null)
        {
            if (given.Row < 0 || given.Column < 0 || given.Row >= table.Rows.Count || given.Column >= table.Columns.Count
                || (given.RowSpan ?? 1) > table.Rows.Count - given.Row || (given.ColumnSpan ?? 1) > table.Columns.Count - given.Column)
            {
                Address(context, "/range", table, "The range is not inside the table.");
                return;
            }

            if ((given.RowSpan ?? 1) < 1 || (given.ColumnSpan ?? 1) < 1)
            {
                Rectangle(context, "/range", "A range has at least one row and one column.");
                return;
            }

            range = new TableRange(given.Row, given.Column, (given.RowSpan ?? 1), (given.ColumnSpan ?? 1));
        }
        else if (operation.Range is null && operation.From is { } from && operation.To is { } to)
        {
            bool found = TryCell(context, from, "/from", out TableCell? first);
            if (!TryCell(context, to, "/to", out TableCell? last) || !found)
            {
                return;
            }

            if (!ReferenceEquals(first!.Row!.Table, table) || !ReferenceEquals(last!.Row!.Table, table))
            {
                Address(context, "/from", table, "from and to are not cells of the target table.");
                return;
            }

            range = Between(table, first, last);
        }
        else
        {
            Rectangle(context, "/range", "Give either range, or from and to.");
            return;
        }

        if (range.CellCount < 2)
        {
            Rectangle(context, operation.Range is null ? "/to" : "/range", "A merge needs at least two cells.");
            return;
        }

        if (operation.AllowSplitting)
        {
            return;
        }

        foreach (TableRange area in MergeMap.Build(table).Areas.Where(area => area.IntersectsWith(range) && !range.Contains(area)))
        {
            string name = TableOperationErrors.Say($"rows {area.Row} to {area.LastRow}, columns {area.Column} to {area.LastColumn}");
            context.Report(
                PartialOverlapCode,
                operation.Range is null ? "/from" : "/range",
                "The range overlaps the merged area of " + name + " without containing it.",
                found: name,
                hint: "Extend the range to contain the area, or set allowSplitting to true to unmerge it first.");
            return;
        }
    }

    public static void Apply(MergeCellsOperation operation, ApplyContext context)
    {
        Table table = context.ResolveTarget<Table>(operation.Target);
        TableRange range = operation.Range is { } given
            ? new TableRange(given.Row, given.Column, (given.RowSpan ?? 1), (given.ColumnSpan ?? 1))
            : Between(table, context.ResolveTarget<TableCell>(operation.From!), context.ResolveTarget<TableCell>(operation.To!));
        TableCell origin = table.MergeCells(range, new MergeOptions { AllowSplitting = operation.AllowSplitting, Text = operation.Text });
        context.ReportChanged(ElementRef.Of(origin));
    }

    private static void Rectangle(ValidationContext context, string pointer, string message)
    {
        context.Report(MergeRangeCode, pointer, message, hint: "Give a rectangle of at least two cells, as range or as two corner cells.");
    }

    // The rectangle of two corner cells, each with the whole of its merged area.
    private static TableRange Between(Table table, TableCell first, TableCell last)
    {
        TableRange a = table.GetMergeArea(first.RowIndex, first.ColumnIndex) ?? new TableRange(first.RowIndex, first.ColumnIndex, 1, 1);
        TableRange b = table.GetMergeArea(last.RowIndex, last.ColumnIndex) ?? new TableRange(last.RowIndex, last.ColumnIndex, 1, 1);
        int row = Math.Min(a.Row, b.Row);
        int column = Math.Min(a.Column, b.Column);
        return new TableRange(row, column, Math.Max(a.LastRow, b.LastRow) - row + 1, Math.Max(a.LastColumn, b.LastColumn) - column + 1);
    }
}
