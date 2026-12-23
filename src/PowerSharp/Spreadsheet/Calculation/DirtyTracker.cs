// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Spreadsheet.Calculation;

/// <summary>
/// The dirty marks of the formula engine (spec 16 section 6.12.3, FR-CHM-320): which formula cells and defined names an incremental recalculation
/// evaluates, found from the edits of the workbook through its <see cref="DependencyGraph"/>.
/// </summary>
/// <remarks>
/// <para>
/// Marking. A value or formula edit marks the cell as changed; a number format changes no value and marks nothing. Every transitive dependant of a
/// changed cell is marked dirty, and so is a changed cell that holds a formula. Clearing a worksheet changes every cell of it. A table resize
/// (<see cref="MarkTableChanged"/>), a sheet rename and a defined-name change mark every formula that refers to the table, the worksheet or the name
/// dirty, with their dependants: a formula refers to a table through its structured references, to a worksheet when one of its precedents lies on
/// it, and to a name when it looks up the name's text. A worksheet that is appended is treated as a rename, because references that named no
/// worksheet can now resolve to it. Rows or columns inserted or deleted (FR-CHM-278) change every formula of the worksheet, whose text the rewrite
/// may have changed without telling, and every cell from the edit to the end of the grid, whose contents moved.
/// </para>
/// <para>
/// The walk. Dependants are found breadth-first over the reverse edges of the graph with an explicit queue, and each node is visited once: a node
/// is queued only when it becomes dirty, so the dependants of a node that is already dirty are not walked again. That holds because the dirty set
/// is closed under dependants: every way in which the graph gains an edge into a dirty node (a formula edit, a table resize, a rename, a name
/// change, a structural edit) marks the node that gains it.
/// </para>
/// <para>
/// Life cycle. The tracker registers as a change listener of the workbook when it is made. A listener runs before the graph is updated, or while a
/// rename is half done, so the tracker only records what an edit changed and walks the graph on its next query, when the graph is up to date; the
/// graph is then built if it was not yet. Marks are kept by cell position and by name, so they survive the rebuilding of nodes; the changed
/// positions of a worksheet follow its structural edits, and its dirty formulas are marked again at their new positions. A position whose formula
/// is gone, and a name that was removed, are no longer dirty; an edit of a cell takes its old mark off first, so that a formula set there is
/// queued and walked. While the
/// tracker is suspended (<see cref="Suspend"/>), as it is while a calculator commits the values it computed, cell edits mark nothing. The tracker is
/// not safe for concurrent use.
/// </para>
/// </remarks>
internal sealed class DirtyTracker : IWorkbookChangeListener
{
    private readonly ChartWorkbook _workbook;
    private readonly DependencyGraph _graph;
    private readonly HashSet<CellKey> _dirtyCells = [];
    private readonly HashSet<DefinedName> _dirtyNames = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<CellKey> _changedCells = [];
    private readonly HashSet<CellKey> _pendingCells = [];
    private readonly List<SheetRange> _pendingRanges = [];
    private readonly HashSet<Worksheet> _pendingSheetFormulas = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<string> _pendingNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _pendingTables = new(StringComparer.OrdinalIgnoreCase);
    private bool _pendingAll;
    private int _suspended;

