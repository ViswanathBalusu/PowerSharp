// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using PowerSharp.Spreadsheet.Package;

namespace PowerSharp.Spreadsheet;

/// <summary>The columns <c>FirstColumn</c> to <c>LastColumn</c> (zero-based, inclusive) that share the style <c>Style</c> of an <c>x:col</c> element.</summary>
/// <param name="FirstColumn">The first column.</param>
/// <param name="LastColumn">The last column.</param>
/// <param name="Style">The <c>x:col@style</c> index into <c>x:cellXfs</c>.</param>
internal readonly record struct ColumnStyleSpan(int FirstColumn, int LastColumn, int Style);

public sealed partial class Worksheet
{
    private readonly Dictionary<int, int> _rowStyles = [];
    private readonly List<ColumnStyleSpan> _columnStyles = [];
    private readonly List<GridRange> _mergedRanges = [];
    private WorkbookPackageSource? _pendingSource;
    private WorkbookSheetEntry? _pendingEntry;
    private ExceptionDispatchInfo? _loadFailure;

    /// <summary>Gets a value that tells whether the cells of the worksheet are still in the package, unparsed.</summary>
    internal bool IsPending => _pendingSource is not null;

    /// <summary>
    /// Gets the style indexes of the rows that have <c>customFormat="1"</c>, by zero-based row (FR-CHM-274). A row with the format and the style 0
    /// is in the list: it uses <c>xf</c> 0 and not the style of its column.
    /// </summary>
    internal IReadOnlyDictionary<int, int> RowStyles
    {
        get
        {
            EnsureLoaded();
            return _rowStyles;
        }
    }

    /// <summary>Gets the style of the columns that have one, in document order (<c>x:col@style</c>, FR-CHM-274).</summary>
    internal IReadOnlyList<ColumnStyleSpan> ColumnStyles
    {
        get
        {
            EnsureLoaded();
            return _columnStyles;
        }
    }

    /// <summary>Gets the sizes, outlines and drawing of the worksheet, or <see langword="null"/> when the workbook does not keep them (<see cref="WorkbookPackageSource.KeepLayout"/>).</summary>
    internal SheetLayout? Layout
    {
        get
        {
            EnsureLoaded();
            return field;
        }

        set;
    }

    /// <summary>Marks the worksheet as one whose cells are read from the package when they are first needed (FR-CHM-270).</summary>
    /// <param name="source">The package of the workbook.</param>
    /// <param name="entry">The sheet entry of the worksheet.</param>
    internal void MarkPending(WorkbookPackageSource source, WorkbookSheetEntry entry)
    {
        _pendingSource = source;
        _pendingEntry = entry;
    }

    /// <summary>
    /// Reads the worksheet part if that has not happened. A limit failure or a cancellation is remembered and thrown again by every later
    /// access, so that a partly loaded worksheet is never taken for a whole one.
    /// </summary>
    internal void EnsureLoaded()
    {
        if (_pendingSource is { } source)
        {
            WorkbookSheetEntry entry = _pendingEntry!;
            _pendingSource = null;
            _pendingEntry = null;
            try
            {
                WorksheetReader.Load(this, source, entry);
            }
            catch (Exception exception)
            {
                _loadFailure = ExceptionDispatchInfo.Capture(exception);
                throw;
            }

            return;
        }

        _loadFailure?.Throw();
    }

    internal void AddRowStyle(int row, int style)
    {
        _rowStyles[row] = style;
    }

    internal void AddColumnStyle(ColumnStyleSpan span)
    {
        _columnStyles.Add(span);
    }

    /// <summary>
    /// Gets the merged ranges of the worksheet (<c>x:mergeCell@ref</c>) in document order. A dynamic array does not spill into them (spec 16
    /// section 6.12.8); nothing else in the model reads them, and the writer keeps the part's own <c>x:mergeCells</c>.
    /// </summary>
    internal IReadOnlyList<GridRange> MergedRanges
    {
        get
        {
            EnsureLoaded();
            return _mergedRanges;
        }
    }

    /// <summary>Adds a merged range, as the worksheet reader does for each <c>x:mergeCell</c>.</summary>
    /// <param name="range">The range.</param>
    internal void AddMergedRange(GridRange range)
    {
        _mergedRanges.Add(range);
    }

    // Merged ranges move through a structural edit; one that loses its cells, or keeps only one, goes, as the writer's x:mergeCells do.
    private void MoveMergedRanges(WorksheetStructureEdit edit)
    {
        for (int i = _mergedRanges.Count - 1; i >= 0; i--)
        {
            GridRange range = _mergedRanges[i];
            if (edit.TryMapRange(ref range) && (range.FirstRow != range.LastRow || range.FirstColumn != range.LastColumn))
            {
                _mergedRanges[i] = range;
            }
            else
            {
                _mergedRanges.RemoveAt(i);
            }
        }
    }
}
