// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Vba.Risk;

/// <summary>
/// How much attention a finding deserves, from <see cref="Info"/> to <see cref="High"/>. The values are ordered, so a larger value is a
/// higher severity. Severity rates the capability a pattern points at, not the intent of the macro (FR-VBA-169).
/// </summary>
public enum MacroSeverity
{
    /// <summary>The pattern is common in ordinary macros and is reported for completeness.</summary>
    Info = 0,

    /// <summary>The pattern can be benign and is worth a look.</summary>
    Low = 1,

    /// <summary>The pattern gives a macro a capability that ordinary presentation macros rarely need.</summary>
    Medium = 2,

    /// <summary>The pattern is a typical building block of malicious macros.</summary>
    High = 3,
}
