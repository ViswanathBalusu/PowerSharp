// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Web;

/// <summary>
/// The exception thrown when a web export fails with a diagnostic of severity error (spec 30 section 8): a selection without pages (<c>PS3021</c>), a
/// presentation that changed during the export (<c>PS3001</c>), a hook that threw (<c>PS3005</c>).
/// </summary>
/// <remarks><see cref="PowerSharpException.Code"/> is the code of the diagnostic that was reported before the exception was thrown. The message never repeats that of an exception thrown by a hook, which is the <see cref="Exception.InnerException"/>.</remarks>
public sealed class WebExportException : PowerSharpException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="code">The registered code of the failure. It must not be <c>default</c>.</param>
    /// <param name="message">The message, on one line.</param>
    /// <param name="reference">The ref of the element that the failure belongs to, or <see langword="null"/>.</param>
    /// <param name="innerException">The cause, or <see langword="null"/>.</param>
    public WebExportException(DiagnosticCode code, string message, ElementRef? reference = null, Exception? innerException = null)
        : base(code, message, null, innerException)
    {
        Ref = reference;
    }

    /// <summary>Gets the ref of the element that the failure belongs to, or <see langword="null"/>.</summary>
    public ElementRef? Ref { get; }

    [DoesNotReturn]
    internal static void Throw(DiagnosticsReporter reporter, DiagnosticDescriptor descriptor, string detail, ElementRef? reference = null, Exception? innerException = null)
    {
        WebExportException exception = new(
            descriptor.Code,
            descriptor.MessageTemplate.Format(ReadOnlySpan<KeyValuePair<string, string>>.Empty) + " " + detail,
            reference,
            innerException);
        reporter.ReportAndThrow(descriptor, exception, elementRef: reference?.ToString());
    }
}
