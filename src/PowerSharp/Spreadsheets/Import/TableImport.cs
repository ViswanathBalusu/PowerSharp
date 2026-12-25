// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Spreadsheet.Import;

/// <summary>A cell of a table that is made: where it is, and the cell of the workbook that it shows.</summary>
/// <param name="Row">The row of the table.</param>
/// <param name="Column">The column of the table.</param>
/// <param name="RowSpan">The rows of the table that the cell covers.</param>
/// <param name="ColumnSpan">The columns of the table that the cell covers.</param>
/// <param name="Source">The cell of the worksheet that has the text and the look; that of a merged range is its first cell.</param>
internal readonly record struct ImportedCell(int Row, int Column, int RowSpan, int ColumnSpan, CellAddress Source);

/// <summary>Makes a table of a range of a workbook (spec 31 FR-IMP-440, FR-IMP-445 to FR-IMP-448). It is used inside <see cref="Workbook.Read{T}"/>.</summary>
internal sealed class TableImport
{
    private readonly Workbook _workbook;
    private readonly WorkbookSheet _sheet;
    private readonly WorkbookTableImportOptions _options;
    private readonly int[] _rows;
    private readonly int[] _columns;
    private readonly List<ImportedCell> _cells = [];
    private readonly bool[,] _covered;

    /// <summary>Plans the table. Nothing is changed when the range cannot be imported.</summary>
    /// <param name="workbook">The workbook.</param>
    /// <param name="range">The range.</param>
    /// <param name="options">The options.</param>
    internal TableImport(Workbook workbook, in ResolvedReference range, WorkbookTableImportOptions options)
    {
        _workbook = workbook;
        _sheet = range.Sheet;
        _options = options;
        _rows = Workbook.Shown(_sheet.Rows, range.Range.FirstRow, range.Range.LastRow, options.IncludeHidden);
        _columns = Workbook.Shown(_sheet.Columns, range.Range.FirstColumn, range.Range.LastColumn, options.IncludeHidden);
        long count = (long)_rows.Length * _columns.Length;
        if (count == 0)
        {
            throw new ArgumentException("The range has no cell that is shown.", nameof(range));
        }

        if (count > options.MaxCells)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The range has {count:N0} cells and at most {options.MaxCells:N0} are allowed (MaxCells)."), nameof(range));
        }

        if (range.CellCount > workbook.Limits.MaxCellsRead)
        {
            workbook.Diagnostics.ThrowLimitExceeded(
                workbook.Limits[WorkbookLimitKind.MaxCellsRead].Id, workbook.Limits.MaxCellsRead, range.CellCount, Workbook.Locate(_sheet, null));
        }

        if (TableLimits.Exceeded(_rows.Length, _columns.Length) is { } limit)
        {
            workbook.Diagnostics.ThrowLimitExceeded(limit.Id, limit.Limit, limit.Id == PowerSharp.Primitives.Limits.LimitIds.MaxTableRows ? _rows.Length : _columns.Length);
        }

