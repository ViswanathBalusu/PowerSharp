// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// A defined name of a workbook (spec 16 sections 6.11 and 5.13, <c>x:definedName</c>): a name for a reference, a constant or a formula. The record
/// does not check the name; the editing API of the workbook applies the name rules of spec 16 section 6.11.
/// </summary>
/// <param name="Name">The name. A built-in name keeps its <c>_xlnm.</c> prefix.</param>
/// <param name="Formula">What the name stands for, as formula text without the leading <c>=</c>.</param>
/// <param name="LocalSheetIndex">The zero-based index of the worksheet that the name is scoped to, or <see langword="null"/> for a workbook-scoped name.</param>
/// <param name="Hidden">Whether the name is hidden from the name lists of the spreadsheet application.</param>
public sealed record DefinedName(string Name, string Formula, int? LocalSheetIndex, bool Hidden)
{
    /// <summary>
    /// Gets a value that tells whether the name is a macro name, one that the file marks with <c>function</c> or <c>xlm</c> (spec 16 section 5.13):
    /// it is never evaluated, and a reference to it is unsupported (PS1610, FR-CHM-302). The reader sets it; the names that the editing API adds
    /// are not macro names.
    /// </summary>
    internal bool IsMacro { get; init; }

    /// <summary>Compares the name, the formula, the scope and the hidden flag; the macro flag is a property of the file, not of the name.</summary>
    /// <param name="other">The other name.</param>
    /// <returns><see langword="true"/> when the names are equal.</returns>
    public bool Equals(DefinedName? other)
    {
        return other is not null
            && string.Equals(Name, other.Name, StringComparison.Ordinal)
            && string.Equals(Formula, other.Formula, StringComparison.Ordinal)
            && LocalSheetIndex == other.LocalSheetIndex
            && Hidden == other.Hidden;
    }

    /// <summary>Gets a hash code that agrees with <see cref="Equals(DefinedName?)"/>.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        return HashCode.Combine(Name, Formula, LocalSheetIndex, Hidden);
    }
}
