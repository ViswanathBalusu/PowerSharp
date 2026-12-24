// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Pdf.Security;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;

namespace PowerSharp.Export.Pdf;

/// <summary>Reports what an export cannot do as it was asked to (spec 27 section 8.1). The codes PS2701 to PS2738 come from the diagnostics registry.</summary>
internal static class PdfDiagnostics
{
    /// <summary>Reports the options that do not apply to the pages of the export, each once as <c>PS2702</c> with the value that is used.</summary>
    /// <param name="options">The effective options.</param>
    /// <param name="reporter">The reporter.</param>
    public static void ReportUnusedOptions(PdfExportOptions options, DiagnosticsReporter reporter)
    {
        if (options is { PagePerBuildStep: true, Layout: not SlidePageLayout })
        {
            // Notes pages and handouts show slides at rest.
            PdfSecurityHandler.ReportAdjustment(reporter, nameof(PdfExportOptions.PagePerBuildStep), "false");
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
