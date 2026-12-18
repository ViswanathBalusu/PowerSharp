// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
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
/// component of more than one node, or a node with an edge to itself, is a cycle: with <c>ThrowOnCircularReference</c> the first cycle is thrown as
/// <see cref="FormulaCircularReferenceException"/> before anything is evaluated, otherwise every cycle is recorded and reported with PS1611 and its
/// cells are fixed at their cached values, or 0. (5) The other components are evaluated in emission order into a pending buffer, which the evaluations
/// read before the committed values; an unsupported function or unparsed text keeps the cell's cached value (FR-CHM-313). (6) Spill changes of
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
/// the array. A dynamic-array anchor whose result has the extent of its current spill range writes that range; one whose extent differs needs the
/// spill algorithm of section 6.12.8 (T16.22.06), and until it exists such an anchor becomes <c>#SPILL!</c>, as an anchor still changing after the
/// last follow-up pass does, and its spill range keeps its values.
/// </para>
/// <para>
/// <c>Cell.Calculate</c> evaluates the cell and its precedents that are dirty or have no cached value. There, volatility spreads within that set: a
/// node is volatile when its formula calls a volatile function or one of its precedents in the set is volatile. The recalculator is not safe for
/// concurrent use.
/// </para>
/// </remarks>
internal sealed class Recalculator : IWorkbookCalculator
{
    /// <summary>The most changed references that a <see cref="RecalculationResult"/> lists (FR-CHM-326).</summary>
    internal const int MaxChangedReferences = 1_000;

    /// <summary>The number of evaluations between two checks of the cancellation token and two progress reports (FR-CHM-325).</summary>
    internal const int CheckInterval = 1_024;

    private readonly ChartWorkbook _workbook;
    private readonly DiagnosticsReporter _diagnostics;
    private readonly UnsupportedFunctionLog _unsupported;

    /// <summary>Initializes the recalculator of a workbook. Nothing is built before the first call.</summary>
    /// <param name="workbook">The workbook.</param>
    /// <param name="diagnostics">Receives PS1610, PS1611 and PS1620, or <see langword="null"/> for a reporter without a sink.</param>
    /// <exception cref="ArgumentNullException"><paramref name="workbook"/> is <see langword="null"/>.</exception>
    internal Recalculator(ChartWorkbook workbook, DiagnosticsReporter? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        _workbook = workbook;
        _diagnostics = diagnostics ?? new DiagnosticsReporter(DiagnosticsSinks.Null);
        _unsupported = new UnsupportedFunctionLog(_diagnostics);
    }

    /// <summary>
    /// Gets what asked for the recalculation whose values are being committed, or <see langword="null"/> outside a commit. A change listener that marks
    /// chart caches stale leaves them alone while this is <see cref="CalculationTrigger.ChartRefresh"/>, because the refresh rewrites them next
    /// (spec 16 section 6.12.4, step 8).
    /// </summary>
    internal CalculationTrigger? ActiveTrigger { get; private set; }

    /// <inheritdoc/>
    void IWorkbookCalculator.Recalculate(CalculationTrigger trigger)
    {
        _ = Recalculate(new RecalculationOptions(), trigger, CancellationToken.None);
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
        _unsupported.BeginRun();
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
        run.Execute(set);
        run.Commit();

        // Every mark is settled: a full run evaluated everything, an incremental one the dirty nodes and what reads them.
        if (options.Full)
        {
            dirty.ClearAll();
        }
        else
        {
            run.SettleMarks(dirty, touched, new HashSet<DependencyNode>(dirtyNodes, ReferenceEqualityComparer.Instance));
        }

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
            run.Execute(set);
            run.Commit();
            run.SettleMarks(dirty, [], wasDirty);
        }

        return sheet.Store.TryGet(row, column, out CellRecord record) ? record.Value : default;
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

    [DoesNotReturn]
    private void ThrowCycle(FormulaCycle cycle)
    {
        var exception = new FormulaCircularReferenceException(cycle.Cells);
        var diagnostic = new Diagnostic
        {
            Code = exception.Code,
            Severity = DiagnosticSeverity.Error,
            Category = DiagnosticCategory.UnexpectedContent,
            Message = exception.Message,
        };
        _diagnostics.ReportAndThrow(diagnostic, exception);
    }

