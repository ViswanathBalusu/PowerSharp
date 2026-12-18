// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace PowerSharp.Spreadsheet.Formulas;

/// <summary>
/// Reads R1C1 formula text and gives the A1 text of the same formula for a cell (spec 16 FR-CHM-314, section 6.11.1): <c>R2C3</c> is <c>$C$2</c>,
/// <c>R[-1]C[2]</c> is the cell one row up and two columns right, <c>RC</c> is the cell itself, <c>R</c> and <c>R[1]</c> are whole rows, <c>C</c>
/// and <c>C2</c> whole columns, and <c>R2:R5</c> or <c>C1:C3</c> are the row and column ranges. Files always store A1, so the result is what
/// <c>SetFormulaR1C1</c> stores.
/// </summary>
/// <remarks>
/// <para>
/// The text is converted, not parsed: only the R1C1 references change, and everything else is copied to the A1 grammar of
/// <see cref="FormulaParser"/>, which then checks the whole formula. The scan passes over strings, quoted worksheet names, array constants,
/// bracketed worksheet and table parts, error literals and numbers whole, so their characters are never read as references. A word is a
/// reference when it has the form <c>R</c>, <c>C</c>, <c>RC</c>, <c>R1</c>, <c>C5</c>, <c>R1C1</c>, <c>RC2</c>, <c>R3C</c>, <c>R[-1]C</c> or
/// <c>R[1]C[2]</c> in any case and no name character follows it; any other word is copied, so function calls, names and worksheet names go through
/// unchanged. The text may not hold a reference that A1 notation would read as a cell (<c>B2</c>) or any <c>$</c>, so A1 text is not accepted
/// by mistake; a function that looks like a cell, such as <c>LOG10(</c>, is a function.
/// </para>
/// <para>
/// Every problem is a <see cref="FormulaSyntaxException"/> whose <see cref="FormulaSyntaxException.Position"/> is an offset in the R1C1 text: a
/// row or column outside the grid is reported at the first character of its reference, and a problem that the A1 grammar finds is reported at the
/// R1C1 character that became the offending A1 character. The text may not be longer than <see cref="ChartWorkbookOptions.MaxFormulaLength"/>,
/// which is checked before anything is allocated, and the scan is one pass that never reads past the text.
/// </para>
/// </remarks>
internal static class R1C1Reader
{
    private const long MaxNumber = 100_000_000L;

    private static readonly string[] s_errorLiterals =
    [
        "#NULL!", "#DIV/0!", "#VALUE!", "#REF!", "#NAME?", "#NUM!", "#N/A", "#GETTING_DATA", "#SPILL!", "#CALC!",
    ];

    /// <summary>Converts R1C1 text to the A1 text of the same formula.</summary>
    /// <param name="text">The formula in R1C1 notation without the leading <c>=</c>.</param>
    /// <param name="row">The zero-based row of the cell that holds the formula, which relative references are relative to.</param>
    /// <param name="column">The zero-based column of the cell.</param>
    /// <param name="options">The limits of the workbook, or <see langword="null"/> for the defaults.</param>
    /// <param name="cellReference">The cell as A1 text with its worksheet, for the exception, or <see langword="null"/>.</param>
    /// <returns>The formula in A1 notation, which the grammar of spec 16 section 6.11.2 accepts as a cell formula.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> or <paramref name="column"/> is outside the grid.</exception>
    /// <exception cref="FormulaSyntaxException">The text is not a valid formula, or a reference lies outside the grid.</exception>
    internal static string ToA1(string text, int row, int column, ChartWorkbookOptions? options, string? cellReference)
    {
        ArgumentNullException.ThrowIfNull(text);
        SpreadsheetGrid.CheckRow(row, nameof(row));
        SpreadsheetGrid.CheckColumn(column, nameof(column));
        options ??= ChartWorkbookOptions.Default;
        if (text.Length > options.MaxFormulaLength)
        {
            FormulaParser.ThrowSyntax(
                options.MaxFormulaLength,
                string.Create(CultureInfo.InvariantCulture, $"the formula is longer than {options.MaxFormulaLength} characters (ChartWorkbookOptions.MaxFormulaLength)"),
                cellReference,
                null);
        }

        var output = new Output(text, row, column, cellReference);
        output.Convert();
        string a1 = output.ToString();
        if (!FormulaParser.TryParse(a1, FormulaParseContext.CellFormula, options, null, out _, out int position, out string? reason))
        {
            FormulaParser.ThrowSyntax(output.SourceOffset(position), reason, cellReference, null);
        }

        return a1;
    }

