// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Equations;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// The exception thrown when SVG path data cannot be read (<c>PSA0916</c>, spec 09 FR-SHP-165 and FR-SHP-306). It carries the character offset of
/// the problem, what the grammar expected there and what was found.
/// </summary>
/// <remarks>
/// <see cref="PowerSharpException.Code"/> is always <c>PSA0916</c>: for input that breaks the SVG path grammar, and for input over the limits of
/// FR-SHP-306 (longer than 1 MiB, or with more than 100,000 commands), which <see cref="IsLimitExceeded"/> tells apart. Offsets count UTF-16 code
/// units from 0, as <see cref="string"/> indexes do; <see cref="PowerSharpException.Location"/> holds the same place as a one-based line and column.
/// Text quoted from the data is truncated and escaped.
/// Thrown when SVG path data cannot become the <c>a:pathLst</c> of an <c>a:custGeom</c> (ECMA-376 Part 1, section 20.1.9).
/// </remarks>
public sealed class SvgPathException : PowerSharpException
{
    private static readonly DiagnosticCode s_code = DiagnosticCode.Parse("PSA0916", CultureInfo.InvariantCulture);

    private SvgPathException(int offset, string expected, string found, bool isLimitExceeded, string message, DiagnosticLocation location)
        : base(s_code, message, location)
    {
        Offset = offset;
        Expected = expected;
        Found = found;
        IsLimitExceeded = isLimitExceeded;
    }

    /// <summary>Gets the zero-based UTF-16 offset of the problem in the path data; for input over a limit, the first offset beyond it.</summary>
    public int Offset { get; }

    /// <summary>Gets what the grammar expects at <see cref="Offset"/>, for example <c>a number</c>; empty for input over a limit.</summary>
    public string Expected { get; }

    /// <summary>Gets what was found at <see cref="Offset"/>, for example <c>'x'</c> or <c>end of data</c>; empty for input over a limit.</summary>
    public string Found { get; }

    /// <summary>Gets whether the data is over a limit of FR-SHP-306 (longer than 1 MiB, or more than 100,000 commands) and not a grammar error.</summary>
    public bool IsLimitExceeded { get; }

    /// <summary>
    /// Reports the diagnostic of an SVG path failure and throws the matching <see cref="SvgPathException"/> (FR-DIA-112). This is the only place
    /// that creates the exception.
    /// </summary>
    /// <param name="reporter">The reporter of the operation, or <see langword="null"/> when the caller has none; the failure then goes nowhere but the exception.</param>
    /// <param name="data">The whole path data, from which the line and column are computed.</param>
    /// <param name="error">The error to report.</param>
    /// <exception cref="SvgPathException">Always.</exception>
    [DoesNotReturn]
    internal static void Throw(DiagnosticsReporter? reporter, string data, SvgPathError error)
    {
        DiagnosticLocation location = MathParseException.LocationOf(data, error.Offset);
        string message = error.IsLimitExceeded
            ? string.Create(CultureInfo.InvariantCulture, $"SVG path data error at offset {error.Offset}: {error.Reason}.")
            : string.Create(
                CultureInfo.InvariantCulture,
                $"SVG path data error at offset {error.Offset} (line {location.Line}, column {location.Column}): expected {error.Expected} but found {error.Found}.");
        var exception = new SvgPathException(error.Offset, error.Expected, error.Found, error.IsLimitExceeded, message, location);
        var diagnostic = new Diagnostic
        {
            Code = s_code,
            Severity = DiagnosticSeverity.Error,
            Category = error.IsLimitExceeded ? DiagnosticCategory.Limits : DiagnosticCategory.UnexpectedContent,
            Message = exception.Message,
            Location = location,
        };
        (reporter ?? new DiagnosticsReporter(DiagnosticsSinks.Null)).ReportAndThrow(diagnostic, exception);
    }
}

/// <summary>An error found by <see cref="SvgPathParser"/>, before it is turned into an <see cref="SvgPathException"/>.</summary>
/// <param name="Offset">The zero-based UTF-16 offset of the problem.</param>
/// <param name="Expected">What the grammar expects there; empty for a limit.</param>
/// <param name="Found">What was found there, already sanitized; empty for a limit.</param>
/// <param name="IsLimitExceeded">Whether the data is over a limit of FR-SHP-306.</param>
/// <param name="Reason">For a limit, the reason as a sentence without a final period; <see langword="null"/> otherwise.</param>
internal readonly record struct SvgPathError(int Offset, string Expected, string Found, bool IsLimitExceeded = false, string? Reason = null);
