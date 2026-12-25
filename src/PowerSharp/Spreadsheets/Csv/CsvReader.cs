// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet.Package;

namespace PowerSharp.Spreadsheet.Import;

/// <summary>Turns CSV text into the cells of a worksheet (spec 31 FR-IMP-423, SR-IMP-115). The text is split by the reader that charts use for CSV data.</summary>
internal static class CsvReader
{
    // More digits than a number of a cell can hold would be lost, so such a field stays text.
    private const int MaxDigits = 15;

    private const int DetectionLines = 10;

    private static readonly char[] s_delimiters = [',', ';', '\t', '|'];

    /// <summary>Reads the text into the first worksheet of a workbook.</summary>
    internal static void Read(string text, CsvOptions options, ChartWorkbook book, WorkbookLimits limits, DiagnosticsReporter diagnostics)
    {
        char delimiter = options.Delimiter ?? DetectDelimiter(text, options.Culture ?? CultureInfo.InvariantCulture);
        if (!Rfc4180Reader.TryRead(text, delimiter, '"', default, out List<List<string>> rows, out (int Row, int Column) open))
        {
            diagnostics.ReportAndThrow(
                DiagnosticDescriptors.WorkbookMissingOrCorrupt,
                new CorruptDocumentException(
                    DiagnosticDescriptors.WorkbookMissingOrCorrupt.Code,
                    string.Create(CultureInfo.InvariantCulture, $"The quoted field {open.Column} of row {open.Row} has no closing quotation mark.")));
        }

        CultureInfo culture = options.Culture ?? CultureInfo.InvariantCulture;
        Worksheet sheet = book.AppendWorksheet(options.SheetName);
        var budget = new CellCount(limits, diagnostics);
        for (int row = 0; row < rows.Count; row++)
        {
            List<string> fields = rows[row];
            if (row >= SpreadsheetGrid.MaxRows || fields.Count > SpreadsheetGrid.MaxColumns)
            {
                diagnostics.ReportAndThrow(
                    DiagnosticDescriptors.WorkbookMissingOrCorrupt,
                    new UnsupportedFormatException(
                        DiagnosticDescriptors.WorkbookMissingOrCorrupt.Code, "The text has more rows or columns than a worksheet, which has 1,048,576 rows and 16,384 columns."));
            }

            for (int column = 0; column < fields.Count; column++)
            {
                string field = fields[column];
                if (field.Length > 0)
                {
                    budget.Charge();
                    sheet.Store.Put(row, column, new CellRecord { Value = TryParseNumber(field, culture, out double number) ? CellValue.FromNumber(number) : CellValue.FromText(field) });
                }
            }
        }
    }

    /// <summary>
    /// Finds the delimiter of the first ten lines: the one that most lines have as often as the first line does, and of several the one that is there most often. A line
    /// break inside quotation marks does not end a line. The decimal separator of the culture is a delimiter only when there is no other.
    /// </summary>
    internal static char DetectDelimiter(string text, CultureInfo culture)
    {
        var lines = new List<int[]> { new int[s_delimiters.Length] };
        bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '"')
            {
                quoted = !quoted;
            }
            else if (!quoted && (c is '\r' or '\n'))
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                if (lines.Count == DetectionLines)
                {
                    break;
                }

                lines.Add(new int[s_delimiters.Length]);
            }
            else if (!quoted && Array.IndexOf(s_delimiters, c) is >= 0 and int found)
            {
                lines[^1][found]++;
            }
        }

        int best = 0;
        (bool IsNoDecimal, int Lines, int Count) bestScore = default;
        for (int d = 0; d < s_delimiters.Length; d++)
        {
            int first = lines[0][d];
            int same = 0;
            foreach (int[] line in lines)
            {
                same += first > 0 && line[d] == first ? 1 : 0;
            }

            (bool, int, int) score = (same > 0 && !culture.NumberFormat.NumberDecimalSeparator.Contains(s_delimiters[d], StringComparison.Ordinal), same, first);
            if (score.CompareTo(bestScore) > 0)
            {
                bestScore = score;
                best = d;
            }
        }

        return s_delimiters[best];
    }

    /// <summary>
    /// Reads a field as a number of a culture. A field that is more than a number stays text: a code with zeros in front such as <c>007</c>, and digits beyond the 15 that a
    /// cell holds.
    /// </summary>
    internal static bool TryParseNumber(string field, CultureInfo culture, out double number)
    {
        const NumberStyles Styles = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent | NumberStyles.AllowLeadingWhite
            | NumberStyles.AllowTrailingWhite | NumberStyles.AllowThousands;
#pragma warning disable PSR006 // The culture is the one that the caller gave for the file (CsvOptions.Culture), never the one of the host.
        return double.TryParse(field, Styles, culture, out number) && double.IsFinite(number) && IsPlain(field.Trim(), culture.NumberFormat);
#pragma warning restore PSR006
    }

    // The digits before the decimal separator: no zeros in front, groups of three digits when there are groups, and not too many digits in all.
    private static bool IsPlain(string field, NumberFormatInfo format)
    {
        int exponent = field.AsSpan().IndexOfAny('e', 'E');
        ReadOnlySpan<char> digits = exponent < 0 ? field : field.AsSpan(0, exponent);
        int count = 0;
        foreach (char c in digits)
        {
            count += char.IsAsciiDigit(c) ? 1 : 0;
        }

        int point = digits.IndexOf(format.NumberDecimalSeparator, StringComparison.Ordinal);
        ReadOnlySpan<char> whole = (point < 0 ? digits : digits[..point]).TrimStart("+-");
        if (count > MaxDigits || (whole.Length > 1 && whole[0] == '0'))
        {
            return false;
        }

        string separator = format.NumberGroupSeparator;
        if (separator.Length == 0 || !digits.Contains(separator, StringComparison.Ordinal))
        {
            return true;
        }

        if (point >= 0 && digits[point..].Contains(separator, StringComparison.Ordinal))
        {
            return false;
        }

        bool isFirst = true;
        foreach (Range part in whole.Split(separator))
        {
            int length = whole[part].Length;
            if (isFirst ? length is 0 or > 3 : length != 3)
            {
                return false;
            }

            isFirst = false;
        }

        return true;
    }

    private struct CellCount(WorkbookLimits limits, DiagnosticsReporter diagnostics)
    {
        private long _count;

        internal void Charge()
        {
            if (++_count > limits.MaxCellsRead)
            {
                diagnostics.ThrowLimitExceeded(limits[WorkbookLimitKind.MaxCellsRead].Id, limits.MaxCellsRead, _count);
            }
        }
    }
}
