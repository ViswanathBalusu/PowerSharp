// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// A native document format that PowerSharp reads or writes (spec 00 section 5, spec 01 section 5). It names the
/// format of a loaded file (<c>LoadOptions.Format</c>, <c>Presentation.SourceFormat</c>) and the target of a save.
/// </summary>
/// <remarks>
/// <para>
/// The members cover the PPTX family (spec 21 section 5.1), the PowerPoint 97-2003 binary formats (spec 22) and the
/// OpenDocument formats (spec 23). Export-only formats (PDF, XPS, SVG, images, HTML, Markdown) are not document
/// formats; they are produced by exporters (<c>IPageExporter</c>).
/// </para>
/// <para>
/// The names and values are stable: they appear in diagnostics, in the JSON of agent views and in test
/// expectations. <see cref="Unknown"/> is zero, so <see langword="default"/> means "not detected".
/// </para>
/// </remarks>
public enum DocumentFormat
{
    /// <summary>
    /// The format is not known: detection found no supported format, or no format has been chosen yet. It is the
    /// result of a failed detection, never a valid target of a save.
    /// </summary>
    Unknown = 0,

    /// <summary>A PowerPoint presentation, <c>.pptx</c> (OPC package, macro-free presentation main part).</summary>
    Pptx = 1,

    /// <summary>A macro-enabled PowerPoint presentation, <c>.pptm</c>.</summary>
    Pptm = 2,

    /// <summary>A PowerPoint slide show, <c>.ppsx</c>.</summary>
    Ppsx = 3,

    /// <summary>A macro-enabled PowerPoint slide show, <c>.ppsm</c>.</summary>
    Ppsm = 4,

    /// <summary>A PowerPoint template, <c>.potx</c>.</summary>
    Potx = 5,

    /// <summary>A macro-enabled PowerPoint template, <c>.potm</c>.</summary>
    Potm = 6,

    /// <summary>A flat OPC XML document (<c>pkg:package</c>) that holds any of the PPTX-family variants, <c>.xml</c>.</summary>
    PptxFlatXml = 7,

    /// <summary>A PowerPoint 97-2003 binary presentation, <c>.ppt</c>.</summary>
    Ppt = 8,

    /// <summary>A PowerPoint 97-2003 binary slide show, <c>.pps</c>.</summary>
    Pps = 9,

    /// <summary>A PowerPoint 97-2003 binary template, <c>.pot</c>.</summary>
    Pot = 10,

    /// <summary>
    /// A PowerPoint 95 binary presentation. It is detected and reported, so that <c>Inspect</c> can name the format
    /// without throwing; reading it is best-effort at most (spec 22 section 4.17, priority P3).
    /// </summary>
    Ppt95 = 11,

    /// <summary>An OpenDocument presentation, <c>.odp</c>.</summary>
    Odp = 12,

    /// <summary>An OpenDocument presentation template, <c>.otp</c>.</summary>
    Otp = 13,

    /// <summary>A flat OpenDocument presentation (single XML file), <c>.fodp</c>.</summary>
    Fodp = 14,
}
