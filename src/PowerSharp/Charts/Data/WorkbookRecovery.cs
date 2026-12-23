// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Package;

namespace PowerSharp.Charts;

/// <summary>A workbook that was built from the caches of a chart, with the references that have to change when it is used.</summary>
/// <param name="Workbook">The workbook.</param>
/// <param name="Rewrites">The holders whose reference or literal does not lead to the cells that hold its values, with the reference that does.</param>
internal sealed record RecoveredWorkbook(ChartWorkbook Workbook, IReadOnlyList<(ChartElement Holder, string Formula)> Rewrites);

/// <summary>Builds a workbook from the caches and literals of a chart (FR-CHM-343, spec 16 section 6.9).</summary>
internal static class WorkbookRecovery
{
    private const string General = "General";

    private static readonly SearchValues<char> s_notInNames = SearchValues.Create("[]:*?/\\");

    /// <summary>Tells whether a chart has references, so that a workbook can be rebuilt for them.</summary>
    /// <param name="chart">The chart.</param>
    /// <returns>The answer.</returns>
    public static bool HasReferences(Chart chart)
    {
        return ChartReferences.GetAll(chart).Any(static holder => ChartReferences.GetFormula(holder) is not null);
    }

    /// <summary>Builds the workbook.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="options">The options of the workbook.</param>
    /// <param name="includeLiterals">Whether literal values get references to the cells that they are written to (<c>CreateWorkbookFromCaches</c>).</param>
    /// <returns>The workbook and the references that change.</returns>
    public static RecoveredWorkbook Build(Chart chart, ChartWorkbookOptions options, bool includeLiterals)
    {
        ChartWorkbook workbook = NewWorkbookTemplate.Create(options, chart.Date1904 ? DateSystem.Excel1904 : DateSystem.Excel1900);
        var rewrites = new List<(ChartElement, string)>();
        var later = new List<ChartElement>();

        // The references that name their cells come first, so that the default layout goes around them.
        foreach (ChartElement holder in ChartReferences.GetAll(chart))
        {
            string? formula = ChartReferences.GetFormula(holder);
            if (formula is not null && TryFindCells(workbook, formula, out List<(Worksheet Sheet, DataBlock Block)> areas))
            {
                Write(chart, holder, areas);
            }
            else if (formula is not null || (includeLiterals && HasContent(holder)))
            {
                later.Add(holder);
            }
        }

        LayOut(chart, workbook, later, rewrites);
        AddTable(chart, workbook);
        return new RecoveredWorkbook(workbook, rewrites);
    }

    private static bool HasContent(ChartElement holder)
    {
        return holder is ChartValues { Source: not ChartValueSource.None, PointCount: > 0 } or ChartText { Kind: ChartTextKind.Literal };
    }

    // The default layout of section 6.8: categories in the first columns, then one column for each series, whose name is above it.
    private static void LayOut(Chart chart, ChartWorkbook workbook, List<ChartElement> holders, List<(ChartElement, string)> rewrites)
    {
        if (holders.Count == 0)
        {
            return;
        }

        Worksheet sheet = workbook.Worksheets[0];
        var pending = new HashSet<ChartElement>(holders, ReferenceEqualityComparer.Instance);
        List<ChartSeries> series = [.. chart.Series];
        int levels = series.Count == 0 ? 1 : Math.Max(1, series.Max(static one => one.Categories.LevelCount));
        int column = levels;
        var shared = new Dictionary<string, DataBlock>(StringComparer.Ordinal);
        foreach (ChartSeries one in series)
        {
            int width = one.BubbleSizes is null ? 1 : 2;
            while (IsUsed(sheet, column, width))
            {
                column++;
            }

            Place(one.Categories, 0, Math.Max(1, one.Categories.LevelCount));
            Place(one.Values, column, 1);
            if (one.BubbleSizes is { } bubbles)
            {
                Place(bubbles, column + 1, 1);
            }

            if (pending.Remove(one.Name))
            {
                var block = new DataBlock(sheet.Name, 0, column, 0, column);
                Write(chart, one.Name, [(sheet, block)]);
                rewrites.Add((one.Name, block.Format()));
            }

            column += width;
        }

        // Titles, labels, error bars and the other dimensions get a column of their own.
        foreach (ChartElement holder in holders)
        {
            if (pending.Remove(holder))
            {
                while (IsUsed(sheet, column, 1))
                {
                    column++;
                }

                int rows = holder is ChartValues values ? Math.Max(1, values.PointCount) : 1;
                var block = new DataBlock(sheet.Name, 1, column, rows, column);
                Write(chart, holder, [(sheet, block)]);
                rewrites.Add((holder, block.Format()));
                column++;
            }
        }

        void Place(ChartValues values, int at, int width)
        {
            if (!pending.Remove(values) || values.PointCount == 0)
            {
                return;
            }

            // Series that shared their categories share them again.
            string key = at == 0 ? Key(values) : string.Empty;
            if (at == 0 && shared.TryGetValue(key, out DataBlock known))
            {
                rewrites.Add((values, known.Format()));
                return;
            }

            int firstColumn = at;
            while (IsUsed(sheet, firstColumn, width))
            {
                firstColumn++;
            }

            var block = new DataBlock(sheet.Name, 1, firstColumn, values.PointCount, firstColumn + width - 1);
            Write(chart, values, [(sheet, block)]);
            rewrites.Add((values, block.Format()));
            if (at == 0)
            {
                shared[key] = block;
            }
        }
    }

