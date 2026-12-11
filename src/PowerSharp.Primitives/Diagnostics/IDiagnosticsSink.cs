// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// Receives the diagnostics of one operation (FR-DIA-020). An operation calls a sink only through its reporter,
/// which applies suppression, severity overrides, de-duplication and caps first (FR-DIA-040, FR-DIA-041).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Report"/> is called on the thread that raised the diagnostic. The reporter delivers one diagnostic at a
/// time, so an implementation needs no locking of its own unless it is shared between operations. An exception thrown
/// from a sink disables it for the rest of the operation (FR-DIA-046); a sink that wants to stop the operation returns
/// <see cref="DiagnosticAction.Abort"/> instead of throwing.
/// </para>
/// <para>
/// A sink must not keep the operation's own objects alive after the operation ends; <see cref="Diagnostic"/> itself is
/// immutable and stays valid (FR-DIA-009).
/// </para>
/// </remarks>
public interface IDiagnosticsSink
{
    /// <summary>Receives one diagnostic.</summary>
    /// <param name="diagnostic">The diagnostic, after the reporter pipeline.</param>
    /// <returns><see cref="DiagnosticAction.Continue"/> to carry on, or <see cref="DiagnosticAction.Abort"/> to stop the operation.</returns>
    DiagnosticAction Report(Diagnostic diagnostic);

    /// <summary>
    /// Tells whether the sink wants diagnostics of a severity, so that a raise site can skip building the message of a
    /// diagnostic nobody reads (FR-DIA-020, FR-DIA-049). The default accepts every severity.
    /// </summary>
    /// <param name="severity">The severity the raise site is about to report.</param>
    /// <returns><see langword="true"/> when <see cref="Report"/> should be called for that severity.</returns>
    bool IsEnabled(DiagnosticSeverity severity)
    {
        return true;
    }
}
