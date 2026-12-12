// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Vba.Risk.Rules;

/// <summary>
/// The process and shell rules VBAR004 to VBAR011 (FR-VBA-162): starting programs, scripting hosts and the automation of other
/// applications. <c>docs/vba/macro-rules.md</c> documents them.
/// </summary>
internal static class ShellAndProcessRules
{
    /// <summary>Appends the rules to <paramref name="rules"/>.</summary>
    /// <param name="rules">The list that receives the rules.</param>
    internal static void AddTo(List<MacroRule> rules)
    {
        rules.Add(new MacroRule(
            "VBAR004",
            MacroCategory.ShellAndProcess,
            MacroSeverity.High,
            "Shell function",
            "The Shell function starts a program with arguments of the macro's choosing.",
            [MacroPattern.Identifier("VBA.Interaction.Shell"), MacroPattern.Identifier("Shell")]));

        rules.Add(new MacroRule(
            "VBAR005",
            MacroCategory.ShellAndProcess,
            MacroSeverity.High,
            "WScript.Shell object",
            "A WScript.Shell object can run commands, read and write the registry and expand environment variables.",
            [MacroPattern.ProgId("WScript.Shell*")]));

        rules.Add(new MacroRule(
            "VBAR006",
            MacroCategory.ShellAndProcess,
            MacroSeverity.High,
            "Shell.Application object",
            "A Shell.Application object can start programs and open files through the Windows shell.",
            [MacroPattern.ProgId("Shell.Application*")]));

        rules.Add(new MacroRule(
            "VBAR007",
            MacroCategory.ShellAndProcess,
            MacroSeverity.Medium,
            "Exec method",
            "A call of .Exec starts a process and can read its output; scripting hosts offer it for running commands.",
            [MacroPattern.Identifier(".Exec")]));

        rules.Add(new MacroRule(
            "VBAR008",
            MacroCategory.ShellAndProcess,
            MacroSeverity.Low,
            "Run method",
            "A call of .Run starts a program or script when the object is a scripting host; it is also the name of harmless calls such as starting a slide show or Application.Run.",
            [MacroPattern.Identifier(".Run")]));

        rules.Add(new MacroRule(
            "VBAR009",
            MacroCategory.ShellAndProcess,
            MacroSeverity.Low,
            "FileSystemObject",
            "A Scripting.FileSystemObject reads, writes, copies and deletes files and folders.",
            [MacroPattern.ProgId("Scripting.FileSystemObject*")]));

        rules.Add(new MacroRule(
            "VBAR010",
            MacroCategory.ShellAndProcess,
            MacroSeverity.Medium,
            "Outlook automation",
            "An Outlook.Application object can read mail and contacts and send mail on behalf of the user.",
            [MacroPattern.ProgId("Outlook.Application*")]));

        rules.Add(new MacroRule(
            "VBAR011",
            MacroCategory.ShellAndProcess,
            MacroSeverity.Low,
            "Office automation",
            "Automating Word, Excel or Access lets a macro reach the macros and data of another application.",
            [MacroPattern.ProgId("Word.Application*", "Excel.Application*", "Access.Application*")]));
    }
}