    private static string Key(ChartValues values)
    {
        var key = new StringBuilder();
        for (int level = 0; level < values.LevelCount; level++)
        {
            for (int index = 0; index < values.PointCount; index++)
            {
                _ = key.Append(values.GetValue(index, level).ToString()).Append('\n');
            }

            _ = key.Append('\f');
        }

        return key.ToString();
    }

    private static bool IsUsed(Worksheet sheet, int firstColumn, int width)
    {
        if (sheet.UsedRange is not { } used)
        {
            return false;
        }

        for (int column = firstColumn; column < firstColumn + width; column++)
        {
            for (int row = used.Start.Row; row <= used.End.Row; row++)
            {
                if (!sheet[row, column].Value.IsEmpty)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // The rectangles of a reference, or of a union of them. The sheets that they name are made.
    private static bool TryFindCells(ChartWorkbook workbook, string formula, out List<(Worksheet Sheet, DataBlock Block)> areas)
    {
        areas = [];
        string text = formula.Length > 1 && formula[0] == '(' && formula[^1] == ')' ? formula[1..^1] : formula;
        var blocks = new List<DataBlock>();
        int start = 0;
        bool isQuoted = false;
        for (int index = 0; index <= text.Length; index++)
        {
            if (index < text.Length && text[index] == '\'')
            {
                isQuoted = !isQuoted;
            }
            else if (index == text.Length || (!isQuoted && text[index] == ','))
            {
                if (DataBlock.Parse(text[start..index]) is not { } block)
                {
                    return false;
                }

                blocks.Add(block);
                start = index + 1;
            }
        }

        var found = new List<(Worksheet, DataBlock)>(blocks.Count);
        foreach (DataBlock block in blocks)
        {
            Worksheet? sheet = block.Sheet is null
                ? workbook.Worksheets[0]
                : workbook.Worksheets.FirstOrDefault(one => string.Equals(one.Name, block.Sheet, StringComparison.OrdinalIgnoreCase));
            if (sheet is null)
            {
                // A name that no worksheet can have, such as that of another workbook, leaves the reference to the default layout.
                if (!IsSheetName(block.Sheet!))
                {
                    return false;
                }

                sheet = workbook.AddWorksheet(block.Sheet!);
            }

            found.Add((sheet, block));
        }

        areas = found;
        return true;
    }

    private static bool IsSheetName(string name)
    {
        return name.Length is > 0 and <= 31 && name.AsSpan().IndexOfAny(s_notInNames) < 0 && name[0] != '\'' && name[^1] != '\'';
    }

    private static void Write(Chart chart, ChartElement holder, List<(Worksheet Sheet, DataBlock Block)> areas)
    {
        if (holder is ChartText text)
        {
            if (text.PlainText.Length > 0)
            {
                (Worksheet sheet, DataBlock block) = areas[0];
                sheet[block.FirstRow, block.FirstColumn].SetValue(text.PlainText);
            }

            return;
        }

        var values = (ChartValues)holder;
        if (values.LevelCount > 1)
        {
            (Worksheet sheet, DataBlock block) = areas[0];
            bool byColumns = chart.Data.PlotBy == PlotBy.Columns;
            int positions = Math.Min(values.PointCount, byColumns ? block.LastRow - block.FirstRow + 1 : block.LastColumn - block.FirstColumn + 1);
            int lines = byColumns ? block.LastColumn - block.FirstColumn + 1 : block.LastRow - block.FirstRow + 1;
            for (int level = 0; level < Math.Min(values.LevelCount, lines); level++)
            {
                for (int index = 0; index < positions; index++)
                {
                    Cell cell = byColumns ? sheet[block.FirstRow + index, block.LastColumn - level] : sheet[block.LastRow - level, block.FirstColumn + index];
                    Write(cell, values.GetValue(index, level), null);
                }
            }

            return;
        }

        int point = 0;
        foreach ((Worksheet sheet, DataBlock block) in areas)
        {
            for (int row = block.FirstRow; row <= block.LastRow; row++)
            {
                for (int column = block.FirstColumn; column <= block.LastColumn; column++)
                {
                    if (point >= values.PointCount)
                    {
                        return;
                    }

                    ChartValue value = values.LevelCount == 0 ? ChartValue.Blank : values.GetValue(point, 0);
                    if (values.Content.NonNumericTexts is { } others && others.TryGetValue(point, out string? token))
                    {
                        value = ChartValue.FromText(token);
                    }

                    Write(sheet[row, column], value, values.IsNumeric ? values.FormatCode : null);
                    point++;
                }
            }
        }
    }

    private static void Write(Cell cell, ChartValue value, string? format)
    {
        switch (value.Kind)
        {
            case ChartValueKind.Number:
                cell.SetValue(value.Number);
                break;
            case ChartValueKind.Text:
                cell.SetValue(value.Text);
                break;
            case ChartValueKind.Error:
                cell.SetError(value.Text);
                break;
        }

        string? code = value.FormatCode ?? format;
        if (!string.IsNullOrEmpty(code) && !string.Equals(code, General, StringComparison.Ordinal))
        {
            cell.SetNumberFormat(code);
        }
    }

    private static void AddTable(Chart chart, ChartWorkbook workbook)
    {
        if (workbook.Worksheets[0] is { Tables.Count: 0, UsedRange: not null } sheet
            && ChartDataLayout.GetBounds(chart) is { LastRow: > 0 } bounds
            && (bounds.Sheet is null || string.Equals(bounds.Sheet, sheet.Name, StringComparison.OrdinalIgnoreCase)))
        {
            _ = NewWorkbookTemplate.AddDataTable(sheet, 0, 0, bounds.LastRow, bounds.LastColumn);
        }
    }
}
