// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Accessibility;

/// <summary>The JSON of an <see cref="AccessibilityReport"/> (spec 40 FR-ENH-906). Its schema is published as <c>accessibility-report</c>; the members are written in declaration order.</summary>
internal sealed class AccessibilityReportJson
{
    /// <summary>The name of the schema document.</summary>
    internal const string SchemaName = "accessibility-report";

    [JsonConverter(typeof(AccessibilityStandardConverter))]
    public required AccessibilityStandard Standard { get; init; }

    public required string Edition { get; init; }

    public required string Layout { get; init; }

    public required AccessibilitySummaryJson Summary { get; init; }

    public required IReadOnlyList<AccessibilityCriterionJson> Criteria { get; init; }

    public required long Version { get; init; }

    internal static AccessibilityReportJson From(AccessibilityReport report, OperationRegistry registry, AccessibilityStandard standard)
    {
        bool isWcag = standard == AccessibilityStandard.Wcag22;
        return new AccessibilityReportJson
        {
            Standard = standard,
            Edition = isWcag ? report.WcagEdition : report.En301549Edition,
            Layout = report.IsLayoutAvailable ? "available" : "unavailable",
            Summary = new AccessibilitySummaryJson
            {
                Pass = report.Count(AccessibilityStatus.Pass),
                Fail = report.Count(AccessibilityStatus.Fail),
                NotApplicable = report.Count(AccessibilityStatus.NotApplicable),
                NeedsReview = report.Count(AccessibilityStatus.NeedsReview),
            },
            Criteria = [.. report.Criteria.Select(criterion => new AccessibilityCriterionJson
            {
                Id = isWcag ? criterion.Id : criterion.Clause,
                Equivalent = isWcag ? criterion.Clause : criterion.Id,
                Name = criterion.Name,
                Level = criterion.Level,
                Status = criterion.Status,
                Reason = criterion.Reason,
                Findings = criterion.Findings.Count == 0 ? null : [.. criterion.Findings.Select(finding => LintFindingJson.From(finding, registry))],
            })],
            Version = report.Version,
        };
    }

    /// <summary>Adds the descriptions of the schema.</summary>
    internal static SchemaConstraints AddTo(SchemaConstraints constraints)
    {
        return constraints.Combine(SchemaConstraints.Create(
            null,
            [
                Describe<AccessibilityReportJson>("standard", "The standard whose numbers are the id of the criteria."),
                Describe<AccessibilityReportJson>("edition", "The edition of the standard."),
                Describe<AccessibilityReportJson>("layout", "Whether text layout was available. Without it, contrast and other layout rules did not run and their criteria need review.", "\"enum\": [\"available\", \"unavailable\"]"),
                Describe<AccessibilityReportJson>("summary", "How many criteria have each status."),
                Describe<AccessibilityReportJson>("criteria", "The criteria of the levels A and AA that a deck can meet or break, in the order of the standard."),
                Describe<AccessibilityReportJson>("version", "The version of the presentation that was checked."),
                Describe<AccessibilityCriterionJson>("equivalent", "The number of the same requirement in the other standard."),
                Describe<AccessibilityCriterionJson>("level", "The conformance level.", "\"enum\": [\"A\", \"AA\"]"),
                Describe<AccessibilityCriterionJson>("status", "fail: a rule has findings. notApplicable: the deck has nothing the criterion applies to. needsReview: a person has to look. pass: the automatic rules found nothing, which is no proof of conformance."),
                Describe<AccessibilityCriterionJson>("reason", "Why the criterion needs review."),
                Describe<AccessibilityCriterionJson>("findings", "The lint findings of a failed criterion. suggestedOps can be sent to Apply as they are."),
            ]));
    }

    private static SchemaConstraint Describe<T>(string property, string description, string? more = null)
    {
        return new SchemaConstraint(typeof(T), property, "{ " + (more is null ? string.Empty : more + ", ") + "\"description\": \"" + description + "\" }");
    }
}

/// <summary>How many criteria have each status.</summary>
internal sealed class AccessibilitySummaryJson
{
    public required int Pass { get; init; }

    public required int Fail { get; init; }

    public required int NotApplicable { get; init; }

    public required int NeedsReview { get; init; }
}

/// <summary>The JSON of an <see cref="AccessibilityCriterionResult"/>.</summary>
internal sealed class AccessibilityCriterionJson
{
    public required string Id { get; init; }

    public required string Equivalent { get; init; }

    public required string Name { get; init; }

    public required string Level { get; init; }

    [JsonConverter(typeof(AccessibilityStatusConverter))]
    public required AccessibilityStatus Status { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Reason { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<LintFindingJson>? Findings { get; init; }
}

internal sealed class AccessibilityStandardConverter() : JsonStringEnumConverter<AccessibilityStandard>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class AccessibilityStatusConverter() : JsonStringEnumConverter<AccessibilityStatus>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
