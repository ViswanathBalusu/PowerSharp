// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Spreadsheet.Package;

/// <summary>
/// The count of cells that the worksheets of one workbook have loaded, checked against <see cref="ChartWorkbookOptions.MaxCells"/> (spec 16
/// FR-CHM-270, FR-CHM-901). The worksheet reader charges every cell it creates before it stores it, so a workbook that holds more cells than
/// the limit fails with <see cref="ResourceLimitExceededException"/> without allocating for the excess.
/// </summary>
/// <remarks>
/// A budget is for one workbook and one thread, like the workbook. Worksheets are parsed on first access, so the count grows as worksheets are
/// opened and never goes down.
/// </remarks>
internal sealed class WorkbookCellBudget
{
    /// <summary>The name of the limit in the exception and in PS0511.</summary>
    internal const string LimitName = "ChartWorkbookOptions.MaxCells";

    private readonly LimitId _id;
    private readonly OperationScope _scope;
    private long _count;

    /// <summary>Initializes a budget with the limit of the options.</summary>
    /// <param name="options">The workbook options, which give <see cref="ChartWorkbookOptions.MaxCells"/>.</param>
    /// <param name="scope">The operation, whose reporter receives PS0511.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal WorkbookCellBudget(ChartWorkbookOptions options, OperationScope scope)
        : this(new LimitId(LimitName), (options ?? throw new ArgumentNullException(nameof(options))).MaxCells, scope)
    {
    }

    /// <summary>Initializes a budget with a limit of its own, such as that of the workbook import.</summary>
    /// <param name="id">The name of the limit in the exception and in PS0511.</param>
    /// <param name="limit">The most cells.</param>
    /// <param name="scope">The operation, whose reporter receives PS0511.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    internal WorkbookCellBudget(LimitId id, long limit, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        Limit = limit;
        _id = id;
        _scope = scope;
    }

    /// <summary>Gets the most cells that the workbook may hold.</summary>
    internal long Limit { get; }

    /// <summary>Gets the number of cells charged so far.</summary>
    internal long Count => _count;

    /// <summary>Charges cells that are about to be stored.</summary>
    /// <param name="cells">The number of cells; not negative.</param>
    /// <param name="partName">The part that the cells are read from, for the location of the failure, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="cells"/> is negative.</exception>
    /// <exception cref="ResourceLimitExceededException">The total passes the limit (PS0511); nothing was stored for the excess.</exception>
    internal void Charge(long cells, string? partName = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(cells);
        long total = _count + cells;
        if (total > Limit)
        {
            _scope.Diagnostics.ThrowLimitExceeded(
                _id,
                Limit,
                total,
                partName is null ? null : new DiagnosticLocation(PartName: partName));
        }

        _count = total;
    }
}
