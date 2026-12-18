// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Spreadsheet.Package;

namespace PowerSharp.Spreadsheet;

public sealed partial class ChartWorkbook
{
    /// <summary>
    /// Gets what a workbook that was read from a package keeps of it (the package, the sheet list, the format and the cell budget), or
    /// <see langword="null"/> for a workbook that was made in memory. It is set by <see cref="WorkbookPackageReader"/> (spec 16 FR-CHM-270).
    /// </summary>
    internal WorkbookPackageSource? Source { get; set; }
}
