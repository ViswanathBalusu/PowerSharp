// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// The exception that stops an operation after its diagnostics sink returned <see cref="DiagnosticAction.Abort"/>, or after a
/// diagnostic at or above <c>DiagnosticsOptions.AbortAt</c> was delivered (FR-DIA-045). It carries the diagnostic that caused
/// the abort.
/// </summary>
/// <remarks>
/// The operation throws it at its next checkpoint, after cleanup, through <see cref="DiagnosticsReporter.ThrowIfAborted"/>,
/// which first delivers PS0504 (<c>OperationAborted</c>). The message is the PS0504 message, so it names the code but holds no
/// document text.
/// </remarks>
public sealed class DiagnosticAbortedException : PowerSharpException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="diagnostic">The diagnostic that aborted the operation.</param>
    /// <exception cref="ArgumentNullException"><paramref name="diagnostic"/> is <see langword="null"/>.</exception>
    public DiagnosticAbortedException(Diagnostic diagnostic)
        : base(DiagnosticDescriptors.OperationAborted.Code, BuildMessage(diagnostic), diagnostic.Location)
    {
        Diagnostic = diagnostic;
    }

    /// <summary>Gets the diagnostic that aborted the operation.</summary>
    public Diagnostic Diagnostic { get; }

    private static string BuildMessage(Diagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        ReadOnlySpan<KeyValuePair<string, string>> arguments = [new KeyValuePair<string, string>("code", diagnostic.Code.Value)];
        return DiagnosticDescriptors.OperationAborted.MessageTemplate.Format(arguments);
    }
}
