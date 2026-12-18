// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Spreadsheet;

/// <summary>What an edit of one cell changed (spec 16 FR-CHM-276, FR-CHM-342).</summary>
[Flags]
internal enum WorkbookCellChange
{
    /// <summary>Nothing changed.</summary>
    None = 0,

    /// <summary>The value, or the cached value of a formula cell, changed.</summary>
    Value = 1,

    /// <summary>The formula was set, changed or removed.</summary>
    Formula = 2,

    /// <summary>The number format changed. Chart caches carry the format code of the cells they cover.</summary>
    NumberFormat = 4,
}

/// <summary>
/// What the workbook model tells the code around it when a workbook is edited through the editing API (spec 16 FR-CHM-276, FR-CHM-277,
/// FR-CHM-342, section 6.12.3). The stale-cache marking of the chart references (T16.23.03), the dependency graph of the formula engine and the
/// change tracker of the workbook writer register as listeners. References are rewritten by the workbook itself (<see cref="Formulas.ReferenceRewriter"/>)
/// before the listeners of a structural edit are told, and after the listeners of a rename are.
/// </summary>
/// <remarks>
/// <para>
/// A listener is called after the edit was made, on the thread of the caller, and it must not edit the workbook that called it. A cell edit that
/// changes nothing (the same value on a cell without a formula, the same number format) calls no listener. The data API of a chart edits the cells
/// through the same members and tells its own listener apart by being the caller.
/// </para>
/// </remarks>
internal interface IWorkbookChangeListener
{
    /// <summary>Called after the value, the formula or the number format of one cell was changed.</summary>
    /// <param name="worksheet">The worksheet of the cell.</param>
    /// <param name="row">The zero-based row of the cell.</param>
    /// <param name="column">The zero-based column of the cell.</param>
    /// <param name="change">What changed; not <see cref="WorkbookCellChange.None"/>.</param>
    void OnCellChanged(Worksheet worksheet, int row, int column, WorkbookCellChange change);

    /// <summary>Called after every cell of a worksheet was removed by <see cref="ChartWorkbook.Clear(int)"/>.</summary>
    /// <param name="worksheet">The worksheet, which is still in the workbook together with its tables.</param>
    void OnWorksheetCleared(Worksheet worksheet);

    /// <summary>Called after a worksheet was appended.</summary>
    /// <param name="worksheet">The new worksheet.</param>
    void OnWorksheetAdded(Worksheet worksheet);

    /// <summary>Called after a worksheet was renamed; references that name it are not rewritten yet when the listener runs.</summary>
    /// <param name="worksheet">The worksheet, which has its new name.</param>
    /// <param name="oldName">The name that it had.</param>
    void OnWorksheetRenamed(Worksheet worksheet, string oldName);

    /// <summary>
    /// Called after a defined name was added or removed. A rewrite of its formula by a structural edit or a rename (FR-CHM-277, FR-CHM-278) is told
    /// as the old name removed and the new one added.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="added"><see langword="true"/> when the name was added, <see langword="false"/> when it was removed.</param>
    void OnDefinedNameChanged(DefinedName name, bool added);

    /// <summary>
    /// Called after rows or columns of a worksheet were inserted or deleted (FR-CHM-278), when its cells, row and column properties and tables have
    /// moved and every reference was rewritten. The cells of the worksheet are not told one by one; the cells of other worksheets whose formulas
    /// changed are, through <see cref="OnCellChanged"/>. A listener that does not need the edit may leave this member out.
    /// </summary>
    /// <param name="worksheet">The worksheet.</param>
    /// <param name="edit">The edit.</param>
    void OnWorksheetStructureChanged(Worksheet worksheet, WorksheetStructureEdit edit)
    {
    }
}
