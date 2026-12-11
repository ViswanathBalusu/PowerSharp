// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// The report-before-throw helpers of <see cref="DiagnosticsReporter"/> (spec 05 section 3.7, FR-DIA-112).
/// </summary>
/// <remarks>
/// <para>
/// Before an operation throws a <see cref="PowerSharpException"/> it delivers the matching diagnostic through its reporter, so that
/// collected diagnostics and telemetry show the failure. Library code does that with these methods and never with a bare
/// <c>throw new</c>. The architecture test <c>ThrowSiteTests</c> scans the IL of the shipped assemblies and fails for every method
/// that constructs a <see cref="PowerSharpException"/> and neither calls one of these methods nor appears in its allow-list
/// (<c>eng/throw-site-allowlist.txt</c>). The allow-list holds the sites that have no reporter in scope yet, each with the reason.
/// </para>
/// <para>
/// The methods report first and throw second: the diagnostic goes through the whole pipeline (suppression, caps,
/// telemetry), and the exception is thrown afterwards whatever the pipeline did with it.
/// </para>
/// </remarks>
public sealed partial class DiagnosticsReporter
{
    /// <summary>
    /// Reports the diagnostic that matches a failure, then throws the exception (FR-DIA-112), so that collected diagnostics and
    /// telemetry show the failure. The diagnostic goes through the whole pipeline.
    /// </summary>
    /// <param name="diagnostic">The diagnostic that matches the failure.</param>
    /// <param name="exception">The exception to throw.</param>
    /// <exception cref="ArgumentNullException"><paramref name="diagnostic"/> or <paramref name="exception"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharpException"><paramref name="exception"/>, always.</exception>
    [DoesNotReturn]
    public void ReportAndThrow(Diagnostic diagnostic, PowerSharpException exception)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        ArgumentNullException.ThrowIfNull(exception);
        Report(diagnostic, null);
        throw exception;
    }

    /// <summary>
    /// Reports the diagnostic of a descriptor that matches a failure, then throws the exception (FR-DIA-112). The diagnostic goes
    /// through the whole pipeline.
    /// </summary>
    /// <param name="descriptor">The descriptor of the code that matches the failure.</param>
    /// <param name="exception">The exception to throw.</param>
    /// <param name="location">Where the problem is, or <see langword="null"/>.</param>
    /// <param name="arguments">The template arguments, as for <see cref="Report(DiagnosticDescriptor, DiagnosticLocation?, ReadOnlySpan{KeyValuePair{string, string}}, string?, string?)"/>.</param>
    /// <param name="elementRef">The canonical element reference, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="descriptor"/> or <paramref name="exception"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharpException"><paramref name="exception"/>, always.</exception>
    [DoesNotReturn]
    public void ReportAndThrow(
        DiagnosticDescriptor descriptor,
        PowerSharpException exception,
        DiagnosticLocation? location = null,
        ReadOnlySpan<KeyValuePair<string, string>> arguments = default,
        string? elementRef = null)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(exception);
        Report(descriptor, location, arguments, null, elementRef);
        throw exception;
    }

    /// <summary>
    /// Reports PS0511 (PS0512 for <see cref="LimitIds.MaxDuration"/>) for an exceeded limit, then throws
    /// <see cref="ResourceLimitExceededException"/> (FR-DIA-111, FR-DIA-112). The diagnostic and the exception say the same thing.
    /// </summary>
    /// <param name="limitId">The limit that was exceeded.</param>
    /// <param name="configuredValue">The configured limit, in the unit of the limit.</param>
    /// <param name="observedValue">The value that was observed and exceeded the limit, in the same unit.</param>
    /// <param name="location">Where the limit was exceeded, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="limitId"/> has no name.</exception>
    /// <exception cref="ResourceLimitExceededException">Always, after the diagnostic was reported.</exception>
    [DoesNotReturn]
    public void ThrowLimitExceeded(LimitId limitId, long configuredValue, long observedValue, DiagnosticLocation? location = null)
    {
        var exception = new ResourceLimitExceededException(limitId, configuredValue, observedValue, location);
        ReportAndThrow(
            ResourceLimitExceededException.DescriptorOf(limitId),
            exception,
            location,
            ResourceLimitExceededException.ArgumentsOf(limitId, configuredValue, observedValue));
    }

    /// <summary>
    /// Reports PS0553 for a source that changed while the presentation still depended on it, then throws
    /// <see cref="CorruptDocumentException"/> (FR-DIA-293, FR-DIA-296, FR-DIA-112). The diagnostic and the exception say the same thing.
    /// </summary>
    /// <param name="source">
    /// The name of the source: a file name without its directory, or a label such as <c>media stream</c>. It is truncated and escaped
    /// like every document-derived value (<see cref="MessageText.Sanitize(string?)"/>).
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">Always, after the diagnostic was reported.</exception>
    [DoesNotReturn]
    public void ThrowSourceModified(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.SourceModified;
        KeyValuePair<string, string>[] arguments = [new KeyValuePair<string, string>("source", MessageText.Sanitize(source))];
        var exception = new CorruptDocumentException(descriptor.Code, descriptor.MessageTemplate.Format(arguments));
        ReportAndThrow(descriptor, exception, arguments: arguments);
    }
}
