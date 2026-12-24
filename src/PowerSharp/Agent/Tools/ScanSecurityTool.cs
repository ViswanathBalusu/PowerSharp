// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using PowerSharp.AgentInterface.Contracts;
using PowerSharp.AgentInterface.Enhancements;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Reporting;
using PowerSharp.Reporting.Sarif;
using PowerSharp.SecurityScanning;

namespace PowerSharp.AgentInterface.Tools;

/// <summary>What <see cref="ScanSecurityTool"/> answers: a report, or the error of a wrong request.</summary>
public sealed class ScanSecurityResult
{
    internal ScanSecurityResult(string? report, string? errorCode, string? jsonPointer, string? errorMessage)
    {
        Report = report;
        ErrorCode = errorCode;
        JsonPointer = jsonPointer;
        ErrorMessage = errorMessage;
    }

    /// <summary>Gets the report: compact JSON of the schema <c>security-report</c> or a SARIF log, or <see langword="null"/> when the request is invalid.</summary>
    public string? Report { get; }

    /// <summary>Gets <c>PSA3805</c> when the request is invalid, else <see langword="null"/>.</summary>
    public string? ErrorCode { get; }

    /// <summary>Gets the JSON Pointer of the first error in the request, such as <c>/categories/1</c>.</summary>
    public string? JsonPointer { get; }

    /// <summary>Gets what is wrong with the request.</summary>
    public string? ErrorMessage { get; }
}

/// <summary>
/// The read-only, idempotent tool <c>scanSecurity</c> (spec 40 section 12, FR-ENH-200, FR-ENH-900): looks for active content, disguised files and deceptive links. It opens
/// no link and runs nothing, and its report says what was checked and found, never that a file is safe. A host resolves deck handles to presentations.
/// </summary>
public static class ScanSecurityTool
{
    private static readonly Dictionary<string, SecurityCheck> s_checks = CreateChecks();

    /// <summary>Scans a deck.</summary>
    /// <param name="presentation">The deck, which is not changed.</param>
    /// <param name="categories">The names of the checks in camel case, such as <c>macros</c> or <c>hyperlinks</c>, or <see langword="null"/> for all of <see cref="SecurityCheck"/>.</param>
    /// <param name="format"><c>json</c> (the default) or <c>sarif</c>, which has the findings and not what could not be looked at.</param>
    /// <param name="cancellationToken">Stops the scan.</param>
    /// <returns>The report, or the first error of the request.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is canceled.</exception>
    public static ScanSecurityResult Run(Presentation presentation, IReadOnlyList<string>? categories = null, string? format = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ScanOptions options = ScanOptions.Default;
        if (categories is not null)
        {
            if (categories.Count == 0)
            {
                return Error("/categories", "The list of categories is empty.");
            }

            var selected = new List<SecurityCheck>(categories.Count);
            for (int i = 0; i < categories.Count; i++)
            {
                if (categories[i] is not { } name || !s_checks.TryGetValue(name, out SecurityCheck check))
                {
                    return Error(
                        "/categories/" + i.ToString(CultureInfo.InvariantCulture),
                        "'" + MessageText.Sanitize(categories[i] ?? "null") + "' is not a category. The categories are " + string.Join(", ", s_checks.Keys) + ".");
                }

                if (!selected.Contains(check))
                {
                    selected.Add(check);
                }
            }

            options = new ScanOptions { Checks = selected };
        }

        if (!ReportFormats.TryParse(format, out ReportFormat chosen, out string wrong))
        {
            return Error(ReportFormats.Pointer, wrong);
        }

        SecurityScanReport report = presentation.ScanSecurity(options, cancellationToken);
        return new ScanSecurityResult(
            chosen == ReportFormat.Sarif ? report.ToFindings().ToSarif(new SarifOptions { Presentation = presentation }) : SecurityReportContract.ToJson(report), null, null, null);
    }

    private static ScanSecurityResult Error(string pointer, string message)
    {
        return new ScanSecurityResult(null, PsaCodes.SchemaViolation, pointer, PsaCodes.Format(PsaCodes.SchemaViolation, message));
    }

    private static Dictionary<string, SecurityCheck> CreateChecks()
    {
        var checks = new Dictionary<string, SecurityCheck>(StringComparer.Ordinal);
        foreach (SecurityCheck check in ScanOptions.AllChecks)
        {
            checks.Add(JsonNamingPolicy.CamelCase.ConvertName(check.ToString()), check);
        }

        return checks;
    }
}
