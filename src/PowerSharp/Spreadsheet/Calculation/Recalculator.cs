// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Progress;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Spreadsheet.Functions;
using PowerSharp.Spreadsheet.Package;

namespace PowerSharp.Spreadsheet.Calculation;

/// <summary>
/// The recalculation of the formula engine (spec 16 section 6.12.4, FR-CHM-320, FR-CHM-325, FR-CHM-326): <c>ChartWorkbook.Recalculate</c>,
/// <c>Cell.Calculate</c>, and the calculator that <see cref="WorkbookCalculation"/> runs at the first read of a formula cell without a cached value,
/// after edits in <see cref="CalculationMode.OnEdit"/>, and before chart refreshes and data edits.
/// </summary>
/// <remarks>
/// <para>
/// The nine steps. (1) The set S is every formula cell for a full recalculation, else the dirty nodes of the <see cref="DirtyTracker"/>; in both
/// cases with the formula cells that have no cached value. Volatility spreads here: the volatile cells are the cells whose formulas call a volatile
/// function and every node that depends on one, found by a breadth-first walk over the dependants. They join S when volatile recalculation is enabled
/// and leave it otherwise, except those without a cached value. (2) S is sorted by (worksheet index, row, column), names after cells in ordinal
/// order (<see cref="DependencyGraph.Order"/>). (3) Tarjan's algorithm runs over the subgraph that S induces with an explicit stack, taking roots and
/// precedents in that order; it emits each strongly connected component after every component it depends on, which is the evaluation order. (4) A
/// component of more than one node, or a node with an edge to itself, is a cycle, handled by the <see cref="CycleReporter"/> (section 6.12.5): with
/// <c>ThrowOnCircularReference</c> the first cycle is thrown as <see cref="FormulaCircularReferenceException"/> before anything is evaluated,
/// otherwise every cycle is recorded and reported with PS1611 and its cells are fixed at their cached values, or 0. (5) The other components are
/// evaluated in emission order into a pending buffer, which the evaluations read before the committed values; an unsupported function or unparsed
/// text keeps the cell's cached value (FR-CHM-313) and is reported (PS1610, PS1620); every computed value goes through <see cref="ErrorPolicy.Normalize"/>
/// (FR-CHM-322). <c>TODAY</c>, <c>NOW</c>, <c>RAND</c> and <c>RANDBETWEEN</c> read the
/// <see cref="VolatileContext"/> of the run: the options' clock or the workbook's, and the counter-based generator keyed by the options' seed and
/// the cell (section 6.12.6). (6) Spill changes of
/// dynamic-array anchors start follow-up passes over the dependants outside S of the cells that changed. (7) Every 1,024 evaluations the
/// cancellation token is checked and progress is reported. (8) The pending buffer is committed and every change is told to the workbook's change
/// listeners, which is how chart caches that cover the cells are marked stale (<see cref="ActiveTrigger"/> tells a listener that a chart refresh
/// is the caller). (9) The <see cref="RecalculationResult"/> is built.
/// </para>
/// <para>
/// Commit only on completion. Nothing is written before step 8, so cancellation or an exception leaves every value, and every dirty mark, as it was.
/// Chains are evaluated iteratively, so their length is bounded only by <see cref="ChartWorkbookOptions.MaxCells"/>; expression nesting is bounded by
/// the parser (<see cref="ChartWorkbookOptions.MaxEvaluationDepth"/>).
/// </para>
/// <para>
/// Array formulas. A legacy array formula fills its range: a scalar every cell, a one-row or one-column array broadcast, and <c>#N/A</c> outside
/// the array. A dynamic-array anchor, and a formula entered through <c>SetFormula</c> (<see cref="CellFormulaDetails.IsDynamicEntry"/>), is evaluated
/// with dynamic-array semantics and placed by the spill algorithm of section 6.12.8 (<see cref="SpillEngine"/>): a 1 × 1 result stays in the anchor
/// (an entered formula then stays a normal formula), a larger one spills unless it is blocked, which makes the anchor <c>#SPILL!</c>, and the cells
/// that leave the spill range become empty. The new spill ranges are visible to the spill references evaluated later in the run
/// (<see cref="ISpillRangeSource"/>) and are committed as the anchors' <c>x:f@ref</c>, after which the dependency graph is updated
/// (<see cref="DependencyGraph.UpdateSpillRange"/>).
/// </para>
/// <para>
/// Follow-up passes (step 6). The cells that leave or enter a spill range change value. The formulas that read them and were not evaluated, or were
/// evaluated before the change, form the follow-up set with every formula that depends on them; the set is evaluated as a new pass. The passes stop
/// when the set is empty, or after as many passes as there were anchors in the first set, plus one: an anchor still changing then, because it is in
/// the set or its spill range changed in the last pass, becomes <c>#SPILL!</c> and gives up its spill range.
/// </para>
/// <para>
/// <c>Cell.Calculate</c> evaluates the cell and its precedents that are dirty or have no cached value. There, a node is volatile when its formula
/// calls a volatile function, one of its precedents in the set is volatile, or, for a node that would keep its cached value, one of its precedents
/// outside the set reads a volatile function transitively. The recalculator is not safe for concurrent use.
/// </para>
/// </remarks>
internal sealed class Recalculator : IWorkbookCalculator
{
    /// <summary>The most changed references that a <see cref="RecalculationResult"/> lists (FR-CHM-326).</summary>
    internal const int MaxChangedReferences = 1_000;

    /// <summary>The number of evaluations between two checks of the cancellation token and two progress reports (FR-CHM-325).</summary>
    internal const int CheckInterval = 1_024;

    private readonly ChartWorkbook _workbook;
    private readonly DiagnosticsReporter? _diagnosticsOverride;
    private DiagnosticsReporter _diagnostics;
    private UnsupportedFunctionLog _unsupported;
    private CycleReporter _cycleReporter;
    private NodeTables? _nodeTables;

