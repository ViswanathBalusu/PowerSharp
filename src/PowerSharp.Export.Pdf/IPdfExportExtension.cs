// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Export.Pdf;

/// <summary>
/// The hook through which another chapter extends a PDF export (spec 27 FR-PDF-286): chapter 40 uses it for provenance manifests and
/// AI-disclosure marking. The exporter calls <see cref="OnFinishDocument"/> once, after the last page and before it writes the metadata.
/// </summary>
/// <remarks>
/// The extension can add associated files and XMP properties through the <see cref="PdfExtensionContext"/> and nothing else: it cannot
/// change pages, the information dictionary or the catalog. An addition that the profile forbids fails the export with <c>PS2726</c>.
/// </remarks>
public interface IPdfExportExtension
{
    /// <summary>Called once when every page is written and before the metadata is.</summary>
    /// <param name="context">What the extension can add and the digest of the bytes written so far. It is valid during this call only.</param>
    void OnFinishDocument(PdfExtensionContext context);
}
