// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Tables;
using static PowerSharp.AgentInterface.Operations.Tables.TableOperationErrors;

namespace PowerSharp.AgentInterface.Operations.Tables;

/// <summary>Which neighbour new columns copy their formatting from.</summary>
public enum ColumnFormatSource
{
    /// <summary>The column on the left in the logical order, or the one after at the start.</summary>
    Left,

    /// <summary>The column on the right, or the one before at the end.</summary>
    Right,

    /// <summary>No formatting.</summary>
    None,
}

/// <summary>Inserts columns into a table (spec 13 section 12.3, FR-TBL-412).</summary>
public sealed record InsertColumnsOperation() : DeckOperation("insertColumns")
{
    /// <summary>Gets the ref of the table.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the position of the first new column, from 0 to the number of columns.</summary>
    public required int Index { get; init; }

    /// <summary>Gets the number of columns.</summary>
    public int? Count { get; init; }

    /// <summary>Gets the width of each new column, or <see langword="null"/> for that of the neighbour.</summary>
    public LengthJson? Width { get; init; }

    /// <summary>Gets the neighbour that the columns copy.</summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(ColumnFormatSourceConverter))]
    public ColumnFormatSource FormatFrom { get; init; }

    /// <summary>
    /// Gets whether the table keeps its width, which is the default: all columns shrink in proportion, as in PowerPoint, or, with a given width, the old
    /// columns make room. <see langword="false"/> widens the table.
    /// </summary>
    public bool? KeepTableWidth { get; init; }

    /// <summary>Gets the text of the new cells: one list per new column, from the top down.</summary>
    public IReadOnlyList<IReadOnlyList<CellValueJson?>>? Values { get; init; }
}

internal static class InsertColumnsOperations
{
    public static void Validate(InsertColumnsOperation operation, ValidationContext context)
    {
        bool counted = context.CheckRange<int>((operation.Count ?? 1), 1, InsertRowsOperations.MaxCount, "/count");
        if (!TryTable(context, operation.Target, out Table? table))
        {
            return;
        }

        bool placed = operation.Index >= 0 && operation.Index <= table.Columns.Count;
        if (!placed)
        {
            Address(context, "/index", table, Say($"Columns cannot be inserted at {operation.Index}."));
        }

        if (!counted)
        {
            return;
        }

        TableValues.Validate(context, table, operation.Values, (operation.Count ?? 1), table.Rows.Count);
        if (!CheckSize(context, "/count", table.Rows.Count, (long)table.Columns.Count + (operation.Count ?? 1)) || !placed)
        {
            return;
        }

        long total = TotalWidth(table);
        Length width = default;
        if (operation.Width is { } given)
        {
            if (!given.TryResolve(context, "/width", new Length(total), out width)
                || !TableSizes.Check(context, "/width", width))
            {
                return;
            }
        }
        else if (table.Columns.Count > 0)
        {
            int neighbour = operation.FormatFrom == ColumnFormatSource.Right ? operation.Index : operation.Index - 1;
            width = table.Columns[int.Clamp(neighbour, 0, table.Columns.Count - 1)].Width;
        }

        if (operation.KeepTableWidth != false && operation.Width is not null && (Int128)width.Emu * (operation.Count ?? 1) >= total)
        {
            context.Report(
                SizeOutOfRangeCode,
                "/count",
                Say($"{(operation.Count ?? 1)} columns of {width.Emu} EMU do not fit into a table of {total} EMU that keeps its width."),
                hint: "Give a smaller width, insert fewer columns or set keepTableWidth to false.");
        }
    }

    public static void Apply(InsertColumnsOperation operation, ApplyContext context)
    {
        Table table = context.ResolveTarget<Table>(operation.Target);
        long total = TotalWidth(table);
        FormatSource source = operation.FormatFrom switch
        {
            ColumnFormatSource.Left => FormatSource.Before,
            ColumnFormatSource.Right => FormatSource.After,
            _ => FormatSource.None,
        };
        bool keep = operation.KeepTableWidth != false;
        IReadOnlyList<TableColumn> columns = table.InsertColumns(operation.Index, (operation.Count ?? 1), source, keep && operation.Width is null);
        if (operation.Width is { } given)
        {
            Length width = given.Resolve(new Length(total));
            foreach (TableColumn column in columns)
            {
                column.Width = width;
            }

            if (keep)
            {
                TableSizes.Fill(table, operation.Index, (operation.Count ?? 1), total - (width.Emu * (operation.Count ?? 1)));
            }
        }

        for (int i = 0; i < (operation.Values?.Count ?? 0); i++)
        {
            for (int k = 0; k < operation.Values![i].Count; k++)
            {
                CellValueJson.Apply(operation.Values[i][k], table[k, columns[i].Index], context);
            }
        }

        context.ReportChanged(ElementRef.Of(table));
    }

    private static long TotalWidth(Table table)
    {
        long total = 0;
        foreach (TableColumn column in table.Columns)
        {
            total += column.Width.Emu;
        }

        return total;
    }
}
