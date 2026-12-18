// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace PowerSharp.Spreadsheet.Formulas;

/// <summary>
/// Writes A1 formula text as R1C1 text relative to a cell (spec 16 FR-CHM-314, section 6.11.1): <c>R2C3</c> for an absolute cell,
/// <c>R[-1]C[2]</c> for a relative one, <c>RC</c> for the cell itself, and <c>R</c>, <c>C</c>, <c>R2</c> and <c>C[1]</c> for whole rows and whole
/// columns. Worksheet prefixes are copied as they are, so <c>Sheet1!B2</c> becomes <c>Sheet1!R2C2</c>.
/// </summary>
/// <remarks>
/// <para>
/// Only the cell and whole-row and whole-column tokens of the formula change; every other character is copied, so strings, names, operators,
/// white space and function calls keep their text and case (<c>sum(a1)</c> becomes <c>sum(R1C1)</c>). A cell has its row and column parts in
/// the order <c>R</c> then <c>C</c>; a part without a <c>$</c> is relative, <c>[0]</c> is written as nothing, and a part with a <c>$</c> is the
/// one-based number. A whole-row or whole-column range whose two ends are the same row or column, with the same <c>$</c>, is written once
/// (<c>2:2</c> is <c>R2</c>, <c>A:A</c> is <c>C1</c>), as Excel does; any other pair is written as <c>R2:R5</c> or <c>C1:C3</c>.
/// </para>
/// <para>
/// A formula that does not tokenize has no R1C1 text: <see cref="TryFormat"/> gives <see langword="false"/>. The output is culture-invariant and
/// deterministic.
/// </para>
/// </remarks>
internal static class R1C1Formatter
{
    /// <summary>Writes a formula as R1C1 text.</summary>
    /// <param name="a1">The formula in A1 notation, without the leading <c>=</c>.</param>
    /// <param name="row">The zero-based row of the cell that holds the formula, which relative references are relative to.</param>
    /// <param name="column">The zero-based column of the cell.</param>
    /// <param name="options">The limits of the workbook, or <see langword="null"/> for the defaults.</param>
    /// <param name="r1c1">The formula in R1C1 notation, when the text tokenizes.</param>
    /// <returns><see langword="true"/> when the text tokenizes; <see langword="false"/> for text that is not a formula.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="a1"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> or <paramref name="column"/> is outside the grid.</exception>
    internal static bool TryFormat(string a1, int row, int column, ChartWorkbookOptions? options, [NotNullWhen(true)] out string? r1c1)
    {
        ArgumentNullException.ThrowIfNull(a1);
        SpreadsheetGrid.CheckRow(row, nameof(row));
        SpreadsheetGrid.CheckColumn(column, nameof(column));
        r1c1 = null;
        if (!FormulaTokenizer.TryTokenize(a1, options, null, out FormulaToken[]? tokens, out _, out _))
        {
            return false;
        }

        var builder = new StringBuilder(a1.Length + 16);
        foreach (FormulaToken token in tokens)
        {
            switch (token.Kind)
            {
                case FormulaTokenKind.Cell:
                    AppendRow(builder, token.Row, token.RowAbsolute, row);
                    AppendColumn(builder, token.Column, token.ColumnAbsolute, column);
                    break;

                case FormulaTokenKind.RowRange:
                    AppendRow(builder, token.RangeStart, token.RangeStartAbsolute, row);
                    if (token.RangeStart != token.RangeEnd || token.RangeStartAbsolute != token.RangeEndAbsolute)
                    {
                        builder.Append(':');
                        AppendRow(builder, token.RangeEnd, token.RangeEndAbsolute, row);
                    }

                    break;

                case FormulaTokenKind.ColumnRange:
                    AppendColumn(builder, token.RangeStart, token.RangeStartAbsolute, column);
                    if (token.RangeStart != token.RangeEnd || token.RangeStartAbsolute != token.RangeEndAbsolute)
                    {
                        builder.Append(':');
                        AppendColumn(builder, token.RangeEnd, token.RangeEndAbsolute, column);
                    }

                    break;

                default:
                    builder.Append(a1, token.Start, token.Length);
                    break;
            }
        }

        r1c1 = builder.ToString();
        return true;
    }

    // R2 (absolute, one-based), R[-1] (relative), R (the row of the cell).
    private static void AppendRow(StringBuilder builder, int target, bool absolute, int cellRow)
    {
        builder.Append('R');
        AppendPart(builder, target, absolute, cellRow);
    }

    private static void AppendColumn(StringBuilder builder, int target, bool absolute, int cellColumn)
    {
        builder.Append('C');
        AppendPart(builder, target, absolute, cellColumn);
    }

    private static void AppendPart(StringBuilder builder, int target, bool absolute, int cell)
    {
        if (absolute)
        {
            builder.Append(CultureInfo.InvariantCulture, $"{target + 1}");
            return;
        }

        int offset = target - cell;
        if (offset != 0)
        {
            builder.Append(CultureInfo.InvariantCulture, $"[{offset}]");
        }
    }
}
