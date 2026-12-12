// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Vba.Risk.Rules;

/// <summary>
/// The file-system and registry rules VBAR025 to VBAR029 (FR-VBA-165): file writes, deletes and registry access.
/// <c>docs/vba/macro-rules.md</c> documents them.
/// </summary>
internal static class FileSystemAndRegistryRules
{
    /// <summary>Appends the rules to <paramref name="rules"/>.</summary>
    /// <param name="rules">The list that receives the rules.</param>
    internal static void AddTo(List<MacroRule> rules)
    {
        rules.Add(new MacroRule(
            "VBAR025",
            MacroCategory.FileSystemAndRegistry,
            MacroSeverity.Low,
            "Open for Output or Append",
            "Open ... For Output or For Append creates or extends a file.",
            [MacroPattern.Sequence("Open ... For Output|Append")]));

        rules.Add(new MacroRule(
            "VBAR026",
            MacroCategory.FileSystemAndRegistry,
            MacroSeverity.Low,
            "CreateTextFile",
            "CreateTextFile creates a file and returns a stream to write to it.",
            [MacroPattern.Identifier(".CreateTextFile")]));

        rules.Add(new MacroRule(
            "VBAR027",
            MacroCategory.FileSystemAndRegistry,
            MacroSeverity.Medium,
            "SaveToFile",
            "SaveToFile writes the content of a stream to a file; macros use it to drop downloaded or decoded bytes.",
            [MacroPattern.Identifier(".SaveToFile")]));

        rules.Add(new MacroRule(
            "VBAR028",
            MacroCategory.FileSystemAndRegistry,
            MacroSeverity.Low,
            "Kill statement",
            "Kill deletes files.",
            [MacroPattern.Identifier("Kill")]));

        rules.Add(new MacroRule(
            "VBAR029",
            MacroCategory.FileSystemAndRegistry,
            MacroSeverity.Medium,
            "Registry access",
            "RegWrite, RegRead and RegDelete of a WScript.Shell object read and change the registry, for example to persist or to lower security settings.",
            [MacroPattern.Identifier(".RegWrite"), MacroPattern.Identifier(".RegRead"), MacroPattern.Identifier(".RegDelete")]));
    }
}
