// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Primitives.Colors;
using PowerSharp.Spreadsheet.Package;

namespace PowerSharp.Spreadsheet;

public sealed partial class ChartWorkbook
{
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
}
