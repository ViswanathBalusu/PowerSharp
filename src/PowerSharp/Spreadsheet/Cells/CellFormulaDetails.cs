// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Spreadsheet;

/// <summary>The kind of formula of an <c>x:f</c> element (<c>x:f@t</c>, spec 16 section 5.13.5).</summary>
internal enum CellFormulaKind
{
    /// <summary>A formula that stands for itself (<c>normal</c>, the default).</summary>
    Normal = 0,

    /// <summary>A member of a shared group (<c>shared</c>): the anchor holds the text and the range, the other members hold nothing but the group.</summary>
    Shared = 1,

    /// <summary>A legacy array formula, or the anchor of a dynamic array when <see cref="CellFormulaDetails.IsDynamicArray"/> is set (<c>array</c>).</summary>
    Array = 2,

    /// <summary>A what-if data-table formula (<c>dataTable</c>), which is kept as a constant (FR-CHM-273).</summary>
    DataTable = 3,
}

/// <summary>A rectangle of the grid, zero-based and inclusive: the <c>x:f@ref</c> of a shared group, an array or a spill range.</summary>
/// <param name="FirstRow">The first row.</param>
/// <param name="FirstColumn">The first column.</param>
/// <param name="LastRow">The last row, not before <paramref name="FirstRow"/>.</param>
/// <param name="LastColumn">The last column, not before <paramref name="FirstColumn"/>.</param>
internal readonly record struct GridRange(int FirstRow, int FirstColumn, int LastRow, int LastColumn);

/// <summary>
/// What the workbook reader keeps of the <c>x:f</c> element of a cell beyond the formula text (spec 16 section 5.13.5, FR-CHM-273): the kind, the
/// group or range, the <c>ca</c> flag and the dynamic-array anchor, so that the evaluation and the writer can find them again. Formulas that are
/// plain and not <c>ca</c> have no details.
/// </summary>
internal sealed class CellFormulaDetails
{
    /// <summary>Gets the kind of the formula.</summary>
    internal CellFormulaKind Kind { get; init; }

    /// <summary>Gets <c>x:f@ca</c>: the formula is calculated on every recalculation.</summary>
    internal bool CalculateAlways { get; init; }

    /// <summary>Gets <c>x:f@si</c>, the shared group of a <see cref="CellFormulaKind.Shared"/> formula, or <see langword="null"/>.</summary>
    internal int? SharedIndex { get; init; }

    /// <summary>Gets <c>x:f@ref</c>: the range of a shared group (on its anchor), of an array formula or of a dynamic-array spill, or <see langword="null"/>.</summary>
    internal GridRange? Range { get; init; }

    /// <summary>Gets <c>c@cm</c>, the one-based index into <c>x:cellMetadata</c> of the cell, or <see langword="null"/> when the cell has none.</summary>
    internal int? MetadataIndex { get; init; }

    /// <summary>Gets a value that tells whether the cell is the anchor of a dynamic array: an array formula whose <c>cm</c> names dynamic-array metadata (SR-CHM-128).</summary>
    internal bool IsDynamicArray { get; init; }

    /// <summary>
    /// Gets a value that tells whether a normal formula was entered through <c>SetFormula</c> or <c>SetFormulaR1C1</c> and so is evaluated as a
    /// dynamic-array formula (spec 16 section 6.12.7): when its result has more than one cell the recalculation makes it a dynamic-array anchor that
    /// spills (T16.22.06); otherwise it stays a normal formula and is written as one.
    /// </summary>
    internal bool IsDynamicEntry { get; init; }

    /// <summary>Gets the details of a formula entered through the editing API, which has nothing else (<see cref="IsDynamicEntry"/>).</summary>
    internal static CellFormulaDetails DynamicEntry { get; } = new() { IsDynamicEntry = true };

    /// <summary>
    /// Gets the other attributes of the <c>x:f</c> element in the order they were written (<c>aca</c>, <c>dt2D</c>, <c>dtr</c>, <c>del1</c>,
    /// <c>del2</c>, <c>r1</c>, <c>r2</c> and <c>bx</c>), which are preserved and never interpreted, or an empty list.
    /// </summary>
    internal IReadOnlyList<KeyValuePair<string, string>> OtherAttributes { get; init; } = [];

    /// <summary>Gets a value that tells whether a shared formula is the anchor of its group, which holds the text and the range.</summary>
    internal bool IsSharedAnchor => Kind == CellFormulaKind.Shared && Range is not null;
}
