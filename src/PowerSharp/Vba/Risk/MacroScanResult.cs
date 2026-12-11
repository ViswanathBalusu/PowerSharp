// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Vba.Risk;

/// <summary>
/// The outcome of a <see cref="MacroScanner"/> run: the findings in a deterministic order and what was scanned (FR-VBA-160, FR-VBA-203).
/// The report of T33.08.03 builds its summary from this.
/// </summary>
public sealed class MacroScanResult
{
    internal MacroScanResult(IReadOnlyList<MacroFinding> findings, int ruleTableVersion, int modulesScanned, bool isTruncated)
    {
        Findings = findings;
        RuleTableVersion = ruleTableVersion;
        ModulesScanned = modulesScanned;
        IsTruncated = isTruncated;
    }

    /// <summary>
    /// Gets the findings, ordered by module (in project order), then by line, then by rule (the order of the rule table). The same source
    /// and the same rule table version always give the same list.
    /// </summary>
    public IReadOnlyList<MacroFinding> Findings { get; }

    /// <summary>Gets the <see cref="MacroRuleTable.Version"/> of the table that produced the findings.</summary>
    public int RuleTableVersion { get; }

    /// <summary>Gets the number of modules that were scanned.</summary>
    public int ModulesScanned { get; }

    /// <summary>
    /// Gets a value indicating whether the scan stopped at <see cref="MacroScanner.MaxFindings"/> findings, so that later modules or lines
    /// were not scanned.
    /// </summary>
    public bool IsTruncated { get; }
}
