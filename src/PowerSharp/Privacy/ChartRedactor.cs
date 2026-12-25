// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.Charts;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Sanitization;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Privacy;

/// <summary>
/// Masks what a chart holds more than once and must hold alike (T40.40.02, FR-ENH-084): the names of the worksheets, which formulas and the chart refer to, the headers of the tables, which are cells and names of columns and all differ, and the picture for programs that do
/// not know the chart.
/// </summary>
/// <remarks>
/// The walk over the texts masks each text by itself, which is enough for cells and caches. A mask can however be longer than the name of a worksheet may be, or hold characters that it may not, and two headers can get the same mask; Excel repairs such a workbook when it
/// opens it, and the chart loses its data. So these names are changed through the workbook, which rewrites the references, and the walk then goes over the new workbook.
/// </remarks>
internal static class ChartRedactor
{
    private const string DefaultSheetName = "Sheet";
    private static readonly SearchValues<char> s_notInSheetNames = SearchValues.Create(":\\/?*[]");

    /// <summary>Masks the names of worksheets and the headers of tables, and writes the caches that show such a header.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="scanner">The detectors.</param>
    /// <param name="mask">What takes the place of a match.</param>
    /// <returns><see langword="false"/> when there is no such name, or the workbook cannot be edited.</returns>
    public static bool RedactNames(Chart chart, PiiScanner scanner, MaskWriter mask)
    {
        ArgumentNullException.ThrowIfNull(chart);
        ChartData data = chart.Data;
        if (data.SourceKind != ChartDataSourceKind.EmbeddedWorkbook || !chart.IsReadable || chart.IsPivotChart)
        {
            return false;
        }

        try
        {
            ChartWorkbook read = data.GetWorkbook();
            if (read.IsReadOnly || data.IsWorkbookRecovered || !read.Worksheets.Any(sheet => HasMatch(sheet.Name) || sheet.Tables.Any(table => table.Columns.Any(HasMatch))))
            {
                return false;
            }
        }
        catch (Exception exception) when (exception is PowerSharpException or IOException && exception is not OperationCanceledException)
        {
            // The walk reports a workbook that nobody can read.
            return false;
        }

        // The editor records the change, so that a transaction can take it back. The formulas keep their values: a redaction calculates nothing.
        ChartDataEditor.Run(chart, editor =>
        {
            editor.SkipsRecalculation = true;
            RedactWorkbook(editor);
        });
        return true;

        void RedactWorkbook(ChartDataEditor editor)
        {
            ChartWorkbook workbook = editor.Workbook;
            foreach (Worksheet sheet in workbook.Worksheets.Where(sheet => HasMatch(sheet.Name)).ToArray())
            {
                sheet.Name = Unique(
                    ToSheetName(Mask(sheet.Name, scanner, mask)),
                    WorksheetNames.MaxLength,
                    name => workbook.Worksheets.Any(other => !ReferenceEquals(other, sheet) && string.Equals(other.Name, name, StringComparison.OrdinalIgnoreCase)));
            }

            var headers = new List<(Worksheet Sheet, int Row, int Column)>();
            foreach (Worksheet sheet in workbook.Worksheets)
            {
                foreach (SpreadsheetTable table in sheet.Tables.Where(table => table.Columns.Any(HasMatch)).ToArray())
                {
                    RedactHeaders(workbook, sheet, table, headers);
                }
            }

            TouchCaches(editor, headers);
        }

        bool HasMatch(string text)
        {
            return scanner.Scan(text).Count > 0;
        }

        void RedactHeaders(ChartWorkbook workbook, Worksheet sheet, SpreadsheetTable table, List<(Worksheet Sheet, int Row, int Column)> headers)
        {
            string[] columns = [.. table.Columns];
            var used = new HashSet<string>(columns.Where(name => !HasMatch(name)), StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < columns.Length; i++)
            {
                if (!HasMatch(columns[i]))
                {
                    continue;
                }

                string masked = Mask(columns[i], scanner, mask);
                masked = Unique(masked.Length == 0 ? "Column" + (i + 1).ToString(CultureInfo.InvariantCulture) : masked, int.MaxValue, used.Contains);
                _ = used.Add(masked);
                columns[i] = masked;
                if (table.HeaderRowCount > 0)
                {
                    (int row, int column) = (table.Range.Start.Row, table.Range.Start.Column + i);
                    sheet[row, column].SetValue(masked);
                    headers.Add((sheet, row, column));
                }
            }

            sheet.ReplaceTable(table, new SpreadsheetTable(table.Name, table.DisplayName, table.Range, table.HeaderRowCount, table.TotalsRowCount, columns));
            workbook.Source?.Changes?.MarkTablesChanged(sheet);
        }
    }

    /// <summary>Makes every save write another fallback than the picture that was read, which shows the texts as they were: a new picture when the save can draw charts, else the placeholder that names the kind of the chart.</summary>
    /// <param name="frame">The frame.</param>
    public static void DropFallbackPicture(ChartFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (frame is { ChartKind: ChartKind.Extended, AlternateContent: not null })
        {
            frame.IsFallbackRedacted = true;
        }
    }

    // Only the caches of the headers: another cache can differ from its cells since the file was made, and is no matter of a redaction.
    private static void TouchCaches(ChartDataEditor editor, List<(Worksheet Sheet, int Row, int Column)> headers)
    {
        var caches = new ChartCacheWriter(editor.Chart, editor.Workbook);
        foreach (ChartElement holder in ChartReferences.GetAll(editor.Chart))
        {
            if (ChartReferences.GetFormula(holder) is { } formula && headers.Exists(header => StaleCacheTracker.Covers(caches, formula, header.Sheet, header.Row, header.Column)))
            {
                editor.Touch(holder);
            }
        }
    }

    private static string Mask(string text, PiiScanner scanner, MaskWriter mask)
    {
        var result = new StringBuilder(text.Length);
        int from = 0;
        foreach ((int start, int end) in PiiScanner.Union(scanner.Scan(text)))
        {
            _ = result.Append(text, from, start - from).Append(mask.Write(end - start, isFirst: true));
            from = end;
        }

        return result.Append(text, from, text.Length - from).ToString();
    }

    private static string ToSheetName(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            _ = result.Append(s_notInSheetNames.Contains(c) || char.IsControl(c) ? '_' : c);
        }

        string name = Cut(result.ToString().Trim('\''), WorksheetNames.MaxLength).TrimEnd('\'');
        return string.IsNullOrWhiteSpace(name) ? DefaultSheetName : name;
    }

    // As Excel names a second column: with the next free number behind it.
    private static string Unique(string name, int maxLength, Func<string, bool> isTaken)
    {
        string candidate = name;
        for (int number = 2; isTaken(candidate); number++)
        {
            string suffix = number.ToString(CultureInfo.InvariantCulture);
            candidate = Cut(name, maxLength - suffix.Length) + suffix;
        }

        return candidate;
    }

    private static string Cut(string text, int length)
    {
        return text.Length <= length ? text : text[..(char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)];
    }
}
