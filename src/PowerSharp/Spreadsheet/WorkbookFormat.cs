// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Spreadsheet;

/// <summary>
/// The format of a workbook behind a chart or of a standalone workbook (spec 16 section 3.15, FR-CHM-270). Only the OOXML formats Xlsx, Xlsm,
/// Xltx and Xltm can be read as a <see cref="ChartWorkbook"/>; Xlsb and legacy BIFF are recognized and left alone (the data of such a chart is
/// recovered from its caches, spec 16 section 6.9).
/// </summary>
public enum WorkbookFormat
{
    /// <summary>A SpreadsheetML workbook (<c>spreadsheetml.sheet.main+xml</c>).</summary>
    Xlsx = 0,

    /// <summary>A macro-enabled SpreadsheetML workbook (<c>ms-excel.sheet.macroEnabled.main+xml</c>). The VBA project is preserved, never run.</summary>
    Xlsm = 1,

    /// <summary>A SpreadsheetML template (<c>spreadsheetml.template.main+xml</c>).</summary>
    Xltx = 2,

    /// <summary>A macro-enabled SpreadsheetML template (<c>ms-excel.template.macroEnabled.main+xml</c>).</summary>
    Xltm = 3,

    /// <summary>A binary workbook (<c>workbook.bin</c>). It is recognized and not read.</summary>
    Xlsb = 4,

    /// <summary>A compound file with a <c>Workbook</c> or <c>Book</c> stream (BIFF8 or earlier). It is recognized and not read.</summary>
    LegacyBiff = 5,

    /// <summary>The input is not a workbook that PowerSharp recognizes, or it is damaged or encrypted.</summary>
    Unknown = 6,
}