        workbook.ReportClipping(range);
        _covered = new bool[_rows.Length, _columns.Length];
        PlanMerges(range.Range);
    }

    /// <summary>Gets the cells of the table by row and column. Those that a merged one covers are not among them.</summary>
    internal IReadOnlyList<ImportedCell> Cells => _cells;

    /// <summary>Gets the number of rows of the table.</summary>
    internal int RowCount => _rows.Length;

    /// <summary>Gets the number of columns of the table.</summary>
    internal int ColumnCount => _columns.Length;

    /// <summary>Makes what writes the text of the cells.</summary>
    internal CellTextMapper CreateTexts(bool withStyles, double scale)
    {
        if (withStyles && _sheet.Cells?.Layout is { HasConditionalFormatting: true })
        {
            _workbook.Report(DiagnosticDescriptors.WorkbookConditionalFormattingIgnored, Workbook.Locate(_sheet, null));
        }

        return new CellTextMapper(_workbook, _sheet, _options.Culture, withStyles, scale);
    }

    /// <summary>Makes what writes the fills and borders of the cells.</summary>
    internal CellFormatMapper CreateFormats(double scale)
    {
        return new CellFormatMapper(_workbook, _sheet, _rows, _columns, scale);
    }

    /// <summary>Gets how much larger a table is than the range that it shows.</summary>
    internal double GetScaleOf(Table table)
    {
        return (double)table.Columns.Sum(static column => column.Width.Emu) / _columns.Sum(column => AtLeastOne(_sheet.Columns[column].Size).Emu);
    }

    /// <summary>Adds the table.</summary>
    /// <param name="shapes">The shapes that get it.</param>
    /// <param name="presentation">Their presentation.</param>
    internal Table AddTo(ShapeCollection shapes, Presentation presentation)
    {
        Length[] widths = [.. _columns.Select(column => AtLeastOne(_sheet.Columns[column].Size))];
        Length[] heights = [.. _rows.Select(row => AtLeastOne(_sheet.Rows[row].Size))];
        double scale = GetScale(widths, heights);
        Scale(widths, scale);
        Scale(heights, scale);
        Point2D place = _options.Bounds?.Location ?? ContentArea.GetTopLeft(shapes, presentation);
        var size = new Size2D(new Length(widths.Sum(static width => width.Emu)), new Length(heights.Sum(static height => height.Emu)));
        CellTextMapper texts = CreateTexts(_options.ApplyCellStyles, scale);
        CellFormatMapper formats = CreateFormats(scale);
        Table table = shapes.AddTable(_rows.Length, _columns.Length, new Rect2D(place, size), new AddTableOptions
        {
            Style = _options.ApplyCellStyles ? new NoTableStyle() : _options.TableStyle,
            Options = new TableOptions(_options.FirstRowIsHeader ?? HasHeader(), false, false, false, !_options.ApplyCellStyles, false, false),
            ColumnWidths = widths,
            Fit = TableFitMode.None,
        });
        for (int i = 0; i < heights.Length; i++)
        {
            table.Rows[i].Height = heights[i];
        }

        foreach (ImportedCell cell in _cells)
        {
            if (cell.RowSpan * cell.ColumnSpan > 1)
            {
                _ = table.MergeCells(new TableRange(cell.Row, cell.Column, cell.RowSpan, cell.ColumnSpan));
            }

            texts.Write(table[cell.Row, cell.Column], cell.Source);
            if (_options.ApplyCellStyles)
            {
                formats.Write(table, cell);
            }
        }

        return table;
    }

    // A column of width 0 that is imported because hidden ones are cannot be a column of a table.
    private static Length AtLeastOne(Length length)
    {
        return length > Length.Zero ? length : new Length(Length.EmuPerPoint);
    }

    private static void Scale(Length[] lengths, double scale)
    {
        for (int i = 0; i < lengths.Length && scale != 1; i++)
        {
            lengths[i] = new Length(Math.Max(1, (long)Math.Round(lengths[i].Emu * scale, MidpointRounding.AwayFromZero)));
        }
    }

    private double GetScale(Length[] widths, Length[] heights)
    {
        if (_options.Bounds is not { } bounds || !_options.ScaleToFitBounds)
        {
            return 1;
        }

        double scale = double.PositiveInfinity;
        if (bounds.Width > Length.Zero)
        {
            scale = (double)bounds.Width.Emu / widths.Sum(static width => width.Emu);
        }

        if (bounds.Height > Length.Zero)
        {
            scale = Math.Min(scale, (double)bounds.Height.Emu / heights.Sum(static height => height.Emu));
        }

        return double.IsInfinity(scale) ? 1 : scale;
    }

    // The rows and columns of a merged range that are imported become one cell, which shows the first cell of the whole range (FR-IMP-420, FR-IMP-445).
    private void PlanMerges(GridRange range)
    {
        foreach (GridRange merge in _sheet.Cells?.MergedRanges ?? [])
        {
            if (merge.FirstRow > range.LastRow || merge.LastRow < range.FirstRow || merge.FirstColumn > range.LastColumn || merge.LastColumn < range.FirstColumn)
            {
                continue;
            }

            (int row, int rowSpan) = Clip(_rows, merge.FirstRow, merge.LastRow);
            (int column, int columnSpan) = Clip(_columns, merge.FirstColumn, merge.LastColumn);
            if (rowSpan == 0 || columnSpan == 0 || IsCovered(row, column, rowSpan, columnSpan))
            {
                continue;
            }

            for (int r = row; r < row + rowSpan; r++)
            {
                for (int c = column; c < column + columnSpan; c++)
                {
                    _covered[r, c] = true;
                }
            }

            _cells.Add(new ImportedCell(row, column, rowSpan, columnSpan, new CellAddress(merge.FirstRow, merge.FirstColumn)));
        }

        for (int r = 0; r < _rows.Length; r++)
        {
            for (int c = 0; c < _columns.Length; c++)
            {
                if (!_covered[r, c])
                {
                    _cells.Add(new ImportedCell(r, c, 1, 1, new CellAddress(_rows[r], _columns[c])));
                }
            }
        }

        _cells.Sort(static (a, b) => (a.Row, a.Column).CompareTo((b.Row, b.Column)));
    }

    // Merged ranges overlap only in damaged files; the first one counts.
    private bool IsCovered(int row, int column, int rowSpan, int columnSpan)
    {
        for (int r = row; r < row + rowSpan; r++)
        {
            for (int c = column; c < column + columnSpan; c++)
            {
                if (_covered[r, c])
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static (int First, int Count) Clip(int[] imported, int first, int last)
    {
        int start = Array.FindIndex(imported, index => index >= first);
        int end = Array.FindLastIndex(imported, index => index <= last);
        return start < 0 || end < start ? (0, 0) : (start, end - start + 1);
    }

    // FR-IMP-446: the first row is bold, or has a line below it, and the second row is not or has none.
    private bool HasHeader()
    {
        return _rows.Length > 1 && ((IsBold(0) && !IsBold(1)) || (HasBottomBorder(0) && !HasBottomBorder(1)));
    }

    private bool IsBold(int row)
    {
        bool any = false;
        foreach (int column in _columns)
        {
            WorkbookCell cell = _workbook.ReadCell(_sheet, _rows[row], column, NumberFormatCulture.Invariant);
            if (cell.FormattedText.Length > 0)
            {
                any = true;
                if (!_workbook.Styles[cell.StyleIndex].Font.Bold)
                {
                    return false;
                }
            }
        }

        return any;
    }

    private bool HasBottomBorder(int row)
    {
        return _columns.All(column => _workbook.Styles[_sheet.StyleOf(_rows[row], column)].Border.Bottom is not null);
    }
}
