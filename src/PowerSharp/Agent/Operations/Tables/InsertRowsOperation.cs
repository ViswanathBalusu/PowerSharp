// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Tables;
using static PowerSharp.AgentInterface.Operations.Tables.TableOperationErrors;

namespace PowerSharp.AgentInterface.Operations.Tables;

/// <summary>Which neighbour new rows copy their formatting from.</summary>
public enum RowFormatSource
{
    /// <summary>The row above, or the row below at the top.</summary>
    Above,

    /// <summary>The row below, or the row above at the bottom.</summary>
    Below,

    /// <summary>No formatting.</summary>
    None,
}

/// <summary>Inserts rows into a table (spec 13 section 12.3, FR-TBL-412).</summary>
public sealed record InsertRowsOperation() : DeckOperation("insertRows")
{
    /// <summary>Gets the ref of the table.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the position of the first new row, from 0 to the number of rows.</summary>
    public required int Index { get; init; }

    /// <summary>Gets the number of rows.</summary>
    public int? Count { get; init; }

    /// <summary>Gets the neighbour that the rows copy.</summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(RowFormatSourceConverter))]
    public RowFormatSource FormatFrom { get; init; }

    /// <summary>Gets the text of the new cells, row by row.</summary>
    public IReadOnlyList<IReadOnlyList<CellValueJson?>>? Values { get; init; }
}

internal static class InsertRowsOperations
{
    public const int MaxCount = 1000;

    public static void Validate(InsertRowsOperation operation, ValidationContext context)
    {
        bool counted = context.CheckRange<int>((operation.Count ?? 1), 1, MaxCount, "/count");
        if (!TryTable(context, operation.Target, out Table? table))
        {
            return;
        }

        if (operation.Index < 0 || operation.Index > table.Rows.Count)
        {
            Address(context, "/index", table, Say($"Rows cannot be inserted at {operation.Index}."));
        }

        if (counted)
        {
            _ = CheckSize(context, "/count", (long)table.Rows.Count + (operation.Count ?? 1), table.Columns.Count);
            TableValues.Validate(context, table, operation.Values, (operation.Count ?? 1), table.Columns.Count);
        }
    }

    public static void Apply(InsertRowsOperation operation, ApplyContext context)
    {
        Table table = context.ResolveTarget<Table>(operation.Target);
        IReadOnlyList<TableRow> rows = table.InsertRows(operation.Index, (operation.Count ?? 1), operation.FormatFrom switch
        {
            RowFormatSource.Above => FormatSource.Before,
            RowFormatSource.Below => FormatSource.After,
            _ => FormatSource.None,
        });
        for (int i = 0; i < (operation.Values?.Count ?? 0); i++)
        {
            for (int k = 0; k < operation.Values![i].Count; k++)
            {
                CellValueJson.Apply(operation.Values[i][k], table[rows[i].Index, k], context);
            }
        }

        context.ReportChanged(ElementRef.Of(table));
    }
}

/// <summary>The checks of the <c>values</c> of an insert.</summary>
internal static class TableValues
{
    public static void Validate(ValidationContext context, Table table, IReadOnlyList<IReadOnlyList<CellValueJson?>>? values, int lines, int length)
    {
        if (values is null)
        {
            return;
        }

        if (values.Count > lines)
        {
            Address(context, "/values", table, Say($"There are values for {values.Count} new rows or columns, but {lines} are inserted."));
            return;
        }

        for (int i = 0; i < values.Count; i++)
        {
            if (values[i] is not { } line)
            {
                continue;
            }

            if (line.Count > length)
            {
                Address(context, Say($"/values/{i}"), table, Say($"There are {line.Count} values for {length} cells."));
                continue;
            }

            for (int k = 0; k < line.Count; k++)
            {
                CellValueJson.Validate(line[k], context, Say($"/values/{i}/{k}"));
            }
        }
    }
}
