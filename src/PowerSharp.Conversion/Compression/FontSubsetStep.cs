// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Conversion.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Text;

namespace PowerSharp.Conversion;

/// <summary>Leaves only the characters that the presentation uses in its embedded fonts (spec 34 section 4.4, FR-LOW-066). Chapter 12 makes the subsets.</summary>
internal static class FontSubsetStep
{
    public static FontCompressionReport Run(Presentation presentation, IDiagnosticsSink sink)
    {
        EmbeddedFont[] before = [.. presentation.FontsForReading.EmbeddedFonts];
        if (before.Length == 0)
        {
            return new FontCompressionReport(0, 0, 0, 0);
        }

        _ = presentation.CompressEmbeddedFonts(sink);
        IReadOnlyList<EmbeddedFont> after = presentation.FontsForReading.EmbeddedFonts;
        int subset = 0;
        var reporter = new DiagnosticsReporter(sink);
        for (int i = 0; i < before.Length; i++)
        {
            // A font that changed has another entry in the same place.
            if (!ReferenceEquals(before[i], after[i]))
            {
                subset++;
            }
            else if (!before[i].IsSubset)
            {
                DiagnosticDescriptor descriptor = DiagnosticDescriptors.FontNotSubset;
                string font = MessageText.Sanitize(before[i].Typeface);
                reporter.Report(new Diagnostic
                {
                    Code = descriptor.Code,
                    Severity = descriptor.DefaultSeverity,
                    Category = descriptor.Category,
                    Message = "The embedded font \"" + font + "\" stays whole: it does not allow subsets or cannot be read.",
                    Arguments = [new("font", font)],
                });
            }
        }

        return new FontCompressionReport(subset, before.Length - subset, before.Sum(BytesOf), after.Sum(BytesOf));
    }

    private static long BytesOf(EmbeddedFont font)
    {
        return (font.Regular?.Length ?? 0) + (font.Bold?.Length ?? 0) + (font.Italic?.Length ?? 0) + (font.BoldItalic?.Length ?? 0);
    }
}
