// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// The diagnostics of an operation grouped by code (FR-DIA-022, FR-DIA-048): one entry per code with its count and first
/// occurrence, and how many diagnostics a bounded sink could not keep.
/// </summary>
/// <param name="Entries">One entry per code, in ordinal order of the code.</param>
/// <param name="Dropped">The number of diagnostics that the sink received after it was full and did not keep; they are still counted in <paramref name="Entries"/>.</param>
/// <remarks>Equality is by reference for <paramref name="Entries"/>, like any record that holds a list.</remarks>
public sealed record DiagnosticSummary(IReadOnlyList<DiagnosticSummaryEntry> Entries, int Dropped)
{
    /// <summary>Gets a summary of an operation that reported nothing.</summary>
    public static DiagnosticSummary Empty { get; } = new([], 0);
}

/// <summary>One code in a <see cref="DiagnosticSummary"/>.</summary>
/// <param name="Code">The code.</param>
/// <param name="Severity">The highest severity that the code was reported with.</param>
/// <param name="Count">How many occurrences were reported: the sum of <see cref="Diagnostic.Occurrences"/>, capped at <see cref="int.MaxValue"/>.</param>
/// <param name="First">The first diagnostic with this code, in delivery order.</param>
public sealed record DiagnosticSummaryEntry(DiagnosticCode Code, DiagnosticSeverity Severity, int Count, Diagnostic First);
