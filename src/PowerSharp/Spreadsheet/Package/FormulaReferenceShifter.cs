// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;

namespace PowerSharp.Spreadsheet.Package;

/// <summary>
/// Moves the relative references of an A1 formula by a number of rows and columns, as a member of a shared-formula group sees the text of its anchor
/// (ECMA-376-1:2016 §18.3.1.40, <c>ST_CellFormulaType</c> <c>shared</c>; spec 16 SR-CHM-124): the writer of an edited worksheet writes each member
/// of a changed group as a normal formula with the text that this gives.
/// </summary>
/// <remarks>
/// <para>
/// The text is scanned, not parsed: string literals, quoted sheet names and bracketed parts (structured references, external workbook indexes) are
/// copied as they are; a cell (<c>B2</c>, <c>$B$2</c>), a range of cells, a range of columns (<c>B:C</c>) or a range of rows (<c>2:3</c>) is a
/// reference when it does not touch a name character on either side and is not followed by <c>(</c> (a function such as <c>LOG10</c>) or <c>!</c>
/// (a sheet name). Parts marked with <c>$</c> stay; the others move. A reference that would leave the grid becomes <c>#REF!</c>, as Excel writes it.
/// </para>
/// </remarks>
internal static class FormulaReferenceShifter
{
    private const string RefError = "#REF!";

    /// <summary>Moves the relative references of a formula.</summary>
    /// <param name="formula">The formula text without the leading <c>=</c>.</param>
    /// <param name="rows">The number of rows to move down; negative moves up.</param>
    /// <param name="columns">The number of columns to move right; negative moves left.</param>
    /// <returns>The moved text; <paramref name="formula"/> itself when nothing moves.</returns>
    internal static string Shift(string formula, int rows, int columns)
    {
        ArgumentNullException.ThrowIfNull(formula);
        if (rows == 0 && columns == 0)
        {
            return formula;
        }

        var builder = new StringBuilder(formula.Length + 8);
        int i = 0;
        while (i < formula.Length)
        {
            char c = formula[i];
            switch (c)
            {
                case '"':
                    i = CopyQuoted(formula, i, '"', builder);
                    continue;
                case '\'':
                    i = CopyQuoted(formula, i, '\'', builder);
                    continue;
                case '[':
                    i = CopyBracketed(formula, i, builder);
                    continue;
            }

            if ((c == '$' || char.IsAsciiLetterOrDigit(c)) && (i == 0 || !IsNameChar(formula[i - 1])) && TryShiftReference(formula, i, rows, columns, builder, out int end))
            {
                i = end;
                continue;
            }

            // A name, a function or a number is copied whole, so that a reference is never found inside one.
            if (IsNameChar(c))
            {
                int start = i;
                while (i < formula.Length && IsNameChar(formula[i]))
                {
                    i++;
                }

                builder.Append(formula, start, i - start);
                continue;
            }

            builder.Append(c);
            i++;
        }

        return builder.ToString();
    }

    private static bool IsNameChar(char c)
    {
        return char.IsLetterOrDigit(c) || c is '_' or '.' or '\\' or '?' or '$';
    }

    private static int CopyQuoted(string text, int start, char quote, StringBuilder builder)
    {
        int i = start + 1;
        while (i < text.Length)
        {
            if (text[i] == quote)
            {
                if (i + 1 < text.Length && text[i + 1] == quote)
                {
                    i += 2;
                    continue;
                }

                i++;
                break;
            }

            i++;
        }

        builder.Append(text, start, i - start);
        return i;
    }

    private static int CopyBracketed(string text, int start, StringBuilder builder)
    {
        int depth = 0;
        int i = start;
        while (i < text.Length)
        {
            char c = text[i];
            if (c == '\'' && i + 1 < text.Length)
            {
                // An apostrophe escapes the next character inside a structured reference.
                i += 2;
                continue;
            }

            if (c == '[')
            {
                depth++;
            }
            else if (c == ']')
            {
                depth--;
                if (depth == 0)
                {
                    i++;
                    break;
                }
            }

            i++;
        }

        builder.Append(text, start, i - start);
        return i;
    }

    // A cell, a cell range, a column range or a row range that starts at the index.
    private static bool TryShiftReference(string text, int start, int rows, int columns, StringBuilder builder, out int end)
    {
        end = start;
        if (TryCell(text, start, out Part first, out int after))
        {
            Part? second = null;
            if (after < text.Length && text[after] == ':' && TryCell(text, after + 1, out Part other, out int afterOther))
            {
                second = other;
                after = afterOther;
            }

            if (!IsBoundary(text, after))
            {
                return false;
            }

            end = after;
            Part movedFirst = first.Move(rows, columns);
            Part? movedSecond = second?.Move(rows, columns);
            if (!movedFirst.IsValid || movedSecond is { IsValid: false })
            {
                builder.Append(RefError);
                return true;
            }

            movedFirst.AppendTo(builder);
            if (movedSecond is { } last)
            {
                builder.Append(':');
                last.AppendTo(builder);
            }

            return true;
        }

        // Columns (B:C) or rows (2:3).
        if (TryLine(text, start, letters: true, out Part from, out int colon) && colon < text.Length && text[colon] == ':'
            && TryLine(text, colon + 1, letters: true, out Part to, out int stop) && IsBoundary(text, stop))
        {
            end = stop;
            AppendLines(builder, from.Move(0, columns), to.Move(0, columns));
            return true;
        }

        if (TryLine(text, start, letters: false, out from, out colon) && colon < text.Length && text[colon] == ':'
            && TryLine(text, colon + 1, letters: false, out to, out stop) && IsBoundary(text, stop))
        {
            end = stop;
            AppendLines(builder, from.Move(rows, 0), to.Move(rows, 0));
            return true;
        }

        return false;
    }

