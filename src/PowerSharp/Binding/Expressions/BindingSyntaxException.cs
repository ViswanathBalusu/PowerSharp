// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Binding.Expressions;

/// <summary>
/// The exception thrown when a binding template cannot be parsed (FR-ENH-047, T40.06.01). It carries the
/// zero-based UTF-16 offset of the problem, the token that was expected and a description of what was found.
/// </summary>
/// <remarks>
/// The parser never throws another exception type for malformed input, except <see cref="ResourceLimitExceededException"/>
/// for blocks nested deeper than the configured limit (FR-ENH-400).
/// </remarks>
internal sealed class BindingSyntaxException : PowerSharpException
{
    // Placeholder: the registry has no code for binding template errors yet. PSA4003 (unresolved binding path) is the nearest registered
    // chapter 40 operation error; replace it when a dedicated code is registered.
    private static readonly DiagnosticCode s_code = DiagnosticCode.Parse("PSA4003", CultureInfo.InvariantCulture);

    /// <summary>Initializes a new instance.</summary>
    /// <param name="offset">The zero-based offset in the parsed text where the problem was detected.</param>
    /// <param name="expected">What the grammar expects at <paramref name="offset"/>.</param>
    /// <param name="found">What was found there instead.</param>
    /// <param name="relatedOffset">The offset of the construct the problem relates to (for example the open tag of an unclosed block), or <see langword="null"/>.</param>
    public BindingSyntaxException(int offset, string expected, string found, int? relatedOffset = null)
        : base(s_code, BuildMessage(offset, expected, found, relatedOffset))
    {
        Offset = offset;
        Expected = expected;
        Found = found;
        RelatedOffset = relatedOffset;
    }

    /// <summary>Gets the zero-based offset where the problem was detected.</summary>
    public int Offset { get; }

    /// <summary>Gets the token or construct the grammar expects at <see cref="Offset"/>.</summary>
    public string Expected { get; }

    /// <summary>Gets a description of what was found at <see cref="Offset"/>.</summary>
    public string Found { get; }

    /// <summary>Gets the offset of a related construct (such as the open tag of an unclosed block), or <see langword="null"/>.</summary>
    public int? RelatedOffset { get; }

    private static string BuildMessage(int offset, string expected, string found, int? relatedOffset)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentException.ThrowIfNullOrEmpty(expected);
        ArgumentException.ThrowIfNullOrEmpty(found);
        if (relatedOffset is { } related)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Binding syntax error at offset {offset}: expected {expected} but found {found} (related to offset {related}).");
        }

        return string.Create(CultureInfo.InvariantCulture, $"Binding syntax error at offset {offset}: expected {expected} but found {found}.");
    }
}
