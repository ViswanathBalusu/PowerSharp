// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;

namespace PowerSharp.Import.Pdf.Conversion.Tables;

/// <summary>
/// Limits the comparisons of the table detection on one page. A page of a report takes some thousands; damaged and hostile files can have any number of rules that
/// cross each other. When the budget is used up the page has no tables, and its rules and texts stay shapes.
/// </summary>
/// <param name="guard">Receives PS3119, and checks for cancellation.</param>
/// <param name="total">The number of comparisons.</param>
internal sealed class WorkBudget(LimitGuard guard, long total = WorkBudget.DefaultTotal)
{
    /// <summary>The number of comparisons of a page.</summary>
    public const long DefaultTotal = 10_000_000;

    private long _left = total;

    /// <summary>Gets a value that tells whether nothing is left.</summary>
    public bool IsExhausted => _left < 0;

    /// <summary>Takes from the budget.</summary>
    /// <param name="count">The number of comparisons.</param>
    /// <returns><see langword="false"/> when they are too many.</returns>
    public bool Take(long count)
    {
        if (_left < 0)
        {
            return false;
        }

        guard.Tick();
        _left -= count;
        if (_left < 0)
        {
            ReportLimit();
        }

        return _left >= 0;
    }

    /// <summary>Reports that something was too large for a table.</summary>
    public void ReportLimit()
    {
        guard.Aggregator?.Report(DiagnosticDescriptors.PdfLimitReached);
    }
}
