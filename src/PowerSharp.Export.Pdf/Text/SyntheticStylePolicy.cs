// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf.Fonts;
using PowerSharp.Graphics.Text;

namespace PowerSharp.Export.Pdf.Text;

/// <summary>Chooses how runs with a synthetic bold or oblique are drawn (spec 27 FR-PDF-205).</summary>
internal static class SyntheticStylePolicy
{
    /// <summary>Chooses the rendering of a run whose font may be embedded.</summary>
    /// <param name="style">The synthetic style of the run.</param>
    /// <param name="option"><c>PdfFontOptions.SyntheticStyles</c>.</param>
    /// <returns>Text operators for a run without a synthetic style, otherwise what the option asks for.</returns>
    public static PdfTextRendering Choose(SyntheticStyle style, SyntheticStyleRendering option)
    {
        if (!style.IsBold && !style.IsOblique)
        {
            return PdfTextRendering.TextOperators;
        }

        return option switch
        {
            SyntheticStyleRendering.Outlines => PdfTextRendering.Outline,
            SyntheticStyleRendering.Raster => PdfTextRendering.Raster,
            _ => PdfTextRendering.TextOperators,
        };
    }
}
