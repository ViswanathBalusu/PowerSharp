// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Tables;

namespace PowerSharp.AgentInterface.Operations.Tables;

/// <summary>The error codes of the table operations (spec 13 section 12.4, FR-TBL-402), their reports and the checks that the operations share.</summary>
internal static class TableOperationErrors
{
    public const string CellAddressCode = "PSA1301";

    public const string PartialOverlapCode = "PSA1302";

    public const string BlockTooLargeCode = "PSA1303";

    public const string DeletesEverythingCode = "PSA1304";

    public const string StyleNotFoundCode = "PSA1305";

    public const string SplitCountsCode = "PSA1306";

    public const string NotATableCode = "PSA1307";

    public const string MergeRangeCode = "PSA1308";

    public const string SizeLimitCode = "PSA1309";

    public const string SizeOutOfRangeCode = "PSA1310";

    public const string NeedsLayoutCode = "PSA1311";

    public const string StillOverflowsCode = "PSA1312";

    public static IReadOnlyList<string> Codes { get; } =
    [
        CellAddressCode, PartialOverlapCode, BlockTooLargeCode, DeletesEverythingCode, StyleNotFoundCode, SplitCountsCode, NotATableCode,
        MergeRangeCode, SizeLimitCode, SizeOutOfRangeCode, NeedsLayoutCode, StillOverflowsCode,
    ];

    public static string Say(FormattableString text)
    {
        return text.ToString(CultureInfo.InvariantCulture);
    }

    public static bool TryTable(ValidationContext context, string target, [NotNullWhen(true)] out Table? table)
    {
        table = null;
        if (!context.TryResolveTarget(target, "/target", out object? node))
        {
            return false;
        }

        table = node as Table;
        if (table is not null)
        {
            return true;
        }

        NotA(context, "/target", "table", node);
        return false;
    }

    public static bool TryCell(ValidationContext context, string target, string pointer, [NotNullWhen(true)] out TableCell? cell)
    {
        cell = null;
        if (!context.TryResolveTarget(target, pointer, out object? node))
        {
            return false;
        }

        cell = node as TableCell;
        if (cell is not null)
        {
            return true;
        }

        NotA(context, pointer, "table cell", node);
        return false;
    }

    private static void NotA(ValidationContext context, string pointer, string wanted, object node)
    {
        string kind = node is PowerSharp.Shapes.Shape shape ? shape.Kind.ToString() : node.GetType().Name;
        context.Report(
            NotATableCode,
            pointer,
            Say($"The target is not a {wanted}: it is a {kind}."),
            found: kind,
            expected: [wanted],
            hint: Say($"Use the ref of a {wanted} from the DeckView."));
    }

    /// <summary>Checks a run of rows or columns against the grid.</summary>
    public static bool CheckRun(ValidationContext context, Table table, int index, int count, bool rows)
    {
        int length = rows ? table.Rows.Count : table.Columns.Count;
        if (index >= 0 && index < length && count >= 1 && count <= length - index)
        {
            return true;
        }

        Address(context, index < 0 || index >= length ? "/index" : "/count", table, Say($"The {(rows ? "rows" : "columns")} {index} to {(long)index + count - 1} are not in the table."));
        return false;
    }

    public static void Address(ValidationContext context, string pointer, Table table, string what)
    {
        context.Report(
            CellAddressCode,
            pointer,
            Say($"{what} The table has {table.Rows.Count} rows and {table.Columns.Count} columns, counted from 0."),
            hint: Say($"Use rows 0 to {table.Rows.Count - 1} and columns 0 to {table.Columns.Count - 1}."));
    }

    /// <summary>Warns about what a fit could not solve: words that are wider than their cells, and a table that is still too high.</summary>
    public static void ReportOverflow(ApplyContext context, Table table, IReadOnlyList<TableRange> overflowing, bool fitsHeight, string columnsPointer, string heightPointer)
    {
        foreach (TableRange area in overflowing)
        {
            context.ReportWarning(
                StillOverflowsCode,
                columnsPointer,
                "A word of the cell is wider than the cell.",
                target: ElementRef.Of(table[area.Row, area.Column]).ToString(),
                hint: "Make the table wider, fit both the columns and the text, or shorten the text.");
        }

        if (!fitsHeight)
        {
            context.ReportWarning(
                StillOverflowsCode,
                heightPointer,
                "The table is still higher than the target with the smallest text.",
                target: ElementRef.Of(table).ToString(),
                hint: "Remove rows, shorten the text or allow smaller text with minFontSize of autoFitTable.");
        }
    }

    public static bool CheckSize(ValidationContext context, string pointer, long rows, long columns)
    {
        if (TableLimits.Exceeded(rows, columns) is not var (id, limit))
        {
            return true;
        }

        context.Report(
            SizeLimitCode,
            pointer,
            Say($"The table would have {rows} rows and {columns} columns, more than the limit {id.Name} of {limit} allows."),
            found: Say($"{rows}x{columns}"),
            hint: "Add fewer rows or columns, or split the data over several tables.");
        return false;
    }
}
