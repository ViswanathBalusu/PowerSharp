// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Fonts;

namespace PowerSharp.Import.Pdf.Text;

/// <summary>Where glyphs lie and how far they move the text position in both writing directions (ISO 32000-2 sections 9.4.4 and 9.7.4.3, spec 31 FR-IMP-221, FR-IMP-225).</summary>
internal static class VerticalText
{
    private const double ThousandthsOfText = 1000;

    /// <summary>Gets the origin of a glyph for horizontal writing, which is where its outline is drawn, relative to the text position.</summary>
    /// <param name="glyph">The glyph.</param>
    /// <param name="text">The text state.</param>
    /// <param name="isVertical">Whether the font writes vertically.</param>
    /// <returns>The offset in text space.</returns>
    public static PdfPoint GetOrigin(in PdfGlyph glyph, PdfTextState text, bool isVertical)
    {
        return isVertical
            ? new PdfPoint(-glyph.VerticalOriginX * text.FontSize * text.HorizontalScaling / 100, text.Rise - (glyph.VerticalOriginY * text.FontSize))
            : new PdfPoint(0, text.Rise);
    }

    /// <summary>Gets the displacement after a glyph.</summary>
    /// <param name="glyph">The glyph.</param>
    /// <param name="text">The text state.</param>
    /// <param name="isVertical">Whether the font writes vertically.</param>
    /// <param name="isWordSpace">Whether word spacing applies.</param>
    /// <returns>The displacement in text space.</returns>
    public static PdfPoint GetDisplacement(in PdfGlyph glyph, PdfTextState text, bool isVertical, bool isWordSpace)
    {
        double spacing = text.CharacterSpacing + (isWordSpace ? text.WordSpacing : 0);
        return isVertical
            ? new PdfPoint(0, (glyph.VerticalAdvance * text.FontSize) + spacing)
            : new PdfPoint(((glyph.Width * text.FontSize) + spacing) * text.HorizontalScaling / 100, 0);
    }

    /// <summary>Gets the displacement of a number in the array of <c>TJ</c>.</summary>
    /// <param name="adjustment">The number, in thousandths of the font size; positive numbers move back.</param>
    /// <param name="text">The text state.</param>
    /// <param name="isVertical">Whether the font writes vertically.</param>
    /// <returns>The displacement in text space.</returns>
    public static PdfPoint GetAdjustment(double adjustment, PdfTextState text, bool isVertical)
    {
        double distance = -adjustment / ThousandthsOfText * text.FontSize;
        return isVertical ? new PdfPoint(0, distance) : new PdfPoint(distance * text.HorizontalScaling / 100, 0);
    }
}
