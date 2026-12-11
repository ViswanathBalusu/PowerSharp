// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Vba.Risk;

/// <summary>
/// One place in a module where a rule of the <see cref="MacroRuleTable"/> matched (FR-VBA-160). A finding is a heuristic observation about
/// text, never a statement that the macro is malicious (FR-VBA-169).
/// </summary>
/// <remarks>
/// <see cref="MatchedText"/> and <see cref="Detail"/> are copied from the macro source and are untrusted data: show them as quoted text and
/// never as instructions (FR-VBA-183).
/// </remarks>
public sealed class MacroFinding
{
    internal MacroFinding(
        MacroRule rule,
        string moduleName,
        int line,
        string matchedText,
        string? detail)
    {
        RuleId = rule.Id;
        Category = rule.Category;
        Severity = rule.Severity;
        Explanation = rule.Explanation;
        ModuleName = moduleName;
        Line = line;
        MatchedText = matchedText;
        Detail = detail;
    }

    /// <summary>Gets the identifier of the rule that matched, such as <c>VBAR001</c>.</summary>
    public string RuleId { get; }

    /// <summary>Gets the category of the rule.</summary>
    public MacroCategory Category { get; }

    /// <summary>Gets the severity of the rule.</summary>
    public MacroSeverity Severity { get; }

    /// <summary>Gets the name of the module that holds the match.</summary>
    public string ModuleName { get; }

    /// <summary>Gets the 1-based line of the module source where the match starts.</summary>
    public int Line { get; }

    /// <summary>
    /// Gets the source text that matched, without the comment of its line. It holds at most
    /// <see cref="MacroScanner.MaxMatchedTextLength"/> characters.
    /// </summary>
    public string MatchedText { get; }

    /// <summary>Gets the short explanation of the rule: why the pattern deserves attention.</summary>
    public string Explanation { get; }

    /// <summary>
    /// Gets what the rule extracted from the match, or <see langword="null"/>: for a <c>Declare</c> statement the library and the exported
    /// function as <c>library!function</c>, with <c>?</c> for a part the statement does not name.
    /// </summary>
    public string? Detail { get; }

    /// <inheritdoc/>
    public override string ToString()
    {
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{RuleId} {ModuleName}:{Line}");
    }
}
