// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Spreadsheet.Calculation;

/// <summary>What the spill algorithm decided for one dynamic-array anchor in one recalculation.</summary>
/// <param name="Anchor">The anchor.</param>
/// <param name="Previous">The spill range before the recalculation: the anchor alone when it had none.</param>
/// <param name="Current">The spill range now: the anchor alone when its result is one value or its spill is blocked.</param>
/// <param name="Wanted">The range a blocked spill would take, inside the grid, or <see langword="null"/> when the spill is not blocked.</param>
internal readonly record struct SpillOutcome(CellKey Anchor, GridRange Previous, GridRange Current, GridRange? Wanted);

/// <summary>
/// The spill algorithm of dynamic-array anchors (spec 16 section 6.12.8, FR-CHM-312), and what it remembers between recalculations: the spilled cells
/// that were edited directly, and the blocked anchors with the range they would take.
/// </summary>
/// <remarks>
/// <para>
/// The algorithm. A dynamic-array anchor at (r, c) whose result has h rows and w columns targets (r, c) to (r + h − 1, c + w − 1); a 1 × 1 result
/// stays in the anchor. The spill is blocked, and the anchor becomes <c>#SPILL!</c>, when the target passes row 1,048,576 or column XFD, meets a
/// table or a merged range, meets the output range of another array or dynamic-array anchor (as this recalculation decided it, else as committed),
/// or holds, in a cell other than the anchor, a formula or a value that is not the anchor's own spilled value. A cell of the anchor's current spill
/// range holds its own spilled value unless it was edited directly since: such an edit blocks the spill at the next recalculation (step 7), and the
/// edited value stays when the spill range goes. The cells of the previous spill range that are not in the new one become empty. The recalculator
/// (<see cref="Recalculator"/>) writes the values and commits the new range as the anchor's <c>x:f@ref</c>.
/// </para>
/// <para>
/// Edits. The engine listens to the workbook's cell edits made outside a recalculation and keeps them until the next recalculation starts
/// (<see cref="BeginRun"/>). Then an edit inside the spill range of a dynamic-array anchor, other than the anchor, marks the cell as edited and the
/// anchor as changed, so that it is evaluated and blocked; an edit inside the range a blocked anchor would take marks that anchor changed, so that it
/// spills again when the blocker is cleared. Positions do not follow structural edits: a structural edit or a cleared worksheet forgets what the
/// engine remembers of the worksheet.
/// </para>
/// <para>The engine is not safe for concurrent use.</para>
/// </remarks>
internal sealed class SpillEngine : IWorkbookChangeListener
{
    private readonly ChartWorkbook _workbook;
    private readonly Recalculator _owner;
    private readonly HashSet<CellKey> _pendingEdits = [];
    private readonly HashSet<CellKey> _editedCells = [];
    private readonly Dictionary<CellKey, GridRange> _blocked = [];
    private int _releasing;