    private void ReportCycle(FormulaCycle cycle)
    {
        string text = string.Join(" -> ", cycle.Cells);
        _diagnostics.Report(
            SpreadsheetDiagnostics.CircularReference,
            null,
            [new KeyValuePair<string, string>("cycle", MessageText.Sanitize(text))],
            deduplicationKey: "cycle:" + text);
    }

    /// <summary>One frame of the explicit stack of Tarjan's algorithm: a node and the next of its precedents in S to visit.</summary>
    private sealed class Frame(DependencyNode node, DependencyNode[] precedents)
    {
        internal DependencyNode Node { get; } = node;

        internal DependencyNode[] Precedents { get; } = precedents;

        internal int Next { get; set; }
    }

    /// <summary>One recalculation or <c>Cell.Calculate</c>: the order, the pending buffer, the counts and the commit.</summary>
    private sealed class Run : IFormulaCellValues
    {
        private readonly Recalculator _owner;
        private readonly ChartWorkbook _workbook;
        private readonly DependencyGraph _graph;
        private readonly RecalculationOptions _options;
        private readonly CalculationTrigger _trigger;
        private readonly bool _includeVolatile;
        private readonly bool _throwOnCycle;
        private readonly CancellationToken _cancellationToken;
        private readonly HashSet<DependencyNode> _volatile;
        private readonly bool _spreadsVolatility;
        private readonly Dictionary<CellKey, CellValue> _pending = [];
        private readonly HashSet<DependencyNode> _evaluated = new(ReferenceEqualityComparer.Instance);
        private readonly List<DependencyNode> _written = [];
        private readonly List<FormulaCycle> _cycles = [];
        private readonly List<SheetRange> _spillChanges = [];
        private readonly List<CellKey> _changed = [];
        private Dictionary<Worksheet, Dictionary<int, SharedAnchor>>? _sharedAnchors;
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

