// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Lint;

/// <summary>
/// A problem that a lint rule found (spec 38 section 7): the rule, its severity, where the problem is, what was measured against which
/// thresholds, and the operations that fix it where the fix is mechanical.
/// </summary>
public sealed class LintFinding
{
    internal LintFinding(
        string ruleId,
        DiagnosticSeverity severity,
        ElementRef reference,
        string message,
        LintValue[] values,
        IReadOnlyList<LintValue> thresholds,
        DeckOperation[] suggestedOps)
    {
        RuleId = ruleId;
        Severity = severity;
        Ref = reference;
        Message = message;
        Values = values.AsReadOnly();
        Thresholds = thresholds;
        SuggestedOps = suggestedOps.AsReadOnly();
    }

    /// <summary>Gets the code of the rule, for example <c>PSL3801</c>; <see cref="PowerSharp.Diagnostics.CodeCatalog"/> explains it.</summary>
    public string RuleId { get; }

    /// <summary>Gets the severity: the default of the rule or the override of the options.</summary>
    public DiagnosticSeverity Severity { get; }

    /// <summary>Gets the canonical ref of the element that the finding is about.</summary>
    public ElementRef Ref { get; }

    /// <summary>
    /// Gets the message: the template of the code with its placeholders filled, then what the rule added. Document text in it is truncated and
    /// escaped.
    /// </summary>
    public string Message { get; }

    /// <summary>Gets what the rule measured or found, in the order the rule gave it.</summary>
    public IReadOnlyList<LintValue> Values { get; }

    /// <summary>Gets the thresholds of the rule that were in effect, in declaration order.</summary>
    public IReadOnlyList<LintValue> Thresholds { get; }

    /// <summary>Gets the operations that fix the problem when they are applied as one batch in this order; empty when there is no mechanical fix. To apply the fixes of several findings together, see <see cref="LintReport.Findings"/>.</summary>
    public IReadOnlyList<DeckOperation> SuggestedOps { get; }

    /// <summary>
    /// Returns the finding as compact JSON through the source-generated <c>LintJsonContext</c> (FR-AIX-162): <c>ruleId</c>, <c>severity</c>,
    /// <c>ref</c>, <c>message</c>, <c>values</c>, <c>thresholds</c> and <c>suggestedOps</c>, always in this order. The same finding always gives
    /// the same text, independent of culture and platform.
    /// </summary>
    /// <param name="registry">
    /// The registry of the operations that the host knows. The suggested operations are written as a request would carry them, with their
    /// <c>op</c> name, so that an agent can send them back as they are.
    /// </param>
    /// <returns>The JSON text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A suggested operation has a type that <paramref name="registry"/> does not know.</exception>
    /// <remarks>
    /// Numbers use the invariant culture. Text is escaped as in <see cref="Views.DeckView.ToJson"/>: letters of every script stay readable,
    /// control characters, bidirectional formatting characters, supplementary-plane characters and the HTML-sensitive characters are written as
    /// <c>\u</c> escapes. Findings are written, not read.
    /// </remarks>
    public string ToJson(OperationRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        return LintJsonWriter.Write(this, registry);
    }

    /// <summary>Returns the finding as one line, for example <c>PSL3801 Warning slide:257: Slide has no title.</c></summary>
    /// <returns>The line.</returns>
    public override string ToString()
    {
        return RuleId + " " + Severity.ToString() + " " + Ref.ToString() + ": " + Message;
    }
}
