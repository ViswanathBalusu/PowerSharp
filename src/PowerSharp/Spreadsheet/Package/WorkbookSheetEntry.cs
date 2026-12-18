// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Packaging.Opc;

namespace PowerSharp.Spreadsheet.Package;

/// <summary>What a sheet of <c>x:sheets</c> is, by the relationship type that names its part (spec 16 section 5.13.1).</summary>
internal enum WorkbookSheetKind
{
    /// <summary>A worksheet, which is in <see cref="ChartWorkbook.Worksheets"/>.</summary>
    Worksheet = 0,

    /// <summary>A chart sheet. It is preserved as a part and is not in <see cref="ChartWorkbook.Worksheets"/>.</summary>
    ChartSheet = 1,

    /// <summary>A dialog sheet. It is preserved as a part and is not in <see cref="ChartWorkbook.Worksheets"/>.</summary>
    DialogSheet = 2,

    /// <summary>A macro sheet (<c>xlMacrosheet</c> or <c>xlIntlMacrosheet</c>). It is preserved as a part and is not in <see cref="ChartWorkbook.Worksheets"/>.</summary>
    MacroSheet = 3,

    /// <summary>A sheet whose relationship is missing, is external or has a type that is not a sheet type. It is preserved as it is and is not in <see cref="ChartWorkbook.Worksheets"/>.</summary>
    Unknown = 4,
}

/// <summary>The visibility of a sheet (<c>x:sheet@state</c>, spec 16 section 5.13.2).</summary>
internal enum WorkbookSheetState
{
    /// <summary>The default: the sheet shows as a tab.</summary>
    Visible = 0,

    /// <summary>The sheet is hidden and the user can show it again.</summary>
    Hidden = 1,

    /// <summary>The sheet is hidden and only code can show it again.</summary>
    VeryHidden = 2,
}

/// <summary>
/// One <c>x:sheet</c> of the workbook part in document order, with what the later parts of the reader and the writer need to find its part
/// again (spec 16 FR-CHM-271). Every sheet has an entry, chart sheets and the like included, because <c>localSheetId</c> and the writer count
/// them all.
/// </summary>
/// <param name="Name">The name of the sheet as written; empty when the attribute is missing.</param>
/// <param name="SheetId">The <c>sheetId</c> as written, or <see langword="null"/> when the attribute is missing.</param>
/// <param name="State">The visibility; <see cref="WorkbookSheetState.Visible"/> when the attribute is missing or has no known value.</param>
/// <param name="Kind">What the sheet is.</param>
/// <param name="RelationshipId">The <c>r:id</c> as written, or <see langword="null"/> when the attribute is missing.</param>
/// <param name="Part">The part that the relationship names, or <see langword="null"/> when there is no internal relationship; the part does not have to exist.</param>
/// <param name="WorksheetIndex">The zero-based index in <see cref="ChartWorkbook.Worksheets"/> of a <see cref="WorkbookSheetKind.Worksheet"/>, otherwise -1.</param>
internal sealed record WorkbookSheetEntry(
    string Name,
    string? SheetId,
    WorkbookSheetState State,
    WorkbookSheetKind Kind,
    string? RelationshipId,
    PartName? Part,
    int WorksheetIndex);
