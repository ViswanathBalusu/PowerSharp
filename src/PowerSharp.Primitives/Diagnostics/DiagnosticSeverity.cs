// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// How serious a diagnostic is (FR-DIA-003). The numeric values order the severities, so
/// <c>Info &lt; Warning &lt; Error</c> holds for comparisons such as the minimum-severity filter and
/// <c>DiagnosticsOptions.AbortAt</c>.
/// </summary>
public enum DiagnosticSeverity
{
    /// <summary>Noteworthy, with nothing lost.</summary>
    Info = 1,

    /// <summary>Content was repaired, approximated, clamped or dropped; the operation continues.</summary>
    Warning = 2,

    /// <summary>Part of the operation failed; the operation then continues or aborts.</summary>
    Error = 3,
}
