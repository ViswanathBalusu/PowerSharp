// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// Why a cell has its value (spec 16 section 6.12.9, FR-CHM-327): the evaluation of its formula on a snapshot of the committed values, step by step,
/// as <see cref="Cell.Explain"/> returns it. Agents and lint use it to explain the value of a chart point. Nothing in the workbook changes, and the
/// trace is the same for the same workbook and options.
/// </summary>
/// <param name="Cell">The cell as a worksheet-qualified A1 reference without <c>$</c>, such as <c>Sheet1!B2</c>.</param>
/// <param name="Value">
/// The value the evaluation gives the cell: what a recalculation would commit, the cached value when an unsupported function or unparsed text keeps
/// it, and for a dynamic-array anchor the first element of its result, or <c>#SPILL!</c> when the spill would be blocked.
/// </param>
/// <param name="Root">The step of the whole formula, or of the value of a cell without a formula.</param>
/// <param name="Truncated">
/// <see langword="true"/> when steps were left out: past <see cref="EvaluationTraceOptions.MaxSteps"/> steps, deeper than
/// <see cref="EvaluationTraceOptions.MaxDepth"/> levels, or range values past <see cref="EvaluationTraceOptions.MaxRangeValues"/>.
/// </param>
public sealed record EvaluationTrace(string Cell, CellValue Value, EvaluationStep Root, bool Truncated);

/// <summary>The bounds of an <see cref="EvaluationTrace"/> (spec 16 section 6.12.9).</summary>
/// <param name="MaxSteps">The most steps the trace holds, at least 1; 200 by default.</param>
/// <param name="MaxDepth">The most levels of steps, the root being level 1, at least 1; 32 by default.</param>
/// <param name="MaxRangeValues">The most cell values a range step lists, at least 0; 10 by default.</param>
public sealed record EvaluationTraceOptions(int MaxSteps = 200, int MaxDepth = 32, int MaxRangeValues = 10);

/// <summary>One node of the syntax tree of a formula as it was evaluated (spec 16 section 6.12.9).</summary>
/// <param name="Expression">The text of the node as the formula writes it, such as <c>SUM(B2:B5)</c> or <c>B2:B5</c>.</param>
/// <param name="Value">
/// The value of the node: for a reference to one cell the cell's value, for a reference to more cells the empty value (its <paramref name="Children"/>
/// list the first cells), and for an array its first element.
/// </param>
/// <param name="Reference">
/// What a reference, a name or a spill reference read, as worksheet-qualified A1 references without <c>$</c> (several areas are separated by
/// commas); <see langword="null"/> for other nodes.
/// </param>
/// <param name="Function">The name of the function a call evaluates, in upper case and without a future-function prefix; <see langword="null"/> for other nodes.</param>
/// <param name="Kind">What the node is, or where its value came from.</param>
/// <param name="Children">The steps of the operands and arguments that were evaluated, in evaluation order, or the first cell values of a range.</param>
public sealed record EvaluationStep(
    string Expression,
    CellValue Value,
    string? Reference,
    string? Function,
    EvaluationStepKind Kind,
    IReadOnlyList<EvaluationStep> Children);

/// <summary>What an <see cref="EvaluationStep"/> is, or where its value came from (spec 16 section 6.12.9).</summary>
public enum EvaluationStepKind
{
    /// <summary>A number, text, Boolean, array constant or missing argument, or the value of a cell without a formula.</summary>
    Constant = 0,

    /// <summary>A reference to one cell, whose value was read.</summary>
    Reference = 1,

    /// <summary>A reference to more than one cell: a range, whole rows or columns, a structured reference.</summary>
    Range = 2,

    /// <summary>A defined name, or a name that <c>LET</c> binds.</summary>
    Name = 3,

    /// <summary>A prefix, postfix or binary operator.</summary>
    Operator = 4,

    /// <summary>A function call.</summary>
    Function = 5,

    /// <summary>
    /// Where the cell's cached value was kept (FR-CHM-313): the call of an unsupported function, unparsed formula text, or a volatile formula whose
    /// cached value a recalculation keeps.
    /// </summary>
    CachedValueKept = 6,

    /// <summary>Where an error was first produced: the step's value is an error that none of its operands had.</summary>
    ErrorOrigin = 7,

    /// <summary>Where a value came from a spill range: a spill reference <c>A1#</c>, or a cell that a dynamic array spilled into.</summary>
    Spill = 8,
}
