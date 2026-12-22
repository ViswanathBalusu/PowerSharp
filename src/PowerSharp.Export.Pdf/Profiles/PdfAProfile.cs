// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Pdf.Profiles;

/// <summary>
/// What a PDF/A level asks of the writer besides the settings that <see cref="PdfProfileResolver"/> forces, and how it is named in the file
/// (spec 27 FR-PDF-290 to FR-PDF-293, FR-PDF-305, SR-PDF-008; ISO 19005-1 to ISO 19005-3 section 6).
/// </summary>
internal static class PdfAProfile
{
    /// <summary>Gets the part of ISO 19005, 1 to 4, or 0 for none.</summary>
    public static int GetPart(PdfAPart level)
    {
        return level switch
        {
            PdfAPart.A1a or PdfAPart.A1b => 1,
            PdfAPart.A2a or PdfAPart.A2b or PdfAPart.A2u => 2,
            PdfAPart.A3a or PdfAPart.A3b or PdfAPart.A3u => 3,
            PdfAPart.A4 or PdfAPart.A4f or PdfAPart.A4e => 4,
            _ => 0,
        };
    }

    /// <summary>Gets the value of <c>pdfaid:conformance</c>, or <see langword="null"/> for none.</summary>
    public static string? GetConformance(PdfAPart level)
    {
        return level switch
        {
            PdfAPart.A1a or PdfAPart.A2a or PdfAPart.A3a => "A",
            PdfAPart.A1b or PdfAPart.A2b or PdfAPart.A3b => "B",
            PdfAPart.A2u or PdfAPart.A3u => "U",
            PdfAPart.A4f => "F",
            PdfAPart.A4e => "E",
            _ => null,
        };
    }

    /// <summary>Tells whether a compliance needs a structure for assistive technology, and with it a document language (FR-PDF-277, FR-PDF-293).</summary>
    public static bool NeedsStructure(PdfCompliance compliance)
    {
        return compliance.PdfUa != PdfUaPart.None || compliance.Wtpdf != WtpdfConformance.None || GetConformance(compliance.PdfA) == "A";
    }

    /// <summary>Gets the name of a profile in a message or in a file, for example <c>PDF/A-2b</c>.</summary>
    public static string GetName(int part, string? conformance)
    {
        return "PDF/A-" + part.ToString(CultureInfo.InvariantCulture) + conformance?.ToLowerInvariant();
    }

    /// <summary>
    /// Fails for a standard whose rules the writer does not meet by construction, so that no file claims it (FR-PDF-305): PDF/A-4, PDF/UA-2 and
    /// WTPDF, which S27.17 adds.
    /// </summary>
    public static void RequireSupported(PdfCompliance compliance, DiagnosticsReporter? reporter)
    {
        if (GetPart(compliance.PdfA) == 4 || compliance.PdfUa == PdfUaPart.Ua2 || compliance.Wtpdf != WtpdfConformance.None)
        {
            PdfExportException.Throw(
                reporter,
                DiagnosticDescriptors.OptionConflictsWithResolvedProfile,
                "Compliance = " + compliance + " cannot be exported yet: this version does not write everything that the standard needs.");
        }
    }

    /// <summary>Gets the identification that goes into XMP, or <see langword="null"/> when the compliance names no standard.</summary>
    public static XmpIdentification? GetIdentification(PdfCompliance compliance)
    {
        int part = GetPart(compliance.PdfA);
        if (part == 0 && compliance.PdfUa == PdfUaPart.None)
        {
            return null;
        }

        return new XmpIdentification
        {
            PdfAPart = part,
            PdfAConformance = GetConformance(compliance.PdfA),
            PdfARevision = part == 4 ? 2020 : 0,
            PdfUaPart = (int)compliance.PdfUa,
            PdfUaRevision = compliance.PdfUa == PdfUaPart.Ua2 ? 2024 : 0,
        };
    }
}
