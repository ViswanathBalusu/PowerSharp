// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Media;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Pdf;

/// <summary>
/// Audio and video in a PDF (spec 27 FR-PDF-402): the scene draws their poster images or its placeholder, no media bytes are written, and
/// the export says so once.
/// </summary>
internal static class PdfMediaPolicy
{
    /// <summary>Reports <c>PS2737</c> when an exported slide has a media frame.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="slides">The zero-based indices of the exported slides.</param>
    /// <param name="reporter">The reporter.</param>
    public static void Report(Presentation presentation, IReadOnlyList<int> slides, DiagnosticsReporter reporter)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.MediaNotEmbedded;
        if (reporter.IsEnabled(descriptor) && slides.Any(index => presentation.Slides[index].Shapes.Descendants().Any(static shape => shape is MediaFrame)))
        {
            reporter.Report(descriptor, default, [], descriptor.Code.ToString());
        }
    }
}
