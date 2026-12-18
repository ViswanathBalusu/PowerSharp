// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// Options of one <see cref="ChartWorkbook.Recalculate"/> call (spec 16 section 6.12, FR-CHM-320, FR-CHM-324, FR-CHM-325). A <see langword="null"/>
/// value of a nullable option takes the value of the workbook's <see cref="ChartWorkbookOptions"/>.
/// </summary>
/// <remarks>
/// The record is immutable; change a copy with a <c>with</c> expression. The defaults recalculate incrementally (the dirty formulas, their dependants and
/// the formula cells without a cached value), keep the cached values of volatile cells, follow the workbook's circular-reference policy and report
/// no progress.
/// </remarks>
public sealed record RecalculationOptions
{
    /// <summary>
    /// Gets whether every formula cell is evaluated. The default, <see langword="false"/>, evaluates only the dirty formulas and their dependants,
    /// with the formula cells that have no cached value (spec 16 section 6.12.4, step 1). Both give the same values.
    /// </summary>
    public bool Full { get; init; }

    /// <summary>
    /// Gets whether the volatile cells (<c>TODAY</c>, <c>NOW</c>, <c>RAND</c>, <c>RANDBETWEEN</c> and every cell that depends on one) are evaluated, or
    /// <see langword="null"/> (the default) to follow <see cref="ChartWorkbookOptions.RecalculateVolatileFunctions"/>. Volatile cells that are not
    /// evaluated keep their cached values, so that by default no clock is read (FR-CHM-324).
    /// </summary>
    public bool? IncludeVolatile { get; init; }

    /// <summary>
    /// Gets whether a circular reference throws <see cref="FormulaCircularReferenceException"/> before anything is evaluated, or
    /// <see langword="null"/> (the default) to follow <see cref="ChartWorkbookOptions.ThrowOnCircularReference"/> (FR-CHM-321).
    /// </summary>
    public bool? ThrowOnCircularReference { get; init; }

    /// <summary>Gets the seed of the counter-based generator of <c>RAND</c> and <c>RANDBETWEEN</c> (spec 16 section 6.12.6). The default is 0.</summary>
    public ulong RandomSeed { get; init; }

    /// <summary>
    /// Gets the clock that <c>TODAY</c> and <c>NOW</c> read through <see cref="TimeProvider.GetLocalNow"/>, or <see langword="null"/> (the default)
    /// for the <see cref="TimeProvider"/> of the load or create options (spec 16 section 6.12.6).
    /// </summary>
    public TimeProvider? Time { get; init; }

    /// <summary>
    /// Gets the receiver of progress reports, or <see langword="null"/> (the default) for none. The recalculation reports in
    /// <see cref="ProgressUnit.Items"/> (one item per formula cell to evaluate) at the start, every 1,024 evaluations and at the end (FR-CHM-325).
    /// </summary>
    public IProgress<ProgressInfo>? Progress { get; init; }
}
