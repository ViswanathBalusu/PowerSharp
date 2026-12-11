// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Spreadsheet;

/// <summary>How the <c>General</c> number format shows numbers (spec 16 section 6.13.7, FR-CHM-366).</summary>
public enum GeneralFormatMode
{
    /// <summary>Chart labels and axes: at most 10 significant digits, with no width limit. This is the default.</summary>
    Chart = 0,

    /// <summary>A workbook cell of standard width: Excel's 11-character rule.</summary>
    Cell = 1,
}
