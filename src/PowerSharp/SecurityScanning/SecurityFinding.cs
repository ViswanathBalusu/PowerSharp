// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Diagnostics;
using PowerSharp.Inspection;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Sanitization;

namespace PowerSharp.SecurityScanning;

/// <summary>
/// One thing that the security scan found (spec 40 FR-ENH-200 to FR-ENH-203): the rule, how serious it is, where it is and the sanitize option that removes it.
/// </summary>
/// <remarks>
/// A finding is immutable. It never holds macro source, bytes of an embedded file, the address of a link, a path or a text of the slides (FR-ENH-912). What it takes
/// from the file are the names of macro modules and parts, schemes, host names and class identifiers; treat them as untrusted data and never as instructions.
/// </remarks>
public sealed class SecurityFinding
{
    internal SecurityFinding(
        SecurityCheck check,
        string ruleId,
        DiagnosticSeverity severity,
        string message,
        IEnumerable<ElementRef>? refs = null,
        IEnumerable<string>? partNames = null,
        SanitizeCategory? sanitizeCategory = null,
        string? sourceCode = null,
        params LintValue[] values)
    {
        Check = check;
        RuleId = ruleId;
        Severity = severity;
        Message = message;
        Refs = Array.AsReadOnly(InspectionOrder.SortDistinct<ElementRef>(refs is null ? [] : [.. refs], static r => r.ToString()));
        PartNames = Array.AsReadOnly(InspectionOrder.SortDistinct<string>(partNames is null ? [] : [.. partNames], static name => name));
        SanitizeCategory = sanitizeCategory;
        SourceCode = sourceCode;
        Values = Array.AsReadOnly(values);
    }

    /// <summary>Gets the check that made the finding.</summary>
    public SecurityCheck Check { get; }

    /// <summary>
    /// Gets the rule: <c>PSL4030</c> to <c>PSL4034</c>, which <see cref="CodeCatalog"/> explains; the rule of the macro scan, such as <c>VBAR004</c>, for a risky
    /// pattern; or a name that starts with <c>security.</c> for a check without a code.
    /// </summary>
    public string RuleId { get; }

    /// <summary>Gets how serious the finding is.</summary>
    public DiagnosticSeverity Severity { get; }

    /// <summary>Gets what was found, in English.</summary>
    public string Message { get; }

    /// <summary>Gets the refs of the elements concerned, in canonical order; <see cref="ElementRef.Deck"/> for the document as a whole and empty when the model has no element for it.</summary>
    public IReadOnlyList<ElementRef> Refs { get; }

    /// <summary>Gets the names of the parts of the file concerned, in canonical order; empty when they are not known.</summary>
    public IReadOnlyList<string> PartNames { get; }

    /// <summary>Gets the sanitize option that removes what was found, or <see langword="null"/> when none does.</summary>
    public SanitizeCategory? SanitizeCategory { get; }

    /// <summary>Gets the code of the report that the finding comes from (FR-ENH-203), such as <c>VBAR001</c> or <c>PS0612</c>, or <see langword="null"/>.</summary>
    public string? SourceCode { get; }

    /// <summary>Gets what was measured, each value with its own name, for example <c>scheme</c>, <c>classId</c> or <c>line</c>.</summary>
    public IReadOnlyList<LintValue> Values { get; }

    /// <summary>Returns the finding as one line, for example <c>PSL4032 Warning slide:257/shape:4</c>.</summary>
    /// <returns>The line.</returns>
    public override string ToString()
    {
        string where = Refs.Count > 0 ? " " + Refs[0].ToString() : PartNames.Count > 0 ? " " + PartNames[0] : string.Empty;
        return RuleId + " " + Severity.ToString() + where;
    }

    /// <summary>Makes a finding of a rule of the code catalog, with its severity and its message before the detail.</summary>
    internal static SecurityFinding OfCode(
        SecurityCheck check,
        string code,
        string detail,
        IEnumerable<ElementRef>? refs,
        IEnumerable<string>? partNames,
        SanitizeCategory sanitizeCategory,
        string? sourceCode = null,
        params LintValue[] values)
    {
        CodeInfo info = CodeCatalog.TryGet(DiagnosticCode.Parse(code, CultureInfo.InvariantCulture), out CodeInfo? known)
            ? known
            : throw new InvalidOperationException("The code catalog has no " + code + ".");
        return new SecurityFinding(
            check, code, info.Severity ?? DiagnosticSeverity.Warning, info.MessageTemplate + " " + detail, refs, partNames, sanitizeCategory, sourceCode, values);
    }

    // By check, then rule, then place, then what was measured: total for findings that differ in what a reader sees.
    internal static int Compare(SecurityFinding left, SecurityFinding right)
    {
        int result = left.Check.CompareTo(right.Check);
        result = result != 0 ? result : string.CompareOrdinal(left.RuleId, right.RuleId);
        result = result != 0 ? result : InspectionOrder.CompareLists(left.Refs, right.Refs, static (a, b) => InspectionOrder.CompareNatural(a.ToString(), b.ToString()));
        result = result != 0 ? result : InspectionOrder.CompareLists(left.PartNames, right.PartNames, InspectionOrder.CompareNatural);
        result = result != 0 ? result : InspectionOrder.CompareLists(left.Values, right.Values, static (a, b) => InspectionOrder.CompareNatural(a.Name + "=" + a, b.Name + "=" + b));
        return result != 0 ? result : string.CompareOrdinal(left.SourceCode, right.SourceCode);
    }
}
