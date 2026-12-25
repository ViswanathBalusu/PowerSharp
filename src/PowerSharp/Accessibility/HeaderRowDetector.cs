// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Tables;

namespace PowerSharp.Accessibility;

/// <summary>What the first row of a table looks like beside the others.</summary>
internal enum HeaderRowEvidence
{
    /// <summary>The first row differs from the rows below it.</summary>
    Distinct,

    /// <summary>The first row looks like the rows below it, or its own cells differ, so nothing says that it is a header.</summary>
    Uniform,

    /// <summary>The first row has no text.</summary>
    EmptyFirstRow,

    /// <summary>No row below the first has text.</summary>
    NoBody,
}

/// <summary>
/// Tells whether the first row of a table looks like a header although the table does not say so (spec 40 FR-ENH-222): all its cells with text have a fill, a weight or a font size that the rows below do
/// not have.
/// </summary>
/// <remarks>
/// A row has a value when all its cells with text have it, so that a bold first column says nothing. The bands of the table style are no fill of a row. A total at the end is often bold like the header:
/// for the weight and the size it is enough that the second row and at least half of the rows below are different. A fill has to be in no other row, because rows are also striped by hand.
/// </remarks>
internal static class HeaderRowDetector
{
    /// <summary>Compares the first row with the others.</summary>
    /// <param name="table">The table.</param>
    /// <param name="differences">What is different: <c>bold</c>, <c>fontSize</c>, <c>fill</c>.</param>
    /// <returns>What it says.</returns>
    internal static HeaderRowEvidence Examine(Table table, out IReadOnlyList<string> differences)
    {
        differences = [];
        RowLook[] rows = [.. Enumerable.Range(0, table.Rows.Count).Select(row => Look(table, row))];
        if (rows.Length == 0 || !rows[0].HasText)
        {
            return HeaderRowEvidence.EmptyFirstRow;
        }

        RowLook[] body = [.. rows.Skip(1).Where(static row => row.HasText)];
        if (body.Length == 0)
        {
            return HeaderRowEvidence.NoBody;
        }

        RowLook first = rows[0];
        var found = new List<string>();
        if (first.Bold == true && Mostly(static (row, _) => row.Bold != true))
        {
            found.Add("bold");
        }

        if (first.Size is not null && Mostly(static (row, header) => row.Size != header.Size))
        {
            found.Add("fontSize");
        }

        if (first.Fill is { } fill && body.All(row => !fill.Equals(row.Fill)))
        {
            found.Add("fill");
        }

        differences = found;
        return found.Count > 0 ? HeaderRowEvidence.Distinct : HeaderRowEvidence.Uniform;

        bool Mostly(Func<RowLook, RowLook, bool> differs)
        {
            return differs(body[0], first) && 2 * body.Count(row => differs(row, first)) >= body.Length;
        }
    }

    private static RowLook Look(Table table, int row)
    {
        var cells = new List<(bool? Bold, Length? Size, Fill? Fill)>();
        for (int column = 0; column < table.Columns.Count; column++)
        {
            TableCell cell = table[row, column];
            if (cell.IsHorizontalContinuation || cell.IsVerticalContinuation || !ReadingOrder.HasText(cell.TextBody))
            {
                continue;
            }

            EffectiveRunProperties[] runs = [.. cell.TextBody!.Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<Run>().Where(static run => !string.IsNullOrWhiteSpace(run.Text)).Select(static run => run.GetEffective())];
            EffectiveValue<Fill> fill = table.GetEffectiveCellFormat(row, column).Fill;
            cells.Add((Common(runs, static run => run.Bold), Common(runs, static run => run.Size), fill.SourceRegion is null && fill.Value is not NoFill ? fill.Value : null));
        }

        return cells.Count == 0
            ? default
            : new RowLook(true, Same(cells.Select(static cell => cell.Bold)), Same(cells.Select(static cell => cell.Size)), cells.All(cell => Equals(cell.Fill, cells[0].Fill)) ? cells[0].Fill : null);
    }

    private static T? Common<T>(EffectiveRunProperties[] runs, Func<EffectiveRunProperties, T> value)
        where T : struct
    {
        return Same(runs.Select(run => (T?)value(run)));
    }

    // The value that all have, or null.
    private static T? Same<T>(IEnumerable<T?> values)
        where T : struct
    {
        T?[] distinct = [.. values.Distinct().Take(2)];
        return distinct.Length == 1 ? distinct[0] : null;
    }

    private readonly record struct RowLook(bool HasText, bool? Bold, Length? Size, Fill? Fill);
}
