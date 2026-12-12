// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Vba.Risk.Rules;

/// <summary>
/// The auto-execution rules VBAR001 to VBAR003 (FR-VBA-161): procedures that the host runs on its own when a presentation opens, closes,
/// activates or advances. <c>docs/vba/macro-rules.md</c> documents them. The names in VBAR001 and VBAR002 are the auto-run names of
/// <c>MacroEnumerator</c>; a test keeps the two lists equal.
/// </summary>
internal static class AutoExecRules
{
    /// <summary>The names of VBAR001: the classic auto-run procedures of a standard module.</summary>
    internal static readonly string[] AutoRunNames = ["Auto_Open", "Auto_Close", "Auto_Exec", "AutoExec"];

    /// <summary>The names of VBAR002: the slide show procedures that the host calls by name.</summary>
    internal static readonly string[] SlideShowNames = ["OnSlideShowPageChange", "OnSlideShowTerminate"];

    /// <summary>Appends the rules to <paramref name="rules"/>.</summary>
    /// <param name="rules">The list that receives the rules.</param>
    internal static void AddTo(List<MacroRule> rules)
    {
        rules.Add(new MacroRule(
            "VBAR001",
            MacroCategory.AutoExec,
            MacroSeverity.Medium,
            "Auto-run procedure",
            "A procedure with a name that the host runs on its own (Auto_Open, Auto_Close, Auto_Exec, AutoExec) starts code without a user action.",
            [MacroPattern.Procedure(AutoRunNames)],
            [VbaModuleKind.Standard]));

        rules.Add(new MacroRule(
            "VBAR002",
            MacroCategory.AutoExec,
            MacroSeverity.Low,
            "Slide show event procedure",
            "A procedure with the name OnSlideShowPageChange or OnSlideShowTerminate is called by the host while a slide show runs, so its code starts without a user action.",
            [MacroPattern.Procedure(SlideShowNames)],
            [VbaModuleKind.Standard]));

        rules.Add(new MacroRule(
            "VBAR003",
            MacroCategory.AutoExec,
            MacroSeverity.Low,
            "Document or application event handler",
            "An event handler such as Document_Open, *_Activate or App_* in a document or class module runs when the host raises the event, so its code starts without a user action.",
            [MacroPattern.Procedure("Document_Open", "*_Activate", "App_*")],
            [VbaModuleKind.Document, VbaModuleKind.Class]));
    }
}