    // One reference as written: its row and column parts, each absolute (a one-based number), relative (an offset) or absent.
    private readonly record struct Part(bool Present, bool Absolute, long Value);

    private readonly record struct Reference(Part Row, Part Column, int End)
    {
        internal bool IsRowOnly => Row.Present && !Column.Present;

        internal bool IsColumnOnly => Column.Present && !Row.Present;
    }

    /// <summary>The A1 text being built, with the offset in the R1C1 text that each of its characters comes from.</summary>
    private sealed class Output
    {
        private readonly string _text;
        private readonly int _row;
        private readonly int _column;
        private readonly string? _cellReference;
        private readonly StringBuilder _builder;
        private readonly List<int> _sources;

        internal Output(string text, int row, int column, string? cellReference)
        {
            _text = text;
            _row = row;
            _column = column;
            _cellReference = cellReference;
            _builder = new StringBuilder(text.Length + 16);
            _sources = new List<int>(text.Length + 16);
        }

        public override string ToString()
        {
            return _builder.ToString();
        }

        /// <summary>Gets the offset in the R1C1 text of the character at an offset of the A1 text; the length of the text for the end.</summary>
        internal int SourceOffset(int position)
        {
            return (uint)position < (uint)_sources.Count ? _sources[position] : _text.Length;
        }

        internal void Convert()
        {
            int i = 0;
            int n = _text.Length;
            while (i < n)
            {
                char c = _text[i];
                if (c == '"')
                {
                    i = CopyQuoted(i, '"');
                }
                else if (c == '\'')
                {
                    i = CopyQuoted(i, '\'');
                }
                else if (c == '#')
                {
                    i = CopyError(i);
                }
                else if (c == '{')
                {
                    i = CopyArray(i);
                }
                else if (c == '[')
                {
                    i = CopyBrackets(i);
                }
                else if (c == '$')
                {
                    Fail(i, "'$' is not used in R1C1 notation");
                }
                else if (char.IsAsciiDigit(c) || (c == '.' && i + 1 < n && char.IsAsciiDigit(_text[i + 1])))
                {
                    i = CopyNumber(i);
                }
                else if (CellReferenceReader.IsNameStart(c))
                {
                    i = ConvertWord(i);
                }
                else
                {
                    Copy(i, i + 1);
                    i++;
                }
            }
        }

        private void Copy(int start, int end)
        {
            _builder.Append(_text, start, end - start);
            for (int i = start; i < end; i++)
            {
                _sources.Add(i);
            }
        }

        private void Emit(string text, int source)
        {
            _builder.Append(text);
            for (int i = 0; i < text.Length; i++)
            {
                _sources.Add(source);
            }
        }

        [DoesNotReturn]
        private void Fail(int position, string reason)
        {
            FormulaParser.ThrowSyntax(position, reason, _cellReference, null);
        }

        // A string or a quoted worksheet name, with the quote doubled inside; an unterminated one is copied to the end, where the A1 grammar finds it.
        private int CopyQuoted(int start, char quote)
        {
            int j = start + 1;
            while (j < _text.Length)
            {
                if (_text[j] == quote)
                {
                    if (j + 1 < _text.Length && _text[j + 1] == quote)
                    {
                        j += 2;
                        continue;
                    }

                    j++;
                    Copy(start, j);
                    return j;
                }

                j++;
            }

            Copy(start, _text.Length);
            return _text.Length;
        }

        private int CopyError(int start)
        {
            foreach (string literal in s_errorLiterals)
            {
                if (_text.AsSpan(start).StartsWith(literal, StringComparison.OrdinalIgnoreCase))
                {
                    Copy(start, start + literal.Length);
                    return start + literal.Length;
                }
            }

            Copy(start, start + 1);
            return start + 1;
        }

