// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet.Package;

namespace PowerSharp.Spreadsheet;

public sealed partial class ChartWorkbook
{
    private static readonly DiagnosticsReporter s_silentDiagnostics = new(DiagnosticsSinks.Null);

    /// <summary>
    /// Gets what a workbook that was read from a package keeps of it (the package, the sheet list, the format and the cell budget), or
    /// <see langword="null"/> for a workbook that was made in memory. It is set by <see cref="WorkbookPackageReader"/> (spec 16 FR-CHM-270).
    /// </summary>
    internal WorkbookPackageSource? Source { get; set; }

    /// <summary>
    /// Gets the <c>x:colors/x:indexedColors</c> of the workbook from index 0, which <see cref="NumberFormatColor.GetRgb"/> uses in place of the
    /// default table for the colors of number formats (FR-CHM-274, FR-CHM-371), or <see langword="null"/> when the workbook has none or was made
    /// in memory. The styles part is read on first use.
    /// </summary>
    internal IReadOnlyList<Rgb24>? IndexedColors => Source?.Styles.IndexedColors;

    /// <summary>
    /// Gets the reporter that the formula engine reports to (PS1610, PS1611 and PS1620): the diagnostics of the operation that read the workbook
    /// while its scope is open, or a reporter without a sink for a workbook that was made in memory (spec 16 FR-CHM-323: a problem in a loaded file is
    /// a diagnostic).
    /// </summary>
    internal DiagnosticsReporter Diagnostics => Source?.Scope.Diagnostics ?? s_silentDiagnostics;
}