    /// <summary>Initializes the spill engine of a workbook and registers it as a change listener of the workbook.</summary>
    /// <param name="workbook">The workbook.</param>
    /// <param name="owner">The recalculator, whose commits are not edits.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal SpillEngine(ChartWorkbook workbook, Recalculator owner)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        ArgumentNullException.ThrowIfNull(owner);
        _workbook = workbook;
        _owner = owner;
        workbook.AddChangeListener(this);
    }

    /// <summary>Gets the number of blocked anchors that wait for the range they would take to be cleared.</summary>
    internal int BlockedAnchorCount => _blocked.Count;

    /// <summary>Gives the cell alone as a range.</summary>
    /// <param name="cell">The cell.</param>
    /// <returns>The range of one cell.</returns>
    internal static GridRange Single(CellKey cell)
    {
        return new GridRange(cell.Row, cell.Column, cell.Row, cell.Column);
    }

    /// <summary>Tells whether a range holds a cell.</summary>
    /// <param name="range">The range.</param>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <returns><see langword="true"/> when the cell is in the range.</returns>
    internal static bool Contains(GridRange range, int row, int column)
    {
        return row >= range.FirstRow && row <= range.LastRow && column >= range.FirstColumn && column <= range.LastColumn;
    }

    /// <summary>
    /// Finds the dynamic-array anchor whose committed spill range holds a cell other than the anchor itself: where the value of a spilled cell
    /// comes from.
    /// </summary>
    /// <param name="sheet">The worksheet.</param>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <param name="anchor">The anchor.</param>
    /// <param name="range">Its spill range.</param>
    /// <returns><see langword="true"/> when the cell is a spilled cell.</returns>
    internal bool TryFindAnchor(Worksheet sheet, int row, int column, out CellKey anchor, out GridRange range)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        foreach (DependencyNode owner in _workbook.Calculation.Graph.GetOutputOwners(sheet, new GridRange(row, column, row, column)))
        {
            if ((owner.Flags & DependencyNodeFlags.DynamicArray) != 0 && (owner.Row != row || owner.Column != column) && owner.OutputRange is { } output)
            {
                anchor = new CellKey(sheet, owner.Row, owner.Column);
                range = output;
                return true;
            }
        }

        anchor = default;
        range = default;
        return false;
    }

    /// <summary>
    /// Starts a recalculation: the edits made since the last one that hit the spill range of a dynamic-array anchor, or the range a blocked anchor
    /// would take, mark the anchor as changed (spec 16 section 6.12.8, step 7).
    /// </summary>
    internal void BeginRun()
    {
        if (_pendingEdits.Count == 0)
        {
            return;
        }

        CellKey[] edits = [.. _pendingEdits];
        _pendingEdits.Clear();
        DependencyGraph graph = _workbook.Calculation.Graph;
        DirtyTracker dirty = _workbook.Calculation.Dirty;
        foreach (CellKey edit in edits)
        {
            foreach (DependencyNode owner in graph.GetOutputOwners(edit.Sheet, Single(edit)))
            {
                if ((owner.Flags & DependencyNodeFlags.DynamicArray) != 0 && (owner.Row != edit.Row || owner.Column != edit.Column))
                {
                    _ = _editedCells.Add(edit);
                    dirty.MarkCellChanged(owner.Sheet!, owner.Row, owner.Column);
                }
            }

            foreach (KeyValuePair<CellKey, GridRange> blocked in _blocked)
            {
                if (ReferenceEquals(blocked.Key.Sheet, edit.Sheet) && Contains(blocked.Value, edit.Row, edit.Column) && blocked.Key != edit)
                {
                    dirty.MarkCellChanged(blocked.Key.Sheet, blocked.Key.Row, blocked.Key.Column);
                }
            }
        }
    }

    /// <summary>Tells whether a cell of a spill range was edited directly, so that its value is the user's and not the anchor's.</summary>
    /// <param name="cell">The cell.</param>
    /// <returns><see langword="true"/> when the cell was edited.</returns>
    internal bool IsEdited(CellKey cell)
    {
        return _editedCells.Contains(cell);
    }

    /// <summary>
    /// Decides whether the result of a dynamic-array anchor spills (spec 16 section 6.12.8, steps 2 and 3).
    /// </summary>
    /// <param name="anchor">The anchor.</param>
    /// <param name="rows">The rows of the result, more than one cell in all.</param>
    /// <param name="columns">The columns of the result.</param>
    /// <param name="current">The anchor's current spill range: the anchor alone when it has none.</param>
    /// <param name="values">The values of the recalculation, pending ones first, or <see langword="null"/> for the committed values.</param>
    /// <param name="decided">The spill ranges that the recalculation decided for other anchors.</param>
    /// <param name="target">
    /// The target range when the spill is not blocked; when it is, the range it would take, or the anchor alone when that passes the edge of the grid.
    /// </param>
    /// <returns><see langword="true"/> when the result spills into <paramref name="target"/>; <see langword="false"/> when the spill is blocked.</returns>
    internal bool TryPlace(
        CellKey anchor,
        int rows,
        int columns,
        GridRange current,
        IFormulaCellValues? values,
        IReadOnlyDictionary<CellKey, GridRange> decided,
        out GridRange target)
    {
        ArgumentNullException.ThrowIfNull(decided);
        target = Single(anchor);
        if ((long)anchor.Row + rows > SpreadsheetGrid.MaxRows || (long)anchor.Column + columns > SpreadsheetGrid.MaxColumns)
        {
            return false;
        }

        Worksheet sheet = anchor.Sheet;
        target = new GridRange(anchor.Row, anchor.Column, anchor.Row + rows - 1, anchor.Column + columns - 1);
        foreach (SpreadsheetTable table in sheet.Tables)
        {
            CellRange range = table.Range;
            var area = new GridRange(
                Math.Min(range.Start.Row, range.End.Row),
                Math.Min(range.Start.Column, range.End.Column),
                Math.Max(range.Start.Row, range.End.Row),
                Math.Max(range.Start.Column, range.End.Column));
            if (Overlaps(area, target))
            {
                return false;
            }
        }

        foreach (GridRange merged in sheet.MergedRanges)
        {
            if (Overlaps(merged, target))
            {
                return false;
            }
        }

        if (MeetsOtherSpill(anchor, target, decided))
        {
            return false;
        }

        for (int row = target.FirstRow; row <= target.LastRow; row++)
        {
            for (int column = target.FirstColumn; column <= target.LastColumn; column++)
            {
                if (row == anchor.Row && column == anchor.Column)
                {
                    continue;
                }

                bool stored = sheet.Store.TryGet(row, column, out CellRecord record);
                if (stored && (record.Formula is not null || record.FormulaDetails is { Kind: CellFormulaKind.Shared }))
                {
                    return false;
                }

                CellValue value = values is null ? record.Value : values.Read(sheet, row, column);
                if (!value.IsEmpty && (!Contains(current, row, column) || _editedCells.Contains(new CellKey(sheet, row, column))))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// Ends a recalculation that committed: the edited cells of the spill ranges that changed are the user's own now, and the blocked anchors are
    /// remembered with the range they would take.
    /// </summary>
    /// <param name="outcomes">What the recalculation decided for each anchor it evaluated.</param>
    internal void CompleteRun(IReadOnlyList<SpillOutcome> outcomes)
    {
        ArgumentNullException.ThrowIfNull(outcomes);
        foreach (SpillOutcome outcome in outcomes)
        {
            CellKey anchor = outcome.Anchor;
            if (_editedCells.Count > 0)
            {
                _ = _editedCells.RemoveWhere(cell => ReferenceEquals(cell.Sheet, anchor.Sheet)
                    && (Contains(outcome.Previous, cell.Row, cell.Column) || Contains(outcome.Current, cell.Row, cell.Column)));
            }

            if (outcome.Wanted is { } wanted)
            {
                _blocked[anchor] = wanted;
            }
            else
            {
                _ = _blocked.Remove(anchor);
            }
        }
    }

    /// <summary>
    /// Empties the spill range of a dynamic-array anchor whose formula an edit replaced or removed, and tells the workbook's listeners; a cell that
    /// was edited directly keeps its value. Called by the editing API after it stored the cell and before it told the listeners about it.
    /// </summary>
    /// <param name="sheet">The worksheet of the anchor.</param>
    /// <param name="row">The zero-based row of the anchor.</param>
    /// <param name="column">The zero-based column of the anchor.</param>
    /// <param name="replaced">The formula details the cell had before the edit.</param>
    internal void Release(Worksheet sheet, int row, int column, CellFormulaDetails? replaced)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        var anchor = new CellKey(sheet, row, column);
        _ = _blocked.Remove(anchor);
        if (replaced is not { IsDynamicArray: true, Range: { } range } || range == Single(anchor))
        {
            return;
        }

        _releasing++;
        try
        {
            for (int r = range.FirstRow; r <= range.LastRow; r++)
            {
                for (int c = range.FirstColumn; c <= range.LastColumn; c++)
                {
                    if ((r == row && c == column) || _editedCells.Remove(new CellKey(sheet, r, c)))
                    {
                        continue;
                    }

                    if (sheet.Store.TryGet(r, c, out CellRecord record) && record.Formula is null && record.FormulaDetails is null && !record.Value.IsEmpty)
                    {
                        sheet.Store.SetValue(r, c, CellValue.Empty);
                        _workbook.NotifyCellChanged(sheet, r, c, WorkbookCellChange.Value);
                    }
                }
            }
        }
        finally
        {
            _releasing--;
        }
    }

    /// <inheritdoc/>
    void IWorkbookChangeListener.OnCellChanged(Worksheet worksheet, int row, int column, WorkbookCellChange change)
    {
        if (_releasing > 0 || _owner.ActiveTrigger is not null || _workbook.Calculation.IsCalculating
            || (change & (WorkbookCellChange.Value | WorkbookCellChange.Formula)) == 0)
        {
            return;
        }

        _ = _pendingEdits.Add(new CellKey(worksheet, row, column));
    }

    /// <inheritdoc/>
    void IWorkbookChangeListener.OnWorksheetCleared(Worksheet worksheet)
    {
        Forget(worksheet);
    }

    /// <inheritdoc/>
    void IWorkbookChangeListener.OnWorksheetAdded(Worksheet worksheet)
    {
    }

    /// <inheritdoc/>
    void IWorkbookChangeListener.OnWorksheetRenamed(Worksheet worksheet, string oldName)
    {
    }

    /// <inheritdoc/>
    void IWorkbookChangeListener.OnDefinedNameChanged(DefinedName name, bool added)
    {
    }

    /// <inheritdoc/>
    void IWorkbookChangeListener.OnWorksheetStructureChanged(Worksheet worksheet, WorksheetStructureEdit edit)
    {
        Forget(worksheet);
    }

    private static bool Overlaps(GridRange a, GridRange b)
    {
        return a.FirstRow <= b.LastRow && b.FirstRow <= a.LastRow && a.FirstColumn <= b.LastColumn && b.FirstColumn <= a.LastColumn;
    }

    // Another anchor's output range, as this recalculation decided it or else as committed, meets the target.
    private bool MeetsOtherSpill(CellKey anchor, GridRange target, IReadOnlyDictionary<CellKey, GridRange> decided)
    {
        foreach (DependencyNode owner in _workbook.Calculation.Graph.GetOutputOwners(anchor.Sheet, target))
        {
            var key = new CellKey(owner.Sheet!, owner.Row, owner.Column);
            if (key == anchor)
            {
                continue;
            }

            GridRange range = decided.TryGetValue(key, out GridRange pending) ? pending : owner.OutputRange!.Value;
            if (Overlaps(range, target))
            {
                return true;
            }
        }

        foreach (KeyValuePair<CellKey, GridRange> entry in decided)
        {
            if (ReferenceEquals(entry.Key.Sheet, anchor.Sheet) && entry.Key != anchor && Overlaps(entry.Value, target))
            {
                return true;
            }
        }

        return false;
    }

    private void Forget(Worksheet worksheet)
    {
        _ = _pendingEdits.RemoveWhere(cell => ReferenceEquals(cell.Sheet, worksheet));
        _ = _editedCells.RemoveWhere(cell => ReferenceEquals(cell.Sheet, worksheet));
        var anchors = new List<CellKey>();
        foreach (CellKey anchor in _blocked.Keys)
        {
            if (ReferenceEquals(anchor.Sheet, worksheet))
            {
                anchors.Add(anchor);
            }
        }

        foreach (CellKey anchor in anchors)
        {
            _ = _blocked.Remove(anchor);
        }
    }
}
