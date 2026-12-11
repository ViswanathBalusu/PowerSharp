// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Binding.Expressions;

/// <summary>
/// The exception thrown when a formatting filter cannot run (FR-ENH-046, T40.06.03): the filter is unknown, an
/// argument has the wrong count, type or range, or the value it receives cannot be formatted by it. It carries the
/// zero-based UTF-16 offset of the offending token in the parsed template.
/// </summary>
/// <remarks>
/// The offset is the position of the filter name for an unknown filter, a wrong argument count and an input that the
/// filter cannot format, and the position of the argument for a wrong argument type or value. A path that has no
/// value is not an error here; the binder maps it to <c>BindOptions.Unresolved</c> (FR-ENH-050).
/// </remarks>
internal sealed class BindingFilterException : PowerSharpException
{
    // Placeholder: the registry has no code for binding template errors yet. PSA4003 (unresolved binding path) is the nearest registered
    // chapter 40 operation error; replace it when a dedicated code is registered.
    private static readonly DiagnosticCode s_code = DiagnosticCode.Parse("PSA4003", CultureInfo.InvariantCulture);

    /// <summary>Initializes a new instance.</summary>
    /// <param name="offset">The zero-based offset in the parsed text of the offending token.</param>
    /// <param name="filterName">The name of the filter, or an empty string when the error is not about one filter.</param>
    /// <param name="reason">What is wrong.</param>
    public BindingFilterException(int offset, string filterName, string reason)
        : base(s_code, BuildMessage(offset, filterName, reason))
    {
        Offset = offset;
        FilterName = filterName;
        Reason = reason;
    }

    /// <summary>Gets the zero-based offset of the offending token in the parsed template.</summary>
    public int Offset { get; }

    /// <summary>Gets the name of the filter the error is about, or an empty string.</summary>
    public string FilterName { get; }

    /// <summary>Gets what is wrong, without position or filter name.</summary>
    public string Reason { get; }

    private static string BuildMessage(int offset, string filterName, string reason)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentNullException.ThrowIfNull(filterName);
        ArgumentException.ThrowIfNullOrEmpty(reason);
        if (filterName.Length == 0)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Binding error at offset {offset}: {reason}.");
        }

        return string.Create(CultureInfo.InvariantCulture, $"Binding error at offset {offset} in filter '{filterName}': {reason}.");
    }
}