    /// <summary>Initializes the recalculator of a workbook. Nothing is built before the first call.</summary>
    /// <param name="workbook">The workbook.</param>
    /// <param name="diagnostics">
    /// Receives PS1610, PS1611 and PS1620, or <see langword="null"/> for the reporter of the workbook (<c>ChartWorkbook.Diagnostics</c>): the
    /// diagnostics of the operation that read it, looked up at each run because the reader sets them after the workbook is made.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="workbook"/> is <see langword="null"/>.</exception>
    internal Recalculator(ChartWorkbook workbook, DiagnosticsReporter? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        _workbook = workbook;
        _diagnosticsOverride = diagnostics;
        _diagnostics = diagnostics ?? workbook.Diagnostics;
        _unsupported = new UnsupportedFunctionLog(_diagnostics);
        _cycleReporter = new CycleReporter(_diagnostics);
        Spill = new SpillEngine(workbook, this);
    }

    /// <summary>Gets the spill engine of the workbook (spec 16 section 6.12.8), which remembers edits of spilled cells and blocked anchors.</summary>
    internal SpillEngine Spill { get; }

    /// <summary>
    /// Gets what asked for the recalculation whose values are being committed, or <see langword="null"/> outside a commit. A change listener that marks
    /// chart caches stale leaves them alone while this is <see cref="CalculationTrigger.ChartRefresh"/>, because the refresh rewrites them next
    /// (spec 16 section 6.12.4, step 8).
    /// </summary>
    internal CalculationTrigger? ActiveTrigger { get; private set; }

    /// <inheritdoc/>
    void IWorkbookCalculator.Recalculate(CalculationTrigger trigger)
    {
        _ = Recalculate(new RecalculationOptions(), trigger, _workbook.Calculation.Cancellation);
    }

    /// <inheritdoc/>
    CellValue IWorkbookCalculator.Calculate(Worksheet sheet, int row, int column)
    {
        return Calculate(sheet, row, column);
    }

    /// <summary>Recalculates the workbook by the nine steps of spec 16 section 6.12.4 and commits the values.</summary>
    /// <param name="options">The options of the call.</param>
    /// <param name="trigger">What asked for the recalculation.</param>
    /// <param name="cancellationToken">Cancels the recalculation; nothing is committed then.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormulaCircularReferenceException">A cycle was found while the circular-reference policy throws; nothing changed.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled; nothing changed.</exception>
    internal RecalculationResult Recalculate(RecalculationOptions options, CalculationTrigger trigger, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        BindDiagnostics();
        _unsupported.BeginRun();
        Spill.BeginRun();
        DependencyGraph graph = _workbook.Calculation.Graph;
        DirtyTracker dirty = _workbook.Calculation.Dirty;
        bool includeVolatile = options.IncludeVolatile ?? _workbook.Options.RecalculateVolatileFunctions;

        // Step 1: collect S.
        DependencyNode[] all = graph.GetNodes();
        DependencyNode[] dirtyNodes = options.Full ? all : dirty.GetDirtyNodes();
        var set = new HashSet<DependencyNode>(dirtyNodes, ReferenceEqualityComparer.Instance);
        foreach (DependencyNode node in all)
        {
            if (node.Kind == DependencyNodeKind.Cell && IsUncached(node))
            {
                set.Add(node);
            }
        }

        HashSet<DependencyNode> volatileNodes = SpreadVolatility(graph, all);
        var touched = new List<DependencyNode>(dirtyNodes);
        foreach (DependencyNode node in volatileNodes)
        {
            if (includeVolatile)
            {
                set.Add(node);
            }
            else if (node.Kind == DependencyNodeKind.Cell && !IsUncached(node))
            {
                // A volatile cell keeps its cached value; its mark goes with the run.
                set.Remove(node);
                touched.Add(node);
            }
        }

        var run = new Run(this, options, trigger, includeVolatile, volatileNodes, cancellationToken);
        try
        {
            run.Execute(set);
            run.Commit();
        }
        finally
        {
            run.EndPending();
        }

        // Every mark is settled: a full run evaluated everything, an incremental one the dirty nodes and what reads them.
        if (options.Full)
        {
            dirty.ClearAll();
        }
        else
        {
            run.SettleMarks(dirty, touched, new HashSet<DependencyNode>(dirtyNodes, ReferenceEqualityComparer.Instance));
        }

        Spill.CompleteRun(run.SpillOutcomes);
        return run.BuildResult();
    }

    /// <summary>
    /// Evaluates one cell and its precedents that are dirty or have no cached value, commits them, marks the dependants of what changed dirty and
    /// returns the value of the cell (<c>Cell.Calculate</c>, spec 16 section 6.12.1). A cell without a formula gives its stored value.
    /// </summary>
    /// <param name="sheet">The worksheet.</param>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <returns>The committed value of the cell.</returns>
    /// <exception cref="FormulaCircularReferenceException">The cell or a precedent is in a cycle while the circular-reference policy throws.</exception>
    internal CellValue Calculate(Worksheet sheet, int row, int column)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        DependencyGraph graph = _workbook.Calculation.Graph;
        DirtyTracker dirty = _workbook.Calculation.Dirty;
        BindDiagnostics();
        Spill.BeginRun();
        if (graph.TryGetCellNode(sheet, row, column, out DependencyNode? target))
        {
            _unsupported.BeginRun();
            var set = new HashSet<DependencyNode>(ReferenceEqualityComparer.Instance) { target };
            var wasDirty = new HashSet<DependencyNode>(ReferenceEqualityComparer.Instance);
            if (dirty.IsDirty(target))
            {
                wasDirty.Add(target);
            }

            var pending = new Stack<DependencyNode>();
            pending.Push(target);
            while (pending.Count > 0)
            {
                foreach (DependencyNode precedent in graph.GetPrecedents(pending.Pop()))
                {
                    if (set.Contains(precedent))
                    {
                        continue;
                    }

                    bool isDirty = dirty.IsDirty(precedent);
                    if (isDirty || (precedent.Kind == DependencyNodeKind.Cell && IsUncached(precedent)))
                    {
                        set.Add(precedent);
                        pending.Push(precedent);
                        if (isDirty)
                        {
                            wasDirty.Add(precedent);
                        }
                    }
                }
            }

            var run = new Run(this, new RecalculationOptions(), CalculationTrigger.CellCalculate, _workbook.Options.RecalculateVolatileFunctions, null, CancellationToken.None);
            try
            {
                run.Execute(set);
                run.Commit();
            }
            finally
            {
                run.EndPending();
            }

            run.SettleMarks(dirty, [], wasDirty);
            Spill.CompleteRun(run.SpillOutcomes);
        }

