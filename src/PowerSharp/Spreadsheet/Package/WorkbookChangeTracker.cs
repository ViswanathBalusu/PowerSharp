// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Spreadsheet.Package;

/// <summary>
/// Records what was edited in a workbook that was read from a package, so that the writer can tell an unmodified workbook, which it writes as its
/// original bytes (spec 16 FR-CHM-281), from an edited one, of which it rewrites only the parts that changed (FR-CHM-280).
/// </summary>
/// <remarks>
/// <para>
/// The reader registers the tracker as a change listener of the workbook it builds (<see cref="IWorkbookChangeListener"/>), so every edit through
/// the editing API is seen: cells whose value, formula or number format changed, cleared, added and renamed worksheets, and added or removed
/// defined names. The date system is compared with the one that was read. Tables that a data edit resized or added are recorded by
/// <see cref="TableWriter.Resize"/> and <see cref="NewWorkbookTemplate.AddDataTable"/> through <see cref="MarkTablesChanged"/>.
/// </para>
/// <para>
/// An edit that is undone (a value set and then set back) still counts: the tracker records edits, not differences. Code that changes cells
/// without the editing API (the store members that the readers use) is not seen and must not be used on a loaded workbook; the recalculation of
/// the formula engine (T16.20) tells the listeners of the cached values it changes.
/// </para>
/// </remarks>
internal sealed class WorkbookChangeTracker : IWorkbookChangeListener
{
    private readonly Dictionary<Worksheet, HashSet<long>> _cells = [];
    private readonly HashSet<Worksheet> _cleared = [];
    private readonly HashSet<Worksheet> _added = [];
    private readonly HashSet<Worksheet> _renamed = [];
    private readonly HashSet<Worksheet> _tables = [];
    private readonly Dictionary<Worksheet, List<WorksheetStructureEdit>> _structure = [];
    private readonly DateSystem _dateSystem;
    private bool _namesChanged;

