// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.SecurityScanning;

/// <summary>One group of checks of the security scan (spec 40 FR-ENH-200). The values are explicit and give the order of the findings in a report.</summary>
public enum SecurityCheck
{
    /// <summary>The VBA project: procedures that run on their own (PSL4030) and risky API patterns.</summary>
    Macros = 0,

    /// <summary>Embedded files and OLE packages: programs, scripts and shortcuts (PSL4031), archives and documents with macros.</summary>
    EmbeddedObjects = 1,

    /// <summary>ActiveX controls with their class identifiers.</summary>
    ActiveXControls = 2,

    /// <summary>Links to pictures, media, objects and pages outside the file with their schemes (PSL4032).</summary>
    ExternalLinks = 3,

    /// <summary>Hyperlinks to scripts and local files (PSL4033), links whose text shows another domain (PSL4034) and links that run macros.</summary>
    Hyperlinks = 4,

    /// <summary>Embedded fonts whose license does not allow embedding.</summary>
    EmbeddedFonts = 5,

    /// <summary>Parts that are larger than <see cref="ScanOptions.MaxPartBytes"/>, and what the load repaired, dropped or found damaged.</summary>
    PackageHealth = 6,
}

/// <summary>The members of <see cref="SecurityCheck"/>.</summary>
internal static class SecurityChecks
{
    internal static IReadOnlyList<SecurityCheck> All { get; } = Array.AsReadOnly(Enum.GetValues<SecurityCheck>());
}