        return sheet.Store.TryGet(row, column, out CellRecord record) ? record.Value : default;
    }

    /// <summary>
    /// Gets the formula text of a cell: its own, or for a member of a shared group the text of the group's anchor moved to the cell; the anchor is
    /// searched for in the worksheet, so this is for one cell at a time (<c>Cell.Explain</c>).
    /// </summary>
    /// <param name="sheet">The worksheet.</param>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <param name="record">The record of the cell.</param>
    /// <returns>The stored text, or <see langword="null"/> when the cell holds no formula.</returns>
    internal static string? FormulaTextOf(Worksheet sheet, int row, int column, in CellRecord record)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        if (record.Formula is { } text)
        {
            return text;
        }

        if (record.FormulaDetails is not { Kind: CellFormulaKind.Shared, SharedIndex: { } group })
        {
            return null;
        }

        foreach (StoredCell cell in sheet.Store.GetOrdered())
        {
            if (cell.Record.FormulaDetails is { IsSharedAnchor: true, SharedIndex: { } index } && index == group && cell.Record.Formula is { } found)
            {
                return FormulaReferenceShifter.Shift(found, row - cell.Row, column - cell.Column);
            }
        }

        return null;
    }

    // The workbook's reporter is the one of the operation that read it, which the reader sets after the workbook is made; a run uses what is current.
    private void BindDiagnostics()
    {
        DiagnosticsReporter current = _diagnosticsOverride ?? _workbook.Diagnostics;
        if (ReferenceEquals(current, _diagnostics))
        {
            return;
        }

        _diagnostics = current;
        _unsupported = new UnsupportedFunctionLog(current);
        _cycleReporter = new CycleReporter(current);
    }

    private static bool IsUncached(DependencyNode node)
    {
        return node.Sheet!.Store.TryGet(node.Row, node.Column, out CellRecord record) && CalculationModes.IsUncachedFormula(record);
    }

    // The cells whose formulas call a volatile function, and every node that depends on one (spec 16 section 6.12.1), walked breadth-first once.
    private static HashSet<DependencyNode> SpreadVolatility(DependencyGraph graph, DependencyNode[] all)
    {
        var found = new HashSet<DependencyNode>(ReferenceEqualityComparer.Instance);
        var queue = new Queue<DependencyNode>();
        foreach (DependencyNode node in all)
        {
            if ((node.Flags & DependencyNodeFlags.Volatile) != 0 && found.Add(node))
            {
                queue.Enqueue(node);
            }
        }

        while (queue.Count > 0)
        {
            foreach (DependencyNode dependant in graph.GetDependants(queue.Dequeue()))
            {
                if (found.Add(dependant))
                {
                    queue.Enqueue(dependant);
                }
            }
        }

        return found;
    }

    private static int CompareKeys(CellKey x, CellKey y)
    {
        int order = x.Sheet.Index.CompareTo(y.Sheet.Index);
        if (order == 0)
        {
            order = x.Row.CompareTo(y.Row);
        }

        return order != 0 ? order : x.Column.CompareTo(y.Column);
    }

    private static string Format(CellKey key)
    {
        return CellReferenceFormatter.Format(new CellReference(key.Row, key.Column, RowAbsolute: false, ColumnAbsolute: false, key.Sheet.Name));
    }

    /// <summary>What the walk of Tarjan's algorithm knows of each node, by <see cref="DependencyNode.Id"/>: identifiers are small and stay as they are until the values are committed.</summary>
    /// <param name="size">The number of nodes.</param>
    private sealed class NodeTables(int size)
    {
        /// <summary>Gets the order of the visit, from 1; 0 for a node that was not visited.</summary>
        internal int[] Index { get; } = new int[size];

        internal int[] Low { get; } = new int[size];

        internal bool[] OnStack { get; } = new bool[size];

        internal DependencyNode[]?[] Precedents { get; } = new DependencyNode[size][];

        internal void Clear(int id)
        {
            Index[id] = 0;
            Precedents[id] = null;
        }
    }

    /// <summary>One frame of the explicit stack of Tarjan's algorithm: a node and the next of its precedents in S to visit.</summary>
    private readonly record struct Frame(DependencyNode Node, DependencyNode[] Precedents, int Next);

    /// <summary>One recalculation or <c>Cell.Calculate</c>: the order, the pending buffer, the counts and the commit.</summary>
    private sealed class Run : IFormulaCellValues, ISpillRangeSource
    {
        private readonly Recalculator _owner;
        private readonly ChartWorkbook _workbook;
        private readonly DependencyGraph _graph;
        private readonly RecalculationOptions _options;
        private readonly CalculationTrigger _trigger;
        private readonly bool _includeVolatile;
        private readonly bool _throwOnCycle;
        private readonly CancellationToken _cancellationToken;
        private readonly VolatileContext _volatileContext;
        private readonly HashSet<DependencyNode> _volatile;
        private readonly bool _spreadsVolatility;
        private readonly Dictionary<CellKey, CellValue> _pending = [];
        private readonly HashSet<DependencyNode> _evaluated = new(ReferenceEqualityComparer.Instance);
        private readonly List<DependencyNode> _written = [];
        private readonly List<FormulaCycle> _cycles = [];
        private readonly List<(SheetRange Range, long Sequence)> _spillChanges = [];
        private readonly List<CellKey> _changed = [];
        private readonly Dictionary<CellKey, GridRange> _decided = [];
        private readonly Dictionary<CellKey, SpillOutcome> _outcomes = [];
        private readonly Dictionary<DependencyNode, long> _evaluatedAt = new(ReferenceEqualityComparer.Instance);
        private readonly HashSet<DependencyNode> _fixed = new(ReferenceEqualityComparer.Instance);
        private readonly HashSet<DependencyNode> _counted = new(ReferenceEqualityComparer.Instance);
        private readonly HashSet<Worksheet> _pendingSheets = new(ReferenceEqualityComparer.Instance);
        private readonly List<CellKey> _changedInPass = [];
        private readonly List<SheetRange> _committedSpillChanges = [];
        private Dictionary<Worksheet, Dictionary<int, SharedAnchor>>? _sharedAnchors;
        private HashSet<DependencyNode>? _readsNoVolatile;
        private long _sequence;
        private long _total;
        private long _done;
        private double _fraction;
        private int _evaluatedCells;

        internal Run(
            Recalculator owner,
            RecalculationOptions options,
            CalculationTrigger trigger,
            bool includeVolatile,
            HashSet<DependencyNode>? volatileNodes,
            CancellationToken cancellationToken)
        {
            _owner = owner;
            _workbook = owner._workbook;
            _graph = _workbook.Calculation.Graph;
            _options = options;
            _trigger = trigger;
            _includeVolatile = includeVolatile;
            _throwOnCycle = options.ThrowOnCircularReference ?? _workbook.Options.ThrowOnCircularReference;
            _cancellationToken = cancellationToken;
            _volatileContext = VolatileContext.For(_workbook, options);
            _spreadsVolatility = volatileNodes is null;
            _volatile = volatileNodes ?? new HashSet<DependencyNode>(ReferenceEqualityComparer.Instance);
        }

        /// <inheritdoc/>
        public CellValue Read(Worksheet sheet, int row, int column)
        {
            if (_pending.TryGetValue(new CellKey(sheet, row, column), out CellValue value))
            {
                return value;
            }

            return sheet.Store.TryGet(row, column, out CellRecord record) ? record.Value : default;
        }

        /// <inheritdoc/>
        public bool TryGetSpillRange(Worksheet sheet, int row, int column, out GridRange range)
        {
            return _decided.TryGetValue(new CellKey(sheet, row, column), out range);
        }

        /// <summary>Gets what the spill algorithm decided for each anchor that the run evaluated, in (worksheet index, row, column) order.</summary>
        internal IReadOnlyList<SpillOutcome> SpillOutcomes
        {
            get
            {
                var outcomes = new SpillOutcome[_outcomes.Count];
                _outcomes.Values.CopyTo(outcomes, 0);
                Array.Sort(outcomes, static (x, y) => CompareKeys(x.Anchor, y.Anchor));
                return outcomes;
            }
        }

        /// <summary>Removes the pending spill ranges from the stores, after the commit or when the run ends early.</summary>
        internal void EndPending()
        {
            foreach (Worksheet sheet in _pendingSheets)
            {
                sheet.Store.ClearPendingRanges();
            }

            _pendingSheets.Clear();
        }

        // Steps 2 to 7, then the follow-up passes of step 6.
        internal void Execute(HashSet<DependencyNode> set)
        {
            int anchors = 0;
            foreach (DependencyNode node in set)
            {
                if ((node.Flags & DependencyNodeFlags.DynamicArray) != 0 || IsDynamicEntry(node))
                {
                    anchors++;
                }
            }

            _total = CountCells(set);
            Report(0);
            Pass(set);
            for (int pass = 1; _spillChanges.Count > 0; pass++)
            {
                HashSet<DependencyNode> followUp = FollowUp();
                _spillChanges.Clear();
                if (followUp.Count == 0)
                {
                    break;
                }

                if (pass > anchors)
                {
                    // Section 6.12.4, step 6: an anchor still changing after the last pass, because its spill range changed in it or it would be
                    // evaluated again, is #SPILL! and gives up its spill range.
                    var still = new HashSet<CellKey>(_changedInPass);
                    foreach (DependencyNode node in followUp)
                    {
                        var key = new CellKey(node.Sheet!, node.Row, node.Column);
                        if ((node.Flags & DependencyNodeFlags.DynamicArray) != 0 || _decided.ContainsKey(key))
                        {
                            _ = still.Add(key);
                        }
                    }

                    var ordered = new CellKey[still.Count];
                    still.CopyTo(ordered);
                    Array.Sort(ordered, CompareKeys);
                    foreach (CellKey key in ordered)
                    {
                        Block(key, CurrentSpillRange(key), wanted: null);
                    }

                    break;
                }

                _total += CountCells(followUp);
                Pass(followUp);
            }
        }

        // Step 8: the pending buffer goes into the cells, in (worksheet index, row, column) order, and every change is told.
        internal void Commit()
        {
            var keys = new CellKey[_pending.Count];
            _pending.Keys.CopyTo(keys, 0);
            Array.Sort(keys, CompareKeys);
            _owner.ActiveTrigger = _trigger;
            try
            {
                foreach (CellKey key in keys)
                {
                    CellValue value = _pending[key];
                    CellStore store = key.Sheet.Store;
                    CellRecord record = store.TryGet(key.Row, key.Column, out CellRecord stored) ? stored : default;
                    if (record.Value == value)
                    {
                        continue;
                    }

                    record.Value = value;

                    // The rich runs of a shared string belong to the text that was read, not to a computed one.
                    record.SharedStringIndexPlusOne = 0;
                    store.Put(key.Row, key.Column, in record);
                    _changed.Add(key);
                    _workbook.NotifyCellChanged(key.Sheet, key.Row, key.Column, WorkbookCellChange.Value);
                }

                CommitSpillRanges();
            }
            finally
            {
                _owner.ActiveTrigger = null;
            }

            Report(_done, done: true);
        }

        // The decided spill ranges become the anchors' x:f@ref, and the dependency graph follows them (section 6.12.8, step 4).
        private void CommitSpillRanges()
        {
            var anchors = new CellKey[_decided.Count];
            _decided.Keys.CopyTo(anchors, 0);
            Array.Sort(anchors, CompareKeys);
            var moved = new List<CellKey>();
            foreach (CellKey anchor in anchors)
            {
                GridRange range = _decided[anchor];
                CellStore store = anchor.Sheet.Store;
                if (!store.TryGet(anchor.Row, anchor.Column, out CellRecord record))
                {
                    continue;
                }

                CellFormulaDetails? details = record.FormulaDetails;
                if (details is { IsDynamicArray: true } && details.Range == range)
                {
                    continue;
                }

                record.FormulaDetails = new CellFormulaDetails
                {
                    Kind = CellFormulaKind.Array,
                    IsDynamicArray = true,
                    Range = range,
                    CalculateAlways = details?.CalculateAlways ?? false,
                    MetadataIndex = details?.MetadataIndex,
                    OtherAttributes = details?.OtherAttributes ?? [],
                };
                store.Put(anchor.Row, anchor.Column, in record);
                moved.Add(anchor);
                _committedSpillChanges.Add(new SheetRange(anchor.Sheet, details is { IsDynamicArray: true, Range: { } old } ? old : SpillEngine.Single(anchor)));
                _committedSpillChanges.Add(new SheetRange(anchor.Sheet, range));

                // The x:f@ref of the cell changed, which the writer must see even when its value did not.
                _workbook.NotifyCellChanged(anchor.Sheet, anchor.Row, anchor.Column, WorkbookCellChange.Value);
            }

            foreach (CellKey anchor in moved)
            {
                _graph.UpdateSpillRange(anchor.Sheet, anchor.Row, anchor.Column);
            }
        }

        // The dirty marks after an incremental run or a Cell.Calculate. A node that was dirty has dirty dependants already; the readers of a node
        // that was clean, or had no cached value, and changed are stale now, and so are the readers of the cells that left or entered a spill range.
        // The nodes that were evaluated, fixed or kept are clean.
        internal void SettleMarks(DirtyTracker dirty, List<DependencyNode> touched, HashSet<DependencyNode> wasDirty)
        {
            foreach (SheetRange range in _committedSpillChanges)
            {
                dirty.MarkRangeChanged(range.Sheet, range.Range);
            }

            var changed = new HashSet<CellKey>(_changed);
            foreach (DependencyNode node in _written)
            {
                if (!wasDirty.Contains(node) && (node.OutputRange is not null || changed.Contains(new CellKey(node.Sheet!, node.Row, node.Column))))
                {
                    dirty.MarkDependantsDirty(node);
                }
            }

            foreach (DependencyNode node in _evaluated)
            {
                dirty.ClearDirty(node);
            }

            foreach (DependencyNode node in touched)
            {
                dirty.ClearDirty(node);
            }
        }

        // Step 9.
        internal RecalculationResult BuildResult()
        {
            int listed = Math.Min(_changed.Count, MaxChangedReferences);
            string[] references = new string[listed];
            for (int i = 0; i < listed; i++)
            {
                references[i] = Format(_changed[i]);
            }

            int errors = 0;
            foreach (CellValue value in _pending.Values)
            {
                if (value.Kind == CellValueKind.Error)
                {
                    errors++;
                }
            }

            return new RecalculationResult(
                _evaluatedCells,
                _changed.Count,
                errors,
                Array.AsReadOnly(references),
                _changed.Count > MaxChangedReferences,
                _cycles.AsReadOnly(),
                _owner._unsupported.Met);
        }

        private static long CountCells(HashSet<DependencyNode> set)
        {
            long count = 0;
            foreach (DependencyNode node in set)
            {
                if (node.Kind == DependencyNodeKind.Cell)
                {
                    count++;
                }
            }

            return count;
        }

        // Steps 2 to 5 over one set.
        private void Pass(HashSet<DependencyNode> set)
        {
            _changedInPass.Clear();
            _ = _pending.EnsureCapacity(_pending.Count + set.Count);
            _ = _evaluated.EnsureCapacity(_evaluated.Count + set.Count);
            _ = _evaluatedAt.EnsureCapacity(_evaluatedAt.Count + set.Count);
            _ = _counted.EnsureCapacity(_counted.Count + set.Count);
            var roots = new DependencyNode[set.Count];
            set.CopyTo(roots);
            Array.Sort(roots, DependencyGraph.Order);
            List<Component> components = Order(roots, set);

            // Step 4: every cycle is found before anything is evaluated.
            foreach (Component component in components)
            {
                if (component.PrecedentsOf is { } precedentsOf)
                {
                    _owner._cycleReporter.Handle(CycleReporter.Extract(component.Nodes, precedentsOf), _throwOnCycle, _cycles, Locate(component.First));
                }
            }

            // Step 5.
            foreach (Component component in components)
            {
                if (component.PrecedentsOf is not null)
                {
                    foreach (DependencyNode node in component.Nodes)
                    {
                        _evaluated.Add(node);
                        _fixed.Add(node);
                        if (node.Kind == DependencyNodeKind.Cell)
                        {
                            _pending[new CellKey(node.Sheet!, node.Row, node.Column)] = CycleReporter.FixedValue(Read(node.Sheet!, node.Row, node.Column));
                        }
                    }

                    continue;
                }

                DependencyNode single = component.First;
                _evaluated.Add(single);
                _evaluatedAt[single] = ++_sequence;
                if (single.Kind == DependencyNodeKind.Cell)
                {
                    Evaluate(single, component.Precedents);
                    Tick();
                }
            }
        }

        // Step 6: the formulas that read a cell that left or entered a spill range, and were not evaluated or were evaluated before the change, with
        // every formula that depends on them; the cells of circular references stay fixed.
        private HashSet<DependencyNode> FollowUp()
        {
            var followUp = new HashSet<DependencyNode>(ReferenceEqualityComparer.Instance);
            var queue = new Queue<DependencyNode>();
            foreach ((SheetRange change, long sequence) in _spillChanges)
            {
                foreach (DependencyNode reader in _graph.GetRangeDependants(change.Sheet, change.Range))
                {
                    if (!_fixed.Contains(reader) && (!_evaluatedAt.TryGetValue(reader, out long at) || at < sequence) && followUp.Add(reader))
                    {
                        queue.Enqueue(reader);
                    }
                }
            }

            while (queue.Count > 0)
            {
                foreach (DependencyNode dependant in _graph.GetDependants(queue.Dequeue()))
                {
                    if (!_fixed.Contains(dependant) && followUp.Add(dependant))
                    {
                        queue.Enqueue(dependant);
                    }
                }
            }

            return followUp;
        }

        private static bool IsDynamicEntry(DependencyNode node)
        {
            return node.Kind == DependencyNodeKind.Cell
                && node.Sheet!.Store.TryGet(node.Row, node.Column, out CellRecord record)
                && record.FormulaDetails is { IsDynamicEntry: true };
        }

        // Step 3: Tarjan's algorithm with an explicit stack; components come out after every component they depend on.
        private List<Component> Order(DependencyNode[] roots, HashSet<DependencyNode> set)
        {
            // Calculating one cell after another must not make tables for the whole graph each time, so a run gives its tables to the next one.
            NodeTables tables = Interlocked.Exchange(ref _owner._nodeTables, null) is { } known && known.Index.Length >= _graph.IdLimit ? known : new NodeTables(_graph.IdLimit + (_graph.IdLimit / 2));
            int[] index = tables.Index;
            int[] low = tables.Low;
            bool[] onStack = tables.OnStack;
            DependencyNode[]?[] precedentsOf = tables.Precedents;
            var stack = new Stack<DependencyNode>();
            var calls = new Stack<Frame>();
            var components = new List<Component>(roots.Length);
            int visited = 0;
            foreach (DependencyNode root in roots)
            {
                if (index[root.Id] != 0)
                {
                    continue;
                }

                calls.Push(Enter(root));
                while (calls.TryPop(out Frame frame))
                {
                    DependencyNode node = frame.Node;
                    if (frame.Next < frame.Precedents.Length)
                    {
                        DependencyNode precedent = frame.Precedents[frame.Next];
                        calls.Push(frame with { Next = frame.Next + 1 });
                        if (index[precedent.Id] == 0)
                        {
                            calls.Push(Enter(precedent));
                        }
                        else if (onStack[precedent.Id])
                        {
                            low[node.Id] = Math.Min(low[node.Id], index[precedent.Id]);
                        }

                        continue;
                    }

                    if (low[node.Id] == index[node.Id])
                    {
                        components.Add(Leave(node));
                    }

                    if (calls.TryPeek(out Frame outer))
                    {
                        DependencyNode caller = outer.Node;
                        low[caller.Id] = Math.Min(low[caller.Id], low[node.Id]);
                    }
                }
            }

            foreach (Component component in components)
            {
                foreach (DependencyNode node in component.Members ?? [])
                {
                    tables.Clear(node.Id);
                }

                tables.Clear(component.First.Id);
            }

            _owner._nodeTables = tables;
            return components;

            Frame Enter(DependencyNode node)
            {
                if (++visited % CheckInterval == 0)
                {
                    _cancellationToken.ThrowIfCancellationRequested();
                }

                index[node.Id] = visited;
                low[node.Id] = visited;
                stack.Push(node);
                onStack[node.Id] = true;
                DependencyNode[] precedents = _graph.GetPrecedents(node);
                int inSet = 0;
                foreach (DependencyNode precedent in precedents)
                {
                    inSet += set.Contains(precedent) ? 1 : 0;
                }

                if (inSet < precedents.Length)
                {
                    precedents = inSet == 0 ? [] : Array.FindAll(precedents, set.Contains);
                }

                precedentsOf[node.Id] = precedents;
                return new Frame(node, precedents, 0);
            }

            // Takes the component of the node from the stack.
            Component Leave(DependencyNode node)
            {
                DependencyNode[] precedents = precedentsOf[node.Id]!;
                DependencyNode member = stack.Pop();
                onStack[member.Id] = false;
                if (ReferenceEquals(member, node))
                {
                    return new Component(node, null, Array.IndexOf(precedents, node) >= 0 ? new Dictionary<DependencyNode, DependencyNode[]>(ReferenceEqualityComparer.Instance) { [node] = precedents } : null, precedents);
                }

                var members = new List<DependencyNode> { member };
                do
                {
                    member = stack.Pop();
                    onStack[member.Id] = false;
                    members.Add(member);
                }
                while (!ReferenceEquals(member, node));

                members.Sort(DependencyGraph.Order);
                var inside = new Dictionary<DependencyNode, DependencyNode[]>(members.Count, ReferenceEqualityComparer.Instance);
                foreach (DependencyNode each in members)
                {
                    inside.Add(each, precedentsOf[each.Id]!);
                }

                return new Component(members[0], [.. members], inside, precedents);
            }
        }

        private DiagnosticLocation? Locate(DependencyNode node)
        {
            return node.Sheet is { } sheet ? _workbook.LocateCell(sheet, node.Row, node.Column) : null;
        }

        // Step 5 for one formula cell.
        private void Evaluate(DependencyNode node, DependencyNode[] precedents)
        {
            Worksheet sheet = node.Sheet!;
            var key = new CellKey(sheet, node.Row, node.Column);
            if (!sheet.Store.TryGet(node.Row, node.Column, out CellRecord record))
            {
                return;
            }

            bool uncached = CalculationModes.IsUncachedFormula(record);
            if (IsKeptVolatile(node, precedents, uncached))
            {
                return;
            }

            if (FormulaText(sheet, node, record) is not { } text)
            {
                return;
            }

            // The graph parsed the text to find its precedents. Unparsed text keeps the cell's cached value (FR-CHM-313) and is reported with PS1620
            // naming the cell (FR-CHM-273), once per cell.
            FormulaExpression? tree = node.Expression;
            if ((tree is null || !string.Equals(text, node.FormulaText, StringComparison.Ordinal))
                && !FormulaParser.TryParseStored(text, Format(key), _workbook.Options, _owner._diagnostics, out tree, Locate(node)))
            {
                return;
            }

            CellValue cached = record.Value;
            FunctionContext context = _volatileContext.CreateFunctionContext(_owner._unsupported, cached, sheet, node.Row, node.Column);
            var names = new DefinedNameResolver(_workbook, sheet, node.Row, node.Column, _owner._diagnostics);
            bool dynamicAnchor = (node.Flags & DependencyNodeFlags.DynamicArray) != 0;
            bool legacyArray = (node.Flags & DependencyNodeFlags.LegacyArray) != 0;
            bool arrayMode = dynamicAnchor || legacyArray || record.FormulaDetails is { IsDynamicEntry: true };
            var evaluator = new FormulaEvaluator(names.CreateReferenceResolver(_workbook.ExternalValues), (node.Row, node.Column), new FunctionDispatcher(context), this)
            {
                DynamicArrays = arrayMode,
            };

            if (_counted.Add(node))
            {
                _evaluatedCells++;
                _written.Add(node);
            }

            if (!arrayMode)
            {
                _pending[key] = ErrorPolicy.Normalize(context.ResolveResult(evaluator.EvaluateResult(tree)));
                return;
            }

            FormulaValue result = evaluator.EvaluateArrayResult(tree);
            if (context.UnsupportedMet && !cached.IsEmpty)
            {
                // The anchor and its range keep what they hold.
                return;
            }

            if (legacyArray)
            {
                WriteArray(node, result);
                return;
            }

            Spill(key, result, dynamicAnchor);
        }

        // Section 6.12.8 for a dynamic-array anchor, or a formula entered as one: a 1 × 1 result stays in the cell, a larger one spills unless blocked.
        private void Spill(CellKey key, FormulaValue result, bool isAnchor)
        {
            FormulaArrayConstant? array = result.Kind == FormulaValueKind.Array ? result.Array : null;
            int rows = array?.Rows ?? 1;
            int columns = array?.Columns ?? 1;
            GridRange current = CurrentSpillRange(key);
            if (rows == 1 && columns == 1)
            {
                _pending[key] = ErrorPolicy.Normalize(array is null ? result.Scalar : array.Get(0, 0));
                if (isAnchor || _decided.ContainsKey(key))
                {
                    Place(key, current, SpillEngine.Single(key), wanted: null);
                }

                return;
            }

            if (!_owner.Spill.TryPlace(key, rows, columns, current, this, _decided, out GridRange target))
            {
                bool inGrid = target != SpillEngine.Single(key);
                Block(key, current, inGrid ? target : null);
                return;
            }

            for (int row = 0; row < rows; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    _pending[new CellKey(key.Sheet, key.Row + row, key.Column + column)] = ErrorPolicy.Normalize(array!.Get(row, column));
                }
            }

            Place(key, current, target, wanted: null);
        }

        // A blocked spill: the anchor is #SPILL! and keeps no spill range.
        private void Block(CellKey key, GridRange current, GridRange? wanted)
        {
            _pending[key] = CellValue.FromError(CellError.Spill);
            Place(key, current, SpillEngine.Single(key), wanted);
        }

        // The anchor takes a new spill range: the cells it leaves become empty, except those edited directly and those holding formulas, and the
        // readers of what left or entered go to a follow-up pass.
        private void Place(CellKey key, GridRange current, GridRange next, GridRange? wanted)
        {
            Worksheet sheet = key.Sheet;
            for (int row = current.FirstRow; row <= current.LastRow; row++)
            {
                for (int column = current.FirstColumn; column <= current.LastColumn; column++)
                {
                    var cell = new CellKey(sheet, row, column);
                    if (SpillEngine.Contains(next, row, column) || _owner.Spill.IsEdited(cell)
                        || (sheet.Store.TryGet(row, column, out CellRecord record) && (record.Formula is not null || record.FormulaDetails is not null)))
                    {
                        continue;
                    }

                    _pending[cell] = CellValue.Empty;
                }
            }

            if (next.FirstRow != next.LastRow || next.FirstColumn != next.LastColumn)
            {
                // Functions that clip to the used range or scan stored cells must see the pending values (removed in EndPending).
                sheet.Store.AddPendingRange(next);
                _ = _pendingSheets.Add(sheet);
            }

            GridRange previous = _outcomes.TryGetValue(key, out SpillOutcome earlier) ? earlier.Previous : CommittedSpillRange(key);
            _outcomes[key] = new SpillOutcome(key, previous, next, wanted);
            _decided[key] = next;
            if (next != current)
            {
                _changedInPass.Add(key);
                _spillChanges.Add((new SheetRange(sheet, current), _sequence));
                _spillChanges.Add((new SheetRange(sheet, next), _sequence));
            }
        }

        // The spill range of an anchor: as this run decided it, else as committed, else the anchor alone.
        private GridRange CurrentSpillRange(CellKey key)
        {
            return _decided.TryGetValue(key, out GridRange decided) ? decided : CommittedSpillRange(key);
        }

        private static GridRange CommittedSpillRange(CellKey key)
        {
            return key.Sheet.Store.TryGet(key.Row, key.Column, out CellRecord record) && record.FormulaDetails is { IsDynamicArray: true, Range: { } range }
                ? range
                : SpillEngine.Single(key);
        }

        // Volatile cells keep their cached values unless volatile recalculation is enabled or they have none (spec 16 section 6.12.1).
        private bool IsKeptVolatile(DependencyNode node, DependencyNode[] precedents, bool uncached)
        {
            if (_spreadsVolatility)
            {
                bool isVolatile = (node.Flags & DependencyNodeFlags.Volatile) != 0;
                for (int i = 0; !isVolatile && i < precedents.Length; i++)
                {
                    isVolatile = _volatile.Contains(precedents[i]);
                }

                // A cell that would keep its cached value also depends on a volatile cell through precedents outside the set (FR-CHM-324).
                if (!isVolatile && !_includeVolatile && !uncached)
                {
                    isVolatile = ReadsVolatile(node);
                }

                if (isVolatile)
                {
                    _volatile.Add(node);
                }
            }

            return !_includeVolatile && !uncached && _volatile.Contains(node);
        }

        // Whether the precedents of a node, transitively, include a formula that calls a volatile function. A walk that finds none adds what it
        // visited to the nodes known to read no volatile cell, so the walks of one Cell.Calculate visit each such node once.
        private bool ReadsVolatile(DependencyNode node)
        {
            _readsNoVolatile ??= new HashSet<DependencyNode>(ReferenceEqualityComparer.Instance);
            var visited = new HashSet<DependencyNode>(ReferenceEqualityComparer.Instance) { node };
            var pending = new Stack<DependencyNode>();
            pending.Push(node);
            while (pending.Count > 0)
            {
                foreach (DependencyNode precedent in _graph.GetPrecedents(pending.Pop()))
                {
                    if (_readsNoVolatile.Contains(precedent) || !visited.Add(precedent))
                    {
                        continue;
                    }

                    if ((precedent.Flags & DependencyNodeFlags.Volatile) != 0 || _volatile.Contains(precedent))
                    {
                        return true;
                    }

                    pending.Push(precedent);
                }
            }

            _readsNoVolatile.UnionWith(visited);
            return false;
        }

        private void WriteArray(DependencyNode node, FormulaValue result)
        {
            Worksheet sheet = node.Sheet!;
            GridRange range = node.OutputRange ?? new GridRange(node.Row, node.Column, node.Row, node.Column);
            int rows = range.LastRow - range.FirstRow + 1;
            int columns = range.LastColumn - range.FirstColumn + 1;
            FormulaArrayConstant? array = result.Kind == FormulaValueKind.Array ? result.Array : null;
            CellValue scalar = array is null ? result.Scalar : default;
            for (int row = 0; row < rows; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    CellValue value = array is null ? scalar : Element(array, row, column);
                    _pending[new CellKey(sheet, range.FirstRow + row, range.FirstColumn + column)] = ErrorPolicy.Normalize(value);
                }
            }
        }

        // An element of an array that fills a legacy array range: a single row or column is broadcast, and positions outside the array are #N/A.
        private static CellValue Element(FormulaArrayConstant array, int row, int column)
        {
            int r = array.Rows == 1 ? 0 : row;
            int c = array.Columns == 1 ? 0 : column;
            return r < array.Rows && c < array.Columns ? array.Get(r, c) : CellValue.FromError(CellError.NA);
        }

        // The formula text of a cell: its own, or for a member of a shared group the text of the group's anchor moved to the cell.
        private string? FormulaText(Worksheet sheet, DependencyNode node, in CellRecord record)
        {
            if (record.Formula is { } text)
            {
                return text;
            }

            if (node.SharedGroup is not { } group)
            {
                return null;
            }

            if (_sharedAnchors is null || !_sharedAnchors.ContainsKey(sheet))
            {
                // The anchors of a worksheet are read once per run, when the first member of a shared group is met there.
                _sharedAnchors ??= new Dictionary<Worksheet, Dictionary<int, SharedAnchor>>(ReferenceEqualityComparer.Instance);
                var anchors = new Dictionary<int, SharedAnchor>();
                foreach (StoredCell cell in sheet.Store.GetOrdered())
                {
                    if (cell.Record.FormulaDetails is { IsSharedAnchor: true, SharedIndex: { } index } && cell.Record.Formula is { } found)
                    {
                        anchors[index] = new SharedAnchor(cell.Row, cell.Column, found);
                    }
                }

                _sharedAnchors.Add(sheet, anchors);
            }

            return _sharedAnchors[sheet].TryGetValue(group, out SharedAnchor anchor)
                ? FormulaReferenceShifter.Shift(anchor.Text, node.Row - anchor.Row, node.Column - anchor.Column)
                : null;
        }

        // Step 7.
        private void Tick()
        {
            if (++_done % CheckInterval == 0)
            {
                _cancellationToken.ThrowIfCancellationRequested();
                Report(_done);
            }
        }

        // Progress in items, one per formula cell to evaluate; the fraction never decreases and is 1 only at the end.
        private void Report(long completed, bool done = false)
        {
            if (_options.Progress is not { } progress)
            {
                return;
            }

            double fraction = done ? 1d : _total <= 0 ? 0d : Math.Min(1d, (double)completed / _total);
            _fraction = Math.Max(_fraction, fraction);
            progress.Report(new ProgressInfo(ProgressPhase.Resolving, _fraction, completed, _total, ProgressUnit.Items));
        }
    }

    /// <summary>The anchor of a shared formula group: its position and its text.</summary>
    private readonly record struct SharedAnchor(int Row, int Column, string Text);

    /// <summary>A strongly connected component in emission order, with the precedents in S of each of its nodes.</summary>
    /// <summary>A strongly connected component: one node, or the nodes of a cycle.</summary>
    /// <param name="First">The node that sorts first.</param>
    /// <param name="Members">All nodes in their order, or <see langword="null"/> for one node.</param>
    /// <param name="PrecedentsOf">The precedents of each node of a cycle, or <see langword="null"/> when the component is none.</param>
    /// <param name="Precedents">The precedents of the node that the walk reached first, which for one node is that node.</param>
    private readonly record struct Component(DependencyNode First, DependencyNode[]? Members, Dictionary<DependencyNode, DependencyNode[]>? PrecedentsOf, DependencyNode[] Precedents)
    {
        internal IReadOnlyList<DependencyNode> Nodes => Members ?? [First];
    }
}
