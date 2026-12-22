// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering;

/// <summary>When emoji and other glyphs with colors of their own are drawn in these colors (FR-LYT-338).</summary>
public enum ColorGlyphMode
{
    /// <summary>
    /// As PowerPoint does: in color when the text has a solid fill and no outline; otherwise the one-color form of the glyph has the fill
    /// and outline of the text. Keycaps and warped text have one color. A glyph without a one-color form is drawn in color unless the text has no fill.
    /// </summary>
    PowerPoint = 0,

    /// <summary>Always in color, whatever fill and outline the text has.</summary>
    Always = 1,

    /// <summary>Never in color: the one-color form of the glyph has the fill of the text.</summary>
    Never = 2,
}
