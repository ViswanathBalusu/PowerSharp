// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Accessibility;
using PowerSharp.AgentInterface.Enhancements;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Reporting.Sarif;

namespace PowerSharp.AgentInterface.Tools;

/// <summary>What <see cref="CheckAccessibilityTool"/> answers: a report, or the error of an invalid request.</summary>
public sealed class CheckAccessibilityResult
{
    internal CheckAccessibilityResult(string? report, string? errorCode, string? jsonPointer, string? errorMessage)
    {
        Report = report;
        ErrorCode = errorCode;
        JsonPointer = jsonPointer;
        ErrorMessage = errorMessage;
    }

    /// <summary>Gets the report: JSON of the schema <c>accessibility-report</c> or a SARIF log, or <see langword="null"/> when the request is invalid.</summary>
    public string? Report { get; }

    /// <summary>Gets <c>PSA3805</c> when the request is invalid, else <see langword="null"/>.</summary>
    public string? ErrorCode { get; }

    /// <summary>Gets the JSON Pointer of the error in the request, such as <c>/standard</c>.</summary>
    public string? JsonPointer { get; }

    /// <summary>Gets what is wrong with the request.</summary>
    public string? ErrorMessage { get; }
}

/// <summary>
/// The read-only, idempotent tool <c>checkAccessibility</c> (spec 40 section 12, FR-ENH-220, FR-ENH-903; spec 35 NFR-NFR-218): how a deck meets WCAG 2.2 and
/// EN 301 549, criterion by criterion. A host resolves deck handles to presentations.
/// </summary>
public static class CheckAccessibilityTool
{
    /// <summary>Checks a deck.</summary>
    /// <param name="presentation">The deck, which is not changed.</param>
    /// <param name="standard"><c>wcag22</c> (the default) or <c>en301549</c>: whose numbers name the criteria.</param>
    /// <param name="format"><c>json</c> (the default) or <c>sarif</c>, which lists the findings of the failed criteria each with its criterion.</param>
    /// <param name="rules">The lint rules, or <see langword="null"/> for the core rules. With the module of <c>PowerSharp.Rendering</c> contrast is checked too.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The report, or the error of the request.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static CheckAccessibilityResult Run(
        Presentation presentation,
        string? standard = null,
        string? format = null,
        LintRuleRegistry? rules = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        AccessibilityStandard chosen;
        switch (standard)
        {
            case null or "wcag22":
                chosen = AccessibilityStandard.Wcag22;
                break;
            case "en301549":
                chosen = AccessibilityStandard.En301549;
                break;
            default:
                return Error("/standard", "'" + MessageText.Sanitize(standard) + "' is not a standard. The standards are wcag22, en301549.");
        }

        if (!ReportFormats.TryParse(format, out ReportFormat written, out string wrong))
        {
            return Error(ReportFormats.Pointer, wrong);
        }

        AccessibilityReport report = new AccessibilityReporter(rules ?? LintRuleRegistry.Core).Create(presentation, null, cancellationToken);
        return new CheckAccessibilityResult(
            written == ReportFormat.Sarif ? report.ToSarif(chosen, new SarifOptions { Presentation = presentation }) : report.ToJson(OperationRegistry.Core, chosen), null, null, null);
    }

    private static CheckAccessibilityResult Error(string pointer, string message)
    {
        return new CheckAccessibilityResult(null, PsaCodes.SchemaViolation, pointer, PsaCodes.Format(PsaCodes.SchemaViolation, message));
    }
}