        // An array constant up to its closing brace; strings inside it may hold a brace.
        private int CopyArray(int start)
        {
            int j = start + 1;
            while (j < _text.Length && _text[j] != '}')
            {
                j = _text[j] == '"' ? SkipString(j) : j + 1;
            }

            int end = Math.Min(j + 1, _text.Length);
            Copy(start, end);
            return end;
        }

        private int SkipString(int start)
        {
            int j = start + 1;
            while (j < _text.Length)
            {
                if (_text[j] == '"')
                {
                    if (j + 1 < _text.Length && _text[j + 1] == '"')
                    {
                        j += 2;
                        continue;
                    }

                    return j + 1;
                }

                j++;
            }

            return _text.Length;
        }

        // A bracketed group such as [1] of a worksheet prefix or [Column] of a table, with ' escaping the next character; groups nest.
        private int CopyBrackets(int start)
        {
            int depth = 0;
            int j = start;
            while (j < _text.Length)
            {
                char c = _text[j];
                if (c == '\'')
                {
                    j += 2;
                    continue;
                }

                j++;
                if (c == '[')
                {
                    depth++;
                }
                else if (c == ']' && --depth == 0)
                {
                    break;
                }
            }

            int end = Math.Min(j, _text.Length);
            Copy(start, end);
            return end;
        }

        // A number such as 12, 1.5, .5 or 2E-3 is one piece, so that its E is not read as the start of a word.
        private int CopyNumber(int start)
        {
            int j = start;
            while (j < _text.Length && (char.IsAsciiDigit(_text[j]) || _text[j] == '.'))
            {
                j++;
            }

            if (j < _text.Length && (_text[j] | 0x20) == 'e')
            {
                int k = j + 1;
                if (k < _text.Length && _text[k] is '+' or '-')
                {
                    k++;
                }

                if (k < _text.Length && char.IsAsciiDigit(_text[k]))
                {
                    while (k < _text.Length && char.IsAsciiDigit(_text[k]))
                    {
                        k++;
                    }

                    j = k;
                }
            }

            Copy(start, j);
            return j;
        }

        // A word is an R1C1 reference, or a function, a worksheet name, a table name or a name that is copied.
        private int ConvertWord(int start)
        {
            if (TryReadReference(_text, start, out Reference reference))
            {
                return ConvertReference(start, reference);
            }

            int end = start;
            while (end < _text.Length && CellReferenceReader.IsNamePart(_text[end]))
            {
                end++;
            }

            ReadOnlySpan<char> word = _text.AsSpan(start, end - start);
            char next = end < _text.Length ? _text[end] : '\0';
            if (next == '[' || next == '(' || next == '!')
            {
                // A table name before its columns, a function, a worksheet name before its !.
            }
            else if (next == ':' && IsThreeDimensionalPrefix(end))
            {
                // Sheet1:Sheet3!
            }
            else if (CellReferenceReader.IsA1Cell(word))
            {
                Fail(start, "A1 references are not used in R1C1 notation");
            }

            Copy(start, end);
            return end;
        }

        // The text from a colon is a second worksheet name followed by !, as in Sheet1:Sheet3!A1.
        private bool IsThreeDimensionalPrefix(int colon)
        {
            int j = colon + 1;
            if (j >= _text.Length || !CellReferenceReader.IsNameStart(_text[j]))
            {
                return false;
            }

            while (j < _text.Length && CellReferenceReader.IsNamePart(_text[j]))
            {
                j++;
            }

            return j < _text.Length && _text[j] == '!';
        }

        // Writes the A1 text of a reference. A row alone or a column alone is a whole row or column, and with a colon and another of the same
        // kind it is the range of rows or columns.
        private int ConvertReference(int start, Reference first)
        {
            if (first.Row.Present && first.Column.Present)
            {
                string cell = CellText(start, first.Row, first.Column);
                Emit(cell, start);
                return first.End;
            }

            int end = first.End;
            string left = LineText(start, first);
            string? right = null;
            int rightStart = end + 1;
            if (end < _text.Length
                && _text[end] == ':'
                && rightStart < _text.Length
                && CellReferenceReader.IsNameStart(_text[rightStart])
                && TryReadReference(_text, rightStart, out Reference second)
                && (first.IsRowOnly ? second.IsRowOnly : second.IsColumnOnly))
            {
                right = LineText(rightStart, second);
                end = second.End;
            }

            Emit(left, start);
            if (right is null)
            {
                Emit(":", start);
                Emit(left, start);
            }
            else
            {
                Emit(":", first.End);
                Emit(right, rightStart);
            }

            return end;
        }

