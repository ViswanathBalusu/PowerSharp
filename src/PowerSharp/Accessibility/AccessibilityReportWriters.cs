// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Diffing;
using PowerSharp.Reporting;
using PowerSharp.Reporting.Sarif;

namespace PowerSharp.Accessibility;

/// <summary>Writes an <see cref="AccessibilityReport"/> for people and for tools (spec 40 FR-ENH-220, FR-ENH-906); <see cref="AccessibilityReport.ToJson"/> writes it for agents.</summary>
public static class AccessibilityReportWriters
{
    // A message of a rule quotes little of the deck; this keeps one line readable whatever it quotes.
    private const int MaxMessageLength = 400;

    /// <summary>
    /// Returns the report as Markdown: a table of the criteria for WCAG 2.2 and one for EN 301 549, then the findings of the criteria that failed and the reasons of those that a
    /// person has to look at. Text of the deck is escaped, so it cannot change the structure.
    /// </summary>
    /// <param name="report">The report.</param>
    /// <returns>The Markdown; lines end with LF. The same report always gives the same text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is <see langword="null"/>.</exception>
    public static string ToMarkdown(this AccessibilityReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var text = new StringBuilder("# Accessibility report\n\n");
        _ = text.Append(CultureInfo.InvariantCulture, $"Version {report.Version} of the presentation: {report.Count(AccessibilityStatus.Fail)} fail, ")
            .Append(CultureInfo.InvariantCulture, $"{report.Count(AccessibilityStatus.NeedsReview)} need review, {report.Count(AccessibilityStatus.Pass)} pass, ")
            .Append(CultureInfo.InvariantCulture, $"{report.Count(AccessibilityStatus.NotApplicable)} not applicable.\n\n")
            .Append("Automatic rules cover a part of each criterion, so a pass is no proof of conformance.\n");
        if (!report.IsLayoutAvailable)
        {
            _ = text.Append("\nText layout was not available: contrast and the other rules that need it did not run.\n");
        }

        AppendTable(text, report, "WCAG " + report.WcagEdition, "Criterion", static criterion => criterion.Id);
        AppendTable(text, report, "EN 301 549 " + report.En301549Edition, "Clause", static criterion => criterion.Clause);

        AccessibilityCriterionResult[] failed = [.. report.Criteria.Where(static criterion => criterion.Findings.Count > 0)];
        if (failed.Length > 0)
        {
            _ = text.Append("\n## Findings\n");
        }

        foreach (AccessibilityCriterionResult criterion in failed)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"\n### {criterion.Id} {criterion.Name}\n\n");
            foreach (LintFinding finding in criterion.Findings)
            {
                _ = text.Append("- ").Append(DiffSummaryWriter.Code(finding.Ref.ToString())).Append(' ').Append(finding.RuleId).Append(": ")
                    .Append(DiffSummaryWriter.Escape(finding.Message, MaxMessageLength)).Append('\n');
            }
        }

        AccessibilityCriterionResult[] open = [.. report.Criteria.Where(static criterion => criterion.Status == AccessibilityStatus.NeedsReview)];
        if (open.Length > 0)
        {
            _ = text.Append("\n## Needs review\n\n");
        }

        foreach (AccessibilityCriterionResult criterion in open)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"- {criterion.Id} {criterion.Name}");
            _ = criterion.Reason is { } reason ? text.Append(": ").Append(DiffSummaryWriter.Escape(reason, MaxMessageLength)).Append('\n') : text.Append('\n');
        }

        return text.ToString();
    }

    /// <summary>
    /// Returns the findings of the criteria that failed as a SARIF 2.1.0 log. A finding that breaks two criteria is there twice. The property bag of each result says which criterion it
    /// is about: <c>standard</c>, <c>criterion</c>, <c>equivalent</c>, <c>criterionName</c> and <c>conformanceLevel</c>.
    /// </summary>
    /// <param name="report">The report.</param>
    /// <param name="standard">The standard whose numbers are the <c>criterion</c>; the number in the other standard is <c>equivalent</c>.</param>
    /// <param name="options">The options of the log, or <see langword="null"/> for the defaults.</param>
    /// <returns>The JSON text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="standard"/> is not a defined value.</exception>
    public static string ToSarif(this AccessibilityReport report, AccessibilityStandard standard = AccessibilityStandard.Wcag22, SarifOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(report);
        if (!Enum.IsDefined(standard))
        {
            throw new ArgumentOutOfRangeException(nameof(standard), standard, "The standard is not a defined value.");
        }

        bool isWcag = standard == AccessibilityStandard.Wcag22;
        var findings = new List<Finding>();
        foreach (AccessibilityCriterionResult criterion in report.Criteria)
        {
            LintValue[] about =
            [
                new("standard", isWcag ? "wcag22" : "en301549"),
                new("criterion", isWcag ? criterion.Id : criterion.Clause),
                new("equivalent", isWcag ? criterion.Clause : criterion.Id),
                new("criterionName", criterion.Name),
                new("conformanceLevel", criterion.Level),
            ];
            string suffix = " (" + (isWcag ? "WCAG " + criterion.Id : "EN 301 549 " + criterion.Clause) + " " + criterion.Name + ")";
            foreach (LintFinding lint in criterion.Findings)
            {
                var finding = lint.ToFinding();
                findings.Add(new Finding(
                    finding.RuleId,
                    finding.Level,
                    finding.Message + suffix,
                    finding.Refs,
                    finding.PartNames,
                    [.. about, .. finding.Properties.Where(property => !about.Any(known => known.Name == property.Name))],
                    finding.SuggestedOps));
            }
        }

        return findings.ToSarif(options);
    }

    private static void AppendTable(StringBuilder text, AccessibilityReport report, string title, string column, Func<AccessibilityCriterionResult, string> number)
    {
        _ = text.Append("\n## ").Append(title).Append("\n\n| ").Append(column).Append(" | Name | Level | Status | Findings |\n|---|---|---|---|---:|\n");
        foreach (AccessibilityCriterionResult criterion in report.Criteria)
        {
            string status = criterion.Status switch
            {
                AccessibilityStatus.Pass => "pass",
                AccessibilityStatus.Fail => "fail",
                AccessibilityStatus.NotApplicable => "not applicable",
                _ => "needs review",
            };
            _ = text.Append(CultureInfo.InvariantCulture, $"| {number(criterion)} | {criterion.Name} | {criterion.Level} | {status} | {criterion.Findings.Count} |\n");
        }
    }
}
