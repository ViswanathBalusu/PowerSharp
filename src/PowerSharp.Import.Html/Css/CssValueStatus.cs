// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats;
using PowerSharp.Import.Html.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Import.Html;

/// <summary>The outcome of reading one CSS value with <see cref="CssLengths"/>, <see cref="CssColors"/> or <see cref="FontSizes"/>.</summary>
internal enum CssValueStatus
{
    /// <summary>The value is valid and supported; the result of the call is set.</summary>
    Valid = 0,

    /// <summary>The value is not valid for the property (FR-IMP-353): its declaration is dropped and <c>PS3132</c> reported once per property name.</summary>
    Invalid = 1,

    /// <summary>
    /// The value is valid CSS that the importer does not support (a math function, a unit that needs layout, a viewport unit when the size of the target is not
    /// known): its declaration is dropped and <c>PS3131</c> reported once per property name.
    /// </summary>
    Unsupported = 2,
}

/// <summary>
/// Reports the outcome of a value parser as the diagnostics of FR-IMP-353: <c>PS3132</c> for an invalid value and <c>PS3131</c> for a value form that is
/// not supported, each once per property name. The value parsers themselves report nothing, because only the caller knows the property and whether a keyword such as
/// <c>inherit</c> was meant for the cascade.
/// </summary>
/// <remarks>The reporter remembers at most <see cref="DeclarationParser.MaxRememberedNames"/> names of each kind and is not thread-safe: one reporter serves one import.</remarks>
internal sealed class CssValueDiagnostics
{
    private readonly ImportDiagnosticAggregator? _diagnostics;
    private readonly HashSet<string> _invalidReported = new(StringComparer.Ordinal);
    private readonly HashSet<string> _unsupportedReported = new(StringComparer.Ordinal);

    /// <summary>Initializes a reporter.</summary>
    /// <param name="diagnostics">The aggregator of the import that receives the diagnostics, or <see langword="null"/> to report nothing.</param>
    public CssValueDiagnostics(ImportDiagnosticAggregator? diagnostics)
    {
        _diagnostics = diagnostics;
    }

    /// <summary>Reports a status.</summary>
    /// <param name="property">The lowercase name of the property whose value was read.</param>
    /// <param name="status">The status that a value parser returned.</param>
    /// <returns><see langword="true"/> when the status is <see cref="CssValueStatus.Valid"/>, so a caller can write <c>if (reporter.Report(name, status))</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="property"/> is <see langword="null"/>.</exception>
    public bool Report(string property, CssValueStatus status)
    {
        ArgumentNullException.ThrowIfNull(property);
        if (status == CssValueStatus.Valid)
        {
            return true;
        }

        bool invalid = status == CssValueStatus.Invalid;
        string name = MessageText.Sanitize(property);
        HashSet<string> remembered = invalid ? _invalidReported : _unsupportedReported;
        if (remembered.Count < DeclarationParser.MaxRememberedNames && remembered.Add(name))
        {
            _diagnostics?.Report(
                invalid ? DiagnosticDescriptors.HtmlCssValueInvalid : DiagnosticDescriptors.HtmlCssIgnored,
                [new KeyValuePair<string, string>("property", name)]);
        }

        return false;
    }
}
