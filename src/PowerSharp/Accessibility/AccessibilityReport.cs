// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Accessibility;

/// <summary>What the check of one accessibility criterion gave (spec 40 FR-ENH-220).</summary>
/// <remarks>The values are stable: new ones are only ever appended.</remarks>
public enum AccessibilityStatus
{
    /// <summary>Every rule of the criterion ran and found nothing. A rule cannot see everything, so this is no proof of conformance.</summary>
    Pass = 0,

    /// <summary>A rule of the criterion has a finding.</summary>
    Fail = 1,

    /// <summary>The deck has nothing that the criterion applies to.</summary>
    NotApplicable = 2,

    /// <summary>A person has to look: no rule tests the criterion, or a rule that tests it could not run.</summary>
    NeedsReview = 3,
}

/// <summary>The standard whose numbers name the criteria of a written <see cref="AccessibilityReport"/>.</summary>
public enum AccessibilityStandard
{
    /// <summary>WCAG 2.2: success criteria such as <c>1.1.1</c>.</summary>
    Wcag22 = 0,

    /// <summary>EN 301 549: clauses for documents that are no web pages, such as <c>10.1.1.1</c>.</summary>
    En301549 = 1,
}

/// <summary>The result of one criterion of an <see cref="AccessibilityReport"/>.</summary>
public sealed class AccessibilityCriterionResult
{
    internal AccessibilityCriterionResult(AccessibilityCriterion criterion, AccessibilityStatus status, string? reason, LintFinding[] findings)
    {
        Id = criterion.Id;
        Clause = criterion.Clause;
        Name = criterion.Name;
        Level = criterion.Level;
        Rules = criterion.Rules;
        Status = status;
        Reason = reason;
        Findings = findings.AsReadOnly();
    }

    /// <summary>Gets the number of the WCAG 2.2 success criterion, for example <c>1.1.1</c>.</summary>
    public string Id { get; }

    /// <summary>Gets the clause of EN 301 549 with the same requirement, for example <c>10.1.1.1</c>.</summary>
    public string Clause { get; }

    /// <summary>Gets the name of the success criterion.</summary>
    public string Name { get; }

    /// <summary>Gets the conformance level, <c>A</c> or <c>AA</c>.</summary>
    public string Level { get; }

    /// <summary>Gets the codes of the lint rules that test the criterion; empty when only a person can.</summary>
    public IReadOnlyList<string> Rules { get; }

    /// <summary>Gets the result.</summary>
    public AccessibilityStatus Status { get; }

    /// <summary>Gets why the criterion needs review, or <see langword="null"/> for another status.</summary>
    public string? Reason { get; }

    /// <summary>Gets the findings of the rules, with refs and suggested operations, in the order of a <see cref="LintReport"/>.</summary>
    public IReadOnlyList<LintFinding> Findings { get; }
}

/// <summary>
/// How a deck meets the success criteria of WCAG 2.2 and the clauses of EN 301 549, criterion by criterion (spec 40 FR-ENH-220, spec 35 NFR-NFR-218).
/// <see cref="AccessibilityReporter"/> makes it.
/// </summary>
/// <remarks>The report helps to document conformance. It does not replace the review by a person: automatic rules cover a part of each criterion.</remarks>
public sealed class AccessibilityReport
{
    internal AccessibilityReport(long version, bool isLayoutAvailable, AccessibilityCriterionResult[] criteria)
    {
        Version = version;
        IsLayoutAvailable = isLayoutAvailable;
        Criteria = criteria.AsReadOnly();
    }

    /// <summary>Gets the edition of WCAG, <c>2.2</c>.</summary>
    public string WcagEdition { get; } = CriterionCatalog.WcagVersion;

    /// <summary>Gets the edition of EN 301 549, for example <c>3.2.1</c>.</summary>
    public string En301549Edition { get; } = CriterionCatalog.En301549Version;

    /// <summary>Gets the <see cref="Presentation.Version"/> that was checked.</summary>
    public long Version { get; }

    /// <summary>Gets a value indicating whether text layout was available, so that contrast and the other layout rules ran.</summary>
    public bool IsLayoutAvailable { get; }

    /// <summary>Gets the criteria of the levels A and AA that a deck can meet or break, in the order of the standard.</summary>
    public IReadOnlyList<AccessibilityCriterionResult> Criteria { get; }

    /// <summary>Counts the criteria with a status.</summary>
    /// <param name="status">The status.</param>
    /// <returns>The number of criteria.</returns>
    public int Count(AccessibilityStatus status)
    {
        return Criteria.Count(criterion => criterion.Status == status);
    }

    /// <summary>
    /// Returns the report as compact JSON, which the schema <c>accessibility-report</c> describes. The findings are those of <see cref="LintFinding.ToJson"/>, so an
    /// agent can send their <c>suggestedOps</c> back as they are. The same report always gives the same text.
    /// </summary>
    /// <param name="registry">The registry of the operations that the host knows.</param>
    /// <param name="standard">The standard whose numbers are the <c>id</c> of the criteria; the number in the other standard is <c>equivalent</c>.</param>
    /// <returns>The JSON text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="standard"/> is not a defined value.</exception>
    /// <exception cref="ArgumentException">A suggested operation has a type that <paramref name="registry"/> does not know.</exception>
    public string ToJson(OperationRegistry registry, AccessibilityStandard standard = AccessibilityStandard.Wcag22)
    {
        ArgumentNullException.ThrowIfNull(registry);
        if (!Enum.IsDefined(standard))
        {
            throw new ArgumentOutOfRangeException(nameof(standard), standard, "The standard is not a defined value.");
        }

        return LintJsonWriter.Write(this, registry, standard);
    }
}
