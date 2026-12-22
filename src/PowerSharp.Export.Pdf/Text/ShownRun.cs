// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf.Fonts;
using PowerSharp.Graphics.Text;

namespace PowerSharp.Export.Pdf.Text;

/// <summary>A glyph run with what text operators need: the codes, the widths of the viewer and the fonts.</summary>
/// <param name="Run">The run.</param>
/// <param name="Codes">The character code of each glyph.</param>
/// <param name="Widths">The width of each glyph in <c>/W</c> or <c>/Widths</c>.</param>
/// <param name="CodeBytes">The bytes of a code: 2 with Identity-H, 1 with WinAnsiEncoding.</param>
/// <param name="FontNames">The resource name of the font of each glyph, or one name for the whole run.</param>
/// <param name="Fonts">The embedded fonts in the order of <paramref name="FontNames"/>; <see langword="null"/> for a font that is not embedded.</param>
internal sealed record ShownRun(GlyphRun Run, ushort[] Codes, int[] Widths, int CodeBytes, string[] FontNames, PdfFont[]? Fonts)
{
    /// <summary>Gets the resource name of the font of a glyph.</summary>
    /// <param name="index">The index of the glyph.</param>
    /// <returns>The name.</returns>
    public string GetFontName(int index)
    {
        return FontNames.Length == 1 ? FontNames[0] : FontNames[index];
    }

    /// <summary>Gets the embedded font of a glyph.</summary>
    /// <param name="index">The index of the glyph.</param>
    /// <returns>The font, or <see langword="null"/>.</returns>
    public PdfFont? GetFont(int index)
    {
        return Fonts is null ? null : Fonts.Length == 1 ? Fonts[0] : Fonts[index];
    }
}
