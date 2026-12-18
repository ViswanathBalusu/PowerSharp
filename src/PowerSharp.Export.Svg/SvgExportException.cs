// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Svg;

/// <summary>
/// The exception thrown when an SVG export fails with a diagnostic of severity error (spec 29 section 8): a formatting callback that threw
/// (<c>PS2909</c>, FR-SVG-086), a presentation that changed during the export (<c>PS2901</c>, FR-SVG-002) and the other error codes of the chapter.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="PowerSharpException.Code"/> is the code of the diagnostic that the exporter reported before it threw (FR-DIA-112). When the failure
/// belongs to an element of the presentation, <see cref="Ref"/> is its ref, as the diagnostic's element ref is. The exception for an exceeded
/// limit is <see cref="ResourceLimitExceededException"/>, not this type.
/// </para>
/// <para>
/// The message never repeats the message of an exception that a callback threw: that text is not the library's and may hold anything. The
/// original exception is the <see cref="Exception.InnerException"/>.
/// </para>
/// </remarks>
public sealed class SvgExportException : PowerSharpException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="code">The registered code of the failure, for example <c>PS2909</c>. It must not be <c>default</c>.</param>
    /// <param name="message">The message that describes the failure, on one line. Document text in it must already be sanitized with <see cref="MessageText"/>.</param>
    /// <param name="reference">The ref of the element that the failure belongs to, or <see langword="null"/>.</param>
    /// <param name="location">Where the failure was found, or <see langword="null"/>.</param>
    /// <param name="innerException">The exception that caused this one, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="code"/> is <c>default(DiagnosticCode)</c>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="message"/> is <see langword="null"/>.</exception>
    public SvgExportException(
        DiagnosticCode code,
        string message,
        ElementRef? reference = null,
        DiagnosticLocation? location = null,
        Exception? innerException = null)
        : base(code, message, location, innerException)
    {
        Ref = reference;
    }

    /// <summary>Gets the ref of the element that the failure belongs to (the shape or run whose callback threw), or <see langword="null"/> when it is not tied to one.</summary>
    public ElementRef? Ref { get; }

    /// <summary>Reports the diagnostic of a descriptor through the reporter and throws the exception that matches it (FR-DIA-112).</summary>
    /// <param name="reporter">The reporter of the export, or <see langword="null"/> to report to nothing.</param>
    /// <param name="descriptor">The descriptor of the error code.</param>
    /// <param name="detail">What is wrong, in one sentence, without document text that has not been sanitized.</param>
    /// <param name="reference">The ref of the element that the failure belongs to, or <see langword="null"/>.</param>
    /// <param name="innerException">The exception that caused the failure, or <see langword="null"/>.</param>
    /// <exception cref="SvgExportException">Always, after the diagnostic was reported.</exception>
    [DoesNotReturn]
    internal static void Throw(
        DiagnosticsReporter? reporter,
        DiagnosticDescriptor descriptor,
        string detail,
        ElementRef? reference = null,
        Exception? innerException = null)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(detail);
        SvgExportException exception = new(
            descriptor.Code,
            descriptor.MessageTemplate.Format(ReadOnlySpan<KeyValuePair<string, string>>.Empty) + " " + detail,
            reference,
            location: null,
            innerException);
        (reporter ?? new DiagnosticsReporter(DiagnosticsSinks.Null)).ReportAndThrow(descriptor, exception, elementRef: reference?.ToString());
    }
}
