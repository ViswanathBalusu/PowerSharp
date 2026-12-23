// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Spreadsheet.Calculation;

/// <summary>What asks the formula engine of a workbook to evaluate (spec 16 section 6.12.1).</summary>
internal enum CalculationTrigger
{
    /// <summary><c>ChartWorkbook.Recalculate</c>, which evaluates in every mode.</summary>
    Recalculate = 0,

    /// <summary><c>Cell.Calculate</c>, which evaluates in every mode.</summary>
    CellCalculate,

    /// <summary>The start of <c>ChartData.Refresh</c>, before the chart caches are rewritten.</summary>
    ChartRefresh,

    /// <summary>The refresh of stale chart caches at save (FR-CHM-342).</summary>
    SaveRefresh,

    /// <summary>An edit through the data API of a chart, before the caches it touches are rewritten.</summary>
    DataEdit,

    /// <summary>An edit of the value or the formula of one cell through the editing API (<c>SetValue</c>, <c>SetFormula</c>, <c>SetFormulaR1C1</c>).</summary>
    CellEdit,

    /// <summary>The first read of a formula cell that has no cached value.</summary>
    FirstRead,
}

/// <summary>
/// The table of calculation modes (spec 16 section 6.12.1, FR-CHM-320): which <see cref="CalculationTrigger"/> evaluates formulas under which
/// <see cref="CalculationMode"/>, and what a formula cell without a cached value reads as.
/// </summary>
/// <remarks>
/// <list type="table">
/// <listheader><term>Mode</term><description>Evaluates at</description></listheader>
/// <item><term><see cref="CalculationMode.Manual"/></term><description>Only <c>ChartWorkbook.Recalculate</c> and <c>Cell.Calculate</c>. <c>ChartData.Refresh</c> rewrites the caches from the current cell values without recalculating, and a formula cell without a cached value reads as empty.</description></item>
/// <item><term><see cref="CalculationMode.OnRefresh"/></term><description>Also the start of <c>ChartData.Refresh</c>, the save-time refresh of stale caches and data-API edits; a formula cell without a cached value is evaluated when it is first read.</description></item>
/// <item><term><see cref="CalculationMode.OnEdit"/></term><description>Everything <see cref="CalculationMode.OnRefresh"/> does, and also after every cell edit, incrementally.</description></item>
/// </list>
/// </remarks>
internal static class CalculationModes
{
    /// <summary>Tells whether a mode evaluates formulas at a trigger.</summary>
    /// <param name="mode">The mode of the workbook (<see cref="ChartWorkbookOptions.Calculation"/>).</param>
    /// <param name="trigger">What asks for the evaluation.</param>
    /// <returns><see langword="true"/> when the formulas are evaluated.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> or <paramref name="trigger"/> is not a member of its enumeration.</exception>
    internal static bool Evaluates(CalculationMode mode, CalculationTrigger trigger)
    {
        if (!Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "The value is not a member of CalculationMode.");
        }

        return trigger switch
        {
            CalculationTrigger.Recalculate or CalculationTrigger.CellCalculate => true,
            CalculationTrigger.ChartRefresh or CalculationTrigger.SaveRefresh or CalculationTrigger.DataEdit or CalculationTrigger.FirstRead
                => mode != CalculationMode.Manual,
            CalculationTrigger.CellEdit => mode == CalculationMode.OnEdit,
            _ => throw new ArgumentOutOfRangeException(nameof(trigger), trigger, "The value is not a member of CalculationTrigger."),
        };
    }

    /// <summary>
    /// Tells whether a formula cell without a cached value reads as empty instead of being evaluated on its first read: in
    /// <see cref="CalculationMode.Manual"/> only.
    /// </summary>
    /// <param name="mode">The mode of the workbook.</param>
    /// <returns><see langword="true"/> when such a cell reads as empty.</returns>
    internal static bool ReadsUncachedFormulaAsEmpty(CalculationMode mode)
    {
        return !Evaluates(mode, CalculationTrigger.FirstRead);
    }

    /// <summary>
    /// Tells whether a cell record is a formula cell without a cached value, which is evaluated on its first read: it holds formula text, or is a
    /// member of a shared group, and its value is empty. A what-if data-table formula is kept as a constant (FR-CHM-273) and never counts.
    /// </summary>
    /// <param name="record">The record of the cell.</param>
    /// <returns><see langword="true"/> when the cell is a formula cell without a cached value.</returns>
    internal static bool IsUncachedFormula(in CellRecord record)
    {
        if (!record.Value.IsEmpty || record.FormulaDetails is { Kind: CellFormulaKind.DataTable })
        {
            return false;
        }

        return record.Formula is not null || record.FormulaDetails is { Kind: CellFormulaKind.Shared };
    }
}

