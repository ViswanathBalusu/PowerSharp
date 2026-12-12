// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Vba.Risk.Rules;

/// <summary>
/// The dynamic code and evasion rules VBAR018 to VBAR024 (FR-VBA-164): computed <c>Application.Run</c> names, <c>Eval</c>, environment
/// access, string building with many <c>Chr</c> calls, base64-looking literals and changes to the VBA project itself.
/// <c>docs/vba/macro-rules.md</c> documents them.
/// </summary>
internal static class DynamicCodeAndEvasionRules
{
    /// <summary>The number of <c>Chr</c>, <c>ChrW</c> and <c>ChrB</c> calls in one statement at which VBAR021 reports.</summary>
    internal const int ChrCallThreshold = 8;

    /// <summary>The length of a base64-looking string literal at which VBAR022 reports.</summary>
    internal const int Base64LiteralLength = 64;

    /// <summary>Appends the rules to <paramref name="rules"/>.</summary>
    /// <param name="rules">The list that receives the rules.</param>
    internal static void AddTo(List<MacroRule> rules)
    {
        rules.Add(new MacroRule(
            "VBAR018",
            MacroCategory.DynamicCodeAndEvasion,
            MacroSeverity.Medium,
            "Application.Run with a computed name",
            "Application.Run with a name that is not a plain string calls a procedure that cannot be read from the source.",
            [MacroPattern.Identifier("Application.Run", argumentMustBeComputed: true)]));

        rules.Add(new MacroRule(
            "VBAR019",
            MacroCategory.DynamicCodeAndEvasion,
            MacroSeverity.Medium,
            "Eval and Excel 4 macros",
            "Eval and ExecuteExcel4Macro run code that is built as text.",
            [MacroPattern.Identifier("Eval"), MacroPattern.Identifier("ExecuteExcel4Macro")]));

        rules.Add(new MacroRule(
            "VBAR020",
            MacroCategory.DynamicCodeAndEvasion,
            MacroSeverity.Low,
            "Environ function",
            "Environ reads environment variables; macros use it to find folders, user names and paths for dropped files.",
            [MacroPattern.Identifier("Environ")]));

        rules.Add(new MacroRule(
            "VBAR021",
            MacroCategory.DynamicCodeAndEvasion,
            MacroSeverity.Medium,
            "Chr-heavy string building",
            "A statement that builds text from many Chr or ChrW calls hides the text from a reader and from simple searches.",
            [MacroPattern.Count(ChrCallThreshold, "Chr", "ChrW", "ChrB")]));

        rules.Add(new MacroRule(
            "VBAR022",
            MacroCategory.DynamicCodeAndEvasion,
            MacroSeverity.Medium,
            "Base64-looking literal",
            "A long string literal of base64 characters can carry an encoded payload.",
            [MacroPattern.Base64Literal(Base64LiteralLength)]));

        rules.Add(new MacroRule(
            "VBAR023",
            MacroCategory.DynamicCodeAndEvasion,
            MacroSeverity.Medium,
            "VBA project access",
            "Code that reaches the VBProject, its VBComponents or the VBE can inspect and change the project it runs from.",
            [
                MacroPattern.Identifier("VBProject"),
                MacroPattern.Identifier("VBComponents"),
                MacroPattern.Identifier("ActiveVBProject"),
                MacroPattern.Identifier(".VBE"),
            ]));

        rules.Add(new MacroRule(
            "VBAR024",
            MacroCategory.DynamicCodeAndEvasion,
            MacroSeverity.High,
            "Code written into the project",
            "AddFromString, AddFromFile, InsertLines and ReplaceLine write VBA source into a module at run time (self-modification).",
            [
                MacroPattern.Identifier(".AddFromString"),
                MacroPattern.Identifier(".AddFromFile"),
                MacroPattern.Identifier(".InsertLines"),
                MacroPattern.Identifier(".ReplaceLine"),
            ]));
    }
}