    /// <summary>Initializes the dirty marks of a workbook, with nothing dirty, and registers them as a change listener of the workbook.</summary>
    /// <param name="workbook">The workbook.</param>
    /// <param name="graph">The dependency graph of the workbook.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal DirtyTracker(ChartWorkbook workbook, DependencyGraph graph)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        ArgumentNullException.ThrowIfNull(graph);
        _workbook = workbook;
        _graph = graph;
        workbook.AddChangeListener(this);
    }

    private static GridRange WholeGrid => new(0, 0, SpreadsheetGrid.MaxRows - 1, SpreadsheetGrid.MaxColumns - 1);

    /// <summary>Gets a value that tells whether cell edits are ignored now.</summary>
    internal bool IsSuspended => _suspended > 0;

    /// <summary>Gets the number of dirty nodes; walks what the edits since the last query changed first.</summary>
    internal int DirtyCount => GetDirtyNodes().Length;

    /// <summary>Gets a value indicating whether anything is marked. It resolves no mark, so it costs nothing.</summary>
    internal bool HasMarks => _pendingAll || _dirtyCells.Count > 0 || _dirtyNames.Count > 0 || _pendingCells.Count > 0 || _pendingRanges.Count > 0 || _pendingSheetFormulas.Count > 0 || _pendingNames.Count > 0 || _pendingTables.Count > 0;

    /// <summary>Unregisters the tracker from the workbook's change listeners.</summary>
    internal void Detach()
    {
        _workbook.RemoveChangeListener(this);
    }

    /// <summary>Makes cell edits mark nothing until the matching <see cref="Resume"/>; calls nest.</summary>
    internal void Suspend()
    {
        _suspended++;
    }

    /// <summary>Ends one <see cref="Suspend"/>.</summary>
    internal void Resume()
    {
        if (_suspended > 0)
        {
            _suspended--;
        }
    }

    /// <summary>Marks a cell as changed, as a value or formula edit does: the cell, when it holds a formula, and every transitive dependant become dirty.</summary>
    /// <param name="sheet">The worksheet.</param>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    internal void MarkCellChanged(Worksheet sheet, int row, int column)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        SpreadsheetGrid.CheckRow(row, nameof(row));
        SpreadsheetGrid.CheckColumn(column, nameof(column));
        var key = new CellKey(sheet, row, column);

        // A mark left from a formula the edit replaced goes, so that the cell is queued and walked again when it holds a formula now.
        _ = _dirtyCells.Remove(key);
        _ = _changedCells.Add(key);
        _ = _pendingCells.Add(key);
    }

    /// <summary>Marks every formula that refers to a cell of a range, and their transitive dependants, dirty; as a spill range or a cleared area changes the cells.</summary>
    /// <param name="sheet">The worksheet.</param>
    /// <param name="range">The range, inside the grid.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="range"/> is empty or outside the grid.</exception>
    internal void MarkRangeChanged(Worksheet sheet, GridRange range)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        if (range.FirstRow < 0 || range.FirstColumn < 0 || range.LastRow < range.FirstRow || range.LastColumn < range.FirstColumn
            || range.LastRow >= SpreadsheetGrid.MaxRows || range.LastColumn >= SpreadsheetGrid.MaxColumns)
        {
            throw new ArgumentOutOfRangeException(nameof(range), range, "The range must hold at least one cell and lie inside the grid.");
        }

        _pendingRanges.Add(new SheetRange(sheet, range));
    }

    /// <summary>
    /// Marks every formula that refers to a table, and their transitive dependants, dirty after the table was resized or replaced (FR-CHM-283), and
    /// updates the dependency graph (<see cref="DependencyGraph.UpdateTable"/>). The owner of the resize calls this in place of the graph's member.
    /// </summary>
    /// <param name="table">The table as it is now.</param>
    internal void MarkTableChanged(SpreadsheetTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        _graph.UpdateTable(table);
        _ = _pendingTables.Add(table.Name);
        _ = _pendingTables.Add(table.DisplayName);
    }

    /// <summary>Marks every formula and defined name that looks up a name's text, the name itself and their transitive dependants dirty.</summary>
    /// <param name="name">The text of the name, compared without regard to case.</param>
    internal void MarkNameChanged(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        _ = _pendingNames.Add(name);
    }

    /// <summary>Marks every formula that refers to a worksheet, and their transitive dependants, dirty; as a rename does.</summary>
    /// <param name="sheet">The worksheet.</param>
    internal void MarkWorksheetReferencesChanged(Worksheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        _pendingRanges.Add(new SheetRange(sheet, WholeGrid));
    }

    /// <summary>Marks every formula cell and defined name dirty, as a full recalculation does first (spec 16 section 6.12.3).</summary>
    internal void MarkAllDirty()
    {
        _pendingAll = true;
    }

    /// <summary>Marks the transitive dependants of a node dirty, but not the node itself; as <c>Cell.Calculate</c> does after it committed a cell.</summary>
    /// <param name="node">A node of the graph.</param>
    internal void MarkDependantsDirty(DependencyNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        Resolve();
        if (node.IsRemoved)
        {
            return;
        }

        var queue = new Queue<DependencyNode>();
        foreach (DependencyNode dependant in _graph.GetDependants(node))
        {
            Mark(dependant, queue);
        }

        Walk(queue);
    }

    /// <summary>Tells whether a cell holds a formula that is dirty.</summary>
    /// <param name="sheet">The worksheet.</param>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <returns><see langword="true"/> when the cell is dirty.</returns>
    internal bool IsDirty(Worksheet sheet, int row, int column)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        Resolve();
        return _dirtyCells.Contains(new CellKey(sheet, row, column)) && _graph.TryGetCellNode(sheet, row, column, out _);
    }

    /// <summary>Tells whether a defined name of the workbook is dirty.</summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when the name is dirty.</returns>
    internal bool IsDirty(DefinedName name)
    {
        ArgumentNullException.ThrowIfNull(name);
        Resolve();
        return _dirtyNames.Contains(name) && _graph.TryGetNameNode(name, out _);
    }

    /// <summary>Tells whether a node is dirty.</summary>
    /// <param name="node">A node of the graph.</param>
    /// <returns><see langword="true"/> when the node is dirty and still in the graph.</returns>
    internal bool IsDirty(DependencyNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        Resolve();
        return !node.IsRemoved && (node.Kind == DependencyNodeKind.Name ? _dirtyNames.Contains(node.Name!) : _dirtyCells.Contains(KeyOf(node)));
    }

    /// <summary>Tells whether a cell was changed by a value or formula edit since the marks were last cleared.</summary>
    /// <param name="sheet">The worksheet.</param>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <returns><see langword="true"/> when the cell was changed.</returns>
    internal bool IsChanged(Worksheet sheet, int row, int column)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        return _changedCells.Contains(new CellKey(sheet, row, column));
    }

    /// <summary>
    /// Gets the dirty nodes in the order of <see cref="DependencyGraph.Order"/>: cells by (worksheet index, row, column), then names in ordinal order.
    /// Walks what the edits since the last query changed first, and forgets the marks of positions and names that have no node any more.
    /// </summary>
    /// <returns>A new array of the dirty nodes.</returns>
    internal DependencyNode[] GetDirtyNodes()
    {
        Resolve();
        var nodes = new List<DependencyNode>(_dirtyCells.Count + _dirtyNames.Count);
        _ = _dirtyCells.RemoveWhere(key =>
        {
            if (_graph.TryGetCellNode(key.Sheet, key.Row, key.Column, out DependencyNode? node))
            {
                nodes.Add(node);
                return false;
            }

            return true;
        });
        _ = _dirtyNames.RemoveWhere(name =>
        {
            if (_graph.TryGetNameNode(name, out DependencyNode? node))
            {
                nodes.Add(node);
                return false;
            }

            return true;
        });

        DependencyNode[] sorted = [.. nodes];
        Array.Sort(sorted, DependencyGraph.Order);
        return sorted;
    }

    /// <summary>Takes the dirty mark off one node, as the recalculation does when it committed the node's value.</summary>
    /// <param name="node">A node of the graph.</param>
    internal void ClearDirty(DependencyNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        Resolve();
        if (node.Kind == DependencyNodeKind.Name)
        {
            _ = _dirtyNames.Remove(node.Name!);
        }
        else
        {
            _ = _dirtyCells.Remove(KeyOf(node));
        }
    }

    /// <summary>Forgets every mark and every edit not walked yet, as a completed full recalculation does: nothing is dirty or changed afterwards.</summary>
    internal void ClearAll()
    {
        _dirtyCells.Clear();
        _dirtyNames.Clear();
        _changedCells.Clear();
        ClearPending();
    }

    /// <inheritdoc/>
    void IWorkbookChangeListener.OnCellChanged(Worksheet worksheet, int row, int column, WorkbookCellChange change)
    {
        if (_suspended == 0 && (change & (WorkbookCellChange.Value | WorkbookCellChange.Formula)) != 0)
        {
            MarkCellChanged(worksheet, row, column);
        }
    }

    /// <inheritdoc/>
    void IWorkbookChangeListener.OnWorksheetCleared(Worksheet worksheet)
    {
        // The worksheet holds no formula any more, so its marks go with its nodes.
        _ = _dirtyCells.RemoveWhere(key => ReferenceEquals(key.Sheet, worksheet));
        _ = _pendingCells.RemoveWhere(key => ReferenceEquals(key.Sheet, worksheet));
        _pendingRanges.Add(new SheetRange(worksheet, WholeGrid));
    }

    /// <inheritdoc/>
    void IWorkbookChangeListener.OnWorksheetAdded(Worksheet worksheet)
    {
        MarkWorksheetReferencesChanged(worksheet);
    }

    /// <inheritdoc/>
    void IWorkbookChangeListener.OnWorksheetRenamed(Worksheet worksheet, string oldName)
    {
        // The references are rewritten after the listeners run, so the formulas that refer to the worksheet are found on the next query.
        MarkWorksheetReferencesChanged(worksheet);
    }

    /// <inheritdoc/>
    void IWorkbookChangeListener.OnDefinedNameChanged(DefinedName name, bool added)
    {
        if (!added)
        {
            _ = _dirtyNames.Remove(name);
        }

        MarkNameChanged(name.Name);
    }

    /// <inheritdoc/>
    void IWorkbookChangeListener.OnWorksheetStructureChanged(Worksheet worksheet, WorksheetStructureEdit edit)
    {
        // Every formula of the worksheet is marked again below, at its new position, and walked.
        _ = _dirtyCells.RemoveWhere(key => ReferenceEquals(key.Sheet, worksheet));
        MoveKeys(_changedCells, worksheet, edit);
        MoveKeys(_pendingCells, worksheet, edit);
        for (int i = 0; i < _pendingRanges.Count; i++)
        {
            if (ReferenceEquals(_pendingRanges[i].Sheet, worksheet))
            {
                _pendingRanges[i] = new SheetRange(worksheet, Widen(_pendingRanges[i].Range, edit));
            }
        }

        // The rewrite does not tell the cells of the worksheet itself, so all of its formulas count as edited; the cells from the edit on moved.
        _ = _pendingSheetFormulas.Add(worksheet);
        _pendingRanges.Add(new SheetRange(worksheet, edit.IsColumns
            ? new GridRange(0, edit.Index, SpreadsheetGrid.MaxRows - 1, SpreadsheetGrid.MaxColumns - 1)
            : new GridRange(edit.Index, 0, SpreadsheetGrid.MaxRows - 1, SpreadsheetGrid.MaxColumns - 1)));
        foreach (SpreadsheetTable table in worksheet.Tables)
        {
            _ = _pendingTables.Add(table.Name);
            _ = _pendingTables.Add(table.DisplayName);
        }
    }

    private static CellKey KeyOf(DependencyNode node)
    {
        return new CellKey(node.Sheet!, node.Row, node.Column);
    }

    // Moves the positions of a worksheet through a structural edit; a position in deleted rows or columns, or pushed off the grid, goes.
    private static void MoveKeys(HashSet<CellKey> keys, Worksheet sheet, WorksheetStructureEdit edit)
    {
        List<CellKey>? moved = null;
        foreach (CellKey key in keys)
        {
            if (ReferenceEquals(key.Sheet, sheet) && (edit.IsColumns ? key.Column : key.Row) >= edit.Index)
            {
                (moved ??= []).Add(key);
            }
        }

        if (moved is null)
        {
            return;
        }

        foreach (CellKey key in moved)
        {
            _ = keys.Remove(key);
        }

        foreach (CellKey key in moved)
        {
            int coordinate = edit.IsColumns ? key.Column : key.Row;
            int limit = edit.IsColumns ? SpreadsheetGrid.MaxColumns : SpreadsheetGrid.MaxRows;
            if (edit.IsInsert)
            {
                coordinate += edit.Count;
            }
            else if (coordinate < edit.Index + edit.Count)
            {
                continue;
            }
            else
            {
                coordinate -= edit.Count;
            }

            if (coordinate < limit)
            {
                _ = keys.Add(edit.IsColumns ? key with { Column = coordinate } : key with { Row = coordinate });
            }
        }
    }

    // Widens a range that reaches the edit to the end of the grid along the edit's axis, which holds wherever its cells moved.
    private static GridRange Widen(GridRange range, WorksheetStructureEdit edit)
    {
        if (edit.IsColumns)
        {
            return range.LastColumn < edit.Index ? range : range with { FirstColumn = Math.Min(range.FirstColumn, edit.Index), LastColumn = SpreadsheetGrid.MaxColumns - 1 };
        }

        return range.LastRow < edit.Index ? range : range with { FirstRow = Math.Min(range.FirstRow, edit.Index), LastRow = SpreadsheetGrid.MaxRows - 1 };
    }

    // The order of the walk does not change which nodes become dirty; sorting the start cells keeps the queue the same from run to run.
    private static CellKey[] Sorted(HashSet<CellKey> keys)
    {
        CellKey[] sorted = [.. keys];
        Array.Sort(sorted, static (x, y) =>
        {
            int order = x.Sheet.Index.CompareTo(y.Sheet.Index);
            if (order == 0)
            {
                order = x.Row.CompareTo(y.Row);
            }

            return order != 0 ? order : x.Column.CompareTo(y.Column);
        });
        return sorted;
    }

    private void ClearPending()
    {
        _pendingCells.Clear();
        _pendingRanges.Clear();
        _pendingSheetFormulas.Clear();
        _pendingNames.Clear();
        _pendingTables.Clear();
        _pendingAll = false;
    }

    // Walks what the edits since the last query changed: the start nodes become dirty, and then their dependants, breadth-first.
    private void Resolve()
    {
        if (!_pendingAll && _pendingCells.Count == 0 && _pendingRanges.Count == 0 && _pendingSheetFormulas.Count == 0 && _pendingNames.Count == 0
            && _pendingTables.Count == 0)
        {
            return;
        }

        var queue = new Queue<DependencyNode>();
        if (_pendingAll)
        {
            // Every node is dirty, so there is nothing left to walk.
            foreach (DependencyNode node in _graph.GetNodes())
            {
                _ = Add(node);
            }

            ClearPending();
            return;
        }

        foreach (CellKey key in Sorted(_pendingCells))
        {
            if (_graph.TryGetCellNode(key.Sheet, key.Row, key.Column, out DependencyNode? node))
            {
                Mark(node, queue);
            }

            foreach (DependencyNode dependant in _graph.GetCellDependants(key.Sheet, key.Row, key.Column))
            {
                Mark(dependant, queue);
            }
        }

        foreach (SheetRange range in _pendingRanges)
        {
            foreach (DependencyNode dependant in _graph.GetRangeDependants(range.Sheet, range.Range))
            {
                Mark(dependant, queue);
            }
        }

        if (_pendingSheetFormulas.Count > 0 || _pendingNames.Count > 0 || _pendingTables.Count > 0)
        {
            foreach (DependencyNode node in _graph.GetNodes())
            {
                if (IsMentioned(node))
                {
                    Mark(node, queue);
                }
            }
        }

        ClearPending();
        Walk(queue);
    }

    private bool IsMentioned(DependencyNode node)
    {
        if (node.Kind == DependencyNodeKind.Cell ? _pendingSheetFormulas.Contains(node.Sheet!) : _pendingNames.Contains(node.Name!.Name))
        {
            return true;
        }

        foreach (string name in node.MentionedNames)
        {
            if (_pendingNames.Contains(name))
            {
                return true;
            }
        }

        foreach (string table in node.MentionedTables)
        {
            if (_pendingTables.Contains(table))
            {
                return true;
            }
        }

        return false;
    }

    // Marks a node dirty; a node that becomes dirty is queued so that its dependants are walked once.
    private void Mark(DependencyNode node, Queue<DependencyNode> queue)
    {
        if (Add(node))
        {
            queue.Enqueue(node);
        }
    }

    private bool Add(DependencyNode node)
    {
        return node.Kind == DependencyNodeKind.Name ? _dirtyNames.Add(node.Name!) : _dirtyCells.Add(KeyOf(node));
    }

    private void Walk(Queue<DependencyNode> queue)
    {
        while (queue.Count > 0)
        {
            foreach (DependencyNode dependant in _graph.GetDependants(queue.Dequeue()))
            {
                Mark(dependant, queue);
            }
        }
    }
}
