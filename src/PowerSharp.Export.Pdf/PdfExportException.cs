// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Pdf;

/// <summary>
/// The exception thrown when a PDF export fails with a diagnostic of severity error (spec 27 section 8.1): a profile conflict
/// (<c>PS2701</c>), a document without a language under an accessibility profile (<c>PS2724</c>), an export extension that added content
/// the profile forbids (<c>PS2726</c>) and the other error codes of the chapter.
/// </summary>
/// <remarks>
/// <see cref="PowerSharpException.Code"/> is the code of the diagnostic that the exporter reported before it threw (FR-DIA-112). The
/// exception for an exceeded limit is <see cref="ResourceLimitExceededException"/>, not this type.
/// </remarks>
public sealed class PdfExportException : PowerSharpException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="code">The registered code of the failure, for example <c>PS2724</c>. It must not be <c>default</c>.</param>
    /// <param name="message">The message that describes the failure, on one line. Document text in it must already be sanitized with <see cref="MessageText"/>.</param>
    /// <param name="location">Where the failure was found, or <see langword="null"/>.</param>
    /// <param name="innerException">The exception that caused this one, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="code"/> is <c>default(DiagnosticCode)</c>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="message"/> is <see langword="null"/>.</exception>
    public PdfExportException(DiagnosticCode code, string message, DiagnosticLocation? location = null, Exception? innerException = null)
        : base(code, message, location, innerException)
    {
    }

    /// <summary>Reports the diagnostic of a descriptor through the reporter and throws the exception that matches it (FR-DIA-112).</summary>
    /// <param name="reporter">The reporter of the export, or <see langword="null"/> to report to nothing.</param>
    /// <param name="descriptor">The descriptor of the error code.</param>
    /// <param name="detail">What is wrong, in one sentence, without document text that has not been sanitized.</param>
    /// <exception cref="PdfExportException">Always, after the diagnostic was reported.</exception>
    [DoesNotReturn]
    internal static void Throw(DiagnosticsReporter? reporter, DiagnosticDescriptor descriptor, string detail)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(detail);
        PdfExportException exception = new(descriptor.Code, descriptor.MessageTemplate.Format(ReadOnlySpan<KeyValuePair<string, string>>.Empty) + " " + detail);
        (reporter ?? new DiagnosticsReporter(DiagnosticsSinks.Null)).ReportAndThrow(descriptor, exception);
    }
}
