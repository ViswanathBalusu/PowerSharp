// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Security;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Pdf.Profiles;

/// <summary>What is special to PDF/A-4, 4f and 4e (spec 27 FR-PDF-292, FR-PDF-296 to FR-PDF-298; ISO 19005-4).</summary>
/// <remarks>
/// PDF/A-4e is written like PDF/A-4 and only named otherwise: the export makes no 3D or rich-media content. Whether PDF/A-4f has the embedded files that it is for is known when
/// everything else is written, because formulas and the export extension add files.
/// </remarks>
internal static class PdfA4Profile
{
    /// <summary>The value of <c>pdfaid:rev</c>: the year of ISO 19005-4.</summary>
    public const int Revision = 2020;

    /// <summary>The conformance of PDF/A-4f.</summary>
    public const string WithFiles = "F";

    /// <summary>Tells whether an export with these options can have an embedded file.</summary>
    /// <param name="options">The options.</param>
    public static bool MayEmbedFiles(PdfExportOptions options)
    {
        return options.Attachments.EmbedOleData || options.Attachments.FileAttachmentAnnotations || options.Extension is not null
            || options.Accessibility is { Tagged: true, MathMLForFormulas: true };
    }

    /// <summary>Gets the identification that the finished file has: PDF/A-4 instead of PDF/A-4f when no file is embedded (FR-PDF-297), with <c>PS2702</c>.</summary>
    /// <param name="identification">The identification of the profile.</param>
    /// <param name="files">The number of embedded files.</param>
    /// <param name="reporter">The reporter, or <see langword="null"/>.</param>
    /// <returns><paramref name="identification"/> itself when nothing changes.</returns>
    public static XmpIdentification? Settle(XmpIdentification? identification, int files, DiagnosticsReporter? reporter)
    {
        if (identification is not { PdfAPart: 4, PdfAConformance: WithFiles } || files > 0)
        {
            return identification;
        }

        if (reporter is not null)
        {
            PdfSecurityHandler.ReportAdjustment(reporter, "PdfA", nameof(PdfAPart.A4));
        }

        return identification with { PdfAConformance = null };
    }
}
