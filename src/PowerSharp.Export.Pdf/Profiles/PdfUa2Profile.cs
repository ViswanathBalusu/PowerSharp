// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Export.Pdf.Profiles;

/// <summary>How PDF/UA-2 and Well-Tagged PDF are named in the metadata (spec 27 FR-PDF-342, FR-PDF-343; ISO 14289-2 section 5, WTPDF 1.0 section 6.1.4).</summary>
/// <remarks>The rules for the content are those of tagged PDF 2.0, which <see cref="Pdf20Mode"/> turns on, and the checks of <see cref="PdfUaProfile"/>.</remarks>
internal static class PdfUa2Profile
{
    /// <summary>The value of <c>pdfuaid:rev</c>: the year of ISO 14289-2.</summary>
    public const int Revision = 2024;

    /// <summary>The PDF Declaration of WTPDF 1.0 for accessibility.</summary>
    public const string Accessibility = "http://pdfa.org/declarations/wtpdf#accessibility1.0";

    /// <summary>The PDF Declaration of WTPDF 1.0 for reuse.</summary>
    public const string Reuse = "http://pdfa.org/declarations/wtpdf#reuse1.0";

    /// <summary>Gets the declarations of a WTPDF conformance, one for each level.</summary>
    /// <param name="conformance">The conformance.</param>
    /// <returns>The URIs; none for <see cref="WtpdfConformance.None"/>.</returns>
    public static IReadOnlyList<string> GetDeclarations(WtpdfConformance conformance)
    {
        return conformance switch
        {
            WtpdfConformance.Accessibility => [Accessibility],
            WtpdfConformance.Reuse => [Reuse],
            WtpdfConformance.AccessibilityAndReuse => [Accessibility, Reuse],
            _ => [],
        };
    }
}
