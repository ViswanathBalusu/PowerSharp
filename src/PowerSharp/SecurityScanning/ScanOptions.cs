// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;

namespace PowerSharp.SecurityScanning;

/// <summary>What <see cref="SecurityScanner.ScanSecurity"/> checks and how much it reports.</summary>
public sealed record ScanOptions : OptionsBase
{
    /// <summary>The default of <see cref="MaxPartBytes"/>: 100 MiB.</summary>
    public const long DefaultMaxPartBytes = 100L * 1024 * 1024;

    /// <summary>The default of <see cref="MaxFindings"/>.</summary>
    public const int DefaultMaxFindings = 10_000;

    /// <summary>Gets the default options: every check.</summary>
    public static ScanOptions Default { get; } = new();

    /// <summary>Gets every check, in the order of the report.</summary>
    public static IReadOnlyList<SecurityCheck> AllChecks => SecurityChecks.All;

    /// <summary>Gets the checks to run. The order does not matter, and a check that is given twice runs once.</summary>
    public IReadOnlyList<SecurityCheck> Checks { get; init; } = SecurityChecks.All;

    /// <summary>Gets the size in bytes above which a part of the file is reported as oversized.</summary>
    public long MaxPartBytes { get; init; } = DefaultMaxPartBytes;

    /// <summary>
    /// Gets the most findings that a report holds. When there are more, the most severe ones stay and <see cref="SecurityScanReport.IsTruncated"/> says so.
    /// </summary>
    public int MaxFindings { get; init; } = DefaultMaxFindings;

    /// <inheritdoc/>
    public override void Validate()
    {
        RequireNotNull(Checks, nameof(Checks));
        if (Checks.Count == 0)
        {
            ThrowInvalid(nameof(Checks), "The list must select at least one check.");
        }

        foreach (SecurityCheck check in Checks)
        {
            if (!Enum.IsDefined(check))
            {
                ThrowInvalid(nameof(Checks), FormattableString.Invariant($"The value {(int)check} is not a member of SecurityCheck."));
            }
        }

        if (MaxPartBytes < 0)
        {
            ThrowInvalid(nameof(MaxPartBytes), "The value must not be negative.");
        }

        if (MaxFindings < 1)
        {
            ThrowInvalid(nameof(MaxFindings), "The value must be at least 1.");
        }
    }
}
