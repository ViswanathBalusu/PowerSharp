// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Tables;

/// <summary>
/// The seven flags of a table (the attributes of <c>a:tblPr</c>, <c>CT_TableProperties</c> of ECMA-376 Part 1 §21.1.3.15; spec 13
/// section 3.3, FR-TBL-002, IR-TBL-003). The first six say which regions of the table style apply; the last one mirrors the columns.
/// </summary>
/// <remarks>
/// An immutable value: change one flag with <c>table.Options = table.Options with { FirstRow = true }</c>. The default value has every
/// flag off, which is what a table without the attributes declares.
/// </remarks>
/// <param name="FirstRow">The first row is a header row and takes the first-row format of the style (<c>firstRow</c>).</param>
/// <param name="FirstColumn">The first column takes the first-column format of the style (<c>firstCol</c>).</param>
/// <param name="LastRow">The last row is a total row and takes the last-row format of the style (<c>lastRow</c>).</param>
/// <param name="LastColumn">The last column takes the last-column format of the style (<c>lastCol</c>).</param>
/// <param name="BandedRows">Odd and even rows take the two row-band formats of the style (<c>bandRow</c>).</param>
/// <param name="BandedColumns">Odd and even columns take the two column-band formats of the style (<c>bandCol</c>).</param>
/// <param name="RightToLeft">
/// Column 0 is drawn at the right edge (<c>rtl</c>). It reverses the visual order only; indexes stay in the logical order (spec 13 section 3.2).
/// </param>
public readonly record struct TableOptions(
    bool FirstRow,
    bool FirstColumn,
    bool LastRow,
    bool LastColumn,
    bool BandedRows,
    bool BandedColumns,
    bool RightToLeft);
