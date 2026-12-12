// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Vba.Risk.Rules;

/// <summary>
/// The declaration rule VBAR030 (FR-VBA-166): <c>Declare</c> statements, which are how most malicious macros reach the operating system.
/// <c>docs/vba/macro-rules.md</c> documents it.
/// </summary>
internal static class DeclareRules
{
    /// <summary>Appends the rules to <paramref name="rules"/>.</summary>
    /// <param name="rules">The list that receives the rules.</param>
    internal static void AddTo(List<MacroRule> rules)
    {
        rules.Add(new MacroRule(
            "VBAR030",
            MacroCategory.Declare,
            MacroSeverity.Medium,
            "Declare statement",
            "A Declare statement binds a function of a native library to the macro, so the macro can call the operating system directly; the finding names the library and the function.",
            [MacroPattern.Declare()]));
    }
}
