// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Tables;
using static PowerSharp.AgentInterface.Operations.Tables.TableOperationErrors;

namespace PowerSharp.AgentInterface.Operations.Tables;

/// <summary>Sets the fill, borders, margins and text placement of cells (spec 13 section 12.3, FR-TBL-417).</summary>
public sealed record SetCellFormatOperation() : DeckOperation("setCellFormat")
{
    /// <summary>Gets the refs of the cells; each is a range of its own. Give this, or <see cref="Target"/> and <see cref="Range"/>.</summary>
    public IReadOnlyList<string>? Targets { get; init; }

    /// <summary>Gets the ref of the table with the range.</summary>
    public string? Target { get; init; }

    /// <summary>Gets the cells of the table. Merged areas that it touches count as a whole.</summary>
    public CellRangeJson? Range { get; init; }

    /// <summary>Gets the formatting; what it leaves out stays.</summary>
    public required CellFormatSpecJson Format { get; init; }
}

internal static class SetCellFormatOperations
{
    public static void Validate(SetCellFormatOperation operation, ValidationContext context)
    {
        CellFormatRequest.Validate(operation.Format, context, "/format");
        if (operation.Targets is { Count: > 0 } targets && operation.Target is null && operation.Range is null)
        {
            for (int i = 0; i < targets.Count; i++)
            {
                _ = TryCell(context, targets[i], Say($"/targets/{i}"), out _);
            }

            return;
        }

        if (operation.Targets is not null || operation.Target is not { } target || operation.Range is not { } range)
        {
            context.Report(
                PsaCodes.SchemaViolation, "/targets", "setCellFormat takes targets, or target and range.", expected: ["targets", "target and range"], found: "none, a part or both",
                hint: "Give cell refs in targets, or the ref of the table in target with a range.");
            return;
        }

        if (TryTable(context, target, out Table? table) && !TryRange(table, range, out _))
        {
            Address(context, "/range", table, "The range is not inside the table.");
        }
    }

    public static void Apply(SetCellFormatOperation operation, ApplyContext context)
    {
        if (operation.Targets is { } targets)
        {
            foreach (string target in targets)
            {
                TableCell cell = context.ResolveTarget<TableCell>(target);
                CellFormatRequest.Apply(operation.Format, cell.Row!.Table!, new TableRange(cell.RowIndex, cell.ColumnIndex, 1, 1), context);
                context.ReportChanged(ElementRef.Of(cell));
            }

            return;
        }

        Table table = context.ResolveTarget<Table>(operation.Target!);
        _ = TryRange(table, operation.Range!, out TableRange? range);
        CellFormatRequest.Apply(operation.Format, table, range!.Value, context);
        context.ReportChanged(ElementRef.Of(table));
    }

    private static bool TryRange(Table table, CellRangeJson given, [NotNullWhen(true)] out TableRange? range)
    {
        int rows = given.RowSpan ?? 1;
        int columns = given.ColumnSpan ?? 1;
        range = given.Row >= 0 && given.Column >= 0 && rows >= 1 && columns >= 1
            && given.Row < table.Rows.Count && given.Column < table.Columns.Count
            && rows <= table.Rows.Count - given.Row && columns <= table.Columns.Count - given.Column
                ? new TableRange(given.Row, given.Column, rows, columns)
                : null;
        return range is not null;
    }
}
