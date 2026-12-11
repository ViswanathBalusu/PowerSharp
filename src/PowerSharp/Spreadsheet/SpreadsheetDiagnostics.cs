// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// The diagnostic codes of the workbook model, the formula engine and the workbook reader and writer (spec 16 section 8.1, T16.19.01): the
/// descriptors that the code registry generates, gathered under the names that the spreadsheet code uses, and the registered code that each
/// <see cref="ChartWorkbookException"/> carries.
/// </summary>
/// <remarks>
/// <para>
/// The registry (<c>eng/diagnostics/registry.json</c>) is the source of truth; the descriptors are generated from it, so nothing here repeats a
/// code, a severity or a message. The registry messages have no placeholders: the cell, function or table a diagnostic is about goes in its
/// <see cref="DiagnosticLocation"/> or its arguments, as the raise site of each requirement states.
/// </para>
/// <para>
/// The registry has no code of its own for a malformed cell reference or a value that a cell cannot hold. Until PS1619 or PS1621 (reserved for
/// chapter 16) are registered for them, <see cref="InvalidCellReferenceException"/> and <see cref="UnsupportedCellValueException"/> carry PS1602
/// (an attribute value that is unparseable or out of range), which is the nearest registered code.
/// </para>
/// </remarks>
internal static class SpreadsheetDiagnostics
{
    private static readonly DiagnosticDescriptor[] s_descriptors =
    [
        DiagnosticDescriptors.UnsupportedFunction,
        DiagnosticDescriptors.CircularReference,
        DiagnosticDescriptors.InvalidNumberFormat,
        DiagnosticDescriptors.FormulaParseFailedOnLoad,
        DiagnosticDescriptors.TableRangeAdjusted,
        DiagnosticDescriptors.IterativeCalculationIgnored,
    ];

    /// <summary>Gets PS1610: recalculation met a function outside the supported set (FR-CHM-313). Reported once per function name and workbook.</summary>
    internal static DiagnosticDescriptor UnsupportedFunction => DiagnosticDescriptors.UnsupportedFunction;

    /// <summary>Gets PS1611: a cycle was found while <see cref="ChartWorkbookOptions.ThrowOnCircularReference"/> is <see langword="false"/> (FR-CHM-321). Reported once per cycle.</summary>
    internal static DiagnosticDescriptor CircularReference => DiagnosticDescriptors.CircularReference;

    /// <summary>Gets PS1614: a number-format code cannot be parsed, or its ID resolves to nothing (FR-CHM-274, FR-CHM-360). The cell formats as <c>General</c>.</summary>
    internal static DiagnosticDescriptor InvalidNumberFormat => DiagnosticDescriptors.InvalidNumberFormat;

    /// <summary>Gets PS1620: a workbook formula does not parse (FR-CHM-273). The cell keeps its cached value.</summary>
    internal static DiagnosticDescriptor FormulaParseFailedOnLoad => DiagnosticDescriptors.FormulaParseFailedOnLoad;

    /// <summary>Gets PS1622: a data edit resized a table part (FR-CHM-283). Carries the old and new ranges.</summary>
    internal static DiagnosticDescriptor TableRangeAdjusted => DiagnosticDescriptors.TableRangeAdjusted;

    /// <summary>Gets PS1623: the workbook requests iterative calculation, which is not performed (FR-CHM-271). Reported once per workbook.</summary>
    internal static DiagnosticDescriptor IterativeCalculationIgnored => DiagnosticDescriptors.IterativeCalculationIgnored;

    /// <summary>Gets the descriptors of the six codes of the workbook model in the order of their numbers.</summary>
    internal static IReadOnlyList<DiagnosticDescriptor> Descriptors => s_descriptors;

    /// <summary>Gets the code of <see cref="FormulaSyntaxException"/>: PS1620, the code of a formula that does not parse.</summary>
    internal static DiagnosticCode FormulaSyntaxCode => DiagnosticDescriptors.FormulaParseFailedOnLoad.Code;

    /// <summary>Gets the code of <see cref="FormulaCircularReferenceException"/>: PS1611, the code of a circular reference.</summary>
    internal static DiagnosticCode CircularReferenceCode => DiagnosticDescriptors.CircularReference.Code;

    /// <summary>Gets the code of <see cref="InvalidCellReferenceException"/> and <see cref="UnsupportedCellValueException"/>: PS1602, see the remarks of the type.</summary>
    internal static DiagnosticCode InvalidValueCode => DiagnosticDescriptors.InvalidChartValue.Code;
}
