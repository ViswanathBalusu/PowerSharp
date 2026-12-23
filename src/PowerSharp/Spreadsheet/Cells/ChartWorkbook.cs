// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using PowerSharp.Spreadsheet.Calculation;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// The spreadsheet behind a chart, or a standalone workbook of the import (spec 16 sections 3.15 and 6.11, IR-CHM-003): worksheets of sparse
/// cells, defined names and the date system. The type lives in <c>PowerSharp.Spreadsheet</c> and depends on nothing of the chart model, so the
/// import of chapter 31 uses it too.
/// </summary>
/// <remarks>
/// <para>
/// A workbook is made by the workbook reader or by the writer of a new workbook; it has no public constructor. Indices are zero-based. The
/// editing members (<c>AddWorksheet</c>, <c>GetCell</c>, <c>AddDefinedName</c>, <c>Clear</c>), the formula engine (<c>Recalculate</c>) and the
/// package members come with the tasks of spec 16 sections 4.18 to 4.21 and 6.11 to 6.14. Workbooks are not safe for concurrent use.
/// </para>
/// </remarks>
public sealed partial class ChartWorkbook
{
    private readonly List<Worksheet> _worksheets = [];
    private readonly List<DefinedName> _definedNames = [];
    private readonly ReadOnlyCollection<Worksheet> _worksheetsView;
    private readonly ReadOnlyCollection<DefinedName> _definedNamesView;
    private DateSystem _dateSystem;
    private TimeProvider _timeProvider = TimeProvider.System;

    internal ChartWorkbook(ChartWorkbookOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        Options = options;
        _worksheetsView = new ReadOnlyCollection<Worksheet>(_worksheets);
        _definedNamesView = new ReadOnlyCollection<DefinedName>(_definedNames);

        // Made with the workbook, so that the dirty marks see every edit; nothing is built before the first query. The recalculator is the
        // workbook's calculator, which first reads, edits, refreshes and data edits run (spec 16 section 6.12.1).
        Calculation = new WorkbookCalculation(this);
        Recalculator = new Recalculator(this);
        Calculation.Calculator = Recalculator;
    }

    /// <summary>Gets the worksheets in workbook order, hidden ones included.</summary>
    public IReadOnlyList<Worksheet> Worksheets => _worksheetsView;

    /// <summary>Gets the defined names in the order of the workbook, workbook-scoped and sheet-scoped.</summary>
    public IReadOnlyList<DefinedName> DefinedNames => _definedNamesView;

    /// <summary>
    /// Gets or sets the date system in which the serials of the workbook are read (<c>x:workbookPr@date1904</c>). The default is
    /// <see cref="DateSystem.Excel1900"/>. Changing it does not change a stored serial.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not a member of <see cref="DateSystem"/>.</exception>
    public DateSystem DateSystem
    {
        get => _dateSystem;
        set
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The value is not a member of DateSystem.");
            }

            ThrowIfReadOnly();
            _dateSystem = value;
            DateSystemChanged?.Invoke(value);
        }
    }

    internal ChartWorkbookOptions Options { get; }

    /// <summary>
    /// Gets or sets the clock of the load or create operation that made the workbook (spec 01 section 7), which <c>TODAY</c> and <c>NOW</c> read when
    /// <see cref="RecalculationOptions.Time"/> is <see langword="null"/> (spec 16 section 6.12.6). The workbook reader sets the clock of its operation
    /// scope; <see cref="System.TimeProvider.System"/> for a workbook made without one. Setting it reads no clock.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    internal TimeProvider TimeProvider
    {
        get => _timeProvider;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _timeProvider = value;
        }
    }

    /// <summary>Gets the formula engine state of the workbook: the dependency graph, the dirty marks and the calculation mode points (spec 16 section 6.12).</summary>
    internal WorkbookCalculation Calculation { get; }

    /// <summary>Gets the recalculator of the workbook (spec 16 section 6.12.4), which is also its registered calculator.</summary>
    internal Recalculator Recalculator { get; }

    /// <summary>
    /// Recalculates the formulas of the workbook in every calculation mode (spec 16 section 6.12, FR-CHM-320, FR-CHM-325, FR-CHM-326): incrementally,
    /// the dirty formulas, their dependants and the formula cells without a cached value, or every formula with
    /// <see cref="RecalculationOptions.Full"/>; both give the same values. Formulas are evaluated in dependency order into a pending buffer that is
    /// committed only when the recalculation completes, so a cancellation or an exception leaves every value as it was.
    /// </summary>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="ct">Cancels the recalculation; the token is checked at least every 1,024 evaluations.</param>
    /// <returns>The counts, the changed cells, the cycles and the unsupported functions met; the same for the same workbook and options.</returns>
    /// <exception cref="FormulaCircularReferenceException">
    /// A circular reference was found while <see cref="RecalculationOptions.ThrowOnCircularReference"/> (by default
    /// <see cref="ChartWorkbookOptions.ThrowOnCircularReference"/>) is <see langword="true"/>; nothing was evaluated or changed.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled; no value changed.</exception>
    /// <exception cref="InvalidOperationException">The call was made while a recalculation of the workbook runs, from a change listener.</exception>
    public RecalculationResult Recalculate(RecalculationOptions? options = null, CancellationToken ct = default)
    {
        if (Calculation.IsCalculating)
        {
            throw new InvalidOperationException("The workbook is being recalculated; a recalculation cannot start inside another.");
        }

        RecalculationOptions effective = options ?? new RecalculationOptions();
        return Calculation.Run(() => Recalculator.Recalculate(effective, CalculationTrigger.Recalculate, ct));
    }

    /// <summary>Appends a worksheet without checking its name; the editing API checks names (FR-CHM-277).</summary>
    internal Worksheet AppendWorksheet(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var worksheet = new Worksheet(this, _worksheets.Count, name);
        _worksheets.Add(worksheet);
        return worksheet;
    }

    /// <summary>Appends a defined name without checking it.</summary>
    internal void AppendDefinedName(DefinedName name)
    {
        ArgumentNullException.ThrowIfNull(name);
        _definedNames.Add(name);
    }
}
