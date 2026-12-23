// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Xml;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Calculation;
using PowerSharp.Spreadsheet.Package;

namespace PowerSharp.Charts;

/// <summary>
/// The one path of every edit of chart data (FR-CHM-250, FR-CHM-259 to FR-CHM-261): checks, cells, recalculation, caches. The edit is one change of the presentation, and an
/// exception leaves workbook, references and caches as they were.
/// </summary>
internal sealed class ChartDataEditor
{
    private readonly HashSet<ChartElement> _touched = new(ReferenceEqualityComparer.Instance);
    private ChartWorkbook? _workbook;
    private TableLink? _table;
    private bool _isNew;

    private ChartDataEditor(Chart chart)
    {
        Chart = chart;
    }

    public Chart Chart { get; }

    /// <summary>Gets or sets a value indicating whether the formulas keep their values in this edit.</summary>
    public bool SkipsRecalculation { get; set; }

    /// <summary>Gets the direction of the series.</summary>
    public PlotBy By => Chart.Data.PlotBy;

    /// <summary>Gets the workbook, which the edit can change from then on. A chart without data gets a new one.</summary>
    public ChartWorkbook Workbook
    {
        get
        {
            if (_workbook is null)
            {
                _isNew = Chart.Data.SourceKind == ChartDataSourceKind.None;
                _workbook = Chart.Data.BeginWorkbookEdit();
                _table = TableLink.Find(this);
            }

            return _workbook;
        }
    }

    /// <summary>Runs an edit, or joins the one that is running.</summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="chart">The chart.</param>
    /// <param name="edit">The edit.</param>
    /// <returns>The result.</returns>
    public static T Run<T>(Chart chart, Func<ChartDataEditor, T> edit)
    {
        ChartData data = chart.Data;
        if (data.Editor is { } running)
        {
            return edit(running);
        }

        Check(chart);
        var editor = new ChartDataEditor(chart);
        List<(ChartElement Holder, object? Content)>? detached = null;
        if (chart.Presentation is null)
        {
            // Nothing records the changes of a chart outside of a presentation.
            detached = [.. ChartReferences.GetAll(chart).OfType<ChartValues>().Select(static values => ((ChartElement)values, (object?)values.Content))];
        }

        data.Editor = editor;
        data.PreviousRevision = null;
        try
        {
            return chart.Presentation is { } presentation ? ImportTransaction.Run(presentation, _ => editor.Execute(edit)) : editor.Execute(edit);
        }
        catch
        {
            if (detached is not null)
            {
                data.UndoWorkbookEdit();
                foreach ((ChartElement holder, object? content) in detached)
                {
                    ((ChartValues)holder).SetContent((ChartValueContent)content!);
                }
            }

            data.SyncWorkbook();
            throw;
        }
        finally
        {
            data.Editor = null;
        }
    }

    public static void Run(Chart chart, Action<ChartDataEditor> edit)
    {
        _ = Run(chart, editor =>
        {
            edit(editor);
            return 0;
        });
    }

    /// <summary>Rewrites the cache of a dimension or a text at the end of the edit.</summary>
    /// <param name="holder">The dimension or text.</param>
    public void Touch(ChartElement holder)
    {
        _ = _touched.Add(holder);
    }

    /// <summary>Lets a dimension or text refer to other cells.</summary>
    /// <param name="holder">The dimension or text.</param>
    /// <param name="block">The cells.</param>
    public void Refer(ChartElement holder, DataBlock block)
    {
        ChartReferences.SetFormula(holder, block.Format());
        Touch(holder);
    }

