// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp;

public sealed partial class Presentation
{
    // Fonts at save (spec 12 section 6.18.6). A font that was added needs the service, which knows how to make its data; the fonts that were read are written as they are without it.
    private void EmbedFonts(DocumentFormat format, SaveOptions options, CancellationToken cancellationToken)
    {
        if (Fonts.EmbeddedFonts.Count == 0 || !PptxVariants.IsPptxFamily(format))
        {
            return;
        }

        DiagnosticsReporter reporter = options.Diagnostics.CreateReporter();
        if (options.Layout.FontEmbedding is { } service)
        {
            _ = service.Refresh(this, reporter, cancellationToken);
            return;
        }

        foreach (EmbeddedFont font in Fonts.EmbeddedFonts)
        {
            if (font.HasOriginals)
            {
                string message = "The font \"" + MessageText.Sanitize(font.Typeface) + "\" was added to the presentation, and embedding it needs the font service of PowerSharp.Rendering: "
                    + "save with SaveOptions.Layout = RenderingLayoutServices.Default.";
                reporter.ReportAndThrow(
                    new Diagnostic { Code = FormatErrorCodes.Write, Severity = DiagnosticSeverity.Error, Category = DiagnosticCategory.NotImplemented, Message = message },
                    new FeatureNotSupportedException(FormatErrorCodes.Write, message));
            }
        }
    }
}
