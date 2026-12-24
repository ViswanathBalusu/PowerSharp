// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Inspection;

namespace PowerSharp.SecurityScanning;

/// <summary>Something that a check could not look at. What is in it is not known, so a report without findings says nothing about it.</summary>
public sealed class SecurityScanGap
{
    internal SecurityScanGap(SecurityCheck check, string reason, IEnumerable<ElementRef>? refs = null, IEnumerable<string>? partNames = null)
    {
        Check = check;
        Reason = reason;
        Refs = Array.AsReadOnly(InspectionOrder.SortDistinct<ElementRef>(refs is null ? [] : [.. refs], static r => r.ToString()));
        PartNames = Array.AsReadOnly(InspectionOrder.SortDistinct<string>(partNames is null ? [] : [.. partNames], static name => name));
    }

    /// <summary>Gets the check that has the gap.</summary>
    public SecurityCheck Check { get; }

    /// <summary>Gets what was not examined and why, in English.</summary>
    public string Reason { get; }

    /// <summary>Gets the refs of the elements concerned; empty when there is none.</summary>
    public IReadOnlyList<ElementRef> Refs { get; }

    /// <summary>Gets the names of the parts concerned; empty when they are not known.</summary>
    public IReadOnlyList<string> PartNames { get; }
}

/// <summary>
/// What <see cref="SecurityScanner.ScanSecurity"/> checked, what it found and what it could not look at. It is a list of facts and no verdict: a report without
/// findings does not say that a file is safe (<see cref="Notice"/>).
/// </summary>
public sealed class SecurityScanReport
{
    /// <summary>The statement that every report carries: what the scan is and what it is not.</summary>
    public const string StaticScanNotice =
        "This is a static scan of the listed checks. Nothing was run, opened or fetched. It is no verdict and not exhaustive: a finding does not prove that the file is "
        + "harmful, and no findings do not prove that it is safe.";

    internal SecurityScanReport(IEnumerable<SecurityCheck> checks, IReadOnlyCollection<SecurityFinding> findings, IEnumerable<SecurityScanGap> gaps, int maxFindings)
    {
        Checks = Array.AsReadOnly<SecurityCheck>([.. checks.Distinct().Order()]);
        TotalFindings = findings.Count;
        IEnumerable<SecurityFinding> kept = findings.Order(Comparer<SecurityFinding>.Create(SecurityFinding.Compare));
        if (findings.Count > maxFindings)
        {
            // Both sorts are stable, so equal inputs keep the same findings.
            kept = kept.OrderByDescending(static finding => finding.Severity).Take(maxFindings).Order(Comparer<SecurityFinding>.Create(SecurityFinding.Compare));
        }

        Findings = new ReadOnlyCollection<SecurityFinding>([.. kept]);
        Gaps = new ReadOnlyCollection<SecurityScanGap>([.. gaps.OrderBy(static gap => gap.Check)]);
    }

    /// <summary>Gets the statement that the report is no verdict: <see cref="StaticScanNotice"/>.</summary>
    public string Notice { get; } = StaticScanNotice;

    /// <summary>Gets the checks that ran. A check that is not listed says nothing about the file.</summary>
    public IReadOnlyList<SecurityCheck> Checks { get; }

    /// <summary>Gets the findings, ordered by check, then by rule, then by place.</summary>
    public IReadOnlyList<SecurityFinding> Findings { get; }

    /// <summary>Gets what the checks could not look at, ordered by check.</summary>
    public IReadOnlyList<SecurityScanGap> Gaps { get; }

    /// <summary>Gets how many findings there were before <see cref="ScanOptions.MaxFindings"/> was applied.</summary>
    public int TotalFindings { get; }

    /// <summary>Gets a value indicating whether <see cref="Findings"/> leaves findings out because of <see cref="ScanOptions.MaxFindings"/>.</summary>
    public bool IsTruncated => TotalFindings > Findings.Count;
}
