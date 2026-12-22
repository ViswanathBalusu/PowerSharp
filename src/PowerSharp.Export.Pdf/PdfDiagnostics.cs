// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Pdf.Security;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Pdf;

/// <summary>Reports what an export cannot do as it was asked to (spec 27 section 8.1). The codes PS2701 to PS2738 come from the diagnostics registry.</summary>
internal static class PdfDiagnostics
{
    private const string False = "false";

    /// <summary>
    /// Reports the options that this version of the library does not apply yet, each once as <c>PS2702</c> with the value that is used. An
    /// entry goes away with the story that writes the feature.
    /// </summary>
    /// <param name="options">The effective options.</param>
    /// <param name="reporter">The reporter.</param>
    public static void ReportPendingOptions(PdfExportOptions options, DiagnosticsReporter reporter)
    {
        // Each entry has the setting, whether the options ask for it, and the value used instead. The story is the one that adds the feature.
        (string Setting, bool Asked, string Value)[] pending =
        [
            ("Tagged", options.Accessibility.Tagged, False), // S27.16
            ("Outlines", options.Navigation.Outlines != PdfOutlineMode.None, nameof(PdfOutlineMode.None)), // S27.13
            ("PageLabels", options.Navigation.PageLabels, False), // S27.13
            ("Links", options.Navigation.Links, False), // S27.12
            ("NamedDestinations", options.Navigation.NamedDestinations, False), // S27.12
            ("PageMode", options.Navigation.PageMode == PdfPageMode.UseOutlines, nameof(PdfPageMode.Auto)), // S27.13
            ("PageTransitions", options.Navigation.PageTransitions, False), // S27.13
            ("CommentsAsAnnotations", options.Navigation.CommentsAsAnnotations, False), // S27.12
            ("PagePerBuildStep", options.PagePerBuildStep, False),
            ("MetafilesAsPng", options.Images.MetafilesAsPng, False), // S27.08
            ("TransparentColor", options.Images.TransparentColor is not null, "null"), // S27.08
            ("EmbedOleData", options.Attachments.EmbedOleData, False), // S27.17
            ("FileAttachmentAnnotations", options.Attachments.FileAttachmentAnnotations, False), // S27.17
        ];
        foreach ((string setting, bool asked, string value) in pending)
        {
            if (asked)
            {
                PdfSecurityHandler.ReportAdjustment(reporter, setting, value);
            }
        }
    }

    /// <summary>Reports the options that turned out to matter for the content of this document and that are not applied yet.</summary>
    /// <param name="options">The effective options.</param>
    /// <param name="writer">The writer after the end of the document.</param>
    /// <param name="reporter">The reporter.</param>
    public static void ReportPendingContent(PdfExportOptions options, PdfDocumentWriter writer, DiagnosticsReporter reporter)
    {
        if (writer.Text.HasColorGlyphs && options.Fonts.ColorGlyphs)
        {
            // T27.10.05 needs the color tables of the fonts (S12.16).
            PdfSecurityHandler.ReportAdjustment(reporter, "ColorGlyphs", False);
        }

        if (writer.Images is { ImageCount: > 0 } images
            && (options.Images.Compression is PdfImageCompression.Jpeg or PdfImageCompression.Smallest || images.HasJpegSource)
            && options.Images.Compression != PdfImageCompression.Lossless)
        {
            PdfSecurityHandler.ReportAdjustment(reporter, "Compression", nameof(PdfImageCompression.Lossless));
        }

        if (writer.Images is { HasJpegSource: true } && options.Images.PassThroughJpeg)
        {
            PdfSecurityHandler.ReportAdjustment(reporter, "PassThroughJpeg", False);
        }

        if (writer.ExtensionAssociatedFiles.Count > 0)
        {
            // S27.17 writes them.
            PdfSecurityHandler.ReportAdjustment(reporter, "AssociatedFiles", False);
        }
    }

    /// <summary>Reports a link whose target slide has no page (<c>PS2721</c>, FR-PDF-004, FR-PDF-232).</summary>
    /// <param name="slideIndex">The zero-based position of the slide with the link.</param>
    /// <param name="targetIndex">The zero-based position of the target.</param>
    /// <param name="reporter">The reporter.</param>
    public static void ReportDroppedSlideLink(int slideIndex, int targetIndex, DiagnosticsReporter reporter)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.LinkToSlide;
        if (!reporter.IsEnabled(descriptor))
        {
            return;
        }

        string slide = (slideIndex + 1).ToString(CultureInfo.InvariantCulture);
        string target = (targetIndex + 1).ToString(CultureInfo.InvariantCulture);
        KeyValuePair<string, string>[] arguments = [new("slide", slide), new("target", target)];
        reporter.Report(descriptor, new DiagnosticLocation(SlideIndex: slideIndex), arguments, "PS2721|" + slide + "|" + target);
    }
}
