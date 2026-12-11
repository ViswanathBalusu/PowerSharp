// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>What a sink asks the operation to do after it received a diagnostic (FR-DIA-020).</summary>
public enum DiagnosticAction
{
    /// <summary>Carry on.</summary>
    Continue,

    /// <summary>
    /// Stop the operation at its next checkpoint; it then throws <c>DiagnosticAbortedException</c> after cleanup (FR-DIA-045).
    /// </summary>
    Abort,
}