        // Steps 2 to 7, then the follow-up passes of step 6.
        internal void Execute(HashSet<DependencyNode> set)
        {
            int anchors = 0;
            foreach (DependencyNode node in set)
            {
                if ((node.Flags & DependencyNodeFlags.DynamicArray) != 0)
                {
                    anchors++;
                }
            }

            _total = CountCells(set);
            Report(0);
            Pass(set);
            for (int pass = 1; _spillChanges.Count > 0; pass++)
            {
                // The cells that left or entered spill ranges changed value: their readers outside what was evaluated go again.
                var followUp = new HashSet<DependencyNode>(ReferenceEqualityComparer.Instance);
                foreach (SheetRange change in _spillChanges)
                {
                    foreach (DependencyNode reader in _graph.GetRangeDependants(change.Sheet, change.Range))
                    {
                        if (!_evaluated.Contains(reader))
                        {
                            followUp.Add(reader);
                        }
                    }
                }

                _spillChanges.Clear();
                if (followUp.Count == 0)
                {
                    break;
                }

                if (pass > anchors)
                {
                    // Section 6.12.4, step 6: an anchor still changing after the last pass is #SPILL!.
                    foreach (DependencyNode node in followUp)
                    {
                        if ((node.Flags & DependencyNodeFlags.DynamicArray) != 0)
                        {
                            _pending[new CellKey(node.Sheet!, node.Row, node.Column)] = CellValue.FromError(CellError.Spill);
                        }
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
            }
            finally
            {
                _owner.ActiveTrigger = null;
            }

            Report(_done, done: true);
        }

        // The dirty marks after an incremental run or a Cell.Calculate. A node that was dirty has dirty dependants already; the readers of a node
        // that was clean, or had no cached value, and changed are stale now. The nodes that were evaluated, fixed or kept are clean.
        internal void SettleMarks(DirtyTracker dirty, List<DependencyNode> touched, HashSet<DependencyNode> wasDirty)
        {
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
            var roots = new DependencyNode[set.Count];
            set.CopyTo(roots);
            Array.Sort(roots, DependencyGraph.Order);
            List<Component> components = Order(roots, set);

            // Step 4: every cycle is found before anything is evaluated.
            foreach (Component component in components)
            {
                if (component.IsCycle)
                {
                    FormulaCycle cycle = ExtractCycle(component);
                    if (_throwOnCycle)
                    {
                        _owner.ThrowCycle(cycle);
                    }

                    _cycles.Add(cycle);
                    _owner.ReportCycle(cycle);
                }
            }

            // Step 5.
            foreach (Component component in components)
            {
                if (component.IsCycle)
                {
                    foreach (DependencyNode node in component.Nodes)
                    {
                        _evaluated.Add(node);
                        if (node.Kind == DependencyNodeKind.Cell)
                        {
                            CellValue cached = Read(node.Sheet!, node.Row, node.Column);
                            _pending[new CellKey(node.Sheet!, node.Row, node.Column)] = cached.IsEmpty ? CellValue.FromNumber(0d) : cached;
                        }
                    }

                    continue;
                }

                DependencyNode single = component.Nodes[0];
                _evaluated.Add(single);
                if (single.Kind == DependencyNodeKind.Cell)
                {
                    Evaluate(single, component.Precedents);
                    Tick();
                }
            }
        }

        // Step 3: Tarjan's algorithm with an explicit stack; components come out after every component they depend on.
        private List<Component> Order(DependencyNode[] roots, HashSet<DependencyNode> set)
        {
            var index = new Dictionary<DependencyNode, int>(ReferenceEqualityComparer.Instance);
            var low = new Dictionary<DependencyNode, int>(ReferenceEqualityComparer.Instance);
            var onStack = new HashSet<DependencyNode>(ReferenceEqualityComparer.Instance);
            var stack = new Stack<DependencyNode>();
            var calls = new Stack<Frame>();
            var precedentsOf = new Dictionary<DependencyNode, DependencyNode[]>(ReferenceEqualityComparer.Instance);
            var components = new List<Component>();
            int visited = 0;
            foreach (DependencyNode root in roots)
            {
                if (index.ContainsKey(root))
                {
                    continue;
                }

                calls.Push(Enter(root));
                while (calls.Count > 0)
                {
                    Frame frame = calls.Peek();
                    DependencyNode node = frame.Node;
                    if (frame.Next < frame.Precedents.Length)
                    {
                        DependencyNode precedent = frame.Precedents[frame.Next++];
                        if (!index.TryGetValue(precedent, out int precedentIndex))
                        {
                            calls.Push(Enter(precedent));
                        }
                        else if (onStack.Contains(precedent))
                        {
                            low[node] = Math.Min(low[node], precedentIndex);
                        }

                        continue;
                    }

                    calls.Pop();
                    if (low[node] == index[node])
                    {
                        var members = new List<DependencyNode>();
                        DependencyNode member;
                        do
                        {
                            member = stack.Pop();
                            onStack.Remove(member);
                            members.Add(member);
                        }
                        while (!ReferenceEquals(member, node));

                        members.Sort(DependencyGraph.Order);
                        DependencyNode[] precedents = precedentsOf[node];
                        bool selfReference = Array.IndexOf(precedents, node) >= 0;
                        components.Add(new Component([.. members], members.Count > 1 || selfReference, precedents, precedentsOf));
                    }

                    if (calls.Count > 0)
                    {
                        DependencyNode caller = calls.Peek().Node;
                        low[caller] = Math.Min(low[caller], low[node]);
                    }
                }
            }

            return components;

            Frame Enter(DependencyNode node)
            {
                if (++visited % CheckInterval == 0)
                {
                    _cancellationToken.ThrowIfCancellationRequested();
                }

                index[node] = index.Count;
                low[node] = index[node];
                stack.Push(node);
                onStack.Add(node);
                DependencyNode[] all = _graph.GetPrecedents(node);
                var inSet = new List<DependencyNode>(all.Length);
                foreach (DependencyNode precedent in all)
                {
                    if (set.Contains(precedent))
                    {
                        inSet.Add(precedent);
                    }
                }

                DependencyNode[] precedents = [.. inSet];
                precedentsOf[node] = precedents;
                return new Frame(node, precedents);
            }
        }

        // Section 6.12.5: from the node that sorts first, step to the first precedent inside the component until a node repeats; the loop found
        // is rotated to start at its node that sorts first.
        private static FormulaCycle ExtractCycle(Component component)
        {
            var members = new HashSet<DependencyNode>(component.Nodes, ReferenceEqualityComparer.Instance);
            var path = new List<DependencyNode>();
            var seen = new Dictionary<DependencyNode, int>(ReferenceEqualityComparer.Instance);
            DependencyNode current = component.Nodes[0];
            while (!seen.ContainsKey(current))
            {
                seen[current] = path.Count;
                path.Add(current);
                DependencyNode? next = null;
                foreach (DependencyNode precedent in component.PrecedentsOf[current])
                {
                    if (members.Contains(precedent))
                    {
                        next = precedent;
                        break;
                    }
                }

                current = next!;
            }

            List<DependencyNode> loop = path.GetRange(seen[current], path.Count - seen[current]);
            int start = 0;
            for (int i = 1; i < loop.Count; i++)
            {
                if (DependencyGraph.Compare(loop[i], loop[start]) < 0)
                {
                    start = i;
                }
            }

            string[] cells = new string[loop.Count];
            for (int i = 0; i < loop.Count; i++)
            {
                cells[i] = loop[(start + i) % loop.Count].ToString();
            }

            return new FormulaCycle(Array.AsReadOnly(cells));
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

            if ((node.Flags & DependencyNodeFlags.Unparsed) != 0 || FormulaText(sheet, node, record) is not { } text
                || !FormulaParser.TryParse(text, FormulaParseContext.CellFormula, _workbook.Options, null, out FormulaExpression? tree, out _, out _))
            {
                // Unparsed text keeps the cell's cached value (FR-CHM-313).
                return;
            }

            CellValue cached = record.Value;
            FunctionContext context = _options.Time is { } time
                ? new FunctionContext(_owner._unsupported, cached) { Time = time }
                : new FunctionContext(_owner._unsupported, cached);
            var names = new DefinedNameResolver(_workbook, sheet, node.Row, node.Column, _owner._diagnostics);
            bool arrayAnchor = (node.Flags & (DependencyNodeFlags.DynamicArray | DependencyNodeFlags.LegacyArray)) != 0;
            var evaluator = new FormulaEvaluator(names.CreateReferenceResolver(), (node.Row, node.Column), new FunctionDispatcher(context), this)
            {
                DynamicArrays = arrayAnchor,
            };

            _evaluatedCells++;
            _written.Add(node);

            if (!arrayAnchor)
            {
                _pending[key] = context.ResolveResult(evaluator.EvaluateResult(tree));
                return;
            }

            FormulaValue result = evaluator.EvaluateArrayResult(tree);
            if (context.UnsupportedMet && !cached.IsEmpty)
            {
                // The anchor and its range keep what they hold.
                return;
            }

            WriteArray(node, result);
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

                if (isVolatile)
                {
                    _volatile.Add(node);
                }
            }

            return !_includeVolatile && !uncached && _volatile.Contains(node);
        }

        private void WriteArray(DependencyNode node, FormulaValue result)
        {
            Worksheet sheet = node.Sheet!;
            GridRange range = node.OutputRange ?? new GridRange(node.Row, node.Column, node.Row, node.Column);
            int rows = range.LastRow - range.FirstRow + 1;
            int columns = range.LastColumn - range.FirstColumn + 1;
            FormulaArrayConstant? array = result.Kind == FormulaValueKind.Array ? result.Array : null;
            CellValue scalar = array is null ? result.Scalar : default;
            if ((node.Flags & DependencyNodeFlags.DynamicArray) != 0)
            {
                int resultRows = array?.Rows ?? 1;
                int resultColumns = array?.Columns ?? 1;
                if (resultRows != rows || resultColumns != columns)
                {
                    // The extent changed: the spill algorithm of section 6.12.8 (T16.22.06) decides; until then the anchor is #SPILL!.
                    _pending[new CellKey(sheet, node.Row, node.Column)] = CellValue.FromError(CellError.Spill);
                    return;
                }
            }

            for (int row = 0; row < rows; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    CellValue value = array is null ? scalar : Element(array, row, column);
                    _pending[new CellKey(sheet, range.FirstRow + row, range.FirstColumn + column)] = value;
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
    private sealed class Component(DependencyNode[] nodes, bool isCycle, DependencyNode[] precedents, Dictionary<DependencyNode, DependencyNode[]> precedentsOf)
    {
        internal DependencyNode[] Nodes { get; } = nodes;

        internal bool IsCycle { get; } = isCycle;

        internal DependencyNode[] Precedents { get; } = precedents;

        internal Dictionary<DependencyNode, DependencyNode[]> PrecedentsOf { get; } = precedentsOf;
    }
}
