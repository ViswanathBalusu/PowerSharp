// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Equations;

/// <summary>
/// The exception thrown when LaTeX math input cannot be read (spec 19 sections 3.5 and 6.3, FR-MTH-110, FR-MTH-112, FR-MTH-231). It carries
/// where in the input the problem is, what was found there, what the grammar expected and, for an unknown command, similar supported commands.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="PowerSharpException.Code"/> is the operation error code of spec 19 section 12.3: PSA1901 for a syntax error, PSA1902 for an
/// unsupported command or environment and for a macro definition (<c>\def</c>, <c>\newcommand</c>, <c>\renewcommand</c>, <c>\let</c> and
/// their relatives, which are always refused), and PSA1906 for input that exceeds a limit of spec 19 section 8.2 (<c>Math.MaxNestingDepth</c>
/// or <c>Math.MaxLatexLength</c>).
/// </para>
/// <para>
/// Positions count UTF-16 code units from 0, as <see cref="string"/> indexes do. <see cref="PowerSharpException.Location"/> holds the same
/// place as a one-based line and column, where a line ends at a line feed, a carriage return or a carriage return followed by a line feed.
/// Text quoted from the input in <see cref="Found"/> and in the message is truncated and escaped (<see cref="MessageText.Sanitize(string?)"/>).
/// </para>
/// </remarks>
public sealed class MathParseException : PowerSharpException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="code">The operation error code: PSA1901, PSA1902 or PSA1906.</param>
    /// <param name="position">The zero-based UTF-16 offset of the problem in the input.</param>
    /// <param name="length">The number of UTF-16 code units of the token or construct at fault; 0 at the end of the input.</param>
    /// <param name="found">What was found at <paramref name="position"/>, already sanitized.</param>
    /// <param name="expected">What the grammar expects at <paramref name="position"/>, or <see langword="null"/> when nothing else would do.</param>
    /// <param name="reason">Why the input is refused, as one sentence without a final period, or <see langword="null"/> for a plain mismatch.</param>
    /// <param name="suggestions">Up to three similar supported commands, with their backslash, or <see langword="null"/> for none.</param>
    /// <param name="location">The line and column of <paramref name="position"/>.</param>
    /// <param name="format">The name of the input format in the message.</param>
    internal MathParseException(
        DiagnosticCode code,
        int position,
        int length,
        string found,
        string? expected,
        string? reason,
        IReadOnlyList<string>? suggestions,
        DiagnosticLocation location,
        string format = "LaTeX")
        : base(code, BuildMessage(format, position, location, found, expected, reason, suggestions), location)
    {
        Position = position;
        Length = length;
        Found = found;
        Expected = expected;
        Suggestions = suggestions is { Count: > 0 } ? new ReadOnlyCollection<string>([.. suggestions]) : ReadOnlyCollection<string>.Empty;
    }

    /// <summary>Gets the zero-based UTF-16 offset of the problem in the input.</summary>
    public int Position { get; }

    /// <summary>Gets the number of UTF-16 code units of the token or construct at fault; 0 when the input ended too early.</summary>
    public int Length { get; }

    /// <summary>Gets a description of what was found at <see cref="Position"/>, for example <c>'}'</c>, <c>\frak</c> or <c>end of input</c>.</summary>
    public string Found { get; }

    /// <summary>Gets what the grammar expects at <see cref="Position"/>, for example <c>'}'</c>, or <see langword="null"/> when the input is refused outright.</summary>
    public string? Expected { get; }

    /// <summary>Gets up to three supported commands similar to an unknown one, each with its backslash; empty when there are none.</summary>
    public IReadOnlyList<string> Suggestions { get; }

    /// <summary>
    /// Reports the diagnostic of a LaTeX parse failure and throws the matching <see cref="MathParseException"/> (FR-DIA-112). This is the only
    /// place that creates the exception.
    /// </summary>
    /// <param name="reporter">The reporter of the operation, or <see langword="null"/> when the caller has none; the failure then goes nowhere but the exception.</param>
    /// <param name="code">The operation error code.</param>
    /// <param name="input">The whole input, from which the line and column are computed.</param>
    /// <param name="position">The zero-based UTF-16 offset of the problem.</param>
    /// <param name="length">The length of the construct at fault.</param>
    /// <param name="found">What was found, already sanitized.</param>
    /// <param name="expected">What was expected, or <see langword="null"/>.</param>
    /// <param name="reason">Why the input is refused, or <see langword="null"/>.</param>
    /// <param name="suggestions">Similar supported commands, or <see langword="null"/>.</param>
    /// <exception cref="MathParseException">Always.</exception>
    /// <param name="format">The name of the input format in the message.</param>
    [DoesNotReturn]
    internal static void Throw(
        DiagnosticsReporter? reporter,
        DiagnosticCode code,
        string input,
        int position,
        int length,
        string found,
        string? expected,
        string? reason = null,
        IReadOnlyList<string>? suggestions = null,
        string format = "LaTeX")
    {
        DiagnosticLocation location = LocationOf(input, position);
        var exception = new MathParseException(code, position, length, found, expected, reason, suggestions, location, format);
        var diagnostic = new Diagnostic
        {
            Code = code,
            Severity = DiagnosticSeverity.Error,
            Category = code == LatexErrorCodes.Limit ? DiagnosticCategory.Limits : DiagnosticCategory.UnexpectedContent,
            Message = exception.Message,
            Location = location,
        };
        (reporter ?? new DiagnosticsReporter(DiagnosticsSinks.Null)).ReportAndThrow(diagnostic, exception);
    }

    /// <summary>Computes the one-based line and column of a UTF-16 offset.</summary>
    /// <param name="input">The input.</param>
    /// <param name="position">The offset, from 0 to the length of the input.</param>
    /// <returns>The location with <see cref="DiagnosticLocation.Line"/> and <see cref="DiagnosticLocation.Column"/> set.</returns>
    internal static DiagnosticLocation LocationOf(string input, int position)
    {
        ArgumentNullException.ThrowIfNull(input);
        position = Math.Clamp(position, 0, input.Length);
        int line = 1;
        int lineStart = 0;
        for (int i = 0; i < position; i++)
        {
            char c = input[i];
            if (c == '\n' || (c == '\r' && (i + 1 >= input.Length || input[i + 1] != '\n')))
            {
                line++;
                lineStart = i + 1;
            }
        }

        return new DiagnosticLocation(Line: line, Column: position - lineStart + 1);
    }

    private static string BuildMessage(
        string format,
        int position,
        DiagnosticLocation location,
        string found,
        string? expected,
        string? reason,
        IReadOnlyList<string>? suggestions)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(position);
        ArgumentNullException.ThrowIfNull(location);
        ArgumentException.ThrowIfNullOrEmpty(found);
        string where = string.Create(
            CultureInfo.InvariantCulture,
            $"{format} error at offset {position} (line {location.Line}, column {location.Column}): ");
        string what = (reason, expected) switch
        {
            ({ } why, { } wanted) => why + "; expected " + wanted + " but found " + found,
            ({ } why, null) => why + " (" + found + ")",
            (null, { } wanted) => "expected " + wanted + " but found " + found,
            (null, null) => "unexpected " + found,
        };
        string hint = suggestions is { Count: > 0 } ? " Did you mean " + string.Join(", ", suggestions) + "?" : string.Empty;
        return where + what + "." + hint;
    }
}

/// <summary>The operation error codes of the LaTeX reader (spec 19 section 12.3).</summary>
internal static class LatexErrorCodes
{
    /// <summary>PSA1901: LaTeX syntax error.</summary>
    internal static readonly DiagnosticCode Syntax = DiagnosticCode.Parse("PSA1901", CultureInfo.InvariantCulture);

    /// <summary>PSA1902: unsupported LaTeX command, environment or macro definition.</summary>
    internal static readonly DiagnosticCode Unsupported = DiagnosticCode.Parse("PSA1902", CultureInfo.InvariantCulture);

    /// <summary>PSA1906: the input exceeds <c>Math.MaxNestingDepth</c> or <c>Math.MaxLatexLength</c>.</summary>
    internal static readonly DiagnosticCode Limit = DiagnosticCode.Parse("PSA1906", CultureInfo.InvariantCulture);
}