    private static void AppendLines(StringBuilder builder, Part from, Part to)
    {
        if (!from.IsValid || !to.IsValid)
        {
            builder.Append(RefError);
            return;
        }

        from.AppendTo(builder);
        builder.Append(':');
        to.AppendTo(builder);
    }

    // After a reference: the end, or a character that cannot continue a name, open a call or close a sheet name.
    private static bool IsBoundary(string text, int index)
    {
        return index >= text.Length || !(IsNameChar(text[index]) || text[index] is '(' or '!');
    }

    // $?letters$?digits, inside the grid.
    private static bool TryCell(string text, int start, out Part part, out int end)
    {
        part = default;
        end = start;
        int i = start;
        bool columnAbsolute = i < text.Length && text[i] == '$';
        if (columnAbsolute)
        {
            i++;
        }

        int column = 0;
        int letters = 0;
        while (i < text.Length && char.IsAsciiLetter(text[i]) && letters < 4)
        {
            column = (column * 26) + (char.ToUpperInvariant(text[i]) - 'A' + 1);
            letters++;
            i++;
        }

        if (letters is 0 or > 3 || column > SpreadsheetGrid.MaxColumns)
        {
            return false;
        }

        bool rowAbsolute = i < text.Length && text[i] == '$';
        if (rowAbsolute)
        {
            i++;
        }

        long row = 0;
        int digits = 0;
        while (i < text.Length && char.IsAsciiDigit(text[i]) && digits < 8)
        {
            row = (row * 10) + (text[i] - '0');
            digits++;
            i++;
        }

        if (digits is 0 or > 7 || row < 1 || row > SpreadsheetGrid.MaxRows)
        {
            return false;
        }

        end = i;
        part = new Part(column - 1, columnAbsolute, (int)row - 1, rowAbsolute, HasColumn: true, HasRow: true);
        return true;
    }

    // $?letters (a column) or $?digits (a row), inside the grid.
    private static bool TryLine(string text, int start, bool letters, out Part part, out int end)
    {
        part = default;
        end = start;
        int i = start;
        bool absolute = i < text.Length && text[i] == '$';
        if (absolute)
        {
            i++;
        }

        long value = 0;
        int count = 0;
        while (i < text.Length && count < 8 && (letters ? char.IsAsciiLetter(text[i]) : char.IsAsciiDigit(text[i])))
        {
            value = letters ? (value * 26) + (char.ToUpperInvariant(text[i]) - 'A' + 1) : (value * 10) + (text[i] - '0');
            count++;
            i++;
        }

        if (count == 0 || (letters && (count > 3 || value > SpreadsheetGrid.MaxColumns)) || (!letters && (count > 7 || value < 1 || value > SpreadsheetGrid.MaxRows)))
        {
            return false;
        }

        end = i;
        part = letters
            ? new Part((int)value - 1, absolute, 0, false, HasColumn: true, HasRow: false)
            : new Part(0, false, (int)value - 1, absolute, HasColumn: false, HasRow: true);
        return true;
    }

    /// <summary>One end of a reference: a column, a row or both, each with its <c>$</c> marker.</summary>
    private readonly record struct Part(int Column, bool ColumnAbsolute, int Row, bool RowAbsolute, bool HasColumn, bool HasRow)
    {
        internal bool IsValid => (!HasColumn || (Column >= 0 && Column < SpreadsheetGrid.MaxColumns)) && (!HasRow || (Row >= 0 && Row < SpreadsheetGrid.MaxRows));

        internal Part Move(int rows, int columns)
        {
            return this with
            {
                Column = HasColumn && !ColumnAbsolute ? Column + columns : Column,
                Row = HasRow && !RowAbsolute ? Row + rows : Row,
            };
        }

        internal void AppendTo(StringBuilder builder)
        {
            if (HasColumn)
            {
                if (ColumnAbsolute)
                {
                    builder.Append('$');
                }

                builder.Append(CellReferenceFormatter.ColumnName(Column));
            }

            if (HasRow)
            {
                if (RowAbsolute)
                {
                    builder.Append('$');
                }

                builder.Append((Row + 1).ToString(CultureInfo.InvariantCulture));
            }
        }
    }
}