    /// <summary>Gets the worksheet of a reference.</summary>
    /// <param name="block">The reference.</param>
    /// <returns>The worksheet.</returns>
    public Worksheet GetSheet(DataBlock block)
    {
        IReadOnlyList<Worksheet> sheets = Workbook.Worksheets;
        if (block.Sheet is null && sheets.Count > 0)
        {
            return sheets[0];
        }

        return sheets.FirstOrDefault(sheet => string.Equals(sheet.Name, block.Sheet, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("The workbook of the chart has no worksheet " + block.Sheet + ".");
    }

    public Cell GetCell(DataBlock block, int line, int position)
    {
        return GetCell(GetSheet(block), By, line, position);
    }

    /// <summary>Gets a cell. A loop takes the worksheet and the direction once: both are searched for, the direction in all series.</summary>
    public static Cell GetCell(Worksheet sheet, PlotBy by, int line, int position)
    {
        return by == PlotBy.Columns ? sheet[position, line] : sheet[line, position];
    }

    public void InsertLines(DataBlock block, int line, int count)
    {
        Worksheet sheet = GetSheet(block);
        if (By == PlotBy.Columns)
        {
            sheet.InsertColumns(line, count);
        }
        else
        {
            sheet.InsertRows(line, count);
        }
    }

    public void DeleteLines(DataBlock block, int line, int count)
    {
        DeleteLines(By, block.WithLines(By, line, line + count - 1));
    }

    /// <summary>Deletes the lines of a block, also when no series is left that says how they lie.</summary>
    /// <param name="by">The direction of the lines.</param>
    /// <param name="block">The block.</param>
    public void DeleteLines(PlotBy by, DataBlock block)
    {
        Worksheet sheet = GetSheet(block);
        if (by == PlotBy.Columns)
        {
            sheet.DeleteColumns(block.FirstColumn, block.Lines(by));
        }
        else
        {
            sheet.DeleteRows(block.FirstRow, block.Lines(by));
        }
    }

    public void InsertPositions(DataBlock block, int position, int count)
    {
        Worksheet sheet = GetSheet(block);
        if (By == PlotBy.Columns)
        {
            sheet.InsertRows(position, count);
        }
        else
        {
            sheet.InsertColumns(position, count);
        }
    }

    public void DeletePositions(DataBlock block, int position, int count)
    {
        Worksheet sheet = GetSheet(block);
        if (By == PlotBy.Columns)
        {
            sheet.DeleteRows(position, count);
        }
        else
        {
            sheet.DeleteColumns(position, count);
        }
    }

    /// <summary>Makes a line of a block as long as its new content. Cells below the data that would be overwritten are moved away first; cells that the line loses are cleared.</summary>
    /// <param name="block">The block.</param>
    /// <param name="count">The number of positions, at least 1.</param>
    /// <returns>The new block.</returns>
    public DataBlock Resize(DataBlock block, int count)
    {
        PlotBy by = By;
        int first = block.First(by);
        int last = block.Last(by);
        int newLast = checked(first + count - 1);
        int limit = by == PlotBy.Columns ? SpreadsheetGrid.MaxRows : SpreadsheetGrid.MaxColumns;
        if (newLast >= limit)
        {
            throw new ArgumentException("The worksheet has no room for " + count + " points.", nameof(count));
        }

        if (newLast > last)
        {
            // Values below the data range, such as a total, belong to the user.
            int end = ChartDataLayout.GetBounds(Chart) is { } bounds && bounds.IsOnSheetOf(block) ? Math.Max(bounds.Last(by), last) : last;
            if (newLast > end && HasContent(block.WithPositions(by, end + 1, newLast)))
            {
                InsertPositions(block, end + 1, newLast - end);
            }

            CopyFormats(block, last, newLast);
        }
        else
        {
            Clear(block.WithPositions(by, first, last), newLast + 1);
        }

        return block.WithPositions(by, first, newLast);
    }

    /// <summary>Removes the values of the cells of a block from a position on; their formats stay.</summary>
    /// <param name="block">The block.</param>
    /// <param name="from">The first position.</param>
    public void Clear(DataBlock block, int from)
    {
        PlotBy by = By;
        Worksheet sheet = GetSheet(block);
        for (int line = block.FirstLine(by); line <= block.LastLine(by); line++)
        {
            for (int position = from; position <= block.Last(by); position++)
            {
                GetCell(sheet, by, line, position).SetValue((string?)null);
            }
        }
    }

    public static void SetNumber(Cell cell, double? value)
    {
        if (value is { } number)
        {
            cell.SetValue(number);
        }
        else
        {
            cell.SetValue((string?)null);
        }
    }

    private static void Check(Chart chart)
    {
        if (!chart.IsReadable)
        {
            throw new InvalidOperationException("The chart was not read, so its data cannot be edited.");
        }

        if (chart.IsPivotChart)
        {
            Refuse(chart, "The data of a pivot chart comes from its pivot table \"" + GetPivotSource(chart) + "\" and cannot be edited in the chart.");
        }
    }

    private static void Refuse(Chart chart, string message)
    {
        chart.Data.Reporter.ReportAndThrow(
            new Diagnostic { Code = FormatErrorCodes.Write, Severity = DiagnosticSeverity.Error, Category = DiagnosticCategory.Compatibility, Message = message },
            new FeatureNotSupportedException(FormatErrorCodes.Write, message));
    }

    // The element is kept as it was read; only its name is needed.
    private static string GetPivotSource(Chart chart)
    {
        foreach (PreservedPayload payload in chart.Preserved)
        {
            if (payload is { LocalName: "pivotSource", IsBinary: false, Text: { } text })
            {
                int start = text.IndexOf("name>", StringComparison.Ordinal);
                int end = start < 0 ? -1 : text.IndexOf('<', start);
                return end < 0 ? string.Empty : System.Net.WebUtility.HtmlDecode(text[(start + 5)..end]);
            }
        }

        return string.Empty;
    }

    private T Execute<T>(Func<ChartDataEditor, T> edit)
    {
        using var batch = ChangeBatch.Begin(Chart.Data);
        T result = edit(this);
        if (_workbook is null)
        {
            ChartLimits.Check(Chart);
            return result;
        }

        _table?.Update(this);
        if (_isNew && _workbook.Worksheets[0] is { Tables.Count: 0 } sheet && ChartDataLayout.GetBounds(Chart) is { LastRow: > 0 } data)
        {
            // The table of a new workbook covers the empty corner too (spec 16 section 6.8).
            _ = NewWorkbookTemplate.AddDataTable(sheet, 0, 0, data.LastRow, data.LastColumn);
        }

        bool isRecalculated = !SkipsRecalculation && _workbook.Calculation.RecalculateFor(CalculationTrigger.DataEdit);
        var caches = new ChartCacheWriter(Chart, _workbook);

        // Error bars and labels can show the cells of a series, whose cache changes with that of the series.
        var formulas = _touched.Select(ChartReferences.GetFormula).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (ChartElement holder in ChartReferences.GetAll(Chart))
        {
            if (_touched.Contains(holder) || (ChartReferences.GetFormula(holder) is { } formula && (formulas.Contains(formula) || (isRecalculated && caches.HasFormulas(formula)))))
            {
                caches.Write(holder);
            }
        }

        ChartLimits.Check(Chart);
        return result;
    }

    private bool HasContent(DataBlock block)
    {
        PlotBy by = By;
        Worksheet sheet = GetSheet(block);
        for (int line = block.FirstLine(by); line <= block.LastLine(by); line++)
        {
            for (int position = block.First(by); position <= block.Last(by); position++)
            {
                Cell cell = GetCell(sheet, by, line, position);
                if (!cell.Value.IsEmpty || cell.Formula is not null)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private void CopyFormats(DataBlock block, int last, int newLast)
    {
        PlotBy by = By;
        Worksheet sheet = GetSheet(block);
        for (int line = block.FirstLine(by); line <= block.LastLine(by); line++)
        {
            string code = GetCell(sheet, by, line, last).NumberFormatCode;
            for (int position = last + 1; position <= newLast && code != "General"; position++)
            {
                GetCell(sheet, by, line, position).SetNumberFormat(code);
            }
        }
    }

    // The table around the data, which grows and shrinks with it (FR-CHM-283).
    private sealed class TableLink(Worksheet sheet, string name, bool endsWithRows, bool endsWithColumns)
    {
        public static TableLink? Find(ChartDataEditor editor)
        {
            if (ChartDataLayout.GetBounds(editor.Chart) is not { } bounds
                || editor._workbook!.Worksheets.FirstOrDefault(sheet => bounds.Sheet is null || string.Equals(sheet.Name, bounds.Sheet, StringComparison.OrdinalIgnoreCase)) is not { } sheet)
            {
                return null;
            }

            foreach (SpreadsheetTable table in sheet.Tables)
            {
                CellRange range = table.Range;
                if (bounds.FirstRow <= range.End.Row && bounds.LastRow >= range.Start.Row && bounds.FirstColumn <= range.End.Column && bounds.LastColumn >= range.Start.Column)
                {
                    return new TableLink(sheet, table.Name, bounds.LastRow == range.End.Row - table.TotalsRowCount, bounds.LastColumn == range.End.Column);
                }
            }

            return null;
        }

        public void Update(ChartDataEditor editor)
        {
            if (sheet.Tables.FirstOrDefault(table => table.Name == name) is not { } table || ChartDataLayout.GetBounds(editor.Chart) is not { } bounds)
            {
                return;
            }

            CellRange range = table.Range;
            int dataEnd = range.End.Row - table.TotalsRowCount;
            int row = (endsWithRows || bounds.LastRow > dataEnd ? bounds.LastRow : dataEnd) + table.TotalsRowCount;
            int column = endsWithColumns || bounds.LastColumn > range.End.Column ? bounds.LastColumn : range.End.Column;
            SpreadsheetTable resized = TableWriter.Resize(sheet, table, row, Math.Max(column, range.Start.Column));
            if (resized.HeaderRowCount > 0)
            {
                // The columns are named after the header cells, also when only those changed.
                CellReference start = resized.Range.Start;

                if (bounds.FirstColumn < start.Column)
                {
                    // Outer levels of categories come before the first column, and automatic names say the position.
                    for (int index = 0; index < resized.Columns.Count; index++)
                    {
                        Cell header = sheet[start.Row, start.Column + index];
                        if (header.Value is { Kind: CellValueKind.Text, Text: { } text } && text == "Column" + (index + 1).ToString(CultureInfo.InvariantCulture))
                        {
                            header.SetValue((string?)null);
                        }
                    }

                    start = start with { Column = bounds.FirstColumn };
                }

                string[] columns = NewWorkbookTemplate.NameColumns(sheet, start.Row, start.Column, resized.Range.End.Column);
                if (!columns.AsSpan().SequenceEqual(resized.Columns.ToArray()))
                {
                    var renamed = new SpreadsheetTable(resized.Name, resized.DisplayName, new CellRange(start, resized.Range.End), resized.HeaderRowCount, resized.TotalsRowCount, columns);
                    sheet.ReplaceTable(resized, renamed);
                    sheet.Workbook.Source?.Changes?.MarkTablesChanged(sheet);
                    resized = renamed;
                }
            }

            if (!ReferenceEquals(resized, table))
            {
                sheet.Workbook.Calculation.Dirty.MarkTableChanged(resized);
            }
        }
    }
}