    /// <summary>Initializes a tracker of a workbook as it was read.</summary>
    /// <param name="workbook">The workbook, just built by the reader.</param>
    internal WorkbookChangeTracker(ChartWorkbook workbook)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        _dateSystem = workbook.DateSystem;
    }

    /// <summary>Gets the date system that was read.</summary>
    internal DateSystem OriginalDateSystem => _dateSystem;

    /// <summary>Gets a value indicating whether a defined name was added or removed.</summary>
    internal bool NamesChanged => _namesChanged;

    /// <summary>Tells whether the workbook was edited since it was read (FR-CHM-281).</summary>
    /// <param name="workbook">The workbook.</param>
    /// <returns><see langword="true"/> when anything was edited.</returns>
    internal bool IsModified(ChartWorkbook workbook)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        return _cells.Count > 0 || _cleared.Count > 0 || _added.Count > 0 || _renamed.Count > 0 || _tables.Count > 0 || _structure.Count > 0 || _namesChanged
            || workbook.DateSystem != _dateSystem;
    }

    /// <summary>Tells whether the workbook part must be written again: sheets were added or renamed, names changed, or the date system changed.</summary>
    /// <param name="workbook">The workbook.</param>
    /// <returns><see langword="true"/> when it must.</returns>
    internal bool IsWorkbookPartChanged(ChartWorkbook workbook)
    {
        return _added.Count > 0 || _renamed.Count > 0 || _namesChanged || workbook.DateSystem != _dateSystem;
    }

    /// <summary>Tells whether a worksheet was appended after the read.</summary>
    /// <param name="worksheet">The worksheet.</param>
    /// <returns><see langword="true"/> when it is new.</returns>
    internal bool IsAdded(Worksheet worksheet)
    {
        return _added.Contains(worksheet);
    }

    /// <summary>Tells whether the cells of a worksheet changed: one was edited or all were cleared.</summary>
    /// <param name="worksheet">The worksheet.</param>
    /// <returns><see langword="true"/> when they changed.</returns>
    internal bool AreCellsChanged(Worksheet worksheet)
    {
        return _cleared.Contains(worksheet) || _cells.ContainsKey(worksheet) || _structure.ContainsKey(worksheet);
    }

    /// <summary>Tells whether a cell was edited, or its worksheet cleared or restructured, since the read.</summary>
    /// <param name="worksheet">The worksheet.</param>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <returns><see langword="true"/> when the cell must be written from the model.</returns>
    internal bool IsCellChanged(Worksheet worksheet, int row, int column)
    {
        return _cleared.Contains(worksheet) || _structure.ContainsKey(worksheet)
            || (_cells.TryGetValue(worksheet, out HashSet<long>? keys) && keys.Contains(Key(row, column)));
    }

    /// <summary>
    /// Gets the rows and columns inserted and deleted in a worksheet since the read, oldest first (FR-CHM-278). Every cell of such a worksheet is
    /// written from the model, and the writer moves the rows, column ranges and range lists of its part through these edits.
    /// </summary>
    /// <param name="worksheet">The worksheet.</param>
    /// <returns>The edits; empty when there were none.</returns>
    internal IReadOnlyList<WorksheetStructureEdit> GetStructureEdits(Worksheet worksheet)
    {
        return _structure.TryGetValue(worksheet, out List<WorksheetStructureEdit>? edits) ? edits : [];
    }

    /// <summary>Tells whether a table of a worksheet was resized or added.</summary>
    /// <param name="worksheet">The worksheet.</param>
    /// <returns><see langword="true"/> when one was.</returns>
    internal bool AreTablesChanged(Worksheet worksheet)
    {
        return _tables.Contains(worksheet);
    }

    /// <summary>Records that a table of a worksheet was resized or added.</summary>
    /// <param name="worksheet">The worksheet.</param>
    internal void MarkTablesChanged(Worksheet worksheet)
    {
        ArgumentNullException.ThrowIfNull(worksheet);
        _ = _tables.Add(worksheet);
    }

    /// <inheritdoc />
    public void OnCellChanged(Worksheet worksheet, int row, int column, WorkbookCellChange change)
    {
        ArgumentNullException.ThrowIfNull(worksheet);
        if (!_cells.TryGetValue(worksheet, out HashSet<long>? keys))
        {
            keys = [];
            _cells.Add(worksheet, keys);
        }

        _ = keys.Add(Key(row, column));
    }

    /// <inheritdoc />
    public void OnWorksheetCleared(Worksheet worksheet)
    {
        ArgumentNullException.ThrowIfNull(worksheet);
        _ = _cleared.Add(worksheet);
    }

    /// <inheritdoc />
    public void OnWorksheetAdded(Worksheet worksheet)
    {
        ArgumentNullException.ThrowIfNull(worksheet);
        _ = _added.Add(worksheet);
    }

    /// <inheritdoc />
    public void OnWorksheetRenamed(Worksheet worksheet, string oldName)
    {
        ArgumentNullException.ThrowIfNull(worksheet);
        _ = _renamed.Add(worksheet);
    }

    /// <inheritdoc />
    public void OnDefinedNameChanged(DefinedName name, bool added)
    {
        _namesChanged = true;
    }

    /// <inheritdoc />
    public void OnWorksheetStructureChanged(Worksheet worksheet, WorksheetStructureEdit edit)
    {
        ArgumentNullException.ThrowIfNull(worksheet);
        if (!_structure.TryGetValue(worksheet, out List<WorksheetStructureEdit>? edits))
        {
            edits = [];
            _structure.Add(worksheet, edits);
        }

        edits.Add(edit);
    }

    /// <summary>Copies what was changed so far.</summary>
    /// <returns>The copy.</returns>
    internal WorkbookChanges Capture()
    {
        return new WorkbookChanges(
            _cells.ToDictionary(static pair => pair.Key, static pair => new HashSet<long>(pair.Value)),
            [.. _cleared],
            [.. _added],
            [.. _renamed],
            [.. _tables],
            _structure.ToDictionary(static pair => pair.Key, static pair => new List<WorksheetStructureEdit>(pair.Value)),
            _namesChanged);
    }

    /// <summary>Goes back to what was changed at an earlier moment, so that a workbook without changes keeps its bytes.</summary>
    /// <param name="changes">The result of <see cref="Capture"/>.</param>
    internal void Restore(WorkbookChanges changes)
    {
        _cells.Clear();
        foreach ((Worksheet sheet, HashSet<long> keys) in changes.Cells)
        {
            _cells.Add(sheet, new HashSet<long>(keys));
        }

        _structure.Clear();
        foreach ((Worksheet sheet, List<WorksheetStructureEdit> edits) in changes.Structure)
        {
            _structure.Add(sheet, new List<WorksheetStructureEdit>(edits));
        }

        Replace(_cleared, changes.Cleared);
        Replace(_added, changes.Added);
        Replace(_renamed, changes.Renamed);
        Replace(_tables, changes.Tables);
        _namesChanged = changes.NamesChanged;

        static void Replace(HashSet<Worksheet> set, Worksheet[] items)
        {
            set.Clear();
            set.UnionWith(items);
        }
    }

    private static long Key(int row, int column)
    {
        return ((long)row * SpreadsheetGrid.MaxColumns) + column;
    }
}

/// <summary>What <see cref="WorkbookChangeTracker"/> knew at one moment.</summary>
internal sealed record WorkbookChanges(
    Dictionary<Worksheet, HashSet<long>> Cells,
    Worksheet[] Cleared,
    Worksheet[] Added,
    Worksheet[] Renamed,
    Worksheet[] Tables,
    Dictionary<Worksheet, List<WorksheetStructureEdit>> Structure,
    bool NamesChanged);
