// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Packaging.Detection;

/// <summary>
/// The format that <see cref="FormatDetector"/> recognized from the content of an input (spec 06 sections 3.6 and 6.12, FR-PKG-400,
/// FR-PKG-408). Only the members from <see cref="Pptx"/> to <see cref="Fodp"/> are presentations that PowerSharp can read; the others
/// let a caller give a precise error or route the input to an importer.
/// </summary>
public enum DetectedFormat
{
    /// <summary>The content matches no known format (the evidence says what was looked at).</summary>
    Unknown,

    /// <summary>PowerPoint presentation (OOXML, <c>.pptx</c>).</summary>
    Pptx,

    /// <summary>Macro-enabled PowerPoint presentation (<c>.pptm</c>).</summary>
    Pptm,

    /// <summary>PowerPoint slide show (<c>.ppsx</c>).</summary>
    Ppsx,

    /// <summary>Macro-enabled PowerPoint slide show (<c>.ppsm</c>).</summary>
    Ppsm,

    /// <summary>PowerPoint template (<c>.potx</c>).</summary>
    Potx,

    /// <summary>Macro-enabled PowerPoint template (<c>.potm</c>).</summary>
    Potm,

    /// <summary>Presentation in the flat OPC XML form (<c>pkg:package</c>).</summary>
    FlatOpcPresentation,

    /// <summary>PowerPoint 97 to 2003 presentation (binary, <c>.ppt</c>).</summary>
    Ppt,

    /// <summary>PowerPoint 97 to 2003 slide show (binary, <c>.pps</c>); the extension tells it from <see cref="Ppt"/>.</summary>
    Pps,

    /// <summary>PowerPoint 97 to 2003 template (binary, <c>.pot</c>); the extension tells it from <see cref="Ppt"/>.</summary>
    Pot,

    /// <summary>PowerPoint 95 presentation (binary, read-only support).</summary>
    Ppt95,

    /// <summary>OpenDocument presentation (<c>.odp</c>).</summary>
    Odp,

    /// <summary>OpenDocument presentation template (<c>.otp</c>).</summary>
    Otp,

    /// <summary>Flat OpenDocument presentation (<c>.fodp</c>).</summary>
    Fodp,

    /// <summary>A password-protected OOXML package in a compound file (<c>EncryptionInfo</c> and <c>EncryptedPackage</c>).</summary>
    EncryptedOoxml,

    /// <summary>A password-protected binary PowerPoint presentation (the <c>Current User</c> header token says encrypted).</summary>
    EncryptedPpt,

    /// <summary>Word document (OOXML); not a presentation.</summary>
    Docx,

    /// <summary>Excel workbook (OOXML); not a presentation.</summary>
    Xlsx,

    /// <summary>Another OOXML package (not WordprocessingML, SpreadsheetML or PresentationML); not a presentation.</summary>
    OtherOoxml,

    /// <summary>Word 97 to 2003 document (binary); not a presentation.</summary>
    Doc,

    /// <summary>Excel 97 to 2003 workbook (binary); not a presentation.</summary>
    Xls,

    /// <summary>Another compound file; not a presentation.</summary>
    OtherCfb,

    /// <summary>An OpenDocument package of another type (text, spreadsheet, graphics and so on); not a presentation.</summary>
    OtherOdf,

    /// <summary>PDF document.</summary>
    Pdf,

    /// <summary>HTML document.</summary>
    Html,

    /// <summary>Rich Text Format document.</summary>
    Rtf,

    /// <summary>Keynote package (recognized, not supported).</summary>
    Keynote,

    /// <summary>
    /// A file that the media sniffer recognizes: an image, but also a font, audio, video or another media file (spec 06 section 6.13).
    /// <see cref="DetectionResult.MediaType"/> says which.
    /// </summary>
    Image,

    /// <summary>A ZIP archive that is none of the above.</summary>
    OtherZip,
}

/// <summary>The kind of container that holds the content of a detected input (spec 06 section 3.6).</summary>
public enum ContainerKind
{
    /// <summary>No container could be determined.</summary>
    None,

    /// <summary>A ZIP archive (OPC, OpenDocument, Keynote or a plain archive).</summary>
    Zip,

    /// <summary>A Compound File Binary (OLE) file.</summary>
    Cfb,

    /// <summary>An XML document (flat OPC, flat OpenDocument) or HTML.</summary>
    Xml,

    /// <summary>A PDF file.</summary>
    Pdf,

    /// <summary>A text-based format that is not XML (RTF).</summary>
    Text,

    /// <summary>A media file that the sniffer recognized by its signature.</summary>
    Image,
}

/// <summary>
/// How sure a detection or a signature match is. <see cref="Low"/> is both a weak match and, together with the media type
/// <c>application/octet-stream</c>, "nothing matched" (FR-PKG-421).
/// </summary>
public enum DetectionConfidence
{
    /// <summary>No evidence at all (the empty input, for example).</summary>
    None,

    /// <summary>Weak or unverified evidence: a signature whose confirming bytes are missing, or only the container signature.</summary>
    Low,

    /// <summary>A signature was found and, where the bytes allow, confirmed.</summary>
    High,

    /// <summary>A long or multi-field signature, or a classification that the structure of the container confirmed.</summary>
    Certain,
}
