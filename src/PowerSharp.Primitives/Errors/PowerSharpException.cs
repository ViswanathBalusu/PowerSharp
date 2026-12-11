// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// Base type of every failure that PowerSharp reports with an exception.
/// </summary>
/// <remarks>
/// <para>
/// Exceptions are for failures that stop an operation (spec 01 section 10). Recoverable problems are diagnostics,
/// never exceptions. Every exception carries a <see cref="Code"/> (FR-DIA-110), so that a caller, a tool or an agent can
/// handle a failure by its code instead of by its message text, and may carry a <see cref="Location"/> that says where in
/// the source the failure was found. The type is deliberately free of serialization support: it has no serialization
/// constructor and carries no <see cref="SerializableAttribute"/>, because binary exception serialization is not supported.
/// </para>
/// <para>
/// Messages follow the rules of diagnostic messages (FR-DIA-114, FR-DIA-006): one line, so the constructor escapes control
/// characters, line and paragraph separators, bidirectional control characters and unpaired surrogates as <c>\uXXXX</c>
/// (<see cref="MessageText.Escape(ReadOnlySpan{char})"/>). Text that comes from a document and goes into a message must be
/// passed through <see cref="MessageText.Sanitize(string?)"/> by the code that builds the message, which also truncates it to
/// 64 characters (FR-DIA-007); the base type cannot tell document text from the rest of a message, so it never truncates.
/// </para>
/// <para>
/// Area chapters derive their own exceptions (for example a chart or PPT exception) from this type so that a
/// host can catch all library failures with one handler. Before an operation throws, it delivers the matching diagnostic
/// through its reporter (FR-DIA-112, <see cref="DiagnosticsReporter.ReportAndThrow(Diagnostic, PowerSharpException)"/>).
/// </para>
/// </remarks>
public class PowerSharpException : Exception
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="code">The registered code of the failure, for example <c>PS0511</c> or <c>PSA0401</c>. It must not be <c>default</c>.</param>
    /// <param name="message">The message that describes the failure, on one line. Control characters are escaped; document text in it must already be sanitized with <see cref="MessageText"/>.</param>
    /// <param name="location">Where in the source the failure was found, or <see langword="null"/> when it is not tied to a place.</param>
    /// <param name="innerException">The exception that caused this one, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="code"/> is <c>default(DiagnosticCode)</c>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="message"/> is <see langword="null"/>.</exception>
    public PowerSharpException(DiagnosticCode code, string message, DiagnosticLocation? location = null, Exception? innerException = null)
        : base(Prepare(code, message), innerException)
    {
        Code = code;
        Location = location;
    }

    /// <summary>Gets the registered code of the failure (FR-DIA-110). It is never <c>default</c>.</summary>
    public DiagnosticCode Code { get; }

    /// <summary>Gets where in the source the failure was found, or <see langword="null"/> when it is not tied to a place.</summary>
    public DiagnosticLocation? Location { get; }

    /// <summary>Checks the code and makes the message safe to carry (FR-DIA-110, FR-DIA-114).</summary>
    private static string Prepare(DiagnosticCode code, string message)
    {
        if (code.IsDefault)
        {
            throw new ArgumentException("An exception needs a registered diagnostic code, not default(DiagnosticCode).", nameof(code));
        }

        ArgumentNullException.ThrowIfNull(message);
        return MessageText.Escape(message);
    }
}
