// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// Writes cells, ranges and references as A1 text (spec 16 FR-CHM-275, FR-CHM-301, section 6.11.10): column letters, <c>$</c> markers, and
/// worksheet prefixes quoted exactly when <see cref="SheetNameQuoting"/> requires it. What <see cref="CellReferenceReader"/> reads, the
/// formatter writes back in the form that Excel writes.
/// </summary>
/// <remarks>
/// <para>
/// The output is culture-invariant and deterministic. A coordinate outside the grid throws <see cref="ArgumentOutOfRangeException"/>, as the
/// indices of the workbook model do (FR-CHM-275). A range takes its worksheet from its start; the worksheet of its end is not written.
/// </para>
/// </remarks>
internal static class CellReferenceFormatter
{
    /// <summary>Gets the letters of a column: 0 is <c>A</c>, 25 is <c>Z</c>, 26 is <c>AA</c> and 16,383 is <c>XFD</c>.</summary>
    /// <param name="column">The zero-based column, from 0 to 16,383.</param>
    /// <returns>The letters, in upper case.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="column"/> is outside the grid.</exception>
    internal static string ColumnName(int column)
    {
        var builder = new StringBuilder(3);
        AppendColumnLetters(builder, column);
        return builder.ToString();
    }

    /// <summary>Writes a cell reference with its worksheet prefix, when it has one, and its <c>$</c> markers.</summary>
    /// <param name="reference">The reference.</param>
    /// <returns>For example <c>Sheet1!$B$2</c> or <c>'My sheet'!C3</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The row or the column is outside the grid.</exception>
    internal static string Format(CellReference reference)
    {
        var builder = new StringBuilder();
        AppendSheet(builder, reference.Sheet);
        AppendCell(builder, reference);
        return builder.ToString();
    }

    /// <summary>Writes a range as <c>start:end</c>, qualified once with the worksheet of its start.</summary>
    /// <param name="range">The range.</param>
    /// <returns>For example <c>Sheet1!$B$2:$B$5</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A row or a column is outside the grid.</exception>
    internal static string Format(CellRange range)
    {
        var builder = new StringBuilder();
        AppendSheet(builder, range.Start.Sheet);
        AppendCell(builder, range.Start);
        builder.Append(':');
        AppendCell(builder, range.End);
        return builder.ToString();
    }

    /// <summary>Writes an area in the shape that it was read with: a cell, <c>A1:B2</c>, <c>A:C</c> or <c>1:3</c>.</summary>
    /// <param name="area">The area.</param>
    /// <returns>The text, with the worksheet prefix of the area.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A row or a column is outside the grid.</exception>
    /// <exception cref="ArgumentException">The kind of the area is not a member of <see cref="ReferenceAreaKind"/>.</exception>
    internal static string Format(ReferenceArea area)
    {
        var builder = new StringBuilder();
        AppendArea(builder, area);
        return builder.ToString();
    }

    /// <summary>Writes parsed reference text back as text.</summary>
    /// <param name="reference">The parsed reference.</param>
    /// <returns>For example <c>Sheet1!$B$2:$B$5</c>, <c>(Sheet1!$B$2,Sheet1!$B$4:$B$6)</c>, <c>Sheet1!Sales</c>, <c>[0]!Sales</c> or <c>#REF!</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A row or a column is outside the grid.</exception>
    internal static string Format(ParsedReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        var builder = new StringBuilder();
        switch (reference.Kind)
        {
            case ReferenceKind.Area:
                AppendArea(builder, reference.Areas[0]);
                break;
            case ReferenceKind.Union:
                builder.Append('(');
                for (int i = 0; i < reference.Areas.Count; i++)
                {
                    if (i > 0)
                    {
                        builder.Append(',');
                    }

                    AppendArea(builder, reference.Areas[i]);
                }

                builder.Append(')');
                break;
            case ReferenceKind.Name:
                if (reference.WorkbookQualified)
                {
                    builder.Append("[0]!");
                }

                AppendSheet(builder, reference.Sheet);
                builder.Append(reference.Name);
                break;
            default:
                AppendSheet(builder, reference.Sheet);
                builder.Append("#REF!");
                break;
        }

        return builder.ToString();
    }

    private static void AppendArea(StringBuilder builder, ReferenceArea area)
    {
        CellRange range = area.Range;
        AppendSheet(builder, range.Start.Sheet);
        switch (area.Kind)
        {
            case ReferenceAreaKind.Cell:
                AppendCell(builder, range.Start);
                break;
            case ReferenceAreaKind.Range:
                AppendCell(builder, range.Start);
                builder.Append(':');
                AppendCell(builder, range.End);
                break;
            case ReferenceAreaKind.Columns:
                AppendColumn(builder, range.Start.Column, range.Start.ColumnAbsolute);
                builder.Append(':');
                AppendColumn(builder, range.End.Column, range.End.ColumnAbsolute);
                break;
            case ReferenceAreaKind.Rows:
                AppendRow(builder, range.Start.Row, range.Start.RowAbsolute);
                builder.Append(':');
                AppendRow(builder, range.End.Row, range.End.RowAbsolute);
                break;
            default:
                throw new ArgumentException("The kind of the area is not a member of ReferenceAreaKind.", nameof(area));
        }
    }

    private static void AppendSheet(StringBuilder builder, string? sheet)
    {
        if (sheet is null)
        {
            return;
        }

        SheetNameQuoting.Append(builder, sheet);
        builder.Append('!');
    }

    private static void AppendCell(StringBuilder builder, CellReference cell)
    {
        AppendColumn(builder, cell.Column, cell.ColumnAbsolute);
        AppendRow(builder, cell.Row, cell.RowAbsolute);
    }

    private static void AppendColumn(StringBuilder builder, int column, bool absolute)
    {
        if (absolute)
        {
            builder.Append('$');
        }

        AppendColumnLetters(builder, column);
    }

    private static void AppendRow(StringBuilder builder, int row, bool absolute)
    {
        SpreadsheetGrid.CheckRow(row, nameof(row));
        if (absolute)
        {
            builder.Append('$');
        }

        builder.Append(CultureInfo.InvariantCulture, $"{row + 1}");
    }

    private static void AppendColumnLetters(StringBuilder builder, int column)
    {
        SpreadsheetGrid.CheckColumn(column, nameof(column));
        Span<char> letters = stackalloc char[3];
        int start = letters.Length;
        int number = column + 1;
        while (number > 0)
        {
            number--;
            letters[--start] = (char)('A' + (number % 26));
            number /= 26;
        }

        builder.Append(letters[start..]);
    }
}
