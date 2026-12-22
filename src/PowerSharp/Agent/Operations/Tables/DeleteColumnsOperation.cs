// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Tables;
using static PowerSharp.AgentInterface.Operations.Tables.TableOperationErrors;

namespace PowerSharp.AgentInterface.Operations.Tables;

/// <summary>Deletes columns of a table (spec 13 section 12.3, FR-TBL-413).</summary>
public sealed record DeleteColumnsOperation() : DeckOperation("deleteColumns")
{
    /// <summary>Gets the ref of the table.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the first column in the logical order.</summary>
    public required int Index { get; init; }

    /// <summary>Gets the number of columns.</summary>
    public int? Count { get; init; }

    /// <summary>Gets a value indicating whether merged areas that the columns cut are deleted whole.</summary>
    public bool WholeMergeAreas { get; init; }
}

internal static class DeleteColumnsOperations
{
    public static void Validate(DeleteColumnsOperation operation, ValidationContext context)
    {
        if (TryTable(context, operation.Target, out Table? table) && CheckRun(context, table, operation.Index, (operation.Count ?? 1), rows: false))
        {
            TableDeletes.CheckRemains(context, table, operation.Index, (operation.Count ?? 1), operation.WholeMergeAreas, rows: false);
        }
    }

    public static void Apply(DeleteColumnsOperation operation, ApplyContext context)
    {
        Table table = context.ResolveTarget<Table>(operation.Target);
        table.DeleteColumns(operation.Index, (operation.Count ?? 1), new DeleteOptions { WholeMergeAreas = operation.WholeMergeAreas });
        context.ReportChanged(ElementRef.Of(table));
    }
}
