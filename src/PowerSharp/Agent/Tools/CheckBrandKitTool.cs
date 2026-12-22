// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Diagnostics.Sarif;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Tools;

/// <summary>How <see cref="CheckBrandKitTool"/> writes its findings (spec 40 FR-ENH-906).</summary>
public enum BrandReportFormat
{
    /// <summary>The compact lint report JSON, with refs and suggested operations.</summary>
    Json,

    /// <summary>A SARIF log.</summary>
    Sarif,
}

/// <summary>What <see cref="CheckBrandKitTool"/> answers: a report, or the error of an invalid kit.</summary>
public sealed class CheckBrandKitResult
{
    internal CheckBrandKitResult(string? report, string? errorCode, string? jsonPointer, string? errorMessage)
    {
        Report = report;
        ErrorCode = errorCode;
        JsonPointer = jsonPointer;
        ErrorMessage = errorMessage;
    }

    /// <summary>Gets the report, or <see langword="null"/> when the kit is invalid.</summary>
    public string? Report { get; }

    /// <summary>Gets <c>PSA4006</c> when the kit is invalid, else <see langword="null"/>.</summary>
    public string? ErrorCode { get; }

    /// <summary>Gets the JSON Pointer of the first error in the request, such as <c>/kit/palette/1</c>.</summary>
    public string? JsonPointer { get; }

    /// <summary>Gets what is wrong with the kit.</summary>
    public string? ErrorMessage { get; }
}

/// <summary>
/// The read-only, idempotent tool <c>checkBrandKit</c> (spec 40 section 12, FR-ENH-102): runs the brand rules PSL4001 to PSL4005 on a
/// deck against a kit given as JSON or derived from a template. A host resolves deck handles to presentations.
/// </summary>
public static class CheckBrandKitTool
{
    private static readonly string[] s_rules = ["PSL4001", "PSL4002", "PSL4003", "PSL4004", "PSL4005"];

    /// <summary>Checks a deck against a kit given as JSON.</summary>
    /// <param name="presentation">The deck, which is not changed.</param>
    /// <param name="kit">The kit JSON, as for <c>applyBrandKit</c>.</param>
    /// <param name="format">How to write the findings.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The report, or the error of the kit.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static CheckBrandKitResult Run(Presentation presentation, JsonElement kit, BrandReportFormat format = BrandReportFormat.Json, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return BrandKitJson.TryRead(kit, out BrandKit? read, out string pointer, out string message)
            ? Check(presentation, read, format, cancellationToken)
            : new CheckBrandKitResult(null, "PSA4006", "/kit" + pointer, "The brand kit is invalid. " + message);
    }

    /// <summary>Checks a deck against the kit derived from a template (<c>fromTemplate</c>).</summary>
    /// <param name="presentation">The deck, which is not changed.</param>
    /// <param name="template">The template, which is not changed.</param>
    /// <param name="format">How to write the findings.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The report.</returns>
    /// <exception cref="ArgumentNullException">A presentation is <see langword="null"/>.</exception>
    public static CheckBrandKitResult RunFromTemplate(Presentation presentation, Presentation template, BrandReportFormat format = BrandReportFormat.Json, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(template);
        return Check(presentation, template.DeriveBrandKit(), format, cancellationToken);
    }

    private static CheckBrandKitResult Check(Presentation presentation, BrandKit kit, BrandReportFormat format, CancellationToken cancellationToken)
    {
        var rules = new Dictionary<string, LintRuleSettings>(StringComparer.Ordinal);
        foreach (string rule in s_rules)
        {
            rules.Add(rule, new LintRuleSettings { Enabled = true });
        }

        LintReport report = new DeckLinter().Lint(presentation, new LintOptions { BrandKit = kit, Rules = rules, OnlyEnabledRules = true }, cancellationToken);
        if (format != BrandReportFormat.Sarif)
        {
            return new CheckBrandKitResult(report.ToJson(OperationRegistry.Core), null, null, null);
        }

        var diagnostics = new List<Diagnostic>(report.Findings.Count);
        foreach (LintFinding finding in report.Findings)
        {
            diagnostics.Add(new Diagnostic
            {
                Code = DiagnosticCode.Parse(finding.RuleId, CultureInfo.InvariantCulture),
                Severity = finding.Severity,
                Category = DiagnosticCategory.Compatibility,
                Message = finding.Message,
                ElementRef = finding.Ref.ToString(),
            });
        }

        return new CheckBrandKitResult(DiagnosticSarifMapper.ToJson(diagnostics), null, null, null);
    }
}
