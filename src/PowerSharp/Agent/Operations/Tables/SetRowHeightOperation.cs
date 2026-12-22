// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Tables;
using static PowerSharp.AgentInterface.Operations.Tables.TableOperationErrors;

namespace PowerSharp.AgentInterface.Operations.Tables;

/// <summary>Sets or equalizes row heights (spec 13 section 12.3, FR-TBL-418).</summary>
public sealed record SetRowHeightOperation() : DeckOperation("setRowHeight")
{
    /// <summary>Gets the ref of the table.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the rows.</summary>
    public required IndexSelectionJson Rows { get; init; }

    /// <summary>Gets the height of each of them; give this or <see cref="Equal"/>. A row is never drawn lower than its text.</summary>
    public LengthJson? Height { get; init; }

    /// <summary>Gets a value indicating whether the rows share their heights equally.</summary>
    public bool Equal { get; init; }
}

internal static class SetRowHeightOperations
{
    public static void Validate(SetRowHeightOperation operation, ValidationContext context)
    {
        if (TryTable(context, operation.Target, out Table? table)
            && TableSizes.CheckSelection(context, table, operation.Rows, operation.Height, operation.Equal, rows: true, out _)
            && operation.Height is { } given
            && given.TryResolve(context, "/height", TotalHeight(table), out Length height))
        {
            _ = TableSizes.Check(context, "/height", height);
        }
    }

    public static void Apply(SetRowHeightOperation operation, ApplyContext context)
    {
        Table table = context.ResolveTarget<Table>(operation.Target);
        _ = operation.Rows.TryResolve(table.Rows.Count, out int first, out int count);
        if (operation.Equal)
        {
            table.DistributeRows(first, count);
        }
        else
        {
            Length height = operation.Height!.Resolve(TotalHeight(table));
            for (int i = first; i < first + count; i++)
            {
                table.Rows[i].Height = height;
            }
        }

        context.ReportChanged(ElementRef.Of(table));
    }

    private static Length TotalHeight(Table table)
    {
        long total = 0;
        foreach (TableRow row in table.Rows)
        {
            total += row.Height.Emu;
        }

        return new Length(total);
    }
}