/// <summary>
/// Evaluates the formulas of a workbook for <see cref="WorkbookCalculation"/>: the recalculator (T16.22.03) registers as one. The calculation runs a
/// calculator with the <see cref="DirtyTracker"/> suspended, so the cached values that a calculator commits mark nothing dirty; the calculator
/// clears the nodes it evaluated and marks dependants dirty itself.
/// </summary>
internal interface IWorkbookCalculator
{
    /// <summary>
    /// Evaluates the dirty formulas, the formula cells without a cached value and, when volatile recalculation is enabled, the volatile cells
    /// (spec 16 section 6.12.4), and commits their values.
    /// </summary>
    /// <param name="trigger">What asked for the evaluation; never <see cref="CalculationTrigger.FirstRead"/>.</param>
    void Recalculate(CalculationTrigger trigger);

    /// <summary>Evaluates one formula cell and its dirty precedents, commits them, marks the cell's dependants dirty and returns the value (<c>Cell.Calculate</c>).</summary>
    /// <param name="sheet">The worksheet of the cell.</param>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <returns>The committed value of the cell.</returns>
    CellValue Calculate(Worksheet sheet, int row, int column);
}

/// <summary>
/// The formula engine state of one workbook (spec 16 sections 6.12.1 to 6.12.3): the dependency graph, the dirty marks, the calculator that the
/// recalculation registers, and the points where <see cref="ChartWorkbookOptions.Calculation"/> decides whether an edit, a refresh or a read
/// evaluates.
/// </summary>
/// <remarks>
/// <para>
/// The workbook makes its calculation when it is made, so that the dirty marks see every edit through the editing API. Nothing is built until the
/// first query: the graph is built on the first recalculation or dirty query after load. Until a calculator is registered, the points that would
/// evaluate do nothing, so the cells keep their cached values.
/// </para>
/// <para>
/// A calculator never runs inside another: a cell read or edit while one runs (a calculator reads and writes the cell store directly, but code it
/// calls may not) evaluates nothing. The calculation is not safe for concurrent use.
/// </para>
/// </remarks>
internal sealed class WorkbookCalculation
{
    private readonly ChartWorkbook _workbook;
    private int _running;