        // $B$2 for R2C2, C5 for R[3]C[-1] in the cell B2, and so on; a coordinate outside the grid is an error at the start of the reference.
        private string CellText(int start, Part row, Part column)
        {
            int r = Resolve(start, row, _row, SpreadsheetGrid.MaxRows, "row");
            int c = Resolve(start, column, _column, SpreadsheetGrid.MaxColumns, "column");
            var builder = new StringBuilder(12);
            if (column.Absolute)
            {
                builder.Append('$');
            }

            builder.Append(CellReferenceFormatter.ColumnName(c));
            if (row.Absolute)
            {
                builder.Append('$');
            }

            builder.Append(CultureInfo.InvariantCulture, $"{r + 1}");
            return builder.ToString();
        }

        // 2 or $2 for a row, B or $B for a column.
        private string LineText(int start, Reference reference)
        {
            var builder = new StringBuilder(8);
            if (reference.IsRowOnly)
            {
                int r = Resolve(start, reference.Row, _row, SpreadsheetGrid.MaxRows, "row");
                if (reference.Row.Absolute)
                {
                    builder.Append('$');
                }

                builder.Append(CultureInfo.InvariantCulture, $"{r + 1}");
            }
            else
            {
                int c = Resolve(start, reference.Column, _column, SpreadsheetGrid.MaxColumns, "column");
                if (reference.Column.Absolute)
                {
                    builder.Append('$');
                }

                builder.Append(CellReferenceFormatter.ColumnName(c));
            }

            return builder.ToString();
        }

        private int Resolve(int start, Part part, int cell, int size, string what)
        {
            long target = part.Absolute ? part.Value - 1 : cell + part.Value;
            if (target < 0 || target >= size)
            {
                Fail(start, "the " + what + " of the reference is outside the grid");
            }

            return (int)target;
        }
    }

    // Reads R, C, RC, R1, C5, R1C1, RC2, R3C, R[-1]C and R[1]C[2] at an offset, in any case. The word must end there: no name character, no
    // opening parenthesis (a call) and no exclamation mark (a worksheet name) may follow.
    private static bool TryReadReference(string text, int start, out Reference reference)
    {
        reference = default;
        int i = start;
        Part row = default;
        Part column = default;
        if (i < text.Length && (text[i] | 0x20) == 'r')
        {
            i++;
            if (!TryReadPart(text, ref i, out row))
            {
                return false;
            }
        }

        if (i < text.Length && (text[i] | 0x20) == 'c')
        {
            i++;
            if (!TryReadPart(text, ref i, out column))
            {
                return false;
            }
        }

        if (i == start || (i < text.Length && (CellReferenceReader.IsNamePart(text[i]) || text[i] is '(' or '!' or '[')))
        {
            return false;
        }

        reference = new Reference(row, column, i);
        return true;
    }

    // After R or C: digits (absolute), a bracketed signed number (relative) or nothing (the cell's own row or column).
    private static bool TryReadPart(string text, ref int i, out Part part)
    {
        part = new Part(true, false, 0);
        if (i >= text.Length)
        {
            return true;
        }

        if (char.IsAsciiDigit(text[i]))
        {
            long value = 0;
            while (i < text.Length && char.IsAsciiDigit(text[i]))
            {
                value = Math.Min((value * 10) + (text[i] - '0'), MaxNumber);
                i++;
            }

            part = new Part(true, true, value);
            return true;
        }

        if (text[i] != '[')
        {
            return true;
        }

        int j = i + 1;
        bool negative = false;
        if (j < text.Length && text[j] is '-' or '+')
        {
            negative = text[j] == '-';
            j++;
        }

        int digits = j;
        long offset = 0;
        while (j < text.Length && char.IsAsciiDigit(text[j]))
        {
            offset = Math.Min((offset * 10) + (text[j] - '0'), MaxNumber);
            j++;
        }

        if (j == digits || j >= text.Length || text[j] != ']')
        {
            return false;
        }

        part = new Part(true, false, negative ? -offset : offset);
        i = j + 1;
        return true;
    }
}
