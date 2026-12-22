// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Tables;
using static PowerSharp.AgentInterface.Operations.Tables.TableOperationErrors;

namespace PowerSharp.AgentInterface.Operations.Tables;

/// <summary>Sets or equalizes column widths (spec 13 section 12.3, FR-TBL-418).</summary>
public sealed record SetColumnWidthOperation() : DeckOperation("setColumnWidth")
{
    /// <summary>Gets the ref of the table.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the columns.</summary>
    public required IndexSelectionJson Columns { get; init; }

    /// <summary>Gets the width of each of them; give this or <see cref="Equal"/>.</summary>
    public LengthJson? Width { get; init; }

    /// <summary>Gets a value indicating whether the columns share their widths equally.</summary>
    public bool Equal { get; init; }

    /// <summary>Gets a value indicating whether the table keeps its width: the other columns grow or shrink in proportion.</summary>
    public bool KeepTableWidth { get; init; }
}

internal static class SetColumnWidthOperations
{
    public static void Validate(SetColumnWidthOperation operation, ValidationContext context)
    {
        if (!TryTable(context, operation.Target, out Table? table)
            || !TableSizes.CheckSelection(context, table, operation.Columns, operation.Width, operation.Equal, rows: false, out int count))
        {
            return;
        }

        long total = TableSizes.TotalWidth(table);
        if (operation.Width is not { } given
            || !given.TryResolve(context, "/width", new Length(total), out Length width)
            || !TableSizes.Check(context, "/width", width)
            || !operation.KeepTableWidth)
        {
            return;
        }

        Int128 taken = (Int128)width.Emu * count;
        if (count == table.Columns.Count ? taken != total : taken >= total)
        {
            context.Report(
                SizeOutOfRangeCode,
                "/width",
                Say($"{count} columns of {width.Emu} EMU leave no room for the others in a table of {total} EMU that keeps its width."),
                hint: "Give a smaller width or leave keepTableWidth out.");
        }
    }

    public static void Apply(SetColumnWidthOperation operation, ApplyContext context)
    {
        Table table = context.ResolveTarget<Table>(operation.Target);
        _ = operation.Columns.TryResolve(table.Columns.Count, out int first, out int count);
        if (operation.Equal)
        {
            table.DistributeColumns(first, count);
        }
        else
        {
            long total = TableSizes.TotalWidth(table);
            Length width = operation.Width!.Resolve(new Length(total));
            for (int i = first; i < first + count; i++)
            {
                table.Columns[i].Width = width;
            }

            if (operation.KeepTableWidth && count < table.Columns.Count)
            {
                TableSizes.Fill(table, first, count, total - (width.Emu * count));
            }
        }

        context.ReportChanged(ElementRef.Of(table));
    }
}

/// <summary>What the operations that size rows and columns share.</summary>
internal static class TableSizes
{
    public static bool Check(ValidationContext context, string pointer, Length size)
    {
        if (size > Length.Zero && size <= Length.MaxCoordinate)
        {
            return true;
        }

        context.Report(
            SizeOutOfRangeCode,
            pointer,
            Say($"The size {size.Emu} EMU is out of range."),
            found: Say($"{size.Emu}"),
            expected: [Say($"1 to {Length.MaxCoordinate.Emu} EMU")],
            hint: "Give a positive size.");
        return false;
    }

    public static bool CheckSelection(ValidationContext context, Table table, IndexSelectionJson selection, LengthJson? size, bool equal, bool rows, out int count)
    {
        int length = rows ? table.Rows.Count : table.Columns.Count;
        if (!selection.TryResolve(length, out _, out count))
        {
            Address(context, rows ? "/rows" : "/columns", table, rows ? "The rows are not in the table." : "The columns are not in the table.");
            return false;
        }

        if ((size is null) != equal)
        {
            context.Report(
                SizeOutOfRangeCode,
                rows ? "/height" : "/width",
                rows ? "Give either height or equal: true." : "Give either width or equal: true.",
                hint: "Set exactly one of the two.");
            return false;
        }

        return true;
    }

    public static long TotalWidth(Table table)
    {
        long total = 0;
        foreach (TableColumn column in table.Columns)
        {
            total += column.Width.Emu;
        }

        return total;
    }

    // Gives the columns outside a run the width that is left, in proportion to their widths; the last of them takes the rounding.
    public static void Fill(Table table, int first, int count, long left)
    {
        long others = 0;
        int last = -1;
        for (int i = 0; i < table.Columns.Count; i++)
        {
            if (i < first || i >= first + count)
            {
                others += table.Columns[i].Width.Emu;
                last = i;
            }
        }

        long rest = left;
        for (int i = 0; i <= last; i++)
        {
            if (i < first || i >= first + count)
            {
                long share = i == last ? rest : others == 0 ? 0 : (long)((Int128)table.Columns[i].Width.Emu * left / others);
                table.Columns[i].Width = new Length(Math.Clamp(share, 0, Length.MaxCoordinate.Emu));
                rest -= share;
            }
        }
    }
}
