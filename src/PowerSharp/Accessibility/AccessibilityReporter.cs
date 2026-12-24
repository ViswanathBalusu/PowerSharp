// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Accessibility;

/// <summary>
/// Checks a deck against the success criteria of WCAG 2.2 and the clauses of EN 301 549 with the lint rules that test them (spec 40 FR-ENH-220, spec 35
/// NFR-NFR-218).
/// </summary>
/// <remarks>
/// A criterion <see cref="AccessibilityStatus.Fail">fails</see> when one of its rules has a finding. Otherwise it is not applicable when the deck has nothing
/// that it applies to, needs review when no rule tests it or a rule could not run, and passes in the other cases. Contrast and the other criteria that need text
/// layout are only tested with the rules of <c>PowerSharp.Rendering</c>: give a registry that has its module and a measurement service. The reporter has no state
/// and is safe to use from several threads.
/// </remarks>
/// <example>
/// <code>
/// AccessibilityReport report = new AccessibilityReporter().Create(presentation);
/// foreach (AccessibilityCriterionResult criterion in report.Criteria.Where(c => c.Status == AccessibilityStatus.Fail))
/// {
///     Console.WriteLine($"{criterion.Id} {criterion.Name}: {criterion.Findings.Count}");
/// }
/// </code>
/// </example>
public sealed class AccessibilityReporter
{
    private readonly DeckLinter _linter;

    /// <summary>Creates a reporter with the core rules, which need no text layout.</summary>
    public AccessibilityReporter()
        : this(LintRuleRegistry.Core)
    {
    }

    /// <summary>Creates a reporter with the rules of a registry.</summary>
    /// <param name="registry">The registry; rules that test no criterion are not run.</param>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/> is <see langword="null"/>.</exception>
    public AccessibilityReporter(LintRuleRegistry registry)
    {
        _linter = new DeckLinter(registry);
    }

    /// <summary>Checks a presentation.</summary>
    /// <param name="presentation">The presentation, which is not changed.</param>
    /// <param name="limits">The limits of the run, or <see langword="null"/> for <see cref="ResourceLimits.Server"/>.</param>
    /// <param name="cancellationToken">A token that cancels the run.</param>
    /// <returns>The report.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="limits"/> is invalid.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="presentation"/> was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    /// <exception cref="ResourceLimitExceededException">The run took longer than <see cref="ResourceLimits.MaxDuration"/> (PS0512).</exception>
    public AccessibilityReport Create(Presentation presentation, ResourceLimits? limits = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        var enabled = new Dictionary<string, LintRuleSettings>(StringComparer.Ordinal);
        foreach (string rule in CriterionCatalog.All.SelectMany(static criterion => criterion.Rules))
        {
            enabled[rule] = new LintRuleSettings { Enabled = true };
        }

        var options = new LintOptions { Rules = enabled, OnlyEnabledRules = true, Limits = limits ?? ResourceLimits.Server };
        LintReport lint = _linter.Lint(presentation, options, cancellationToken);
        ILookup<string, LintFinding> findings = lint.Findings.ToLookup(static finding => finding.RuleId, StringComparer.Ordinal);
        var notRun = new HashSet<string>(
            lint.Notes.Where(static note => note.Kind is LintNoteKind.LayoutUnavailable or LintNoteKind.RuleNotRegistered or LintNoteKind.RuleFailed).Select(static note => note.RuleId).OfType<string>(),
            StringComparer.Ordinal);
        HashSet<AccessibilitySubject> content = DeckContentCensus.Of(presentation, cancellationToken);

        var results = new List<AccessibilityCriterionResult>(CriterionCatalog.All.Count);
        foreach (AccessibilityCriterion criterion in CriterionCatalog.All)
        {
            // The order of the lint report is kept: rules of one criterion are mixed by place.
            LintFinding[] own = criterion.Rules.Any(findings.Contains)
                ? [.. lint.Findings.Where(finding => criterion.Rules.Contains(finding.RuleId, StringComparer.Ordinal))]
                : [];
            string[] missing = [.. criterion.Rules.Where(notRun.Contains)];
            (AccessibilityStatus status, string? reason) = (own.Length, content.Contains(criterion.AppliesTo), criterion.IsManual, missing.Length) switch
            {
                ( > 0, _, _, _) => (AccessibilityStatus.Fail, null),
                (_, false, _, _) => (AccessibilityStatus.NotApplicable, null),
                (_, _, true, _) => (AccessibilityStatus.NeedsReview, "No automatic rule tests this criterion."),
                (_, _, _, > 0) => (AccessibilityStatus.NeedsReview, "Rules that did not run: " + string.Join(", ", missing) + "."),
                _ => (AccessibilityStatus.Pass, (string?)null),
            };
            results.Add(new AccessibilityCriterionResult(criterion, status, reason, own));
        }

        return new AccessibilityReport(lint.Version, lint.IsLayoutAvailable, [.. results]);
    }
}
