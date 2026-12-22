// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Tables;
using static PowerSharp.AgentInterface.Operations.Tables.TableOperationErrors;

namespace PowerSharp.AgentInterface.Operations.Tables;

/// <summary>Deletes rows of a table (spec 13 section 12.3, FR-TBL-413).</summary>
public sealed record DeleteRowsOperation() : DeckOperation("deleteRows")
{
    /// <summary>Gets the ref of the table.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the first row.</summary>
    public required int Index { get; init; }

    /// <summary>Gets the number of rows.</summary>
    public int? Count { get; init; }

    /// <summary>Gets a value indicating whether merged areas that the rows cut are deleted whole.</summary>
    public bool WholeMergeAreas { get; init; }
}

internal static class DeleteRowsOperations
{
    public static void Validate(DeleteRowsOperation operation, ValidationContext context)
    {
        if (TryTable(context, operation.Target, out Table? table) && CheckRun(context, table, operation.Index, (operation.Count ?? 1), rows: true))
        {
            TableDeletes.CheckRemains(context, table, operation.Index, (operation.Count ?? 1), operation.WholeMergeAreas, rows: true);
        }
    }

    public static void Apply(DeleteRowsOperation operation, ApplyContext context)
    {
        Table table = context.ResolveTarget<Table>(operation.Target);
        table.DeleteRows(operation.Index, (operation.Count ?? 1), new DeleteOptions { WholeMergeAreas = operation.WholeMergeAreas });
        context.ReportChanged(ElementRef.Of(table));
    }
}

/// <summary>The check that a delete leaves something.</summary>
internal static class TableDeletes
{
    public static void CheckRemains(ValidationContext context, Table table, int index, int count, bool wholeMergeAreas, bool rows)
    {
        int first = index;
        int last = index + count - 1;
        TableRange[] areas = wholeMergeAreas ? [.. MergeMap.Build(table).Areas] : [];
        for (bool grew = true; grew;)
        {
            grew = false;
            foreach ((int start, int end) in areas.Select(area => rows ? (area.Row, area.LastRow) : (area.Column, area.LastColumn)))
            {
                if (start <= last && end >= first && (start < first || end > last))
                {
                    first = int.Min(first, start);
                    last = int.Max(last, end);
                    grew = true;
                }
            }
        }

        if (last - first + 1 >= (rows ? table.Rows.Count : table.Columns.Count))
        {
            string what = rows ? "row" : "column";
            context.Report(
                DeletesEverythingCode,
                "/count",
                Say($"Every {what} would be deleted, and a table has at least one {what}."),
                hint: "Delete the table shape with deleteElement instead.");
        }
    }
}
