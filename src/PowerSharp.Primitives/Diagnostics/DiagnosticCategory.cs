// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// What kind of problem a diagnostic reports (FR-DIA-004). The first six values are the warning types of the
/// libraries that PowerSharp replaces; the other seven are added by PowerSharp.
/// </summary>
public enum DiagnosticCategory
{
    /// <summary>The source file is damaged or violates its format; the reader repaired or skipped the damage.</summary>
    SourceCorruption,

    /// <summary>Content was dropped or could not be kept.</summary>
    DataLoss,

    /// <summary>Formatting changed in a way that is visible at first glance.</summary>
    MajorFormattingLoss,

    /// <summary>Formatting changed in a way that is hard to see.</summary>
    MinorFormattingLoss,

    /// <summary>A producer-specific, legacy or non-canonical form was accepted or approximated.</summary>
    Compatibility,

    /// <summary>The source holds content the reader did not expect and preserved or ignored.</summary>
    UnexpectedContent,

    /// <summary>A feature of the source is not implemented.</summary>
    NotImplemented,

    /// <summary>A known limitation of PowerSharp applies.</summary>
    KnownIssue,

    /// <summary>A security-relevant event: encryption, macros, external resources, denied access.</summary>
    Security,

    /// <summary>A resource limit or quota was reached.</summary>
    Limits,

    /// <summary>A digital signature is affected.</summary>
    Signature,

    /// <summary>An obsolete behaviour was used.</summary>
    Obsolete,

    /// <summary>Something that costs time or memory beyond the usual.</summary>
    Performance,
}
