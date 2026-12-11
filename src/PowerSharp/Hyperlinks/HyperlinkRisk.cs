// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// What following a hyperlink would reach, as <see cref="Hyperlink.Classify"/> reports it (spec 07 FR-DOM-229), so that callers
/// and the security scan of chapter 40 can filter actions without parsing URIs themselves. The values are classes, not a severity
/// scale. PowerSharp never follows any of them (spec 07 section 8.3).
/// </summary>
public enum HyperlinkRisk
{
    /// <summary>
    /// The link stays inside the presentation or acts on the object it is on: no action, slide jumps, custom shows, media,
    /// OLE verbs, and a URL that only names a fragment of the same document.
    /// </summary>
    Internal = 0,

    /// <summary>
    /// A URL with a scheme that is not a file or unsafe scheme: <c>http</c>, <c>https</c>, <c>ftp</c>, <c>mailto</c> and every
    /// other scheme that an operating system hands to a protocol handler.
    /// </summary>
    ExternalWeb,

    /// <summary>
    /// A file or another presentation: the <c>file</c> scheme, a drive-letter or UNC path, or a relative reference, which
    /// the file system resolves against the location of the presentation.
    /// </summary>
    ExternalFile,

    /// <summary>A link that runs a program (<see cref="HyperlinkActionType.Program"/>).</summary>
    Program,

    /// <summary>A link that runs a macro (<see cref="HyperlinkActionType.Macro"/>).</summary>
    Macro,

    /// <summary>
    /// A URL with the scheme <c>javascript</c>, <c>vbscript</c> or <c>data</c>, which <see cref="Hyperlink.ToUrl"/> refuses
    /// by default (FR-DOM-228).
    /// </summary>
    UnsafeScheme,
}