    /// <summary>Initializes the calculation of a workbook: a dependency graph and a dirty tracker, both registered as change listeners; nothing is built.</summary>
    /// <param name="workbook">The workbook.</param>
    /// <exception cref="ArgumentNullException"><paramref name="workbook"/> is <see langword="null"/>.</exception>
    internal WorkbookCalculation(ChartWorkbook workbook)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        _workbook = workbook;
        Graph = new DependencyGraph(workbook);
        Dirty = new DirtyTracker(workbook, Graph);
    }

    /// <summary>Gets the mode of the workbook (<see cref="ChartWorkbookOptions.Calculation"/>).</summary>
    internal CalculationMode Mode => _workbook.Options.Calculation;

    /// <summary>Gets the dependency graph of the workbook.</summary>
    internal DependencyGraph Graph { get; }

    /// <summary>Gets the dirty marks of the workbook.</summary>
    internal DirtyTracker Dirty { get; }

    /// <summary>Gets or sets the calculator that evaluates formulas, or <see langword="null"/> while none is registered.</summary>
    internal IWorkbookCalculator? Calculator { get; set; }

    /// <summary>Gets or sets the token of the operation that a recalculation on a trigger is part of, such as a chart refresh (FR-CHM-908).</summary>
    internal System.Threading.CancellationToken Cancellation { get; set; }

    /// <summary>Gets a value that tells whether a calculator is running.</summary>
    internal bool IsCalculating => _running > 0;

    /// <summary>Tells whether the mode of the workbook evaluates at a trigger (<see cref="CalculationModes.Evaluates"/>).</summary>
    /// <param name="trigger">What asks for the evaluation.</param>
    /// <returns><see langword="true"/> when the mode evaluates.</returns>
    internal bool ShouldEvaluate(CalculationTrigger trigger)
    {
        return CalculationModes.Evaluates(Mode, trigger);
    }

    /// <summary>
    /// Recalculates the dirty formulas when the mode evaluates at a trigger, a calculator is registered and none is running. A chart refresh, the
    /// save-time refresh and a data-API edit call this before they rewrite chart caches; in <see cref="CalculationMode.Manual"/> they then rewrite
    /// the caches from the current cell values.
    /// </summary>
    /// <param name="trigger">What asks for the evaluation; not <see cref="CalculationTrigger.FirstRead"/>.</param>
    /// <returns><see langword="true"/> when the calculator ran.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="trigger"/> is <see cref="CalculationTrigger.FirstRead"/>, which <see cref="ReadValue"/> handles.</exception>
    internal bool RecalculateFor(CalculationTrigger trigger)
    {
        if (trigger == CalculationTrigger.FirstRead)
        {
            throw new ArgumentOutOfRangeException(nameof(trigger), trigger, "The first read of a cell is handled by ReadValue.");
        }

        IWorkbookCalculator? calculator = Calculator;
        if (calculator is null || _running > 0 || !ShouldEvaluate(trigger))
        {
            return false;
        }

        Run(() => calculator.Recalculate(trigger));
        return true;
    }

    /// <summary>
    /// Called by the editing API after the value or the formula of one cell was edited and the listeners were told: in
    /// <see cref="CalculationMode.OnEdit"/> the dirty formulas are recalculated incrementally. A number format alone changes no value.
    /// </summary>
    /// <param name="change">What the edit changed.</param>
    internal void AfterCellEdit(WorkbookCellChange change)
    {
        if ((change & (WorkbookCellChange.Value | WorkbookCellChange.Formula)) != 0)
        {
            _ = RecalculateFor(CalculationTrigger.CellEdit);
        }
    }

    /// <summary>
    /// Gives the value that a read of a cell returns (spec 16 section 6.12.1): the stored value, except for a formula cell without a cached value,
    /// which is evaluated and committed when the mode allows it and a calculator is registered, and reads as empty otherwise (always in
    /// <see cref="CalculationMode.Manual"/>).
    /// </summary>
    /// <param name="sheet">The worksheet of the cell.</param>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <param name="record">The stored record of the cell.</param>
    /// <returns>The value.</returns>
    internal CellValue ReadValue(Worksheet sheet, int row, int column, in CellRecord record)
    {
        if (!CalculationModes.IsUncachedFormula(record))
        {
            return record.Value;
        }

        IWorkbookCalculator? calculator = Calculator;
        if (calculator is null || _running > 0 || !ShouldEvaluate(CalculationTrigger.FirstRead))
        {
            return default;
        }

        CellValue value = default;
        Run(() => value = calculator.Calculate(sheet, row, column));
        return value;
    }

    /// <summary>
    /// Runs a calculation as a calculator runs: with the <see cref="DirtyTracker"/> suspended, so that the values it commits mark nothing dirty, and
    /// with <see cref="IsCalculating"/> set, so that the reads and edits it causes evaluate nothing. <c>ChartWorkbook.Recalculate</c> and
    /// <c>Cell.Calculate</c> run the recalculator through this.
    /// </summary>
    /// <typeparam name="TResult">The type of the result.</typeparam>
    /// <param name="calculation">The calculation.</param>
    /// <returns>The result of the calculation.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="calculation"/> is <see langword="null"/>.</exception>
    internal TResult Run<TResult>(Func<TResult> calculation)
    {
        ArgumentNullException.ThrowIfNull(calculation);
        _running++;
        Dirty.Suspend();
        try
        {
            return calculation();
        }
        finally
        {
            Dirty.Resume();
            _running--;
        }
    }

    private void Run(Action action)
    {
        _ = Run(() =>
        {
            action();
            return true;
        });
    }
}
