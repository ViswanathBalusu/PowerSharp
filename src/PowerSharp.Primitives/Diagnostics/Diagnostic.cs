// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Collections.Immutable;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// One recoverable problem or noteworthy event: content repaired, dropped, approximated, clamped or not supported
/// (spec 05 section 3.1, FR-DIA-001). Fatal problems are exceptions, which carry a code of their own.
/// </summary>
/// <remarks>
/// <para>
/// A diagnostic is immutable and stays valid after its operation ends (FR-DIA-009). It holds no timestamp, random value
/// or machine-specific path other than the caller's own source path, so that diagnostic output is deterministic
/// (FR-DIA-008). <see cref="Message"/> is one English sentence from the message template of the code in the registry,
/// formatted with the invariant culture (FR-DIA-006); text that comes from the document is truncated to 64 characters
/// and escaped by <see cref="MessageText"/> before it reaches the message or an argument (FR-DIA-007).
/// </para>
/// <para>
/// Equality is by value for the scalar members and by reference for <see cref="Arguments"/>, which is an immutable array.
/// </para>
/// </remarks>
public sealed record Diagnostic
{
    /// <summary>Gets the registered code.</summary>
    public required DiagnosticCode Code { get; init; }

    /// <summary>Gets the severity, after any override of the reporter.</summary>
    public required DiagnosticSeverity Severity { get; init; }

    /// <summary>Gets the category.</summary>
    public required DiagnosticCategory Category { get; init; }

    /// <summary>Gets the English message, built from the registry template with invariant formatting.</summary>
    public required string Message { get; init; }

    /// <summary>Gets where the problem is, or <see langword="null"/> when no location is known.</summary>
    public DiagnosticLocation? Location { get; init; }

    /// <summary>Gets the template arguments as invariant strings, in template order; empty when the template has none.</summary>
    public ImmutableArray<KeyValuePair<string, string>> Arguments { get; init; } = ImmutableArray<KeyValuePair<string, string>>.Empty;

    /// <summary>Gets the canonical element reference (spec 38 section 4) when the element is known.</summary>
    public string? ElementRef { get; init; }

    /// <summary>Gets how many occurrences this diagnostic stands for: 1, or more for summaries and de-duplicated reports.</summary>
    public int Occurrences { get; init; } = 1;
}
