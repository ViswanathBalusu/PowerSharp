// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.SecurityScanning.Checks;

namespace PowerSharp.SecurityScanning;

/// <summary>
/// The static security scan of a deck (spec 40 section 4.11): macros, embedded programs, ActiveX controls, links, fonts and damaged or oversized parts.
/// </summary>
public static class SecurityScanner
{
    /// <summary>
    /// Scans a deck for content that can harm whoever opens it in an office application (FR-ENH-200). The scan reads and never acts: no macro runs, no object is
    /// activated, no link is followed, nothing is fetched or written, and at most the first 64 KiB of each embedded object are read (FR-ENH-201, NFR-ENH-008).
    /// </summary>
    /// <param name="presentation">The deck. Neither the deck nor what a later save writes is changed.</param>
    /// <param name="options">What to check, or <see langword="null"/> for <see cref="ScanOptions.Default"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// What was checked, found and not looked at. The report is no verdict: <see cref="SecurityScanReport.Notice"/>. The findings about the model describe the deck as
    /// it is now; those about parts that the model does not hold, and <see cref="SecurityCheck.PackageHealth"/>, describe the file that it was loaded from.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The options are not valid.</exception>
    /// <exception cref="OperationCanceledException">The scan was cancelled.</exception>
    public static SecurityScanReport ScanSecurity(this Presentation presentation, ScanOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        options ??= ScanOptions.Default;
        options.Validate();

        var context = new ScanContext(presentation, options, cancellationToken);
        foreach (SecurityCheck check in new SortedSet<SecurityCheck>(options.Checks))
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (check)
            {
                case SecurityCheck.Macros:
                    VbaChecks.Run(context);
                    break;
                case SecurityCheck.EmbeddedObjects:
                    OlePackageChecks.Run(context);
                    break;
                case SecurityCheck.ActiveXControls:
                    ActiveContentChecks.FindControls(context);
                    break;
                case SecurityCheck.ExternalLinks:
                    ActiveContentChecks.FindExternalLinks(context);
                    break;
                case SecurityCheck.Hyperlinks:
                    HyperlinkChecks.Run(context);
                    break;
                case SecurityCheck.EmbeddedFonts:
                    PackageHealthChecks.FindRestrictedFonts(context);
                    break;
                default:
                    PackageHealthChecks.FindUnhealthyParts(context);
                    break;
            }
        }

        return new SecurityScanReport(options.Checks, context.Findings, context.Gaps, options.MaxFindings);
    }
}

/// <summary>What the checks of one scan share: the deck, the options and what was found so far.</summary>
internal sealed class ScanContext(Presentation presentation, ScanOptions options, CancellationToken cancellationToken)
{
    /// <summary>What the name of a rule without a code starts with.</summary>
    internal const string RulePrefix = "security.";

    public Presentation Presentation { get; } = presentation;

    public ScanOptions Options { get; } = options;

    public CancellationToken CancellationToken { get; } = cancellationToken;

    public List<SecurityFinding> Findings { get; } = [];

    public List<SecurityScanGap> Gaps { get; } = [];
}
