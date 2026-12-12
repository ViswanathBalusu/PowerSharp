// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;

namespace PowerSharp.Vba.Risk;

/// <summary>
/// The macro risk report of a VBA project: the findings of a static scan and a summary of them, as data for the security scanner of
/// chapter 40 and for agents (FR-VBA-160, FR-VBA-168).
/// </summary>
/// <remarks>
/// <para>
/// The report is a heuristic and says so in <see cref="Notice"/> (FR-VBA-167, FR-VBA-169): it lists text patterns that macros commonly
/// use to start programs, reach the network or hide code. It is neither a malware verdict nor exhaustive; a report without findings is
/// not proof that a project is safe. Building it never executes, compiles, instantiates or resolves anything (FR-VBA-170).
/// </para>
/// <para>
/// The report is immutable. <see cref="Findings"/> keeps the deterministic order of <see cref="MacroScanResult.Findings"/>, so the same
/// project and the same rule table version always give the same report and the same JSON (FR-VBA-203). The text in a finding
/// (<see cref="MacroFinding.MatchedText"/>, <see cref="MacroFinding.Detail"/>) is copied from the macro source and is untrusted data
/// (FR-VBA-183). <see cref="ToJson"/> writes the report with a source-generated contract that is safe for NativeAOT and trimming; it
/// carries no source text beyond the matched text of the findings.
/// </para>
/// </remarks>
public sealed class MacroRiskReport
{
    /// <summary>The statement that every report carries: what the report is and what it is not.</summary>
    public const string HeuristicNotice =
        "This report is a heuristic static scan of macro source text. It is not a malware verdict and it is not exhaustive: a finding "
        + "does not prove that a macro is malicious, and the absence of findings does not prove that it is safe.";

    private readonly MacroFinding[] _findings;

    private MacroRiskReport(MacroScanResult scan)
    {
        _findings = [.. scan.Findings];
        Summary = MacroRiskSummary.Create(_findings);
        RuleTableVersion = scan.RuleTableVersion;
        ModulesScanned = scan.ModulesScanned;
        IsTruncated = scan.IsTruncated;
    }

    /// <summary>Gets the statement that the report is a heuristic and not a verdict. It is the same text for every report (<see cref="HeuristicNotice"/>).</summary>
    public string Notice { get; } = HeuristicNotice;

    /// <summary>
    /// Gets the version of the rule table that produced the findings (<see cref="MacroRuleTable.Version"/>); the same source and the same
    /// version always give the same findings.
    /// </summary>
    public int RuleTableVersion { get; }

    /// <summary>Gets the number of modules that were scanned.</summary>
    public int ModulesScanned { get; }

    /// <summary>
    /// Gets a value indicating whether the scan stopped at <see cref="MacroScanner.MaxFindings"/> findings, so that later modules or lines
    /// were not scanned and <see cref="Summary"/> counts only what was found before it stopped.
    /// </summary>
    public bool IsTruncated { get; }

    /// <summary>Gets the summary of the findings: the counts per category, the highest severity and the auto-exec-with-capability flag.</summary>
    public MacroRiskSummary Summary { get; }

    /// <summary>
    /// Gets the findings, ordered by module (in project order), then by line, then by rule (the order of the rule table).
    /// </summary>
    public IReadOnlyList<MacroFinding> Findings => _findings;

    /// <summary>Scans <paramref name="project"/> and builds the report of the scan (FR-VBA-160).</summary>
    /// <param name="project">The project whose module sources are scanned.</param>
    /// <param name="ruleTable">The rules to apply, or <see langword="null"/> for <see cref="MacroRuleTable.Default"/>.</param>
    /// <param name="cancellationToken">The cancellation token, honoured as <see cref="MacroScanner.Scan"/> honours it.</param>
    /// <returns>The report.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="project"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The source of a module is longer than the module source limit (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The scan was cancelled.</exception>
    public static MacroRiskReport Analyze(VbaProject project, MacroRuleTable? ruleTable = null, CancellationToken cancellationToken = default)
    {
        return Create(MacroScanner.Scan(project, ruleTable, cancellationToken));
    }

    /// <summary>Builds the report of a scan that was already run.</summary>
    /// <param name="scan">The result of <see cref="MacroScanner.Scan"/>.</param>
    /// <returns>The report.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="scan"/> is <see langword="null"/>.</exception>
    public static MacroRiskReport Create(MacroScanResult scan)
    {
        ArgumentNullException.ThrowIfNull(scan);
        return new MacroRiskReport(scan);
    }

    /// <summary>
    /// Writes the report as JSON with the source-generated contract (FR-VBA-168): camelCase keys in the order of the members, every key
    /// present (<c>detail</c> and <c>highestSeverity</c> are <c>null</c> when there is no value), categories and severities as their
    /// camelCase names (<c>autoExec</c>, <c>shellAndProcess</c>, <c>high</c>), no insignificant white space. The text is the same for
    /// equal reports. The matched text of the findings is untrusted data.
    /// </summary>
    /// <returns>The JSON text.</returns>
    public string ToJson()
    {
        return JsonSerializer.Serialize(this, MacroRiskReportJsonContext.Default.MacroRiskReport);
    }
}
