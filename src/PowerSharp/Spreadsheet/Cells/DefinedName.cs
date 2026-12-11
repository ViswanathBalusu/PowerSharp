// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Spreadsheet;

/// <summary>
/// A defined name of a workbook (spec 16 sections 6.11 and 5.13, <c>x:definedName</c>): a name for a reference, a constant or a formula. The record
/// does not check the name; the editing API of the workbook applies the name rules of spec 16 section 6.11.
/// </summary>
/// <param name="Name">The name. A built-in name keeps its <c>_xlnm.</c> prefix.</param>
/// <param name="Formula">What the name stands for, as formula text without the leading <c>=</c>.</param>
/// <param name="LocalSheetIndex">The zero-based index of the worksheet that the name is scoped to, or <see langword="null"/> for a workbook-scoped name.</param>
/// <param name="Hidden">Whether the name is hidden from the name lists of the spreadsheet application.</param>
public sealed record DefinedName(string Name, string Formula, int? LocalSheetIndex, bool Hidden);
